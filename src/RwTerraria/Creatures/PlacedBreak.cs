using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures.Moves;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 生物主动破坏玩家放置的方块：主动攻击玩家的蜥蜴和大型生物凿穿路线，其余只被挡。
    internal static class PlacedBreak
    {
        private enum Tier { Blocked, Lizard, Large }

        private sealed class State
        {
            internal Tier Size;
            internal bool? Hostile;
            internal int Hold;
            internal BreachPlanner.Plan Plan;
            internal int EvalVersion = -1, MissVersion = -1;
            internal IntVector2 EvalGoal, MissGoal, MissAt;
            internal float Speed = 2f;
        }

        private sealed class Memory
        {
            internal int SeenAge = int.MinValue / 2, RememberedAge = -1;
        }

        private static readonly GameTable<Creature, State> States = new GameTable<Creature, State>();
        private static readonly GameTable<Tracker.CreatureRepresentation, Memory> Memories = new GameTable<Tracker.CreatureRepresentation, Memory>();
        private static float _large = 3f, _pad = 6f;
        private const float LargeBreak = 0.5f;
        // 大型站位离缺口的最远格数（雨世界不让它贴近地形，靠身体与翼展够到）
        private const int LargeReach = 5;
        private const int LargeHeldOff = 2;
        private const float ShortcutMargin = 3f;
        private static int _telegraph = 40, _remember = 160;
        private static bool _loaded;

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            Dictionary<string, object> d = ContentDb.Obj(ContentDb.Game, "placedBreak");
            _large = ContentDb.Float(d, "large", 3f);
            _telegraph = Mathf.Max(1, Mathf.RoundToInt(ContentDb.Float(d, "telegraph", 1f) * 40f));
            _remember = Mathf.RoundToInt(ContentDb.Float(d, "remember", 4f) * 40f);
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

        private static State StateOf(Creature c)
        {
            Load();
            if (!States.TryGetValue(c, out State s)) States.Add(c, s = Classify(c));
            return s;
        }

        private static Tier TierOf(Creature c)
        {
            if (c == null) return Tier.Blocked;
            State s = StateOf(c);
            return s.Hostile == false ? Tier.Blocked : s.Size;
        }

        private static State Classify(Creature c)
        {
            if (c is TerraCreature t)
            {
                Dictionary<string, int> dmg = Combat.CreatureHealth.For(t).Damage;
                bool hostile = false;
                if (dmg != null) foreach (int v in dmg.Values) hostile |= v > 0;
                return new State { Size = t.Width * t.Height / (float)(TerraScale.PlayerW * TerraScale.PlayerH) > _large ? Tier.Large : Tier.Blocked, Hostile = hostile };
            }
            return new State { Size = c.Template.IsLizard ? Tier.Lizard : c.Template.bodySize > _large ? Tier.Large : Tier.Blocked, Hostile = Hostile(c.Template) };
        }

        private static bool? Hostile(CreatureTemplate tpl)
        {
            CreatureTemplate.Relationship.Type rel = tpl.CreatureRelationship(StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.Slugcat)).type;
            if (rel == CreatureTemplate.Relationship.Type.SocialDependent) return null;
            return CreatureAttack.Hostile(rel);
        }

        private static bool HostileTo(Creature c, State s, Player p)
        {
            if (s.Hostile != null) return s.Hostile.Value;
            return CreatureAttack.Hostile(c.abstractCreature.abstractAI?.RealAI?.tracker?.RepresentationForCreature(p.abstractCreature, false)?.dynamicRelationship?.currentRelationship.type);
        }

        private static void Tick(Creature c)
        {
            Room room = c.room;
            FineGrid g = FineGrid.For(room);
            if (g == null || g.Placed.Count == 0 || c.dead || !c.Consious || c.inShortcut || Bosses.BossDirector.IsBody(c) || Projectiles.Targeting.IsFriendly(c)) return;
            Tier tier = TierOf(c);
            if (tier == Tier.Blocked) return;
            State s = StateOf(c);
            if (tier == Tier.Large && (s.Hostile != null || Target(c, s) != null))
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    Vector2 a = ch.pos, b = ch.pos + ch.vel;
                    float r = ch.rad + _pad;
                    var rect = Rect.MinMaxRect(Mathf.Min(a.x, b.x) - r, Mathf.Min(a.y, b.y) - r, Mathf.Max(a.x, b.x) + r, Mathf.Max(a.y, b.y) + r);
                    if (AnyPlaced(g, rect)) PlacedSmash.Smash(room, rect);
                }
            if (c is TerraCreature) return;

            BodyChunk head = c.mainBodyChunk;
            if (s.Hold > 0)
            {
                foreach (BodyChunk ch in c.bodyChunks) ch.vel = Vector2.zero;
                if (c is Lizard l) l.JawOpen = 1f;
                if (--s.Hold > 0) return;
                SmashTile(c, s.Plan.Breach);
                s.Plan = null;
                return;
            }
            if (head.vel.magnitude > 0.5f) s.Speed = Mathf.Lerp(s.Speed, head.vel.magnitude, 0.02f);

            Player target = Target(c, s);
            if (target == null || c.grasps != null && c.grasps.Length > 0 && c.grasps[0] != null) { s.Plan = null; return; }
            UpdatePlan(c, s, g, target, tier);
            BreachPlanner.Plan plan = s.Plan;
            if (plan == null || !AtBreach(c, plan)) return;
            if (tier == Tier.Large)
            {
                SmashTile(c, plan.Breach);
                s.Plan = null;
                return;
            }
            s.Hold = _telegraph;
        }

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
            IntVector2 at = c.abstractCreature.pos.Tile;
            if (s.MissVersion == version && s.MissGoal == bg.Tile && s.MissAt == at) return;
            float cost = tier == Tier.Large ? LargeBreak : Mathf.Max(1f, _telegraph / 40f * s.Speed * 2f);
            bool blocked = Unreachable(pf, bg) || tier == Tier.Large && HeldOffByPlaced(room, bg.Tile, c.Template);
            if (blocked)
            {
                s.Plan = BreachPlanner.Find(c, pf, bg.Tile, cost, tier != Tier.Large, LargeReach);
                if (s.Plan == null) { s.MissVersion = version; s.MissGoal = bg.Tile; s.MissAt = at; }
            }
            else if (tier == Tier.Lizard)
            {
                if (s.EvalVersion == version && Custom.ManhattanDistance(s.EvalGoal, bg.Tile) <= 1) return;
                PathFinder.PathingCell cell = pf.PathingCellAtWorldCoordinate(c.abstractCreature.pos);
                WorldCoordinate dest = pf.GetDestination;
                if (cell == null || dest.room != bg.room || Custom.ManhattanDistance(dest.Tile, bg.Tile) > 1 || cell.generation != pf.pathGeneration || !cell.costToGoal.Allowed) return;
                s.EvalVersion = version;
                s.EvalGoal = bg.Tile;
                s.Plan = BreachPlanner.Shortcut(c, pf, bg.Tile, cost, cell.costToGoal.resistance - ShortcutMargin);
            }
            if (s.Plan == null) return;
            if (was == null || was.Stand != s.Plan.Stand || was.Breach != s.Plan.Breach)
                c.abstractCreature.abstractAI.SetDestination(room.GetWorldCoordinate(s.Plan.Stand));
        }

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
            PlacedSmash.Smash(c.room, new Rect(t.x * 20f, t.y * 20f, 19.9f, 19.9f));

        private static float Spread(float d) => Mathf.Lerp(Mathf.Pow(Mathf.Max(d, 0f), 1.5f), 1f, 0.5f);

        private static BreachPlanner.Plan PlanFor(PreyTracker.TrackedPrey tp)
        {
            Creature c = tp.owner?.AI?.creature?.realizedCreature;
            if (c == null || !(tp.critRep?.representedCreature?.realizedCreature is Player) || !States.TryGetValue(c, out State s)) return null;
            return s.Plan;
        }

        internal static bool Unreachable(PathFinder pf, WorldCoordinate at)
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

        internal static Player HostileTarget(Creature c) => Target(c, StateOf(c));

        private static bool AnyPlaced(FineGrid g, Rect r)
        {
            for (int sx = Mathf.FloorToInt(r.xMin / 10f); sx <= Mathf.FloorToInt(r.xMax / 10f); sx++)
                for (int sy = Mathf.FloorToInt(r.yMin / 10f); sy <= Mathf.FloorToInt(r.yMax / 10f); sy++)
                    if (g.Solid(sx, sy) && !g.OrigSolid(sx, sy)) return true;
            return false;
        }

        private static void Remember(Tracker.CreatureRepresentation rep)
        {
            if (!(rep.representedCreature.realizedCreature is Player p)) return;
            Memory m = Memories.GetValue(rep, r => new Memory());
            if (rep.VisualContact) { m.SeenAge = rep.age; return; }
            ArtificialIntelligence ai = rep.parent.AI;
            Creature c = ai.creature.realizedCreature;
            FineGrid g = FineGrid.For(c?.room);
            if (g == null || p.room != c.room || g.Placed.Count == 0 || TierOf(c) == Tier.Blocked && !(c is Scavenger)) return;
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

    }
}
