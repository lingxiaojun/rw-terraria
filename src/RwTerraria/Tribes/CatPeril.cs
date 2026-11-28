using System.Collections.Generic;
using System.Linq;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 假设房里每只敌对怪随时可能冲任一只猫，连同飞着的投射物折成猫沿路线的累积风险率 H = −ln(1−p)，供导航和部族决策共用。
    internal sealed class Peril
    {
        internal struct Trip
        {
            internal float Ticks, Worm, WormNow, Linger, Rate; internal float[] Caught; internal Peril Owner; internal long At;
        }

        private sealed class Foe
        {
            internal Creature C; internal int StunEnd; internal IntVector2 At; internal bool Bites, Full, Carrier;
            internal float P0, Rate;
            internal Player Terra; internal float Scale; internal float[] TerraTicks;
        }

        private readonly Foe[] key;
        private readonly List<CatFoe.Flight> flights;
        private readonly List<object> flying;
        private readonly NavGraph g;
        private readonly Room room;
        private readonly float sigma, within, haste, margin;
        private readonly float[] flightAt, trap, off;
        private static readonly GameTable<Room, Dictionary<(NavGraph, Player), (IntVector2 at, float[] map)>> terraMaps = new GameTable<Room, Dictionary<(NavGraph, Player), (IntVector2, float[])>>();
        private readonly byte[] filled;
        private readonly float[][] cols, colp, colk, colks;
        private readonly CatFoe.Reach[] reach;
        private Dictionary<int, float> blockedUntil;
        private readonly float[] run, climb; private readonly int stamina; private readonly float air;
        private readonly List<(CatFoe.Reach r, IntVector2 goal, float mob)> carriers;
        private readonly IntVector2[] mine; private readonly float grass0; private readonly int plants;
        internal readonly long Origin;
        private readonly Vector2 me0, me1;

        internal int Count => key.Length + flights.Count;
        private int Size => 2 * Count + 1 + key.Length;
        private int Worm => 2 * Count;
        internal int Flights => flights.Count;
        internal float Within => within;

        private Peril(Foe[] key, List<object> flying, List<CatFoe.Flight> flights, NavGraph g, Room room, Player p, float grass0, float air)
        {
            this.key = key; this.flying = flying; this.flights = flights; this.g = g; this.room = room; this.air = air; me0 = p.bodyChunks[0].pos; me1 = p.bodyChunks[1].pos;
            (run, climb) = Tired(p); stamina = Stamina(p);
            Origin = room.game.clock;
            sigma = CatHunt.W("arriveSigma"); within = Ahead; haste = CatHunt.W("foeHaste"); margin = CatHunt.W("arriveMargin");
            int tiles = room.TileWidth * room.TileHeight, n = key.Length;
            filled = new byte[flights.Count > 0 ? tiles : 0];
            flightAt = new float[tiles * flights.Count]; trap = new float[tiles * flights.Count];
            off = key.Select(k => Mathf.Max(0f, k.StunEnd - Origin)).ToArray();
            reach = key.Select(k => k.Terra != null ? null : CatFoe.Fresh(k.C)).ToArray();
            cols = new float[n][]; colp = new float[n][]; colk = new float[n][]; colks = new float[n][];
            for (int i = 0; i < n; i++)
                if (reach[i] != null) (cols[i], colp[i], colk[i], colks[i]) = reach[i].Cols(g, key[i].Bites, tiles);
            carriers = key.Where(k => k.Carrier).Select(k => CatFoe.Route(k.C)).Where(x => x != null).Select(x => x.Value).ToList();
            mine = p.bodyChunks.Select(b => room.GetTilePosition(b.pos)).ToArray(); this.grass0 = grass0; plants = NavWorms.PlantsOf(room).Version;
        }

        private Dictionary<int, float> Blocked()
        {
            if (blockedUntil != null) return blockedUntil;
            var b = new Dictionary<int, float>();
            int h = room.TileHeight;
            void Put(int x, int y, float t)
            {
                if (x < 0 || y < 0 || x >= room.TileWidth || y >= h || System.Array.Exists(mine, m => m.x == x && m.y == y)) return;
                b[x * h + y] = Mathf.Max(b.TryGetValue(x * h + y, out float u) ? u : 0f, t);
            }
            foreach (var r in carriers)
                if (CatFoe.Path(r) is List<(IntVector2 at, float t)> path)
                    foreach (var (at, t) in path)
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = -1; dy <= 1; dy++) Put(at.x + dx, at.y + dy, t);
            return blockedUntil = b;
        }

        private static List<object> Flying(Room room)
        {
            var l = new List<object>();
            foreach (UpdatableAndDeletable o in room.updateList) if (o is Weapon w && w.mode == Weapon.Mode.Thrown || o is LizardSpit s && s.stickChunk == null && s.massLeft == 1f || o is DartMaggot d && d.mode == DartMaggot.Mode.Shot) l.Add(o);
            return l;
        }

        internal static double SnapMs;

        private const int Drift0 = 2;
        private static int Drift(IntVector2 a, IntVector2 b) => System.Math.Max(System.Math.Abs(a.x - b.x), System.Math.Abs(a.y - b.y));

        internal static Peril Of(Player p, NavGraph g, Peril last)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return Build(p, g, last); }
            catch (System.Exception e) { RwTerraria.Core.Log.Warn($"Peril: snapshot for {p.abstractCreature.ID} failed, kept the last one: {e}"); return last; }
            finally { SnapMs += sw.Elapsed.TotalMilliseconds; }
        }

        private static bool Near(float a, float b, float by = 0.1f) => a == b || Mathf.Abs(a - b) <= by * Mathf.Max(Mathf.Abs(a), Mathf.Abs(b));

        private static bool Soon(float a, float b) => a == b || Mathf.Abs(a - b) <= Mathf.Max(0.1f * Mathf.Max(a, b), 5f);

        internal string Dbg => $"剂{grass0:0.00} 份{NavWorms.Shares(g.Cat, me0, me1) + NavWorms.PlantShares(NavWorms.PlantsOf(room), g.Cat, me0, me1):0}";

        internal bool Same(Peril o) => o == this || o != null && Same(o, g, room, flying, key, reach, stamina, plants, air);

        private static bool Same(Peril last, NavGraph g, Room room, List<object> flying, Foe[] key, CatFoe.Reach[] reach, int stamina, int plants, float air) =>
            last.g == g && last.room == room && last.flying.SequenceEqual(flying) && last.key.Length == key.Length && last.key.Zip(key, Same).All(x => x)
            && last.reach.Zip(reach, (r, f) => r == f || r != null && f != null && Drift(r.from, f.from) <= Drift0 && r.mob == f.mob && r.full == f.full && r.lunge == f.lunge && r.lag == 0f && f.lag == 0f).All(x => x)
            && last.stamina == stamina && last.plants == plants && Breaths(last.air) == Breaths(air);

        private static int Breaths(float air) => air == float.MaxValue ? -1 : (int)(air / AirStep);

        private const float AirStep = 20f;

        private static bool Same(Foe a, Foe b) => a.C == b.C && Soon(a.StunEnd, b.StunEnd) && Drift(a.At, b.At) <= Drift0 && a.Bites == b.Bites && a.Full == b.Full && a.Carrier == b.Carrier
            && a.Terra == b.Terra && Near(a.Scale, b.Scale, 0.2f) && Near(a.Rate, b.Rate);

        private static Peril Build(Player p, NavGraph g, Peril last)
        {
            Room room = p.room;
            long now = room.game.clock;
            Scan scan = ScanOf(room);
            var found = new List<Foe>();
            Fastest(p);
            foreach (var (c, bites) in scan.Foes) if (c.room == room && !c.dead && !c.slatedForDeletetion) found.Add(Read(c, p, (int)now, bites));
            foreach (Player q in scan.Players) if (PlayerThreat?.Invoke(p, q) is var (st, pace) && st > 0f) found.Add(Terran(q, p, (int)now, st, pace));
            var key = found.ToArray();
            var flying = scan.Flying;
            float air = Air(p, g);
            int plants = NavWorms.PlantsOf(room, true).Version;
            var reach = key.Select(k => k.Terra != null ? null : CatFoe.Fresh(k.C)).ToArray();
            if (last != null && now - last.Origin <= CatHunt.W("arriveMargin") && Same(last, g, room, flying, key, reach, Stamina(p), plants, air)) return last;
            var fl = flying.Count == 0 ? new List<CatFoe.Flight>() : CatFoe.Flights(room, p);
            return new Peril(key, flying, fl, g, room, p, Grass(p), air);
        }

        private static float Air(Player p, NavGraph g) => p.submerged ? NavAir.Of(NavPhys.From(p, new NavCat(p)), NavAir.Drown).Left(g.Drain) : float.MaxValue;

        private sealed class Scan { internal long At = -1; internal readonly List<(Creature c, bool bites)> Foes = new List<(Creature, bool)>(); internal readonly List<Player> Players = new List<Player>(); internal List<object> Flying; }

        private static readonly GameTable<Room, Scan> scans = new GameTable<Room, Scan>();

        private static Scan ScanOf(Room room)
        {
            Scan s = scans.GetOrCreateValue(room);
            long now = room.game.clock;
            if (s.At == now) return s;
            s.At = now; s.Foes.Clear(); s.Players.Clear();
            foreach (AbstractCreature a in room.abstractRoom.creatures)
            {
                if (a.realizedCreature is Player q && !q.isNPC && !q.dead && q.room == room && !q.inShortcut) s.Players.Add(q);
                else if (a.realizedCreature is Creature c && c.room == room && !c.dead && !(c is PoleMimic || c is TentaclePlant) && CatHunt.Intent(c) is int k && k > 0) { CatFoe.Mobility(c); s.Foes.Add((c, k == 2)); }
            }
            s.Flying = Flying(room);
            return s;
        }

        private static Foe Read(Creature c, Player p, int now, bool bites)
        {
            var f = new Foe { C = c, StunEnd = now + c.stun, At = c.room.GetTilePosition(c.mainBodyChunk.pos), Bites = bites, Full = CatFoe.Full(c), P0 = Mathf.Min(CatFoe.Grip(c.Template), MaxP) };
            f.Carrier = f.Full && !CatFoe.Holds(c, p);
            f.Rate = Rate(p, c);
            return f;
        }

        internal static float Rate(Player cat, Creature c) => c is Player q && !q.isNPC
            ? (PlayerThreat?.Invoke(cat, q) is var (st, _) ? CatFoe.Lethal(st) : 0f) : -Mathf.Log(1f - Mathf.Min(CatFoe.Grip(c.Template), MaxP));

        internal static float Ahead => CatHunt.W("horizon") / 2f;

        internal static System.Func<Player, Player, (float threat, float pace)> PlayerThreat;

        internal static bool Running(Player q) => q.Consious && q.stun == 0 && !q.inShortcut && q.grabbedBy.Count == 0 && PlayerSys.Riding.Of(q) == null && (q.isNPC || PlayerSys.PlayerHealth.For(q).Immune <= 0)
            && (q.canJump > 0 || q.bodyMode == Player.BodyModeIndex.ClimbingOnBeam || q.bodyMode == Player.BodyModeIndex.CorridorClimb || q.bodyMode == Player.BodyModeIndex.WallClimb);

        private static readonly GameTable<Player, System.Runtime.CompilerServices.StrongBox<float>> fastest = new GameTable<Player, System.Runtime.CompilerServices.StrongBox<float>>();
        private static float Fastest(Player cat)
        {
            var box = fastest.GetOrCreateValue(cat);
            if (Running(cat)) box.Value = Mathf.Max(box.Value, Mathf.Abs(cat.mainBodyChunk.vel.x));
            return box.Value;
        }

        private static Foe Terran(Player q, Player p, int now, float strength, float pace)
        {
            float own = Mathf.Max(1f, Fastest(p)), scale = own / Mathf.Max(own, pace);
            return new Foe { C = q, Terra = q, StunEnd = now + q.stun, At = q.room.GetTilePosition(q.mainBodyChunk.pos), Bites = true, P0 = 0f, Rate = CatFoe.Lethal(strength), Scale = scale };
        }

        private float TerraAt(Foe f, IntVector2 t)
        {
            float[] ticks = System.Threading.Volatile.Read(ref f.TerraTicks);
            if (ticks == null)
            {
                lock (f)
                {
                    if (f.TerraTicks == null) System.Threading.Volatile.Write(ref f.TerraTicks, SharedTerra(f));
                    ticks = f.TerraTicks;
                }
            }
            int h = room.TileHeight;
            float r = t.x < 0 || t.y < 0 || t.x >= room.TileWidth || t.y >= h ? float.MaxValue : ticks[t.x * h + t.y];
            return r == float.MaxValue ? r : r * f.Scale;
        }

        private float[] SharedTerra(Foe f)
        {
            var maps = terraMaps.GetValue(room, _ => new Dictionary<(NavGraph, Player), (IntVector2, float[])>());
            lock (maps) if (maps.TryGetValue((g, f.Terra), out var m) && m.at == f.At) return m.map;
            float[] map = TerraMap(f);
            lock (maps) maps[(g, f.Terra)] = (f.At, map);
            return map;
        }

        private float[] TerraMap(Foe f)
        {
            int w = room.TileWidth, h = room.TileHeight;
            var tiles = Enumerable.Repeat(float.MaxValue, w * h).ToArray();
            var ix = g.Ix; var after = ix.After;
            int ne = ix.edge.Length;
            string start = null; float near = float.MaxValue;
            foreach (var kv in g.ByTile) { float d = (kv.Key - f.At).ToVector2().sqrMagnitude; if (d < near) { near = d; start = kv.Value[0]; } }
            int s = start == null ? -1 : ix.Of(null, start);
            if (s < 0) return tiles;
            var dist = Enumerable.Repeat(float.MaxValue, after.Length).ToArray();
            var open = new NavPlan.Heap(); open.Push((0f, 0f, s)); dist[s] = 0f;
            while (open.Count > 0)
            {
                var (d, _, v) = open.Pop();
                if (d > dist[v]) continue;
                IntVector2 at = NavPose.Tile(v < ne ? ix.edge[v].To : ix.node[v - ne]);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 2; dy++)
                    {
                        int x = at.x + dx, y = at.y + dy;
                        if (x >= 0 && y >= 0 && x < w && y < h) tiles[x * h + y] = Mathf.Min(tiles[x * h + y], d);
                    }
                foreach (var (u, c, _) in after[v]) if (d + c < dist[u]) { dist[u] = d + c; open.Push((d + c, 0f, u)); }
            }
            return tiles;
        }

        private float Arrive(float off, float r)
        {
            return r == float.MaxValue ? r : off + r / haste - margin;
        }

        private int Index(IntVector2 t) => t.x < 0 || t.y < 0 || t.x >= room.TileWidth || t.y >= room.TileHeight ? -1 : t.x * room.TileHeight + t.y;

        private int Fill(IntVector2 t)
        {
            int k = Index(t);
            if (k < 0) return k;
            string node = null; bool named = false;
            string Node() { if (!named) { node = g.ByTile.TryGetValue(t, out var nodes) ? nodes[0] : null; named = true; } return node; }
            Vector2 mid = room.MiddleOfTile(t);
            for (int i = 0; i < key.Length; i++)
            {
                if (reach[i] == null || !float.IsNaN(cols[i][k])) continue;
                var (rt, rp, rk, rs, _) = CatFoe.StrikeHit(reach[i], g, Node(), t, mid, key[i].Bites);
                if (rk < float.MaxValue) { var fa = CatFoe.Fall(g, Node(), t); rs = Mathf.Max(rs, fa.ticks + fa.stun); }
                colp[i][k] = rp; colk[i][k] = rk; colks[i][k] = rs;
                System.Threading.Volatile.Write(ref cols[i][k], rt);
            }
            int nf = flights.Count;
            if (nf > 0 && System.Threading.Volatile.Read(ref filled[k]) == 0)
            {
                for (int i = 0; i < nf; i++) (flightAt[k * nf + i], trap[k * nf + i]) = CatFoe.Trap(flights[i], g, Node(), t);
                System.Threading.Volatile.Write(ref filled[k], 1);
            }
            return k;
        }

        // 格 k 须已 Fill
        private float Arrival(int i, int k, IntVector2 t)
        {
            int n = key.Length;
            if (i >= n) return flightAt[k * flights.Count + i - n];
            if (key[i].Terra != null) return Arrive(off[i], TerraAt(key[i], t));
            return reach[i] == null ? float.MaxValue : Arrive(off[i], cols[i][k]);
        }

        private float First(int i, int k) => reach[i] == null ? 0f : colp[i][k] > 0f ? colp[i][k] : key[i].P0;

        private float KnockAt(int i, int k) => reach[i] == null ? float.MaxValue : Arrive(off[i], colk[i][k]);

        private float KnockFor(int i, int k) => KnockAt(i, k) < float.MaxValue ? colks[i][k] : 0f;

        private float Stay(float[] caught, IntVector2 at, float enter, float leave, (int i, float from, float len) stun = default)
        {
            int k = Fill(at);
            if (k < 0) return 0f;
            int n = key.Length, tb = k * flights.Count, w = Worm;
            float held = 0f;
            for (int f = 0; f < flights.Count; f++)
            {
                float ti = flightAt[tb + f], q = Hit(ti, leave, MaxP);
                if (q <= 0f) continue;
                if (Want && trap[tb + f] < 0f && -Mathf.Log(1f - q) > caught[n + f]) { Kinds()[n + f] = "飞"; kindAt[n + f] = ti; }
                if (trap[tb + f] < 0f) Add(caught, n + f, -Mathf.Log(1f - q), 0f);
                else held += q * trap[tb + f];
            }
            for (int i = 0; i < n; i++)
            {
                Foe fo = key[i];
                int ks = Worm + 1 + i;
                float end = leave + held, kf = KnockFor(i, k);
                float dq = kf > 0f ? Hit(KnockAt(i, k), Mathf.Min(end, within), 1f) - caught[ks] : 0f;
                if (dq > 0f)
                {
                    caught[ks] += dq;
                    held += dq * kf; end += dq * kf;
                }
                float ti = Arrival(i, k, at);
                if (ti == float.MaxValue) continue;
                bool hit = stun.len > 0f && i == stun.i;
                if (hit && ti >= stun.from) ti += stun.len;
                float tc = Touch(i, at, ti);
                if (hit && tc >= stun.from) tc += stun.len;
                float stop = Mathf.Min(end, within), q = Hit(ti, stop, Mathf.Min(First(i, k), MaxP)), from = Mathf.Max(tc, enter), stuck = fo.Bites && !fo.Full ? Mathf.Max(0f, stop - from) : 0f;
                if (hit && stuck > 0f) stuck -= Mathf.Max(0f, Mathf.Min(stop, stun.from + stun.len) - Mathf.Max(from, stun.from));
                if (Want && q > 0f && -Mathf.Log(1f - q) > caught[i]) Note(i, at, ti);
                if (q > 0f || stuck > 0f) Add(caught, i, -Mathf.Log(1f - q), fo.Rate * stuck);
            }
            return held;
        }

        private float Touch(int i, IntVector2 at, float ti) => key[i].Terra != null ? ti : Arrive(off[i], CatFoe.Touch(reach[i], at));

        private float Hit(float ti, float leave, float p0)
        {
            if (ti == float.MaxValue) return 0f;
            float z = (leave - ti) / Spread(ti);
            return z < -4f ? 0f : p0 * Phi(z);
        }

        private float Spread(float ti) => 1f + sigma * Mathf.Max(0f, ti);

        internal float Before(float t, float deadline) => deadline == float.MaxValue ? 1f : Phi((deadline - t) / Spread(deadline));

        private static float Phi(float z)
        {
            float t = 1f / (1f + 0.2316419f * Mathf.Abs(z)), d = 0.3989423f * Mathf.Exp(-z * z / 2f);
            float p = d * t * (0.3193815f + t * (-0.3565638f + t * (1.781478f + t * (-1.821256f + t * 1.330274f))));
            return z > 0f ? 1f - p : p;
        }

        private void Add(float[] caught, int i, float once, float stuck)
        {
            caught[i] = Mathf.Max(caught[i], once); caught[Count + i] += stuck;
        }

        private const float MaxP = 0.999f;

        private float Combine(float[] caught, int drop = -1)
        {
            float h = 0f;
            for (int i = 0; i < Worm; i++) if (drop < 0 || i != drop && i != Count + drop) h += caught[i];
            return h + NavWorms.Price(caught[Worm] * NavWorms.Lethal) / NavWorms.Lethal;
        }



        internal static float Grass(Creature c)
        {
            if (c.room == null) return 0f;
            bool any = false; float most = 0f;
            foreach (UpdatableAndDeletable o in c.room.updateList)
                if (o is WormGrass g)
                    foreach (WormGrass.WormGrassPatch pt in g.patches)
                    {
                        bool a = false, b = false; float ta = 0f, tb = 0f;
                        foreach (var t in pt.trackedCreatures) if (t.creature == c) { float v = t.bury > 0f ? 1f : t.pull; ta = a ? System.Math.Max(ta, v) : v; a = true; }
                        foreach (var w in pt.worms) if (w.attachedChunk?.owner == c) { float v = w.dragForce / DragDeath; tb = b ? System.Math.Max(tb, v) : v; b = true; }
                        float m = Mathf.Max(ta, tb);
                        most = any ? System.Math.Max(most, m) : m; any = true;
                    }
            return most;
        }

        // 剂量里虫的拖拽力按这个值折成 1
        private const float DragDeath = 0.85f;

        private void Merge(float[] caught, Trip t)
        {
            if (t.Caught == null) return;
            if (t.Owner == this)
            {
                for (int i = 0; i < Size; i++) caught[i] = Mathf.Max(caught[i], t.Caught[i]);
                return;
            }
            Peril o = t.Owner;
            var slot = System.Threading.Volatile.Read(ref o.mapped);
            int[] map;
            if (slot != null && slot.Item1 == this) map = slot.Item2;
            else System.Threading.Volatile.Write(ref o.mapped, System.Tuple.Create(this, map = Map(o)));
            for (int i = 0; i < Count; i++)
            {
                int j = map[i];
                if (j < 0) continue;
                caught[i] = Mathf.Max(caught[i], t.Caught[j]);
                caught[Count + i] = Mathf.Max(caught[Count + i], t.Caught[o.Count + j]);
                if (i < key.Length) caught[Worm + 1 + i] = Mathf.Max(caught[Worm + 1 + i], t.Caught[o.Worm + 1 + j]);
            }
            caught[Worm] = Mathf.Max(caught[Worm], t.Caught[o.Worm]);
        }

        private System.Tuple<Peril, int[]> mapped;

        private int[] Map(Peril o)
        {
            int n = key.Length;
            return Enumerable.Range(0, Count).Select(i => i < n ? System.Array.FindIndex(o.key, f => f.C == key[i].C) : o.flights.IndexOf(flights[i - n]) is int j && j >= 0 ? j + o.key.Length : -1).ToArray();
        }

        internal static float Loss(float h) => h >= float.MaxValue ? 1f : 1f - Mathf.Exp(-h);

        internal float Lives(long now, Trip trip, IntVector2 at, float leave) => Lives(Scratch(), now, trip, at, leave, null, default, 0f, default);

        internal float Lives(Trip trip, IntVector2 at, float leave, Trip? also = null, IntVector2 alsoAt = default, float alsoLeave = 0f, Trip? then = null, IntVector2 thenAt = default, float thenLeave = 0f,
            Creature struck = null, float fire = 0f, float hit = 0f, float stun = 0f, float kill = 0f, Creature without = null)
        {
            int drop = without == null ? -1 : Slot(without);
            float H((int i, float from, float len) s) => Lives(Scratch(), trip.At, trip, at, leave, also, alsoAt, alsoLeave, s, then, thenAt, thenLeave, drop);
            float miss = H(default);
            string shown = Shown;
            int i = struck == null || hit <= 0f ? -1 : Slot(struck);
            if (i < 0) return miss;
            double h = Mathf.Clamp01(hit), k = Mathf.Clamp(kill, 0f, (float)h);
            double p = (1.0 - h) * System.Math.Exp(-miss) + k * System.Math.Exp(-H((i, fire, float.MaxValue)));
            if (h > k && stun > 0f) p += (h - k) * System.Math.Exp(-H((i, fire, stun)));
            else p += (h - k) * System.Math.Exp(-miss);
            Shown = shown;
            return (float)-System.Math.Log(p);
        }

        private float Lives(float[] caught, long now, Trip trip, IntVector2 at, float leave, Trip? also, IntVector2 alsoAt, float alsoLeave, (int i, float from, float len) stun, Trip? then = null, IntVector2 thenAt = default, float thenLeave = 0f, int drop = -1)
        {
            float age = now - Origin;
            stun.from += age;
            float worm = 0f;
            if (Want) System.Array.Clear(Kinds(), 0, Count);
            void Leg(Trip t, IntVector2 to, float until)
            {
                Merge(caught, t);
                if (t.Ticks + age <= within) Stay(caught, to, t.Ticks + age, until + age, stun);
                worm = Mathf.Max(worm, Worst(t, until - t.Ticks));
            }
            Leg(trip, at, leave);
            if (also is Trip a) Leg(a, alsoAt, alsoLeave);
            if (then is Trip b) Leg(b, thenAt, thenLeave);
            caught[Worm] = Mathf.Max(caught[Worm], worm / NavWorms.Lethal);
            if (Want) Shown = Show(caught, age);
            return Combine(caught, drop);
        }

        [System.ThreadStatic] internal static bool Want;
        [System.ThreadStatic] internal static string Shown;
        [System.ThreadStatic] private static string[] kinds;
        [System.ThreadStatic] private static float[] kindAt;

        private string[] Kinds()
        {
            if (kinds == null || kinds.Length < Count) { kinds = new string[System.Math.Max(Count, 16)]; kindAt = new float[kinds.Length]; }
            return kinds;
        }

        private void Note(int i, IntVector2 at, float ti)
        {
            string k = key[i].Terra != null ? "敌" : reach[i] == null ? "?" : CatFoe.StrikeHit(reach[i], g, g.ByTile.TryGetValue(at, out var nodes) ? nodes[0] : null, at, room.MiddleOfTile(at), key[i].Bites).kind;
            Kinds()[i] = k; kindAt[i] = ti;
        }

        private string Show(float[] caught, float age)
        {
            var sb = new System.Text.StringBuilder();
            int n = key.Length;
            for (int i = 0; i < Count; i++)
            {
                float once = caught[i], st = caught[Count + i], kn = i < n ? caught[Worm + 1 + i] : 0f;
                if (once + st + kn < 0.005f) continue;
                sb.Append(' ').Append(i < n ? key[i].C?.abstractCreature.ID.number.ToString() ?? "敌" : "物" + (i - n));
                sb.Append(kinds[i] == null ? "路" : $"{kinds[i]}@{kindAt[i] - age:0}");
                if (once >= 0.005f) sb.Append($"赶{once:0.00}");
                if (st >= 0.005f) sb.Append($"贴{st:0.00}");
                if (kn >= 0.005f) sb.Append($"晕{kn:0.00}");
            }
            if (caught[Worm] >= 0.005f) sb.Append($" 草{caught[Worm]:0.00}");
            return sb.ToString();
        }

        internal float Rider(Trip trip, IntVector2 at, float leave, float heavier, float start, Creature without = null)
        {
            float[] caught = Scratch();
            Lives(caught, trip.At, trip, at, leave, null, default, 0f, default);
            caught[Worm] = start + caught[Worm] * heavier;
            return Combine(caught, without == null ? -1 : Slot(without));
        }

        internal static float Worst(Trip t, float stay) => Mathf.Max(t.Worm, t.WormNow + t.Linger + t.Rate * Mathf.Max(0f, stay - NavWalker.Pause));

        internal float[] Parts(int[] runs, long start)
        {
            var caught = new float[Size];
            float t = start - Origin;
            for (int i = 0; i < runs.Length; i += 2)
            {
                float enter = t; t += runs[i + 1];
                if (enter <= within) Stay(caught, new IntVector2((short)(runs[i] & 0xFFFF), runs[i] >> 16), enter, t);
            }
            return caught;
        }

        internal Creature Source(int i) => i < key.Length ? key[i].C : null;

        private static int Stamina(Player p) => p.gourmandExhausted || p.exhausted ? Mathf.RoundToInt(p.aerobicLevel * 20f) : -1;

        private static (float[] run, float[] climb) Tired(Player p)
        {
            var r = new List<float>(); var c = new List<float>();
            bool gourmand = p.SlugCatClass == MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Gourmand, tired = p.gourmandExhausted || p.exhausted;
            for (float a = p.aerobicLevel; tired && r.Count < 2000; )
            {
                float k = Mathf.InverseLerp(10f, 0f, NavPhys.Drag(a, true)), stun = !gourmand && a > 0.9f ? 1f + 0.05f * 7f : 1f;
                r.Add((0.5f + 0.5f * k) / stun); c.Add((0.4f + 0.6f * k) / stun);
                a = NavPhys.Rest(a, true, true, false, false);
                tired = a >= 0.4f;
            }
            return (r.ToArray(), c.ToArray());
        }

        private float Slow(float t, string node)
        {
            int i = (int)t;
            if (Count == 0) return 1f;
            if (i < 0 || i >= run.Length) return 1f;
            return 1f / (node[0] == 'P' || node[0] == 'V' ? climb[i] : run[i]);
        }

        // 边的采样拍数，和相邻采样格间最大的跳距（管道）及其位置；只随 Runs 变
        private static System.Tuple<int[], int, int, float> Shape(int[] runs)
        {
            int gap = -1, samples = 0; float far = 0f;
            for (int i = 0; i < runs.Length; i += 2) samples += runs[i + 1];
            for (int i = 2; i < runs.Length; i += 2) { IntVector2 a = Cell(runs[i - 2]), b = Cell(runs[i]); float d = Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y); if (d > far) { far = d; gap = i; } }
            return System.Tuple.Create(runs, samples, gap, far);
        }

        // 管道里没有采样，按边的拍数补上，出口时刻才对得上
        private float Pass(NavEdge e, float t, float[] caught, float slow = 1f)
        {
            int[] runs = e.Runs;
            var shape = e.RunShape;
            if (shape == null || shape.Item1 != runs) e.RunShape = shape = Shape(runs);
            int samples = shape.Item2, gap = shape.Item3; float lag = e.Ticks > samples && shape.Item4 > 2f ? (e.Ticks - samples) * slow : 0f;
            var blocked = Blocked();
            if (blocked.Count == 0)
            {
                for (int i = 0; i < runs.Length; i += 2)
                {
                    if (i == gap) t += lag;
                    float enter = t;
                    t += runs[i + 1] * slow;
                    if (enter <= within) t += Stay(caught, Cell(runs[i]), enter, t);
                }
                return t;
            }
            float go = Free(blocked, runs, 0, t);
            if (go > t) { float enter = t; t = go; if (enter <= within) t += Stay(caught, Cell(e.StartCell), enter, go); }
            for (int i = 0; i < runs.Length; i += 2)
            {
                if (i == gap) t += lag;
                float enter = t;
                t = Free(blocked, runs, i + 2, t + runs[i + 1] * slow);
                if (enter <= within) t += Stay(caught, Cell(runs[i]), enter, t);
            }
            return t;
        }

        private static IntVector2 Cell(int c) => new IntVector2((short)(c & 0xFFFF), c >> 16);

        private float Free(Dictionary<int, float> blocked, int[] runs, int i, float at) =>
            i < runs.Length && blocked.TryGetValue((runs[i] & 0xFFFF) * room.TileHeight + (runs[i] >> 16), out float free) ? Mathf.Max(at, free) : at;

        internal float[] Edge(NavEdge e, long start, float[] from)
        {
            var caught = from == null ? new float[Size] : (float[])from.Clone();
            Pass(e, start - Origin, caught);
            return caught;
        }

        internal float[] Wait(IntVector2 at, long arrive, float stay, float[] from)
        {
            float enter = arrive - Origin, leave = enter + stay, s = Soonest(at, Origin);
            if ((s == float.MaxValue || s - 4f * Spread(s) > leave) && !Near(at)) return from;
            var caught = from == null ? new float[Size] : (float[])from.Clone();
            Stay(caught, at, enter, leave);
            return caught;
        }

        internal float Sum(float[] caught) => caught == null ? 0f : Combine(caught);

        internal float Hold(IntVector2 at, long arrive, float stay) => Sum(Wait(at, arrive, stay, null));

        internal float StayLoss(IntVector2 at, long arrive, float stay, float[] from)
        {
            var caught = from == null ? new float[Size] : (float[])from.Clone();
            float before = from == null ? 0f : Combine(from), enter = arrive - Origin;
            Stay(caught, at, enter, enter + stay);
            return Loss(Combine(caught)) - Loss(before);
        }

        internal static IntVector2 Head(NavGraph g, string node) => NavThreat.TileOf(g.Rest(node).head);

        internal float Contact(Creature c, IntVector2 at, long now)
        {
            int i = Slot(c);
            int k = i < 0 ? -1 : Fill(at);
            float t = k < 0 ? float.MaxValue : Arrival(i, k, at);
            return t == float.MaxValue ? t : Mathf.Max(0f, t - (now - Origin));
        }

        internal static float? ContactOf(Creature c, Player p) =>
            CatRoute.Trips(p).peril is Peril peril ? peril.Contact(c, p.room.GetTilePosition(p.mainBodyChunk.pos), p.room.game.clock) : (float?)null;

        internal float Soonest(IntVector2 at, long now)
        {
            int k = Fill(at);
            float m = float.MaxValue;
            for (int i = 0; k >= 0 && i < Count; i++) m = Mathf.Min(m, Arrival(i, k, at));
            return m == float.MaxValue ? m : m - (now - Origin);
        }

        private bool Near(IntVector2 at)
        {
            int k = Fill(at);
            if (k < 0) return false;
            for (int i = 0; i < key.Length; i++) if (KnockFor(i, k) > 0f) return true;
            return false;
        }

        [System.ThreadStatic] private static float[] scratch;
        // 不用 lambda：捕获参数会让整个方法每次调用都在堆上分配闭包
        private int Slot(Creature c)
        {
            for (int i = 0; i < key.Length; i++) if (key[i].C == c) return i;
            return -1;
        }

        private float[] Scratch()
        {
            if (scratch == null || scratch.Length < Size) scratch = new float[System.Math.Max(Size, 16)];
            System.Array.Clear(scratch, 0, Size);
            return scratch;
        }

        internal float Now(IntVector2 at, long now)
        {
            var caught = Scratch();
            Stay(caught, at, now - Origin, now - Origin);
            return Combine(caught);
        }

        private sealed class AlongBuf
        {
            internal readonly float[] dist, ticks, under; internal readonly (float worst, float now)[] worm; internal readonly float[][] caught; internal readonly NavPlan.Heap open = new NavPlan.Heap();
            internal AlongBuf(int n) { dist = new float[n]; ticks = new float[n]; under = new float[n]; worm = new (float, float)[n]; caught = new float[n][]; }
        }
        [System.ThreadStatic] private static AlongBuf alongBuf;

        internal (Dictionary<string, Trip> trips, Dictionary<string, float> cost) Along(string at, long now, float lead = 0f, System.Func<NavEdge, float, float> wait = null)
        {
            float age = now - Origin;
            var linger = NavPlan.Linger(g); var rates = NavPlan.Rates(g);
            var flora = NavWorms.PlantsOf(g.Cat.Room); float clutch = CatHunt.W("clutchTick");
            var ix = g.Ix; var after = ix.After;
            int ne = ix.edge.Length, s = ix.Of(null, at);
            var best = new Dictionary<string, Trip>(s < 0 ? 0 : ix.node.Length); var cost = new Dictionary<string, float>(s < 0 ? 0 : ix.node.Length);
            if (s < 0) return (best, cost);
            var deep = ix.deep ?? (ix.deep = Enumerable.Range(0, after.Length).Select(v => g.Deep(v < ne ? ix.edge[v].To : ix.node[v - ne])).ToArray());
            if (alongBuf == null || alongBuf.dist.Length < after.Length) alongBuf = new AlongBuf(after.Length);
            var (dist, ticks, worm, caught, under) = (alongBuf.dist, alongBuf.ticks, alongBuf.worm, alongBuf.caught, alongBuf.under);
            for (int i = 0; i < after.Length; i++) dist[i] = float.MaxValue;
            System.Array.Clear(caught, 0, caught.Length);
            caught[s] = new float[Size];
            ticks[s] = lead; worm[s] = (0f, 0f); under[s] = air < float.MaxValue && g.Wet(at) ? 0f : -1f;
            var path = new float[Size];
            var open = alongBuf.open; open.Clear(); open.Push((0f, 0f, s));
            dist[s] = 0f;
            while (open.Count > 0)
            {
                var (d, _, v) = open.Pop();
                if (d > dist[v]) continue;
                string node = v < ne ? ix.edge[v].To : ix.node[v - ne];
                if (!best.ContainsKey(node))
                {
                    float l = linger.TryGetValue(node, out var lv) ? lv.dose : float.MaxValue;
                    best[node] = new Trip { Ticks = ticks[v], Worm = worm[v].worst, WormNow = worm[v].now, Linger = l, Rate = rates.TryGetValue(node, out float rr) ? rr : 0f, Caught = caught[v], Owner = this, At = now };
                    cost[node] = d;
                }
                float at0 = ticks[v] + age, sl = Slow(at0, node), had = float.NaN;
                bool inside = at0 <= within;
                foreach (var (u, c, o) in after[v])
                {
                    if (deep[u] || o.Broke > g.Version) continue;
                    if (inside) System.Array.Copy(caught[v], path, Size);
                    float t = Pass(o, at0, inside ? path : caught[v], sl) - age, queue = wait == null ? 0f : wait(o, ticks[v]), wet = -1f;
                    if (under[v] >= 0f && g.Wet(o.To)) { wet = under[v] + Mathf.Max(c * sl, t - ticks[v]); if (wet + g.Need(null, o.To) * NavAir.Slack + NavAir.Surface > air) continue; }
                    bool more = false;
                    if (inside) for (int i = 0; i < path.Length; i++) more |= path[i] > caught[v][i];
                    if (more && float.IsNaN(had)) had = NavWorms.Rate(Combine(caught[v]));
                    var wu = NavWorms.Dose(worm[v], o, g.Cat, flora);
                    float nd = d + c * sl + Mathf.Max(0f, t - ticks[v] - c * sl) + queue + NavWorms.Price(wu.worst, clutch) - NavWorms.Price(worm[v].worst, clutch) + (more ? NavWorms.Rate(Combine(path)) - had : 0f);
                    if (dist[u] <= nd) continue;
                    dist[u] = nd; ticks[u] = Mathf.Max(ticks[v] + c * sl, t) + queue; worm[u] = wu; under[u] = wet;
                    caught[u] = more ? (float[])path.Clone() : caught[v];
                    open.Push((nd, 0f, u));
                }
            }
            return (best, cost);
        }

    }
}
