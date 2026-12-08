using System.Collections.Generic;
using System.Linq;
using RWCustom;
using UnityEngine;
using static RwTerraria.Tribes.CatNav;

namespace RwTerraria.Tribes
{
    // 假设房里每只敌对怪随时可能冲任一只猫，连同飞着的投射物折成猫沿路线的累积风险率 H = −ln(1−p)，供导航和部族决策共用。
    internal sealed class Peril
    {
        internal struct Trip
        {
            internal float Ticks, Worm; internal float[] Caught; internal Peril Owner; internal long At;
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
        private readonly float[][] once;
        private readonly float[][] cols, colp, colk, colks;
        private readonly CatFoe.Reach[] reach;
        private readonly float[] run, climb; private readonly int stamina; private readonly float breath; private readonly int air;
        private readonly float grass0; private readonly int plants; private readonly OccView occ; private readonly int occVer;
        internal readonly long Origin;
        private readonly Vector2 me0, me1;

        internal int Count => key.Length + flights.Count;
        private int Size => 2 * Count + 1 + key.Length;
        private int Worm => 2 * Count;

        private Peril(Foe[] key, List<object> flying, List<CatFoe.Flight> flights, NavGraph g, Room room, Player p, float grass0, float breath, int air)
        {
            occVer = Lanes.Of(room).Version; occ = Lanes.Of(room).View(g, p, null);
            this.key = key; this.flying = flying; this.flights = flights; this.g = g; this.room = room; this.breath = breath; this.air = air; me0 = p.bodyChunks[0].pos; me1 = p.bodyChunks[1].pos;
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
            once = new float[Count][];
            for (int i = 0; i < Count; i++) once[i] = i < n && reach[i] != null ? reach[i].Once(g, key[i].Bites, off[i], tiles) : Unknown(tiles);
            this.grass0 = grass0; plants = NavWorms.PlantsOf(room).Version;
        }

        internal static float[] Unknown(int n)
        {
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = float.NaN;
            return a;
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

        internal string Dbg => $"剂{grass0:0.00} 份{GrassAt(g, me0, me1) + NavWorms.PlantShares(NavWorms.PlantsOf(room), g.Kit.Rad0, g.Kit.Rad1, me0, me1):0}";

        internal bool Same(Peril o) => o == this || o != null && o.occVer == occVer && Same(o, g, room, flying, key, reach, stamina, plants, air);

        private static bool Same(Peril last, NavGraph g, Room room, List<object> flying, Foe[] key, CatFoe.Reach[] reach, int stamina, int plants, int air)
        {
            if (last.g != g || last.room != room || last.flying.Count != flying.Count || last.key.Length != key.Length) return false;
            for (int i = 0; i < flying.Count; i++) if (!Equals(last.flying[i], flying[i])) return false;
            for (int i = 0; i < key.Length; i++) if (!Same(last.key[i], key[i])) return false;
            for (int i = 0; i < System.Math.Min(last.reach.Length, reach.Length); i++) if (!SameReach(last.reach[i], reach[i])) return false;
            return last.stamina == stamina && last.plants == plants && last.air == air;
        }

        private static bool SameReach(CatFoe.Reach r, CatFoe.Reach f) => r == f || r != null && f != null && Drift(r.from, f.from) <= Drift0 && r.mob == f.mob && r.full == f.full && r.lunge == f.lunge && r.lag == 0f && f.lag == 0f;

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
            int air = (int)(p.airInLungs * 10f);
            float breath = (p.airInLungs - 1f / 3f) * g.Kit.AirFull * (p.lungsExhausted ? 0.5f : 1f);
            int plants = NavWorms.PlantsOf(room, true).Version;
            var reach = key.Select(k => k.Terra != null ? null : CatFoe.Fresh(k.C)).ToArray();
            if (last != null && now - last.Origin <= CatHunt.W("arriveMargin") && last.occVer == Lanes.Of(room).Version && Same(last, g, room, flying, key, reach, Stamina(p), plants, air)) return last;
            var fl = flying.Count == 0 ? new List<CatFoe.Flight>() : CatFoe.Flights(room, p);
            return new Peril(key, flying, fl, g, room, p, Grass(p), breath, air);
        }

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
            IntVector2? start = null; float near = float.MaxValue;
            foreach (var kv in g.ByTile) { float d = (kv.Key - f.At).ToVector2().sqrMagnitude; if (d < near) { near = d; start = kv.Value[0]; } }
            if (start == null) return tiles;
            double[] dist = g.Ticks(new[] { start.Value });
            for (int v = 0; v < dist.Length; v++)
            {
                if (double.IsInfinity(dist[v])) continue;
                IntVector2 at = T(g.Pos[v]);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 2; dy++)
                    {
                        int x = at.x + dx, y = at.y + dy;
                        if (x >= 0 && y >= 0 && x < w && y < h) tiles[x * h + y] = Mathf.Min(tiles[x * h + y], (float)dist[v]);
                    }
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
            IntVector2? node = null; bool named = false;
            IntVector2? Node() { if (!named) { node = g.ByTile.TryGetValue(t, out var nodes) ? nodes[0] : (IntVector2?)null; named = true; } return node; }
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
            for (int i = Count - 1; i >= 0; i--)
                if (float.IsNaN(System.Threading.Volatile.Read(ref once[i][k]))) System.Threading.Volatile.Write(ref once[i][k], Once(i, k, t));
            return k;
        }

        private const float Tau = 30f;

        private float Once(int i, int k, IntVector2 t)
        {
            int n = key.Length;
            float q = i >= n ? (trap[k * flights.Count + i - n] < 0f ? MaxP * Decay(flightAt[k * flights.Count + i - n]) : 0f) : First(i, k) * Decay(Arrival(i, k, t));
            return -Mathf.Log(1f - Mathf.Min(0.99f, q));
        }

        private static float Decay(float arrive) => arrive == float.MaxValue ? 0f : Mathf.Exp(-Mathf.Max(0f, arrive) / Tau);

        // 格 k 须已 Fill
        private float Arrival(int i, int k, IntVector2 t)
        {
            int n = key.Length;
            if (i >= n) return flightAt[k * flights.Count + i - n];
            if (key[i].Terra != null) return Arrive(off[i], TerraAt(key[i], t));
            return reach[i] == null ? float.MaxValue : Arrive(off[i], cols[i][k]);
        }

        internal float HazAt(IntVector2 t)
        {
            int k = Fill(t); float h = 0f;
            if (k >= 0) for (int i = 0; i < Count; i++) h += once[i][k];
            return h;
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
            return h + caught[Worm] / NavWorms.Lethal;
        }



        internal static float Grass(Creature c)
        {
            float most = 0f;
            if (c.room == null) return most;
            foreach (UpdatableAndDeletable o in c.room.updateList)
                if (o is WormGrass g)
                    foreach (WormGrass.WormGrassPatch pt in g.patches)
                    {
                        foreach (var t in pt.trackedCreatures) if (t.creature == c) most = Mathf.Max(most, t.bury > 0f ? 1f : t.pull);
                        foreach (var w in pt.worms) if (w.attachedChunk?.owner == c) most = Mathf.Max(most, w.dragForce / DragDeath);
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
            int i = struck == null || hit <= 0f ? -1 : Slot(struck);
            if (i < 0 && then == null && !Want) return Combine(Caught(trip, at, leave, also, alsoAt, alsoLeave), drop);
            float H((int i, float from, float len) s) => Lives(Scratch(), trip.At, trip, at, leave, also, alsoAt, alsoLeave, s, then, thenAt, thenLeave, drop);
            float miss = H(default);
            string shown = Shown;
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
            if (Want) System.Array.Clear(Kinds(), 0, Count);
            void Leg(Trip t, IntVector2 to, float until)
            {
                Merge(caught, t);
                if (t.Ticks + age <= within) Stay(caught, to, t.Ticks + age, until + age, stun);
            }
            Leg(trip, at, leave);
            if (also is Trip a) Leg(a, alsoAt, alsoLeave);
            if (then is Trip b) Leg(b, thenAt, thenLeave);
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
            if (Want) Lives(caught, trip.At, trip, at, leave, null, default, 0f, default);
            else System.Array.Copy(Caught(trip, at, leave, null, default, 0f), caught, Size);
            caught[Worm] = start + caught[Worm] * heavier;
            return Combine(caught, without == null ? -1 : Slot(without));
        }

        internal Creature Source(int i) => i < key.Length ? key[i].C : null;

        private static int Stamina(Player p) => p.gourmandExhausted || p.exhausted ? Mathf.RoundToInt(p.aerobicLevel * 20f) : -1;

        private static (float[] run, float[] climb) Tired(Player p)
        {
            var r = new List<float>(); var c = new List<float>();
            bool gourmand = p.SlugCatClass == MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Gourmand, tired = p.gourmandExhausted || p.exhausted;
            for (float a = p.aerobicLevel; tired && r.Count < 2000; )
            {
                float k = Mathf.InverseLerp(10f, 0f, Fatigue.Drag(a, true)), stun = !gourmand && a > 0.9f ? 1f + 0.05f * 7f : 1f;
                r.Add((0.5f + 0.5f * k) / stun); c.Add((0.4f + 0.6f * k) / stun);
                a = Fatigue.Rest(a, true, true, false, false);
                tired = a >= 0.4f;
            }
            return (r.ToArray(), c.ToArray());
        }

        private float Slow(float t, IntVector2 node)
        {
            int i = (int)t;
            if (Count == 0) return 1f;
            if (i < 0 || i >= run.Length) return 1f;
            return 1f / (S(node) == P || S(node) == V ? climb[i] : run[i]);
        }

        internal sealed class HazField { internal float[] Edges; internal Peril From; }
        private sealed class FieldSlot { internal HazField Cur; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, FieldSlot> fields = new System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, FieldSlot>();

        internal HazField Field()
        {
            int[] mobs = Mobs();
            FieldSlot slot = fields.GetValue(g, _ => new FieldSlot());
            lock (slot)
            {
                if (slot.Cur is HazField cur && cur.From is Peril o)
                {
                    int[] om = o.Mobs();
                    if (om.Length == mobs.Length && om.Zip(mobs, (a, b) => Same(o.key[a], key[b]) && SameReach(o.reach[a], reach[b])).All(x => x)) return cur;
                }
                float[] edges = null;
                if (mobs.Length > 0)
                {
                    edges = new float[g.EFrom.Length]; var path = new float[Size];
                    foreach (Edge e in g.InE)
                    {
                        System.Array.Clear(path, 0, Count);
                        Pass(e, path);
                        foreach (int i in mobs) edges[e.Id] += path[i];
                    }
                }
                return slot.Cur = new HazField { Edges = edges, From = this };
            }
        }

        private int[] Mobs() => Enumerable.Range(0, key.Length).Where(i => key[i].Terra == null && reach[i] != null).ToArray();

        private void Pass(Edge e, float[] caught)
        {
            for (int i = 0; i < Count; i++)
            {
                float m = 0f;
                foreach (int c in e.Cells) { int k = Fill(new IntVector2(c / room.TileHeight, c % room.TileHeight)); if (k >= 0) m = Mathf.Max(m, once[i][k]); }
                caught[i] += m;
            }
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

        internal static IntVector2 Head(NavGraph g, IntVector2 node) => g.Room.GetTilePosition(g.Rest(node).head);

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

        private sealed class Memo { internal Peril Of; internal Trip T; internal Trip? Also; internal IntVector2 At, AlsoAt; internal float Leave, AlsoLeave; internal float[] Caught = new float[0]; }
        [System.ThreadStatic] private static Memo[] memos;
        [System.ThreadStatic] private static int memoNext;

        private float[] Caught(Trip trip, IntVector2 at, float leave, Trip? also, IntVector2 alsoAt, float alsoLeave)
        {
            if (memos == null) memos = new[] { new Memo(), new Memo() };
            foreach (Memo m in memos)
                if (m.Of == this && SameTrip(m.T, trip) && m.At == at && m.Leave == leave && m.AlsoAt == alsoAt && m.AlsoLeave == alsoLeave && (m.Also is Trip a ? also is Trip b && SameTrip(a, b) : also == null)) return m.Caught;
            Memo n = memos[memoNext];
            memoNext = (memoNext + 1) % memos.Length;
            n.Of = null;
            if (n.Caught.Length < Size) n.Caught = new float[Size];
            else System.Array.Clear(n.Caught, 0, Size);
            Lives(n.Caught, trip.At, trip, at, leave, also, alsoAt, alsoLeave, default);
            n.Of = this; n.T = trip; n.Also = also; n.At = at; n.AlsoAt = alsoAt; n.Leave = leave; n.AlsoLeave = alsoLeave;
            return n.Caught;
        }

        private static bool SameTrip(Trip a, Trip b) => a.Ticks == b.Ticks && a.Worm == b.Worm && a.Caught == b.Caught && a.Owner == b.Owner && a.At == b.At;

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
            internal readonly double[] dist; internal readonly float[] ticks, hold; internal readonly bool[] done, breathed; internal readonly float[][] caught; internal readonly Edge[] via; internal readonly Heap open = new Heap();
            internal AlongBuf(int n) { dist = new double[n]; ticks = new float[n]; hold = new float[Budgets * n]; done = new bool[n]; breathed = new bool[n]; caught = new float[n][]; via = new Edge[n]; }
        }
        [System.ThreadStatic] private static AlongBuf alongBuf;

        internal (Dictionary<IntVector2, Trip> trips, Dictionary<IntVector2, float> cost, Dictionary<IntVector2, Edge> via) Along(IntVector2 at, long now, float lead = 0f)
        {
            float age = now - Origin;
            var flora = NavWorms.PlantsOf(g.Room); float clutch = CatHunt.W("clutchTick");
            if (!g.Id.TryGetValue(at, out int s)) return (new Dictionary<IntVector2, Trip>(Cmp), new Dictionary<IntVector2, float>(Cmp), new Dictionary<IntVector2, Edge>(Cmp));
            int n = g.Pos.Length;
            var best = new Dictionary<IntVector2, Trip>(n, Cmp); var cost = new Dictionary<IntVector2, float>(n, Cmp); var via = new Dictionary<IntVector2, Edge>(n, Cmp);
            if (alongBuf == null || alongBuf.dist.Length < n) alongBuf = new AlongBuf(n);
            var b = alongBuf;
            for (int i = 0; i < n; i++) { b.dist[i] = double.PositiveInfinity; b.done[i] = false; b.caught[i] = null; b.via[i] = null; }
            System.Array.Clear(b.hold, 0, Budgets * n);
            b.dist[s] = 0; b.ticks[s] = lead; b.caught[s] = new float[Size]; b.breathed[s] = g.NFree[Budgets * s];
            var path = new float[Size];
            var open = b.open; open.Clear(); open.Push(0, s);
            while (open.Pop(out double d, out int u))
            {
                if (b.done[u]) continue;
                b.done[u] = true;
                IntVector2 node = g.Pos[u]; float[] cu = b.caught[u];
                if (b.hold[Budgets * u] + g.Exit(node, 0) <= (b.breathed[u] ? Cap(g, 0) : breath) && b.hold[Budgets * u + 1] + g.Exit(node, 1) <= Cap(g, 1) && b.hold[Budgets * u + 2] + g.Exit(node, 2) <= Cap(g, 2))
                {
                    best[node] = new Trip { Ticks = b.ticks[u], Worm = cu[Worm], Caught = cu, Owner = this, At = now };
                    cost[node] = (float)d; if (b.via[u] != null) via[node] = b.via[u];
                }
                if (!g.Out.TryGetValue(node, out var outs)) continue;
                float sl = Slow(b.ticks[u] + age, node), before = Combine(cu);
                foreach (Edge e in outs)
                {
                    int v = g.ETo[e.Id];
                    if (b.done[v]) continue;
                    float h0 = b.hold[Budgets * u] + g.EUse[Budgets * e.Id], h1 = b.hold[Budgets * u + 1] + g.EUse[Budgets * e.Id + 1], h2 = b.hold[Budgets * u + 2] + g.EUse[Budgets * e.Id + 2];
                    if (h0 > (b.breathed[u] ? Cap(g, 0) : breath) || h1 > Cap(g, 1) || h2 > Cap(g, 2) || b.hold[Budgets * u + 2] > PullCap - e.X.Cut) continue;
                    float t = b.ticks[u] + e.Ticks * sl;
                    System.Array.Copy(cu, path, Size);
                    Pass(e, path);
                    path[Worm] += WormWeight * e.X.Danger + g.Plant(e, flora, clutch);
                    double nd = d + (t - b.ticks[u]) + e.Pen + occ.Of(g, e) + NavWorms.Lethal * (double)(Combine(path) - before);
                    if (nd >= b.dist[v]) continue;
                    if (b.caught[v] == null) b.caught[v] = (float[])path.Clone();
                    else System.Array.Copy(path, b.caught[v], Size);
                    b.dist[v] = nd; b.ticks[v] = t; b.via[v] = e; b.breathed[v] = b.breathed[u] || g.NFree[Budgets * v];
                    b.hold[Budgets * v] = g.NFree[Budgets * v] ? 0f : h0; b.hold[Budgets * v + 1] = g.NFree[Budgets * v + 1] ? 0f : h1; b.hold[Budgets * v + 2] = g.NFree[Budgets * v + 2] ? 0f : h2;
                    open.Push(nd, v);
                }
            }
            return (best, cost, via);
        }

    }
}
