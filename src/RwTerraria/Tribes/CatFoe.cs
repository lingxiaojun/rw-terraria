using System.Collections.Generic;
using System.Linq;
using RwTerraria.Core;
using RWCustom;
using UnityEngine;
using Part = RwTerraria.Combat.HeadShield.Result;

namespace RwTerraria.Tribes
{
    // 怪接下来几拍能伤到各处猫的范围，以及猫打中它的效果，供寻路威胁和围猎分工用。
    internal static class CatFoe
    {
        internal const float Tile = 20f, PipeTicks = 3f, CatRad = 9f, Body = 17f;

        internal sealed class Reach { internal Creature c; internal CreatureTemplate tpl; internal IntVector2[] body; internal float lag; internal Limb limb; internal IntVector2[] touch, roots; internal Room room; internal IntVector2 from; internal bool full; internal int lunge; internal float mob, speed; internal float[,] ticks, hit, bite; internal int[] prev; internal List<Shot> shots; internal List<(float t, IntVector2 at)> order; internal readonly Dictionary<(NavGraph, string, long, bool), (float, float, float, float, string)> strikes = new Dictionary<(NavGraph, string, long, bool), (float, float, float, float, string)>(); internal readonly Dictionary<(NavGraph, bool), (float[], float[], float[], float[])> cols = new Dictionary<(NavGraph, bool), (float[], float[], float[], float[])>(); internal readonly object building = new object(); internal Reach Copy() => (Reach)MemberwiseClone();
            internal (float[] t, float[] p, float[] k, float[] ks) Cols(NavGraph g, bool bites, int tiles) { if (!cols.TryGetValue((g, bites), out var v)) cols[(g, bites)] = v = (Enumerable.Repeat(float.NaN, tiles).ToArray(), new float[tiles], new float[tiles], new float[tiles]); return v; } }
        private sealed class Motion { internal float value = 1f, pace = -1f; internal bool full; internal IntVector2? goal; internal readonly List<(long t, Reach r, float stuck)> marks = new List<(long, Reach, float)>(); internal float stuck; internal long seen = -1; }
        private static readonly GameTable<Creature, Reach> reaches = new GameTable<Creature, Reach>(), pending = new GameTable<Creature, Reach>();
        private static readonly GameTable<Creature, Motion> motions = new GameTable<Creature, Motion>();

        private static float W(string key) => CatHunt.W(key);

        private static readonly HashSet<string> unmeasured = new HashSet<string>();
        internal static float Speed(Creature c)
        {
            switch (c)
            {
                case Lizard l: return Drive(l.lizardParams, l.Template) * Terrain(l.lizardParams, AItile.Accessibility.Floor, 1, 0);
                case Centipede ce when !ce.AquaCenti:
                    {
                        float z = Mathf.Clamp01(ce.size * ((ce.State as HealthState)?.health ?? 1f)), mid = 1.5f * (0.5f + z) * (ce.Red ? 1.25f : 1f) + 0.8f * (0.7f + 0.6f * z);
                        float head = ce.Small ? 1f : 3f * (0.7f + 0.6f * z) * (ce.Centiwing ? 0.7f : 1f);
                        int n = ce.bodyChunks.Length;
                        return 0.999f / (1f - 0.7f * 0.999f) * ((n - 2) * mid + head) / n;
                    }
                case Scavenger sc:
                    float e = sc.abstractCreature.personality.energy;
                    return 5.3f * Mathf.Lerp(1f, 0.3f + 0.7f * e, Mathf.Abs(e - 0.5f)) * Mathf.Lerp(1f, 0.1f, sc.Injured);
            }
            string t = c.Template.type.value;
            var table = ContentDb.Obj(Roster.Cfg, "foeSpeeds");
            if (table == null || !table.ContainsKey(t)) lock (unmeasured) if (unmeasured.Add(t)) UnityEngine.Debug.Log($"[RwTerraria] foeSpeeds 没有 {t}，按 foeSpeed");
            return ContentDb.Float(table, t, W("foeSpeed"));
        }

        private static float Drive(LizardBreedParams b, CreatureTemplate t) => 4f / 3f * b.baseSpeed * (1f + b.noGripSpeed) * (t.type == DLCSharedEnums.CreatureTemplateType.EelLizard ? Coil.Value : 1f);

        private static float Terrain(LizardBreedParams b, AItile.Accessibility acc, int dx, int dy)
        {
            var m = b.TerrainSpeed(acc);
            return m.speed * (dx != 0 ? m.horizontal : dy > 0 ? m.up : m.down);
        }

        private static readonly System.Lazy<float> Coil = new System.Lazy<float>(() => Enumerable.Range(0, 60).Average(k =>
        {
            float a = Mathf.Abs(Mathf.Sin(k / 60f * Mathf.PI));
            return Mathf.Lerp(0.25f, 1f, a < 0.6f ? Custom.LerpElasticEaseIn(0f, 1f, a / 0.6f) : Custom.LerpElasticEaseOut(0f, 1f, (a - 0.6f) / 0.4f));
        }));

        private static Reach Built(Reach r)
        {
            if (System.Threading.Volatile.Read(ref r.hit) != null) return r;
            System.Threading.Monitor.Enter(r.building);
            try
            {
                if (r.hit == null) { var (t, pv) = Route(r.room, r.tpl, r.body, r.speed, r.lag); r.ticks = t; r.prev = pv; float[,] hit = Contact(r, t, r.limb.len); r.bite = r.limb.grip > 0f && r.limb.grip < r.limb.len ? Contact(r, t, r.limb.grip) : hit; System.Threading.Volatile.Write(ref r.hit, hit); }
                return r;
            }
            finally { System.Threading.Monitor.Exit(r.building); }
        }

        private static float Hit(Reach r, IntVector2 tile, float mob) => At(Built(r).hit, tile, mob);

        private static float At(float[,] h, IntVector2 tile, float mob)
        {
            float best = tile.x < 0 || tile.y < 0 || tile.x >= h.GetLength(0) || tile.y >= h.GetLength(1) ? float.MaxValue : h[tile.x, tile.y];
            return best == float.MaxValue || mob <= 0f ? float.MaxValue : best / mob;
        }

        internal static float Touch(Reach r, IntVector2 tile) => At(Built(r).bite, tile, r.mob);

        internal static float? ArriveTrace(Creature c, IntVector2 tile) =>
            reaches.TryGetValue(c, out Reach r) && System.Threading.Volatile.Read(ref r.hit) != null && r.room == c.room ? Hit(r, tile, Mob(c)) : (float?)null;

        internal static Reach Fresh(Creature c)
        {
            Room room = c.room;
            if (room?.aimap == null) return null;
            IntVector2 from = room.GetTilePosition(c.mainBodyChunk.pos);
            float mob = Mob(c); bool full = Full(c); int lunge = Lunge(c);
            bool Fits(Reach x) => x.room == room && x.from == from && x.mob == mob && x.full == full && x.lunge == lunge;
            reaches.TryGetValue(c, out Reach done);
            if (pending.TryGetValue(c, out Reach wip) && System.Threading.Volatile.Read(ref wip.hit) != null)
            {
                pending.Remove(c);
                if (wip.room == room) { reaches.Remove(c); reaches.Add(c, wip); done = wip; }
                wip = null;
            }
            if (done != null && Fits(done)) return done;
            bool ready = done?.hit != null && done.room == room;
            if (wip != null) return ready ? done : wip;
            Limb limb = LimbOf(c);
            Reach r = new Reach
            {
                c = c, tpl = c.Template, room = room, from = from, mob = mob, speed = Speed(c), full = full, lunge = lunge, limb = limb, shots = Shots(c, room).ToList(),
                body = c.bodyChunks.Select(b => room.GetTilePosition(b.pos)).ToArray(),
                touch = limb.arms?.SelectMany(a => limb.tip ? new[] { a.Tip } : a.tChunks).Select(k => room.GetTilePosition(k.pos)).ToArray(),
                roots = limb.arms?.Select(a => room.GetTilePosition(a.connectedChunk.pos)).ToArray()
            };
            if (Landing(c) is var (land, lag))
            {
                var near = Custom.eightDirectionsAndZero.Select(d => land + d).Where(t => c.Template.AccessibilityResistance(room.aimap.getAItile(t).acc).Allowed).ToArray();
                r.body = near.Length > 0 ? near : new[] { land }; r.lag = lag;
            }
            NavThreads.Run(() => Built(r));
            if (ready) { pending.Add(c, r); return done; }
            reaches.Remove(c); reaches.Add(c, r);
            return r;
        }

        private static (IntVector2 at, float t)? Landing(Creature c)
        {
            Room room = c.room;
            if (!(c is Lizard l) || !l.applyGravity || !c.Consious || c.grabbedBy.Count > 0 || c.mainBodyChunk.contactPoint.y < 0 || c.mainBodyChunk.vel.y > -4f * c.gravity * room.gravity) return null;
            Vector2 p = c.mainBodyChunk.pos, v = c.mainBodyChunk.vel;
            for (int k = 1; k <= 200; k++)
            {
                v.y -= c.gravity * room.gravity; v *= c.airFriction;
                Room.Tile q = room.GetTile(p + v);
                if (q.Solid || q.Terrain == Room.Tile.TerrainType.Slope || q.Terrain == Room.Tile.TerrainType.Floor && v.y < 0f && !c.GoThroughFloors) return (room.GetTilePosition(p), k);
                p += v;
            }
            return null;
        }

        private static List<(float t, IntVector2 at)> Order(Reach r)
        {
            if (r.order != null) return r.order;
            float[,] t = Built(r).ticks;
            var order = new List<(float t, IntVector2 at)>();
            for (int x = 0; x < t.GetLength(0); x++) for (int y = 0; y < t.GetLength(1); y++) if (t[x, y] < float.MaxValue) order.Add((t[x, y], new IntVector2(x, y)));
            order.Sort((a, b) => a.t.CompareTo(b.t));
            return r.order = order;
        }

        private static (float[,] ticks, int[] prev) Route(Room room, CreatureTemplate tpl, IEnumerable<IntVector2> from, float speed, float lag = 0f)
        {
            AImap ai = room.aimap;
            int w = room.TileWidth, h = room.TileHeight;
            var cost = new float[w, h]; var ticks = new float[w, h]; var prev = Enumerable.Repeat(-1, w * h).ToArray();
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) { cost[x, y] = float.MaxValue; ticks[x, y] = float.MaxValue; }
            var breed = tpl.breedParameters as LizardBreedParams;
            float drive = breed == null ? 0f : Drive(breed, tpl);
            float PerTile(int x, int y, int dx, int dy) => Tile / Mathf.Max(0.1f, breed == null ? speed : drive * Terrain(breed, ai.map[x, y].acc, dx, dy));
            var open = new NavPlan.Heap();
            foreach (IntVector2 f in from)
                if (f.x >= 0 && f.y >= 0 && f.x < w && f.y < h && cost[f.x, f.y] > 0f) { cost[f.x, f.y] = 0f; ticks[f.x, f.y] = lag; open.Push((0f, 0f, f.x * h + f.y)); }
            while (open.Count > 0)
            {
                var (d, _, id) = open.Pop();
                int x = id / h, y = id % h;
                if (d > cost[x, y]) continue;
                foreach (MovementConnection m in ai.map[x, y].outgoingPaths)
                {
                    if (m.destinationCoord.room != room.abstractRoom.index || !m.destinationCoord.TileDefined) continue;
                    int nx = m.destinationCoord.x, ny = m.destinationCoord.y;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    PathCost pc = ai.ConnectionCostForCreature(m, tpl);
                    if (!pc.Allowed) continue;
                    float nd = d + pc.resistance;
                    if (nd >= cost[nx, ny]) continue;
                    bool pipe = m.type == MovementConnection.MovementType.ShortCut || m.type == MovementConnection.MovementType.NPCTransportation || m.type == MovementConnection.MovementType.BigCreatureShortCutSqueeze;
                    bool drop = m.type == MovementConnection.MovementType.DropToFloor || m.type == MovementConnection.MovementType.DropToClimb || m.type == MovementConnection.MovementType.DropToWater;
                    float step = pipe ? m.distance * PipeTicks : drop ? Mathf.Sqrt(2f * m.distance * Tile / (0.9f * room.gravity + 0.01f)) : m.distance * PerTile(nx, ny, nx - x, ny - y);
                    cost[nx, ny] = nd; ticks[nx, ny] = ticks[x, y] + step; prev[nx * h + ny] = id;
                    open.Push((nd, 0f, nx * h + ny));
                }
            }
            return (ticks, prev);
        }

        internal static List<(IntVector2 at, float t)> Path(Creature c) => Route(c) is var r && r != null ? Path(r.Value) : null;

        internal static (Reach r, IntVector2 goal, float mob)? Route(Creature c) =>
            motions.TryGetValue(c, out Motion m) && m.goal is IntVector2 goal && m.pace > 0f && Fresh(c) is Reach r ? (r, goal, m.pace) : ((Reach, IntVector2, float)?)null;

        internal static List<(IntVector2 at, float t)> Path((Reach r, IntVector2 goal, float mob) s)
        {
            Reach r = Built(s.r); IntVector2 goal = s.goal;
            int h = r.ticks.GetLength(1);
            if (goal.x < 0 || goal.y < 0 || goal.x >= r.ticks.GetLength(0) || goal.y >= h || r.ticks[goal.x, goal.y] == float.MaxValue) return null;
            var path = new List<(IntVector2, float)>();
            for (int id = goal.x * h + goal.y; id >= 0; id = r.prev[id]) path.Add((new IntVector2(id / h, id % h), r.ticks[id / h, id % h] / s.mob));
            path.Reverse();
            return path;
        }

        internal struct Limb { internal float len, grip, step, wait, stem; internal Tentacle[] arms; internal bool tip; }
        private static readonly System.Reflection.FieldInfo WakeCounter = typeof(PoleMimic).GetField("wakeUpCounter", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        private static Limb LimbOf(Creature c)
        {
            switch (c)
            {
                case Lizard l: return new Limb { len = Mathf.Max(l.lizardParams.biteInFront + l.lizardParams.biteRadBonus, l.lizardParams.attemptBiteRadius - CatRad), grip = l.lizardParams.biteInFront + l.lizardParams.biteRadBonus };
                case DaddyLongLegs d: return Arms(d.tentacles, 0f);
                case PoleMimic p: { Limb m = Arms(new[] { p.tentacle }, p.huntChunk == null ? float.MaxValue : 0f); m.stem = Mathf.Max(0f, 32f - (int)WakeCounter.GetValue(p)); return m; }
                case TentaclePlant t: return Arms(new[] { t.tentacle }, Mathf.Max(0f, 1f - t.attack) * 90f + 10f);
                case BigEel e: return new Limb { len = 120f, wait = 120f * (e.jawCharge > 0.35f ? 2.35f - e.jawCharge : e.jawCharge > 0f ? 0.35f - e.jawCharge : e.jawChargeFatigue + 0.35f) };
                case MoreSlugcats.Inspector i:
                    Tentacle[] free = i.heads.Where((_, k) => !i.HeadsCrippled(k) && !i.HeadWeaponized(k)).ToArray();
                    if (free.Length == 0) break;
                    float want = i.AI.relationshipTracker.relationships.ToArray()
                        .Where(r => r.trackerRep.representedCreature.realizedCreature is Player && r.currentRelationship.type == CreatureTemplate.Relationship.Type.Eats && r.trackerRep.VisualContact)
                        .Select(r => (1f - r.currentRelationship.intensity) / (0.05f + (Vector2.Distance(i.mainBodyChunk.pos, r.trackerRep.lastSeenCoord.Tile.ToVector2() * Tile) < 100f ? 0.09f : 0f)))
                        .DefaultIfEmpty(0f).Min();
                    Limb head = Arms(free, Mathf.Max(0f, Mathf.Ceil(want))); head.len += 25f - CatRad; head.tip = true;
                    return head;
            }
            return default;
        }

        private static Limb Arms(Tentacle[] arms, float wait) => new Limb { len = arms.Max(a => a.idealLength), step = Tile / arms[0].tProps.chunkVelocityCap, wait = wait, arms = arms };

        private static float[,] Contact(Reach r, float[,] walk, float reach)
        {
            Room room = r.room; Limb b = r.limb;
            int w = walk.GetLength(0), h = walk.GetLength(1);
            var hit = new float[w, h]; var cost = new float[w, h]; var rest = new float[w, h];
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) { hit[x, y] = float.MaxValue; cost[x, y] = float.MaxValue; rest[x, y] = -1f; }
            bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h;
            void Touch(int x, int y, float t) { for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (In(x + dx, y + dy)) hit[x + dx, y + dy] = Mathf.Min(hit[x + dx, y + dy], t); }
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) if (walk[x, y] < float.MaxValue) Touch(x, y, walk[x, y]);
            if (r.touch != null) foreach (IntVector2 t in r.touch) Touch(t.x, t.y, b.tip ? b.wait : b.stem);
            if (reach <= 0f || b.wait == float.MaxValue) return hit;
            var open = new NavPlan.Heap();
            void Push(int x, int y, float t, float rr) { if (!In(x, y) || t >= cost[x, y] && rr <= rest[x, y]) return; cost[x, y] = Mathf.Min(cost[x, y], t); rest[x, y] = Mathf.Max(rest[x, y], rr); open.Push((t, -rr, x * h + y)); }
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) if (walk[x, y] < float.MaxValue && (b.arms == null || walk[x, y] > 0f)) Push(x, y, walk[x, y] + b.wait, reach + CatRad);
            if (r.roots != null) foreach (IntVector2 t in r.roots) Push(t.x, t.y, b.wait, reach + CatRad);
            while (open.Count > 0)
            {
                var (d, nr, id) = open.Pop();
                int x = id / h, y = id % h;
                if (d > cost[x, y] && -nr < rest[x, y]) continue;
                hit[x, y] = Mathf.Min(hit[x, y], d);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if ((dx == 0 && dy == 0) || !In(nx, ny) || room.GetTile(nx, ny).Solid || dx != 0 && dy != 0 && (room.GetTile(x + dx, y).Solid || room.GetTile(x, y + dy).Solid)) continue;
                        float len = dx != 0 && dy != 0 ? 1.41f : 1f, left = -nr - len * Tile;
                        if (left >= 0f) Push(nx, ny, d + len * b.step, left);
                    }
            }
            return hit;
        }

        internal static float Mobility(Creature c)
        {
            Motion m = motions.GetOrCreateValue(c);
            long now = c.room.game.clock;
            m.full = c.grasps?.Length == 1 && Holding(c) != null;
            m.goal = m.full ? Destination(c) : null;
            if (Bound(c)) return m.value = 0f;
            m.value = 1f;
            Pace(c, m, now);
            return m.value;
        }

        private const int PaceTicks = 40;
        private static void Pace(Creature c, Motion m, long now)
        {
            if (!m.full || !(m.goal is IntVector2 goal)) { m.marks.Clear(); m.pace = -1f; return; }
            float prior = m.value * (c is Lizard z ? Mathf.Sqrt(Mathf.Max(z.AI.CombinedFear, 0.5f)) : 1f);
            if (m.pace < 0f) m.pace = prior;
            Reach cur = Fresh(c);
            if (cur == null) return;
            if (m.seen >= 0 && now > m.seen && Blocked(c, cur, goal)) m.stuck += now - m.seen;
            m.seen = now;
            if (c is Lizard l && l.animation == Lizard.Animation.ShakePrey) { m.marks.Clear(); return; }
            m.marks.RemoveAll(x => x.r.room != c.room || now - x.t > W("motionTicks"));
            if (m.marks.Count == 0 || now - m.marks[m.marks.Count - 1].t >= PaceTicks) m.marks.Add((now, cur, m.stuck));
            var first = m.marks[0];
            float span = now - first.t - (m.stuck - first.stuck);
            if (span < PaceTicks) return;
            float Rem(Reach r) { r = Built(r); return goal.x < 0 || goal.y < 0 || goal.x >= r.ticks.GetLength(0) || goal.y >= r.ticks.GetLength(1) ? float.MaxValue : r.ticks[goal.x, goal.y]; }
            float a = Rem(first.r), b = Rem(cur);
            if (a < float.MaxValue && b < float.MaxValue) m.pace = Mathf.Clamp((a - b) / span, Mathf.Min(prior, 1f), 1f);
        }

        private static bool Blocked(Creature c, Reach r, IntVector2 goal)
        {
            var path = Path((r, goal, 1f));
            if (path == null) return false;
            var ahead = path.Take(4).Select(x => x.at).ToList();
            Creature held = Holding(c);
            return c.room.abstractRoom.creatures.Select(a => a.realizedCreature).OfType<Player>().Any(p => p != held && p.room == c.room && p.bodyChunks.Any(b => ahead.Contains(c.room.GetTilePosition(b.pos))));
        }

        private static float Mob(Creature c) => motions.TryGetValue(c, out Motion m) ? m.value : 1f;

        internal static bool Full(Creature c) => motions.TryGetValue(c, out Motion m) && m.full;

        internal static bool Holds(Creature c, PhysicalObject o) => c.grasps != null && System.Array.Exists(c.grasps, g => g?.grabbed == o);

        internal static Creature Holding(Creature c) => c.grasps?.Select(g => g?.grabbed).OfType<Creature>().FirstOrDefault();

        internal static IntVector2? Destination(Creature c)
        {
            if (!(c.abstractCreature.abstractAI is AbstractCreatureAI ai) || ai.destination.room != c.room.abstractRoom.index) return null;
            if (ai.destination.TileDefined) return ai.destination.Tile;
            return ai.destination.NodeDefined && ai.destination.abstractNode < c.room.abstractRoom.nodes.Length ? c.room.LocalCoordinateOfNode(ai.destination.abstractNode).Tile : (IntVector2?)null;
        }

        private static bool Bound(Creature c) =>
            c.inShortcut || c.grabbedBy.Any(g => g.pacifying)
            || c.room.updateList.OfType<WormGrass>().Any(g => g.patches.Any(pt => pt.worms.Any(w => w.attachedChunk?.owner == c)));

        internal struct Shot { internal string name; internal float near, far, flat, drop, wait, fly, stun, p; internal bool harm, narrow; internal System.Func<float, float> lift; internal System.Func<IntVector2, bool> spot; }

        internal static readonly CreatureTemplate Cat = StaticWorld.GetCreatureTemplate(MoreSlugcats.MoreSlugcatsEnums.CreatureTemplateType.SlugNPC);

        private const float SpitStun = 3.5f, DartStun = 200f, RockStun = 45f;
        private static bool Harms(Weapon w) => w is Spear || w is ScavengerBomb;

        private static IEnumerable<Shot> Shots(Creature c, Room room)
        {
            float res = Cat.baseStunResistance;
            if (c is Lizard l)
            {
                LizardBreedParams b = l.lizardParams;
                if (l.tongue != null) yield return new Shot { name = "舌", near = Mathf.Lerp(b.attemptBiteRadius, b.tongueAttackRange, 0.2f), far = b.tongueAttackRange, wait = b.tongueWarmUp, harm = true };
                if (l.AI?.redSpitAI != null) yield return new Shot { name = "吐", near = 6f * Tile, far = 40f * 40f / 0.9f, wait = 12f, stun = SpitStun / res };
                if (b.loungeTendensy > 0f && l.graphicsModule != null)
                {
                    yield return new Shot { name = "扑", far = b.loungeDistance, wait = Crouch(l) ?? Mathf.Max(0, l.loungeDelay) + b.preLoungeCrouch, fly = b.loungeDistance / Mathf.Max(1, b.loungeMaximumFrames), harm = true, narrow = true, p = 0.999f };
                }
            }
            if (c is BigSpider s)
            {
                if (!s.spitter && s.grasps[0] == null) yield return new Shot { name = "跳", far = 120f, wait = Mathf.Max(0f, 0.2f - s.jumpStamina) * 300f + 20f, fly = 16f, harm = true };
                if (s.AI?.spitModule is BigSpiderAI.SpiderSpitModule m && m.ammo > 0) yield return new Shot { name = "射", near = 150f, far = 100f + 100f * m.ammo, wait = m.targetTrailMaxLength, stun = DartStun };
            }
            if (c is Vulture v)
            {
                if (!v.isLaserActive()) yield return new Shot { name = "冲", far = 130f, wait = (1f - v.tuskCharge) / 0.025f + 28f, fly = 130f / 21f, harm = true };
                float lo = KingTusks.Tusk.minShootRange, hi = KingTusks.Tusk.shootRange;
                if (v.kingTusks != null) yield return new Shot { name = "牙", near = Mathf.Lerp(lo, Mathf.Lerp(lo, hi, 0.3f), 0.7f), far = Mathf.Lerp(hi, hi * 0.8f, 0.7f), wait = (1f - v.kingTusks.eyesHomeIn) * 40f + 25f, fly = 40f, harm = true };
            }
            if (c is Scavenger sc && sc.grasps[0]?.grabbed is Weapon w)
            {
                float k = (sc.Elite ? 0.35f : 0.05f) * (w is Spear ? 0.13f : 0.25f), pow = sc.Elite ? 1f : 1.5f, fierce = Mathf.Max(sc.abstractCreature.personality.aggression, 1f - ((sc.State as HealthState)?.health ?? 1f));
                yield return new Shot { name = "掷", far = 1000f, flat = sc.Elite ? 0.9f : 0.975f, lift = d => d > 200f ? Mathf.Pow(d, pow) * k : 0f, wait = Mathf.Lerp(w is Rock ? 10f : sc.Elite ? 20f : 40f, 2f, Mathf.Pow(fierce, 0.93f)), fly = Mathf.Max(20f, w.exitThrownModeSpeed + 5f), harm = Harms(w), stun = RockStun / res };
            }
            if (c is DropBug db)
            {
                yield return new Shot { name = "扑", far = 120f, wait = 15f, fly = 21f, harm = true };
                yield return new Shot { name = "落", far = float.MaxValue, drop = 0.99f, wait = (1f - db.inCeilingMode) / 0.025f + 1f, fly = 14.7f, harm = true, spot = t => DropBugAI.ValidCeilingSpot(room, t) };
            }
            if (c is BigNeedleWorm nw && nw.BigAI != null)
                yield return new Shot { name = "刺", near = 50f, far = nw.fangLength + 667f, wait = Mathf.Max(0f, 65f - nw.BigAI.attackCounter) + Mathf.Max(0f, 0.95f - nw.attackReady) * 160f + (1f - nw.chargingAttack) * 55f, fly = 667f / 5f, harm = true };
            if (c is MoreSlugcats.StowawayBug sb && sb.AI != null && sb.AI.behavior != MoreSlugcats.StowawayBugAI.Behavior.Sleeping && sb.AI.behavior != MoreSlugcats.StowawayBugAI.Behavior.Hidden && sb.AI.behavior != MoreSlugcats.StowawayBugAI.Behavior.EscapeRain
                && (sb.AI.behavior != MoreSlugcats.StowawayBugAI.Behavior.Digesting || sb.placedDirection.y > 0.3f))
            {
                float idle = Enumerable.Range(0, sb.heads.Length).Min(k => sb.grasps[k] != null ? float.MaxValue : sb.headFired[k] ? (1f - sb.heads[k].retractFac) / 0.0055f : 0f);
                if (idle < float.MaxValue) yield return new Shot { name = "吞", far = sb.headLength + CatRad + 16f, wait = Mathf.Max(idle, sb.spitCooldown + 1f, sb.placedDirection.y > 0.3f ? 0f : sb.huntDelay), fly = 45f, harm = true };
            }
            if (c is Cicada ci && ci.AI?.behavior == CicadaAI.Behavior.Antagonize)
            {
                int n = ci.AI.antagonizeMethodCounter;
                float swap = ci.AI.antagonizeMethod == ci.gender ? 0f : ci.AI.antagonizeMethod ? Mathf.Max(0f, 120f - n) + 10f : Mathf.Max(0f, 80f - n) + 80f;
                yield return new Shot { name = "撞", far = 160f, wait = ci.chargeCounter > 0 ? Mathf.Max(0f, 21f - ci.chargeCounter) : swap + 21f, fly = 18f, stun = 4f, spot = t => room.aimap.getTerrainProximity(t) > 1 };
            }
            if (c is JetFish jf && jf.AI?.behavior == JetFishAI.Behavior.Hunt)
                yield return new Shot { name = "撞", far = 1.5f * Tile, wait = jf.AI.attackCounter > 0 ? 0f : jf.AI.attackCounter + 51f, stun = (0.1f * 30f + 10f) / res };
        }

        private static readonly GameTable<Room, Dictionary<NavGraph, System.Threading.Tasks.Task<Dictionary<string, (IntVector2 at, int ticks, int stun, bool dies)>>>> falls = new GameTable<Room, Dictionary<NavGraph, System.Threading.Tasks.Task<Dictionary<string, (IntVector2 at, int ticks, int stun, bool dies)>>>>();

        internal static Dictionary<string, (IntVector2 at, int ticks, int stun, bool dies)> Falls(NavGraph g)
        {
            System.Threading.Tasks.Task<Dictionary<string, (IntVector2, int, int, bool)>> job;
            var byGraph = falls.GetValue(g.Cat.Room, _ => new Dictionary<NavGraph, System.Threading.Tasks.Task<Dictionary<string, (IntVector2 at, int ticks, int stun, bool dies)>>>());
            lock (byGraph) if (!byGraph.TryGetValue(g, out job)) byGraph[g] = job = Job(g);
            return job.Result;
        }

        private static System.Threading.Tasks.Task<Dictionary<string, (IntVector2 at, int ticks, int stun, bool dies)>> Job(NavGraph k) => NavThreads.Run(() =>
            {
                var nodes = k.Out.Keys.ToArray(); var got = new (IntVector2, int, int, bool)[nodes.Length];
                System.Threading.Tasks.Parallel.For(0, nodes.Length, NavThreads.Options, i => { IntVector2 t = NavPose.Tile(nodes[i]); got[i] = NavPhys.At(k.Cat, nodes[i][0], t.x, t.y, 1).Knocked(); });
                return Enumerable.Range(0, nodes.Length).ToDictionary(i => nodes[i], i => got[i]);
            });

        internal static (IntVector2 at, int ticks, int stun, bool dies) Fall(NavGraph g, string node, IntVector2 tile) =>
            g != null && node != null && Falls(g).TryGetValue(node, out var f) ? f : (tile, 0, 0, false);

        internal static (float t, float p, float knock, float stun, string kind) StrikeHit(Reach r, NavGraph g, string node, IntVector2 tile, Vector2 at, bool bites)
        {
            var key = (g, node, ((long)tile.x << 32) | (uint)tile.y, bites);
            lock (r.strikes) if (r.strikes.TryGetValue(key, out var got)) return got;
            var v = StrikeOnce(r, g, node, tile, at, bites);
            lock (r.strikes) r.strikes[key] = v;
            return v;
        }

        private static float? Crouch(Lizard l) => l.animation == Lizard.Animation.Lounge ? 0f : l.animation == Lizard.Animation.PrepareToLounge ? Mathf.Max(0, l.lizardParams.preLoungeCrouch - l.timeInAnimation) : (float?)null;

        private static int Lunge(Creature c) => c is Lizard l && Crouch(l) is float w ? 1 + Mathf.CeilToInt(w / 10f) : 0;

        private static (float t, float p, float knock, float stun, string kind) StrikeOnce(Reach r, NavGraph g, string node, IntVector2 tile, Vector2 at, bool bites)
        {
            Room room = r.room;
            bool full = r.full;
            bites &= !full;
            float mob = r.mob, best = bites ? Hit(r, tile, mob) : float.MaxValue, bp = 0f;
            string bk = "咬";
            if (mob <= 0f) return (best, bp, float.MaxValue, 0f, bk);
            List<(float t, IntVector2 at)> order = Order(r);
            float horizon = W("horizon");
            var f = Fall(g, node, tile);
            float land = float.NaN, kb = float.MaxValue, ks = 0f;
            foreach (Shot s in r.shots)
            {
                bool knock = !s.harm && !f.dies && !bites;
                if (knock && full || s.harm && full || s.narrow && room.aimap.getAItile(tile).narrowSpace) continue;
                int n = Mathf.CeilToInt(Mathf.Min(s.far, 1e5f) / Tile);
                bool disk = 4 * (2 * n + 1) * (2 * n + 1) < order.Count;
                foreach (var q in disk ? Around(Built(r).ticks, tile, n) : order)
                {
                    float cap = knock ? kb : best;
                    if ((q.t + s.wait) / mob >= cap || q.t > horizon) { if (disk) continue; break; }
                    if (Mathf.Abs(q.at.x - tile.x) > n || Mathf.Abs(q.at.y - tile.y) > n) continue;
                    Vector2 from = room.MiddleOfTile(q.at);
                    float d = Vector2.Distance(from, at);
                    float hit = (q.t + s.wait + (s.fly > 0f ? d / s.fly : 0f)) / mob;
                    if (hit >= cap || d < s.near || d > s.far) continue;
                    Vector2 aim = s.lift == null ? at : at + new Vector2(0f, s.lift(d)), dir = (aim - from).normalized;
                    if (Mathf.Abs(dir.x) < s.flat || s.drop > 0f && -dir.y < s.drop || s.spot != null && !s.spot(q.at) || s.narrow && room.aimap.getAItile(q.at).narrowSpace || !room.VisualContact(from, aim)) continue;
                    if (knock) { kb = hit; ks = s.stun; if (disk) continue; break; }
                    float t = After(r, bites, hit, s.harm, s.stun, f, ref land);
                    if (t < best) { best = t; bp = s.harm && bites ? s.p : 0f; bk = s.name; }
                    if (!s.harm && !f.dies && !disk) break;
                }
            }
            return (best, bp, kb, ks, bk);
        }

        private static float After(Reach r, bool bites, float hit, bool harm, float stun, (IntVector2 at, int ticks, int stun, bool dies) f, ref float land)
        {
            if (harm || f.dies) return hit;
            if (float.IsNaN(land)) land = bites && r != null ? Hit(r, f.at, r.mob) : float.MaxValue;
            if (land == float.MaxValue) return float.MaxValue;
            return hit + Mathf.Max(f.ticks, Mathf.Max(0f, land - hit));
        }

        private static IEnumerable<(float t, IntVector2 at)> Around(float[,] t, IntVector2 tile, int n)
        {
            for (int x = Mathf.Max(0, tile.x - n); x <= Mathf.Min(t.GetLength(0) - 1, tile.x + n); x++)
                for (int y = Mathf.Max(0, tile.y - n); y <= Mathf.Min(t.GetLength(1) - 1, tile.y + n); y++)
                    if (t[x, y] < float.MaxValue) yield return (t[x, y], new IntVector2(x, y));
        }

        internal sealed class Flight { internal bool harm; internal float stun; internal readonly Dictionary<int, float> at = new Dictionary<int, float>(); }

        internal static List<Flight> Flights(Room room, Player p)
        {
            var all = new List<Flight>();
            float res = Cat.baseStunResistance;
            int h = room.TileHeight;
            void Add(bool harm, float stun, Vector2 pos, Vector2 vel, float g, float fr, float lift, bool slowFirst, float exit, int frames, float rad)
            {
                var fl = new Flight { harm = harm, stun = stun };
                float r = rad + CatRad;
                for (int k = 1; k <= 400; k++)
                {
                    Vector2 next = pos + vel;
                    FloatRect? wall = SharedPhysics.ExactTerrainRayTrace(room, pos, next);
                    if (wall.HasValue) next = new Vector2(wall.Value.left, wall.Value.bottom);
                    for (int x = Mathf.Max(0, (int)((Mathf.Min(pos.x, next.x) - r) / Tile)); x <= Mathf.Min(room.TileWidth - 1, (int)((Mathf.Max(pos.x, next.x) + r) / Tile)); x++)
                        for (int y = Mathf.Max(0, (int)((Mathf.Min(pos.y, next.y) - r) / Tile)); y <= Mathf.Min(h - 1, (int)((Mathf.Max(pos.y, next.y) + r + Body) / Tile)); y++)
                            for (float down = 0f; down <= Body && !fl.at.ContainsKey(x * h + y); down += Body / 2f)
                            {
                                Vector2 m = room.MiddleOfTile(x, y) - new Vector2(0f, down), ab = next - pos;
                                float u = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(m - pos, ab) / ab.sqrMagnitude) : 0f;
                                if ((pos + ab * u - m).sqrMagnitude <= r * r) fl.at[x * h + y] = k;
                            }
                    if (wall.HasValue || room.PointSubmerged(next) || !room.IsPositionInsideBoundries(room.GetTilePosition(next))) break;
                    if (slowFirst) { if (vel.magnitude < exit || frames > 0 && --frames == 0) break; vel.y -= g; vel *= fr; pos += vel; vel.y += lift; }
                    else { pos = next; vel.y -= g; if (vel.magnitude < exit) break; }
                }
                if (fl.at.Count > 0) all.Add(fl);
            }
            foreach (UpdatableAndDeletable o in room.updateList)
            {
                if (o is Weapon w && w.mode == Weapon.Mode.Thrown && w.thrownBy != p && w.HitThisObject(p))
                    Add(Harms(w), RockStun / res, w.firstChunk.pos, w.firstChunk.vel, w.gravity, w.airFriction, w is Spear ? 0.45f : 0f, true,
                        w.overrideExitThrownSpeed > 0f ? w.overrideExitThrownSpeed : w.exitThrownModeSpeed, w.throwModeFrames, w.firstChunk.rad + (w.thrownBy is Player ? 5f : 0f));
                else if (o is LizardSpit s && s.stickChunk == null && s.massLeft == 1f)
                    Add(false, SpitStun / res + 50.5f * 0.1f / (p.TotalMass + 0.1f), s.pos, s.vel, 0.9f, 1f, 0f, false, 0f, -1, 4f);
                else if (o is DartMaggot d && d.mode == DartMaggot.Mode.Shot)
                    Add(false, DartStun, d.firstChunk.pos, d.firstChunk.vel, d.gravity, 1f, 0f, false, 30f, -1, 1f);
            }
            return all;
        }

        internal static (float hit, float trap) Trap(Flight fl, NavGraph g, string node, IntVector2 tile)
        {
            if (!fl.at.TryGetValue(tile.x * g.Cat.Room.TileHeight + tile.y, out float hit)) return (float.MaxValue, 0f);
            var f = Fall(g, node, tile);
            return (hit, fl.harm || f.dies ? -1f : Mathf.Max(fl.stun, f.ticks + f.stun));
        }

        internal static float SpearDamage(Player p) =>
            ModManager.MSC && p.gourmandExhausted ? 0.3f : p.slugcatStats.throwingSkill == 0 ? 0.66f : p.slugcatStats.throwingSkill == 2 ? (ModManager.MSC && p.SlugCatClass == MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Gourmand ? 3f : 1.25f) : 1f;

        internal sealed class Blow
        {
            private readonly bool terra, vital, lizard, quick, cyan;
            private readonly float health, res, dr0, dr1, stunRes, limit, fixedHarm = -1f, grip, shield, jaw;

            internal Blow(Creature c, Player by, AbstractPhysicalObject.AbstractObjectType weapon, Player victim)
            {
                CreatureTemplate t = c.Template;
                int i = (weapon == AbstractPhysicalObject.AbstractObjectType.Spear ? Creature.DamageType.Stab : Creature.DamageType.Blunt).Index;
                dr0 = i != -1 && t.damageRestistances[i, 0] > 0f ? t.damageRestistances[i, 0] : 1f;
                dr1 = i != -1 && t.damageRestistances[i, 1] > 0f ? t.damageRestistances[i, 1] : 1f;
                res = t.baseDamageResistance; stunRes = t.baseStunResistance; limit = t.instantDeathDamageLimit;
                lizard = c is Lizard; quick = t.quickDeath && !lizard;
                if (c is Lizard l) { shield = l.lizardParams.headShieldAngle; jaw = l.JawOpen; cyan = t.type == CreatureTemplate.Type.CyanLizard; }
                if (c is Player q && !q.isNPC)
                {
                    var h = PlayerSys.PlayerHealth.For(q);
                    terra = true; health = h.Life / (float)Mathf.Max(1, h.MaxLife);
                    fixedHarm = h.Taken(weapon == null ? Combat.DamageTable.ForCreature(by, "hit") : Combat.DamageTable.ForThrown(by, weapon)) / (float)Mathf.Max(1, h.MaxLife);
                }
                else if (c is Creatures.TerraCreature || Combat.CreatureHealth.TryGet(c, out var boss) && boss.Boss)
                {
                    var h = Combat.CreatureHealth.For(c);
                    terra = true; health = h.LifeMax > 0 ? h.Life / (float)h.LifeMax : 1f; res = Combat.CreatureFights.TerraResist(c); dr0 = 1f;
                    if (h.Boss) fixedHarm = 0f;
                }
                else { vital = c.State is HealthState; health = (c.State as HealthState)?.health ?? 1f; }
                grip = victim != null && Holds(c, victim) && !lizard ? Grip(c, victim) : 0f;
            }

            internal Part Hit(Vector2 dir, Vector2 face) => lizard ? Combat.HeadShield.Judge(dir, face, jaw, shield) : Part.None;

            internal float Harm(float damage, Part part) => fixedHarm >= 0f ? fixedHarm : damage / res / dr0 * Combat.HeadShield.Mult(part);

            internal int Enough(float h) => h <= 0f ? int.MaxValue : Mathf.FloorToInt(health / h) + 1;

            internal float Kill(IList<(float a, float h)> shots, float window, float spent = 0f, List<(float p, float harm)> live = null)
            {
                float sum = 0f;
                void Go(int i, float p, float harm, float top)
                {
                    if (p < 1e-5f) return;
                    if (i == shots.Count)
                    {
                        float dead = Dead(health - spent - harm, top, window);
                        sum += p * dead; live?.Add((p * (1f - dead), harm));
                        return;
                    }
                    var (a, h) = shots[i];
                    Go(i + 1, p * a, harm + h, Mathf.Max(top, h));
                    Go(i + 1, p * (1f - a), harm, top);
                }
                Go(0, 1f, 0f, 0f);
                return sum;
            }


            private float Dead(float h, float d, float window)
            {
                if (terra) return h <= 0f ? 1f : 0f;
                if (!lizard && d >= limit) return 1f;
                if (!vital) return 0f;
                float now = quick ? (h < -1f ? 1f : h < 0f ? 1f - (1f + h) * 0.67f : 0f) : 0f;
                return 1f - (1f - now) * (1f - Bleeds(h, window));
            }

            private (float st, float spread) Stunned(float damage, float bonus, Part part)
            {
                if (terra) return (0f, 0f);
                float st = (damage * 30f + bonus) / stunRes / dr1;
                if (part == Part.Shield) st = (damage * 15f + bonus * 2f / 3f) / stunRes * (cyan ? 1.2f : 1f);
                else if (part == Part.Mouth) st = Mathf.Min(st * 2f, 120f);
                if (lizard) { float a = Mathf.InverseLerp(0.75f, 0f, health); st *= health < 0.5f ? 1f + a * 1.5f : 1f; return (st, st * a); }
                return vital ? (st * 1.5f, st * Mathf.InverseLerp(0.5f, 0f, health)) : (st, 0f);
            }

            internal float Stun(float damage, float bonus, Part part = Part.None) { var (st, spread) = Stunned(damage, bonus, part); return st + spread / 2f; }

            internal float Loosen(float damage, float bonus, Part part = Part.None)
            {
                if (!lizard) return grip;
                var (st, spread) = Stunned(damage, bonus, part);
                return st >= LizardDrops ? 1f : st + spread < LizardDrops ? 0f : 1f - (LizardDrops - st) / spread;
            }
        }


        private const float LizardDrops = 10f;

        private static float Grip(Creature holder, Player victim)
        {
            switch (holder)
            {
                case PoleMimic _: return 1f;
                case TentaclePlant _: return ModManager.MMF ? 1f : 0f;
                case DaddyLongLegs d:
                    if (victim != null && Eating(d, victim)) return 0f;
                    int k = victim == null ? 1 : d.tentacles.Count(t => t.grabChunk?.owner == victim);
                    return d.SizeClass ? Mathf.Pow(0.5f, Mathf.Max(0, k - 1)) : 1f;
            }
            return 0f;
        }

        private static readonly System.Reflection.FieldInfo EatObjects = typeof(DaddyLongLegs).GetField("eatObjects", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        private static bool Eating(DaddyLongLegs d, Player victim) => EatObjects?.GetValue(d) is System.Collections.IEnumerable list && list.Cast<object>().Any(o => (o.GetType().GetField("chunk")?.GetValue(o) as BodyChunk)?.owner == victim);

        internal static float? Doom(Creature holder, Player victim)
        {
            switch (holder)
            {
                case PoleMimic m: return m.extended * Custom.LerpMap(Vector2.Distance(victim.mainBodyChunk.pos, m.rootPos), 150f, 50f, 280f, 30f) + 30f;
                case TentaclePlant t: return t.extended / 0.0125f + 30f;
                case DaddyLongLegs d:
                    float done = EatObjects?.GetValue(d) is System.Collections.IEnumerable list ? list.Cast<object>().Where(o => (o.GetType().GetField("chunk")?.GetValue(o) as BodyChunk)?.owner == victim)
                        .Select(o => (float)o.GetType().GetField("progression").GetValue(o)).DefaultIfEmpty(-1f).Max() : -1f;
                    return done >= 0f ? Mathf.Max(0f, 0.5f - done) / 0.0125f : 40f + Vector2.Distance(victim.mainBodyChunk.pos, d.mainBodyChunk.pos) / 5f;
            }
            return null;
        }

        internal static float Near1(float front, float gape)
        {
            float sum = 0f;
            for (int k = 0; k < 20; k++) { float d = Tile * Mathf.Sqrt((k + 0.5f) / 20f); sum += Aim(d, front, gape); }
            return sum / 20f;
        }

        internal static float Aim(float d, float front, float gape)
        {
            if (d + front <= gape) return 1f;
            if (Mathf.Abs(d - front) >= gape) return 0f;
            return Mathf.Acos(Mathf.Clamp((d * d + front * front - gape * gape) / (2f * d * front), -1f, 1f)) / Mathf.PI;
        }

        internal static float Grip(CreatureTemplate t) => t.breedParameters is LizardBreedParams b ? b.biteChance * Near1(b.biteInFront, Mathf.Max(8f, CatRad) + b.biteRadBonus)
            : Mathf.Min(1f, ContentDb.Float(ContentDb.Obj(Roster.Cfg, "foeBites"), t.type.value, 0.999f));

        internal static float Worth(CreatureTemplate t) => Mathf.Sqrt(t.baseDamageResistance * Grip(t) * W("throwTicks"));

        internal static float Lethal(float worth) => worth / W("throwTicks");

        internal static float DiesAnyway(Creature c, float window) => c.State is HealthState hs ? Bleeds(hs.health, window) : 0f;

        private static float Bleeds(float health, float window) => health < 0f ? 1f - Mathf.Pow(1f - Mathf.Min(1f, -health) * 0.025f, window) : 0f;
    }
}
