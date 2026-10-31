using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures.Moves;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 生物对玩家放置的方块（细网格里当前实心而原始不实心的小格）的处理：按体型分小 / 中 / 大三档（参数在 game.json 的 placedBreak），
    // 主动攻击玩家的中、大型用 BreachPlanner 求凿穿路线，到站位后打碎缺口格，小型只被挡；泰拉身体没有雨世界寻路，撞着放置格停住后站定预兆再打碎前方的。
    // 中、大型对已在追踪的玩家，视线只被放置格挡住时 remember 秒内照常刷新其位置。Boss 本体不管，由其招式打碎。
    internal static class PlacedBreak
    {
        internal enum Tier { Small, Medium, Large }

        private sealed class State
        {
            internal Tier Size;
            internal bool? Hostile;
            internal int Blocked, Hold;
            internal Vector2 Dir;
            internal BreachPlanner.Plan Plan;
            // 正预兆要打碎的缺口格（雨世界生物）；泰拉身体为 null，打碎 Dir 前方
            internal IntVector2? Breach;
            // 上次比较绕路与凿墙近路时的地形版本与目标
            internal int EvalVersion = -1;
            internal IntVector2 EvalGoal;
            // 移动时主体块的平均速度（px/tick），换算破坏代价
            internal float Speed = 2f;
        }

        // 追踪表示最近一次真实看见、最近一次"记得"时的 age
        private sealed class Memory
        {
            internal int SeenAge = int.MinValue / 2, RememberedAge = -1;
        }

        private static readonly ConditionalWeakTable<Creature, State> States = new ConditionalWeakTable<Creature, State>();
        private static readonly ConditionalWeakTable<Tracker.CreatureRepresentation, Memory> Memories = new ConditionalWeakTable<Tracker.CreatureRepresentation, Memory>();
        private static float _medium = 1f, _large = 3f, _reach = 20f, _pad = 6f;
        private const float LargeBreak = 0.5f;
        // 大型站位离缺口的最远格数（原版不让它贴近地形，靠身体与翼展够到）
        private const int LargeReach = 5;
        private const int LargeHeldOff = 2;
        // 凿墙近路至少比原版绕路省这么多（格）才凿
        private const float ShortcutMargin = 3f;
        private static int _telegraph = 40, _unreachable = 80, _remember = 160;
        // 停住：主体块速度上限（px/tick）
        private const float Still = 1.5f;
        private static bool _loaded;

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            Dictionary<string, object> d = ContentDb.Obj(ContentDb.Game, "placedBreak");
            _medium = ContentDb.Float(d, "medium", 1f);
            _large = ContentDb.Float(d, "large", 3f);
            _telegraph = Mathf.Max(1, Mathf.RoundToInt(ContentDb.Float(d, "telegraph", 1f) * 40f));
            _unreachable = Mathf.RoundToInt(ContentDb.Float(d, "unreachable", 2f) * 40f);
            _remember = Mathf.RoundToInt(ContentDb.Float(d, "remember", 4f) * 40f);
            _reach = ContentDb.Float(d, "reach", 20f);
            _pad = ContentDb.Float(d, "pad", 6f);
        }

        internal static void Enable()
        {
            On.Creature.Update += (orig, self, eu) =>
            {
                Tick(self);
                orig(self, eu);
            };
            On.AbstractCreatureAI.SetDestination += (orig, self, dest) =>
            {
                Creature c = self.parent.realizedCreature;
                if (c?.room != null && States.TryGetValue(c, out State s) && s.Plan != null && self.RealAI?.utilityComparer?.HighestUtilityModule() is PreyTracker)
                    dest = c.room.GetWorldCoordinate(s.Plan.Stand);
                orig(self, dest);
            };
            On.PreyTracker.TrackedPrey.Update += (orig, self) =>
            {
                orig(self);
                if (PlanFor(self) != null) self.unreachableCounter = 0;
            };
            On.PreyTracker.TrackedPrey.PathFinderCanGetToPrey += (orig, self) => PlanFor(self) != null || orig(self);
            On.PreyTracker.TrackedPrey.Attractiveness += (orig, self) =>
            {
                float r = orig(self);
                BreachPlanner.Plan plan = PlanFor(self);
                if (plan == null) return r;
                // 抵消对不可达目标的折半，距离换成路线代价
                PathFinder pf = self.owner.AI.pathFinder;
                WorldCoordinate bg = self.critRep.BestGuessForPosition();
                if (!pf.CoordinateReachable(bg)) r *= 2f;
                if (!pf.CoordinatePossibleToGetBackFrom(bg)) r *= 2f;
                float d = self.owner.DistanceEstimation(self.owner.AI.creature.pos, bg, self.critRep.representedCreature.creatureTemplate);
                return r * Spread(d) / Spread(plan.Cost);
            };
            On.Tracker.CreatureRepresentation.Update += (orig, self) =>
            {
                orig(self);
                Remember(self);
            };
            On.Tracker.ElaborateCreatureRepresentation.Update += (orig, self) =>
            {
                orig(self);
                if (Memories.TryGetValue(self, out Memory m) && m.RememberedAge == self.age) MoveGhost(self);
            };
        }

        /// <summary>不主动攻击玩家为 Small；SocialDependent 的（尚未认出敌友）按体型，打碎时再看实时关系。</summary>
        internal static Tier TierOf(Creature c)
        {
            if (c == null) return Tier.Small;
            Load();
            if (!States.TryGetValue(c, out State s)) States.Add(c, s = Classify(c));
            return s.Hostile == false ? Tier.Small : s.Size;
        }

        private static State Classify(Creature c)
        {
            if (c is TerraCreature t)
            {
                Dictionary<string, int> dmg = Combat.CreatureHealth.For(t).Damage;
                bool hostile = false;
                if (dmg != null) foreach (int v in dmg.Values) hostile |= v > 0;
                return new State { Size = BySize(t.Width * t.Height / (float)(TerraScale.PlayerW * TerraScale.PlayerH), false), Hostile = hostile };
            }
            return new State { Size = SizeTier(c.Template), Hostile = Hostile(c.Template) };
        }

        internal static Tier SizeTier(CreatureTemplate tpl)
        {
            Load();
            return BySize(tpl.bodySize, tpl.IsLizard);
        }

        /// <summary>模板对蛞蝓猫的关系为 Eats / Attacks 为真，SocialDependent（蜥蜴、拾荒者、蝉乌贼等）为 null（按实时关系），其余为假。</summary>
        internal static bool? Hostile(CreatureTemplate tpl)
        {
            CreatureTemplate.Relationship.Type rel = tpl.CreatureRelationship(StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Slugcat)).type;
            if (rel == CreatureTemplate.Relationship.Type.SocialDependent) return null;
            return rel == CreatureTemplate.Relationship.Type.Eats || rel == CreatureTemplate.Relationship.Type.Attacks;
        }

        private static bool HostileTo(Creature c, State s, Player p)
        {
            if (s.Hostile != null) return s.Hostile.Value;
            CreatureTemplate.Relationship.Type rel = c.abstractCreature.abstractAI?.RealAI?.tracker?.RepresentationForCreature(p.abstractCreature, false)?.dynamicRelationship?.currentRelationship.type;
            return rel == CreatureTemplate.Relationship.Type.Eats || rel == CreatureTemplate.Relationship.Type.Attacks;
        }

        private static Tier BySize(float size, bool lizard) =>
            lizard ? Tier.Medium : size > _large ? Tier.Large : size >= _medium ? Tier.Medium : Tier.Small;

        private static void Tick(Creature c)
        {
            Room room = c.room;
            FineGrid g = FineGrid.For(room);
            if (g == null || g.Placed.Count == 0 || c.dead || !c.Consious || c.inShortcut || Bosses.BossDirector.IsBody(c)) return;
            Tier tier = TierOf(c);
            if (tier == Tier.Small) return;
            States.TryGetValue(c, out State s);
            if (tier == Tier.Large && (s.Hostile != null || Target(c, s) != null))
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    Vector2 a = ch.pos, b = ch.pos + ch.vel;
                    float r = ch.rad + _pad;
                    var rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x) - r, Mathf.Min(a.y, b.y) - r, Mathf.Max(a.x, b.x) + r, Mathf.Max(a.y, b.y) + r);
                    if (AnyPlaced(g, rect)) PlacedSmash.Smash(room, rect, m => Note(c, m));
                }
            if (tier == Tier.Large && c is TerraCreature) return;

            BodyChunk head = c.mainBodyChunk;
            if (s.Hold > 0)
            {
                foreach (BodyChunk ch in c.bodyChunks) ch.vel = Vector2.zero;
                if (c is TerraCreature tc) tc.Velocity.x = 0f;
                Pose(c, 1f - s.Hold / (float)_telegraph);
                if (--s.Hold > 0) return;
                if (s.Breach.HasValue) SmashTile(c, s.Breach.Value);
                else
                {
                    float half = head.rad + _reach * 0.5f;
                    Vector2 at = head.pos + s.Dir * half;
                    PlacedSmash.Smash(room, new Rect(at.x - half, at.y - half, half * 2f, half * 2f), m => Note(c, m));
                }
                s.Breach = null;
                s.Plan = null;
                return;
            }
            if (head.vel.magnitude > 0.5f) s.Speed = Mathf.Lerp(s.Speed, head.vel.magnitude, 0.02f);

            Player target = Target(c, s);
            if (target == null || c.grasps != null && c.grasps.Length > 0 && c.grasps[0] != null) { s.Blocked = 0; s.Plan = null; return; }
            if (c is TerraCreature t)
            {
                if (!t.CollideX || !Ahead(g, head, new Vector2(t.Direction, 0f))) { s.Blocked = 0; return; }
                if (++s.Blocked < _unreachable || head.vel.magnitude > Still) return;
                Note(c, $"blocked by placed cells for {s.Blocked} ticks, telegraph {_telegraph} ticks");
                s.Dir = new Vector2(t.Direction, 0f);
                s.Hold = _telegraph;
                s.Blocked = 0;
                return;
            }
            UpdatePlan(c, s, g, target, tier);
            BreachPlanner.Plan plan = s.Plan;
            if (plan == null || !AtBreach(c, plan)) return;
            if (tier == Tier.Large)
            {
                SmashTile(c, plan.Breach);
                s.Plan = null;
                return;
            }
            Note(c, $"at {plan.Stand}, breaching {plan.Breach}, telegraph {_telegraph} ticks");
            s.Dir = (room.MiddleOfTile(plan.Breach) - head.pos).normalized;
            s.Breach = plan.Breach;
            s.Hold = _telegraph;
        }

        // 求破墙路线；改动未应用完、可达表未刷新或后台在算热图时沿用旧路线
        private static void UpdatePlan(Creature c, State s, FineGrid g, Player p, Tier tier)
        {
            Room room = c.room;
            ArtificialIntelligence ai = c.abstractCreature.abstractAI?.RealAI;
            PathFinder pf = ai?.pathFinder;
            Tracker.CreatureRepresentation rep = ai?.tracker?.RepresentationForCreature(p.abstractCreature, false);
            if (pf == null || rep == null || ai.preyTracker?.MostAttractivePrey?.representedCreature != p.abstractCreature) { s.Plan = null; return; }
            if (!pf.DoneMappingAccessibility || !AimapSync.Settled(room) || AimapSync.HeatBusy(room)) return;
            WorldCoordinate bg = rep.BestGuessForPosition();
            if (bg.room != room.abstractRoom.index || !bg.TileDefined) { s.Plan = null; return; }
            int version = AimapSync.Version(room);
            BreachPlanner.Plan was = s.Plan;
            if (was != null && was.Version == version && Custom.ManhattanDistance(was.Goal, bg.Tile) <= 1 && g.PlacedTile(was.Breach.x, was.Breach.y)) return;
            s.Plan = null;
            float cost = tier == Tier.Large ? LargeBreak : Mathf.Max(1f, _telegraph / 40f * s.Speed * 2f);
            bool blocked = Unreachable(pf, bg) || tier == Tier.Large && HeldOffByPlaced(room, bg.Tile, c.Template);
            if (blocked) s.Plan = BreachPlanner.Find(c, pf, bg.Tile, cost, tier != Tier.Large, LargeReach);
            else if (tier == Tier.Medium)
            {
                if (s.EvalVersion == version && Custom.ManhattanDistance(s.EvalGoal, bg.Tile) <= 1) return;
                // 原版的绕路代价：目的地是玩家且已算到生物所在格才可用，否则下个 tick 再比
                PathFinder.PathingCell cell = pf.PathingCellAtWorldCoordinate(c.abstractCreature.pos);
                WorldCoordinate dest = pf.GetDestination;
                if (cell == null || dest.room != bg.room || Custom.ManhattanDistance(dest.Tile, bg.Tile) > 1 || cell.generation != pf.pathGeneration || !cell.costToGoal.Allowed) return;
                s.EvalVersion = version;
                s.EvalGoal = bg.Tile;
                s.Plan = BreachPlanner.Shortcut(c, pf, bg.Tile, cost, cell.costToGoal.resistance - ShortcutMargin);
            }
            if (s.Plan == null) { if (was != null) Note(c, "no breach route"); return; }
            if (was == null || was.Stand != s.Plan.Stand || was.Breach != s.Plan.Breach)
            {
                Note(c, $"{(blocked ? "plan" : "shortcut")}: stand {s.Plan.Stand}, breach {s.Plan.Breach}, cost {s.Plan.Cost:0.#} (break {cost:0.#}) toward {bg.Tile}");
                c.abstractCreature.abstractAI.SetDestination(room.GetWorldCoordinate(s.Plan.Stand));
            }
        }

        // 大型最近只能靠到离玩家 LargeHeldOff 格以外，而不计放置方块时能再近 LargeHeldOff 格以上（天然遮挡不计）
        private static bool HeldOffByPlaced(Room room, IntVector2 goal, CreatureTemplate t)
        {
            int now = AimapSync.NearestAccessible(room, goal, t, LargeReach * 2, false);
            return now > LargeHeldOff && AimapSync.NearestAccessible(room, goal, t, now - LargeHeldOff, true) <= now - LargeHeldOff;
        }

        private static bool AtBreach(Creature c, BreachPlanner.Plan plan)
        {
            IntVector2 at = c.abstractCreature.pos.Tile;
            if (Mathf.Abs(at.x - plan.Stand.x) <= 1 && Mathf.Abs(at.y - plan.Stand.y) <= 1) return true;
            return Custom.DistLess(c.mainBodyChunk.pos, c.room.MiddleOfTile(plan.Breach), c.mainBodyChunk.rad + 20f);
        }

        private static void SmashTile(Creature c, IntVector2 t) =>
            PlacedSmash.Smash(c.room, new Rect(t.x * 20f, t.y * 20f, 19.9f, 19.9f), m => Note(c, m));

        private static float Spread(float d) => Mathf.Lerp(Mathf.Pow(Mathf.Max(d, 0f), 1.5f), 1f, 0.5f);

        private static BreachPlanner.Plan PlanFor(PreyTracker.TrackedPrey tp)
        {
            Creature c = tp.owner?.AI?.creature?.realizedCreature;
            if (c == null || !(tp.critRep?.representedCreature?.realizedCreature is Player) || !States.TryGetValue(c, out State s)) return null;
            return s.Plan;
        }

        private static bool Unreachable(PathFinder pf, WorldCoordinate at)
        {
            if (pf.CoordinateReachableAndGetbackable(at)) return false;
            for (int i = 0; i < 4; i++)
                if (pf.CoordinateReachableAndGetbackable(at + Custom.fourDirections[i])) return false;
            return true;
        }

        private static Player Target(Creature c, State s)
        {
            if (c is TerraCreature t) return t.Target;
            Tracker tracker = c.abstractCreature.abstractAI?.RealAI?.tracker;
            if (tracker == null) return null;
            Player best = null;
            foreach (AbstractCreature pa in c.room.game.Players)
                if (pa.realizedCreature is Player p && p.room == c.room && !p.dead && tracker.RepresentationForCreature(pa, false) != null && HostileTo(c, s, p)
                    && (best == null || (p.mainBodyChunk.pos - c.mainBodyChunk.pos).sqrMagnitude < (best.mainBodyChunk.pos - c.mainBodyChunk.pos).sqrMagnitude))
                    best = p;
            return best;
        }

        private static bool Ahead(FineGrid g, BodyChunk head, Vector2 dir)
        {
            if (dir.sqrMagnitude < 0.01f) return false;
            for (float d = 2f; d <= _reach; d += 5f)
                if (PlacedAt(g, head.pos + dir * (head.rad + d))) return true;
            return false;
        }

        private static bool PlacedAt(FineGrid g, Vector2 p)
        {
            int sx = Mathf.FloorToInt(p.x / 10f), sy = Mathf.FloorToInt(p.y / 10f);
            return g.Solid(sx, sy) && !g.OrigSolid(sx, sy);
        }

        private static bool AnyPlaced(FineGrid g, Rect r)
        {
            for (int sx = Mathf.FloorToInt(r.xMin / 10f); sx <= Mathf.FloorToInt(r.xMax / 10f); sx++)
                for (int sy = Mathf.FloorToInt(r.yMin / 10f); sy <= Mathf.FloorToInt(r.yMax / 10f); sy++)
                    if (g.Solid(sx, sy) && !g.OrigSolid(sx, sy)) return true;
            return false;
        }

        // 预兆姿态：雨世界的攻击蓄势（蜥蜴张嘴、蜘蛛张颚、蜈蚣蓄电），其余抖动身体；t 为 0→1 的进度
        private static void Pose(Creature c, float t)
        {
            if (c is Lizard l) l.JawOpen = 1f;
            else if (c is BigSpider bs) bs.mandiblesCharged = 1f;
            else if (c is Centipede cp) cp.shockCharge = Mathf.Max(cp.shockCharge, t * 0.9f);
            else if (!(c is TerraCreature))
                foreach (BodyChunk ch in c.bodyChunks) ch.vel = Custom.RNV() * 1.5f;
        }

        private static void Remember(Tracker.CreatureRepresentation rep)
        {
            if (!(rep.representedCreature.realizedCreature is Player p)) return;
            Memory m = Memories.GetValue(rep, r => new Memory());
            if (rep.VisualContact) { m.SeenAge = rep.age; return; }
            ArtificialIntelligence ai = rep.parent.AI;
            Creature c = ai.creature.realizedCreature;
            FineGrid g = FineGrid.For(c?.room);
            if (g == null || p.room != c.room || g.Placed.Count == 0 || TierOf(c) == Tier.Small) return;
            if (rep.age - m.SeenAge > _remember || !SeesPastPlaced(ai, c, g, p)) return;
            rep.HeardThisCreature();
            rep.forgetCounter = 0;
            if (rep is Tracker.SimpleCreatureRepresentation) rep.lastSeenCoord = c.room.GetWorldCoordinate(p.mainBodyChunk.pos);
            m.RememberedAge = rep.age;
        }

        private static void MoveGhost(Tracker.ElaborateCreatureRepresentation rep)
        {
            if (!(rep.representedCreature.realizedCreature is Player p) || p.room == null) return;
            Room room = p.room;
            Vector2 pos = p.mainBodyChunk.pos;
            Tracker.Ghost best = null;
            float d = float.MaxValue;
            foreach (Tracker.Ghost gh in rep.ghosts)
                if (gh.coord.room == room.abstractRoom.index && Custom.DistLess(pos, room.MiddleOfTile(gh.coord), d))
                {
                    d = Vector2.Distance(pos, room.MiddleOfTile(gh.coord));
                    best = gh;
                }
            if (best == null) return;
            best.Move(room.GetWorldCoordinate(pos), pos);
            if (best.vel.magnitude == 0f) best.vel = Custom.RNV();
            best.lastCoord = new WorldCoordinate(-1, -1, -1, -1);
            foreach (Tracker.Ghost gh in rep.ghosts) gh.generation++;
            best.generation = 0;
            rep.bestGhostDirty = true;
        }

        private static bool SeesPastPlaced(ArtificialIntelligence ai, Creature c, FineGrid g, Player p)
        {
            if (PlayerSys.PlayerConcealment.Hidden(p)) return false;
            if (c.Blinded || p.abstractPhysicalObject.rippleLayer != ai.creature.rippleLayer && !p.abstractPhysicalObject.rippleBothSides && !ai.creature.rippleBothSides) return false;
            foreach (BodyChunk ch in p.bodyChunks)
                if (ai.VisualScore(ch.pos, ch.VisibilityBonus(ai.creature.creatureTemplate.movementBasedVision)) > 0f && SeesThroughPlaced(c.room, g, c.VisionPoint, ch.pos)) return true;
            return false;
        }

        // 放置的小格不挡：格的实心按去掉放置小格后的图案判断
        private static bool SeesThroughPlaced(Room room, FineGrid g, Vector2 a, Vector2 b)
        {
            if (SightSolid(room, g, a) || SightSolid(room, g, b)) return false;
            float dist = Vector2.Distance(a, b);
            for (float k = 20f; k < dist; k += 20f)
                if (SightSolid(room, g, Vector2.Lerp(a, b, k / dist))) return false;
            if (room.terrain != null)
                for (float k = 20f; k < dist; k += 20f)
                    if (room.terrain.Contains(Vector2.Lerp(a, b, k / dist))) return false;
            return true;
        }

        private static bool SightSolid(Room room, FineGrid g, Vector2 p)
        {
            IntVector2 t = room.GetTilePosition(p);
            if (!room.GetTile(t).Solid || !g.InTiles(t.x, t.y)) return room.GetTile(t).Solid;
            bool any = false, same = true;
            for (int i = 0; i < 4; i++)
            {
                int sx = t.x * 2 + (i & 1), sy = t.y * 2 + (i >> 1);
                bool orig = g.OrigSolid(sx, sy), kept = orig && g.Solid(sx, sy);
                any |= kept;
                same &= kept == orig;
            }
            return same ? g.OrigTerrain(t.x, t.y) == Room.Tile.TerrainType.Solid : any;
        }

        private static void Note(Creature c, string msg) => AutoTest.Runner.Trace($"placedBreak {Monsters.Of(c)}: {msg}");
    }
}
