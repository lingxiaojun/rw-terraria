using System;
using System.Collections.Generic;
using System.Linq;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 猫之间的通行：停着的身体给路线加价；族猫之间按先后表让路
    internal static partial class CatNav
    {
        internal struct Touch { internal int Seg, In, Out; }

        internal sealed partial class NavGraph
        {
            internal int[] SegOf;
            internal Touch[][] Touches;
            internal Dictionary<int, List<IntVector2>> SegCells;
            internal Dictionary<int, int[]> Mouths;
            internal HashSet<int> GrassSegs;
            internal int Seg(IntVector2 t) => (uint)t.x < (uint)W && (uint)t.y < (uint)H ? SegOf[t.x * H + t.y] : -1;

            private void Segments(List<Edge> all)
            {
                int n = W * H;
                var up = new int[n]; var nar = new bool[n];
                var worm = new bool[n];
                for (int c = 0; c < n; c++)
                {
                    up[c] = c;
                    for (int i = 0; i < 4 && !worm[c]; i++) { var m = new Vector2(c / H * 20f + 5f + i % 2 * 10f, c % H * 20f + 5f + i / 2 * 10f); worm[c] = Held(m) || PullAt(m) > 0f; }
                    worm[c] &= !Room.GetTile(c / H, c % H).Solid; nar[c] = worm[c] || Narrow(new IntVector2(c / H, c % H));
                }
                int Root(int c) { while (up[c] != c) c = up[c] = up[up[c]]; return c; }
                void Join(int a, int b) { a = Root(a); b = Root(b); if (a < b) up[b] = a; else up[a] = b; }
                foreach (Edge e in all)
                    if (e.T == null && e.Kind != "ShortCut" && e.Kind != "NPC管")
                        for (int i = 1; i < e.Cells.Length; i++) if (nar[e.Cells[i - 1]] && nar[e.Cells[i]] && worm[e.Cells[i - 1]] == worm[e.Cells[i]]) Join(e.Cells[i - 1], e.Cells[i]);
                for (int c = 0; c < n; c++) if (worm[c]) { if (c + H < n && worm[c + H]) Join(c, c + H); if (c % H + 1 < H && worm[c + 1]) Join(c, c + 1); }
                SegOf = new int[n]; SegCells = new Dictionary<int, List<IntVector2>>();
                for (int c = 0; c < n; c++)
                {
                    SegOf[c] = nar[c] ? Root(c) : -1;
                    if (SegOf[c] >= 0) { if (!SegCells.TryGetValue(SegOf[c], out var l)) SegCells[SegOf[c]] = l = new List<IntVector2>(); l.Add(new IntVector2(c / H, c % H)); }
                }
                GrassSegs = new HashSet<int>(Enumerable.Range(0, n).Where(c => worm[c]).Select(c => SegOf[c]));

                var touched = new List<int>[all.Count];
                var ends = new Dictionary<int, List<int>>();
                foreach (Edge e in all)
                {
                    if (e.Kind == "ShortCut" || e.Kind == "NPC管") continue;
                    List<int> segs = null;
                    foreach (int c in e.Cells) { int s = SegOf[c]; if (s >= 0 && (segs == null || !segs.Contains(s))) (segs = segs ?? new List<int>(1)).Add(s); }
                    if (segs == null) continue;
                    touched[e.Id] = segs;
                    int a = CellOf(e.From), b = CellOf(e.To);
                    foreach (int s in segs)
                    {
                        if (!ends.TryGetValue(s, out var l)) ends[s] = l = new List<int>();
                        if (SegOf[a] != s && !l.Contains(a)) l.Add(a);
                        if (SegOf[b] != s && !l.Contains(b)) l.Add(b);
                    }
                }
                var mouth = new Dictionary<(int, int), int>();
                foreach (var kv in ends)
                {
                    var l = kv.Value; var g = new int[l.Count];
                    for (int i = 0; i < l.Count; i++) g[i] = i;
                    int R(int i) { while (g[i] != i) i = g[i] = g[g[i]]; return i; }
                    for (int i = 0; i < l.Count; i++)
                        for (int j = i + 1; j < l.Count; j++)
                            if (Math.Abs(l[i] / H - l[j] / H) <= 2 && Math.Abs(l[i] % H - l[j] % H) <= 2) g[R(i)] = R(j);
                    var key = new Dictionary<int, int>();
                    for (int i = 0; i < l.Count; i++) key[R(i)] = key.TryGetValue(R(i), out int k) ? Math.Min(k, l[i]) : l[i];
                    for (int i = 0; i < l.Count; i++) mouth[(kv.Key, l[i])] = key[R(i)];
                }
                Mouths = mouth.GroupBy(kv => kv.Key.Item1).ToDictionary(gr => gr.Key, gr => gr.Select(kv => kv.Value).Distinct().ToArray());
                Touches = new Touch[all.Count][];
                foreach (Edge e in all)
                {
                    var segs = touched[e.Id]; if (segs == null) continue;
                    int a = CellOf(e.From), b = CellOf(e.To);
                    Touches[e.Id] = segs.Select(s => new Touch { Seg = s, In = SegOf[a] != s ? mouth[(s, a)] : -1, Out = SegOf[b] != s ? mouth[(s, b)] : -1 }).ToArray();
                }
            }

            internal int CellOf(IntVector2 n) => T(n).x * H + T(n).y;

            internal bool NearNarrow(IntVector2 t)
            {
                foreach (var (dx, dy) in new[] { (0, 0), (-1, 0), (1, 0), (0, -1), (0, 1) })
                { int x = t.x + dx, y = t.y + dy; if ((uint)x < (uint)W && (uint)y < (uint)H && SegOf[x * H + y] >= 0) return true; }
                return false;
            }

            internal Touch TouchOf(Edge e, int s)
            {
                if (Touches[e.Id] is Touch[] tc) foreach (Touch x in tc) if (x.Seg == s) return x;
                return new Touch { Seg = -1, In = -1, Out = -1 };
            }
        }

        internal sealed class OccView
        {
            internal const float Busy = 60f;
            internal bool[] Taken; internal bool Any;

            internal float Of(NavGraph g, Edge e)
            {
                if (!Any) return 0f;
                if (e.T != null && Taken[g.CellOf(e.To)]) return float.PositiveInfinity;
                float occ = 0f;
                foreach (int c in e.Cells) if (Taken[c]) occ += Busy;
                return occ;
            }
        }


        // 族猫让路：每间房一张先后表，排在后面的猫把前面猫的身体和占用当障碍，在空中的猫对谁都是障碍
        internal sealed class Lanes
        {
            private static readonly GameTable<Room, Lanes> all = new GameTable<Room, Lanes>();
            internal static Lanes Of(Room room) => all.GetValue(room, r => new Lanes(r));
            // 泰拉玩家与生物互相穿过，不占路
            internal static bool Solid(Creature c) => c.CollideWithObjects && !PlayerSys.TerraPlayers.IsTerra(c);
            internal static double ScanMs;
            internal static void ScanAll(RainWorldGame game)
            {
                if (game.world?.activeRooms == null) return;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                foreach (Room r in game.world.activeRooms) if (all.TryGetValue(r, out Lanes l)) l.Scan(game.clock);
                ScanMs += sw.Elapsed.TotalMilliseconds;
            }

            internal readonly Room Room;
            private Lanes(Room r) { Room = r; }

            private sealed class Sight { internal NavWalker W; internal long At; }
            private readonly Dictionary<Player, Sight> walkers = new Dictionary<Player, Sight>();
            private readonly List<NavWalker> alive = new List<NavWalker>();
            internal void Seen(Player p, NavWalker w, long now)
            {
                if (!walkers.TryGetValue(p, out Sight s)) { walkers[p] = s = new Sight(); scanned = -1; }
                s.W = w; s.At = now;
                if (!alive.Contains(w)) alive.Add(w);
            }
            internal NavWalker Walker(Player p) => walkers.TryGetValue(p, out Sight s) ? s.W : null;

            // 不参与让路的身体（别的生物、尸体、睡着或被抓的猫）静止后计入占格
            private readonly Dictionary<Creature, (Vector2 at, long since)> still = new Dictionary<Creature, (Vector2, long)>();
            private Dictionary<Creature, int[]> held = new Dictionary<Creature, int[]>();
            private Dictionary<int, Creature[]> cells = new Dictionary<int, Creature[]>();
            internal int Version;
            internal bool Taken(IntVector2 t, PhysicalObject self) => cells.TryGetValue(t.x * Room.TileHeight + t.y, out Creature[] l) && Array.Exists(l, o => o != self);
            internal OccView View(NavGraph g, PhysicalObject self, PhysicalObject contact)
            {
                var v = new OccView { Taken = new bool[g.W * g.H] };
                foreach (var kv in cells)
                    if (kv.Key < v.Taken.Length && Array.Exists(kv.Value, o => o != self && o != contact)) { v.Taken[kv.Key] = true; v.Any = true; }
                return v;
            }

            private readonly List<NavWalker> order = new List<NavWalker>();
            private readonly Dictionary<NavWalker, long> hitAt = new Dictionary<NavWalker, long>();
            private readonly HashSet<(NavWalker, NavWalker)> hitting = new HashSet<(NavWalker, NavWalker)>();
            private readonly HashSet<string> swapped = new HashSet<string>();
            internal int Rank(NavWalker w) { int i = order.IndexOf(w); return i < 0 ? int.MaxValue : i; }
            private const int Leave = 80, Budget = 2;

            private long scanned = -1;
            internal void Scan(long now)
            {
                if (scanned == now) return;
                scanned = now;
                foreach (var kv in walkers.Where(kv => now - kv.Value.At > 40 || kv.Key.room != Room && !kv.Key.inShortcut).ToList()) walkers.Remove(kv.Key);
                alive.Clear(); alive.AddRange(walkers.Values.Select(s => s.W).Distinct());
                foreach (NavWalker w in order.Where(w => !alive.Contains(w) || !w.Takes || w.Goal != w.Ranked).ToList()) Drop(w);
                Bodies(now);
                var part = alive.Where(w => w.Takes).ToList();
                foreach (NavWalker w in part) w.Publish();
                Order(part, now);
                foreach (NavWalker w in order.Where(w => now - (hitAt.TryGetValue(w, out long h) ? h : now) > Leave).ToList()) Drop(w);
                int left = Budget;
                foreach (NavWalker w in part.OrderBy(Rank))
                {
                    var up = part.Where(o => o != w && (Rank(o) < Rank(w) || o.Airborne)).ToList();
                    if (w.Constrain(up, left > 0)) left--;
                }
                foreach (Pipe q in pipes.Values) if (q.Holder != null && (!alive.Contains(q.Holder) || q.Holder.Me.inShortcut || now - q.Since >= 80 || Exiting(q.Mouth))) q.Holder = null;
            }

            private void Bodies(long now)
            {
                int H = Room.TileHeight, W = Room.TileWidth;
                var nc = new Dictionary<int, List<Creature>>(); var nh = new Dictionary<Creature, int[]>();
                foreach (AbstractCreature ac in Room.abstractRoom.creatures)
                {
                    if (!(ac.realizedCreature is Creature c) || c.room != Room || c.inShortcut || !Solid(c)) continue;
                    Vector2 at = c.mainBodyChunk.pos;
                    if (!still.TryGetValue(c, out var s0) || (at - s0.at).sqrMagnitude > 100f) still[c] = s0 = (at, now);
                    if (c.grabbedBy.Count > 0 || c is Player ob && ob.onBack != null) continue;
                    if (c is Player q && Walker(q) is NavWalker qw && qw.Takes) continue;
                    if (!c.dead && now - s0.since < 40) continue;
                    int[] ks = held.TryGetValue(c, out int[] o) && s0.since != now ? o : c.bodyChunks.Select(b => Room.GetTilePosition(b.pos)).Where(t => (uint)t.x < (uint)W && (uint)t.y < (uint)H).Select(t => t.x * H + t.y).ToArray();
                    nh[c] = ks;
                    foreach (int k in ks) { if (!nc.TryGetValue(k, out var l)) nc[k] = l = new List<Creature>(1); if (!l.Contains(c)) l.Add(c); }
                }
                held = nh;
                if (now % 100 == 0) foreach (Creature c in still.Keys.Where(c => c.room != Room || c.slatedForDeletetion).ToList()) still.Remove(c);
                if (nc.Count != cells.Count || nc.Any(kv => !cells.TryGetValue(kv.Key, out Creature[] o) || !o.SequenceEqual(kv.Value))) { cells = nc.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray()); Version++; }
            }

            // 两只第一次互相妨碍时按彼此的让路损失排先后；之后只在换目标、离房、到站重比、没有合法让法时变
            private void Order(List<NavWalker> part, long now)
            {
                var hit = new HashSet<(NavWalker, NavWalker)>();
                foreach (NavWalker a in part)
                    foreach (NavWalker b in part)
                        if (a != b && !a.Airborne && !b.Airborne && Rank(a) <= Rank(b) && (a.Hits(b) || b.Hits(a)) && !hit.Contains((b, a))) hit.Add((a, b));
                foreach (var (a, b) in hit)
                {
                    hitAt[a] = hitAt[b] = now;
                    bool fresh = !hitting.Contains((a, b)) && !hitting.Contains((b, a));
                    bool ia = order.Contains(a), ib = order.Contains(b);
                    if (!ia && !ib) { float la = a.Loss(b), lb = b.Loss(a); var (x, y) = la > lb || la == lb && Id(a) < Id(b) ? (a, b) : (b, a); Enter(x, order.Count); Enter(y, order.Count); }
                    else if (!ia || !ib)
                    {
                        NavWalker on = ia ? a : b, off = ia ? b : a;
                        int at = order.IndexOf(on);
                        Enter(off, off.Loss(on) > on.Loss(off) ? at : at + 1);
                    }
                    else
                    {
                        NavWalker hi = Rank(a) < Rank(b) ? a : b, lo = hi == a ? b : a;
                        string why = fresh ? "比损失" : "到站";
                        if ((fresh || hi.Arrived) && !Used(lo, hi, why) && lo.Loss(hi) > hi.Loss(lo)) Front(lo, hi, why);
                    }
                }
                hitting.Clear(); hitting.UnionWith(hit);
                foreach (NavWalker w in part) if (w.NoLegal && w.Blocker is NavWalker by && Rank(by) < Rank(w)) Front(w, by, "无让法");
            }

            private static string Key(NavWalker a, NavWalker b, string why) => $"{Id(a)}|{Id(b)}|{a.Goal}|{b.Goal}|{why}";
            private bool Used(NavWalker lo, NavWalker hi, string why) => swapped.Contains(Key(lo, hi, why)) || swapped.Contains(Key(hi, lo, why));
            private void Front(NavWalker lo, NavWalker hi, string why)
            {
                if (Used(lo, hi, why)) return;
                swapped.Add(Key(lo, hi, why)); order.Remove(lo); order.Insert(order.IndexOf(hi), lo);
                if (Clans.Tracing) Core.Log.Info($"LANES {Room.abstractRoom.name} t{Room.game.clock} 换位 {Id(lo)}>{Id(hi)} {why}");
            }

            internal void Drop(NavWalker w) { order.Remove(w); hitAt.Remove(w); hitting.RemoveWhere(p => p.Item1 == w || p.Item2 == w); }
            private void Enter(NavWalker w, int at) { order.Insert(at, w); w.Ranked = w.Goal; }

            private static int Id(NavWalker w) => w.Me?.abstractCreature.ID.number ?? 0;

            internal int Opposed() => hitting.Count;

            private sealed class Pipe { internal NavWalker Holder; internal long Since; internal IntVector2 Mouth; }
            private readonly Dictionary<IntVector2, Pipe> pipes = new Dictionary<IntVector2, Pipe>(Cmp);
            private bool Exiting(IntVector2 m) => Room.game.shortcuts.transportVessels.Any(v => v.room == Room.abstractRoom && CatRoute.Pipe(v, Room) is var (ticks, exit) && ticks <= 40 && exit == m);

            internal bool PipeTake(NavWalker w, IntVector2 m, long now)
            {
                if (!pipes.TryGetValue(m, out Pipe q)) pipes[m] = q = new Pipe { Mouth = m };
                if (Exiting(m)) return false;
                if (q.Holder == w) return true;
                if (q.Holder != null) return false;
                if (Body(m + Room.ShorcutEntranceHoleDirection(m), w.Me, w.Contact) is Creature c && !(c is Player cp && Walker(cp) is NavWalker cw && cw.Takes && Rank(cw) > Rank(w))) return false;
                if (alive.Exists(o => o != w && o.Takes && o.Door == m && o.InZone(m) && Rank(o) < Rank(w))) return false;
                q.Holder = w; q.Since = now;
                return true;
            }

            internal Creature Body(IntVector2 t, PhysicalObject self, PhysicalObject contact) =>
                Room.abstractRoom.creatures.Select(ac => ac.realizedCreature).FirstOrDefault(c => c != null && c != self && c != contact && c.room == Room && !c.inShortcut && Solid(c) && c.grabbedBy.Count == 0 && !(c is Player op && op.onBack != null) && Array.Exists(c.bodyChunks, b => Room.GetTilePosition(b.pos) == t));

            internal string Dbg() => string.Join(">", order.Select(w => Id(w)));
        }

        internal sealed partial class NavWalker
        {
            internal PhysicalObject Contact; internal IntVector2? Door;
            internal string Goal; internal string Ranked;   // 大脑目标；Ranked 为入表时的
            internal bool Waiting, NoLegal;
            internal Player Me;
            internal NavGraph Graph => g;
            private OccView view; private int viewVer = -1; private long viewAt = -1000;
            private string laneWhy;

            // Occ：格→第几拍到；intent：按不受约束的场要走的格
            internal readonly Dictionary<int, int> Occ = new Dictionary<int, int>();
            internal readonly HashSet<int> Body = new HashSet<int>();
            private readonly List<int> intent = new List<int>();
            private readonly Dictionary<int, int> intentAt = new Dictionary<int, int>();
            internal bool Moving, Airborne;
            internal NavWalker Blocker;
            // 排在前面的猫的快照，后台算场和走路判边共用
            internal sealed class Ahead { internal NavWalker W; internal Dictionary<int, int> Occ; internal HashSet<int> Body; internal bool Moving, Airborne; }
            private sealed class Plan { internal NavGraph G; internal HashSet<IntVector2> Goal; internal List<Ahead> Up; internal double[] Left; internal float[] Need; internal HashSet<IntVector2> WaitAt; internal bool Waiting, NoLegal, Loose; internal string Why; }
            private List<Ahead> up = new List<Ahead>();
            private HashSet<long> upSeen = new HashSet<long>();
            private System.Threading.Tasks.Task<Plan> plan;
            private bool relane, loose;
            private HashSet<IntVector2> waitAt;
            private const int Span = 40;

            internal bool Takes => Me != null && Me.room == room && !Me.inShortcut && Me.Consious && !Me.dead && !Me.Sleeping && Me.grabbedBy.Count == 0 && Me.onBack == null && !Wiggling && offAt < 0;
            internal bool Yields(IntVector2 n) => up.Exists(h => h.Occ.ContainsKey(g.CellOf(n)));
            internal bool InZone(IntVector2 m) => (Now ?? At) is IntVector2 n && Zone(m, T(n));

            private void Lane(Player p, long now)
            {
                Me = p;
                Lanes lanes = Lanes.Of(room); lanes.Seen(p, this, now);
                if (view == null) lanes.Scan(now);
                if (view == null || lanes.Version != viewVer && now - viewAt >= 10) { viewVer = lanes.Version; viewAt = now; view = lanes.View(g, p, Contact); Field(); }
            }

            private void Release() { up = new List<Ahead>(); upSeen.Clear(); ban = null; waitAt = null; Waiting = NoLegal = loose = relane = false; laneWhy = null; }
            private void Unlane() { Release(); Blocker = null; plan = null; }

            private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, int[][]> cellsOf = new System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, int[][]>();
            private static int[] Cells(NavGraph g, Edge e)
            {
                int[][] all = cellsOf.GetValue(g, x => new int[x.EFrom.Length][]);
                if (all[e.Id] is int[] got) return got;
                var l = new List<int>();
                if (e.T != null)
                {
                    IntVector2 a = T(e.From); int d = e.Dir;
                    if (e.T.Run) for (int k = 1; k <= RunUp; k++) l.Add((a.x - d * k) * g.H + a.y);
                    else if (e.T.Flip) for (int k = 1; k <= RunUp; k++) l.Add((a.x + d * k) * g.H + a.y);
                    else if (e.T.Charge) l.Add((a.x - d) * g.H + a.y);
                }
                l.AddRange(e.Cells); l.Add(g.CellOf(e.To));
                return all[e.Id] = l.ToArray();
            }

            private void Walk(Func<IntVector2, Edge> next, Func<IntVector2, double> rest, Dictionary<int, int> at, List<int> seq)
            {
                IntVector2? n = Now ?? At; int t = 1;
                for (int k = 0; k < 60 && n is IntVector2 c && t < Span && rest(c) > 0; k++)
                {
                    Edge e = next(c); if (e == null) break;
                    foreach (int x in Cells(g, e)) if ((uint)x < (uint)(g.W * g.H) && !at.ContainsKey(x)) { at[x] = t; seq?.Add(x); }
                    if (e.Kind == "ShortCut" || e.Kind == "NPC管") break;
                    t += Math.Max(1, e.Ticks); n = e.To;
                }
            }

            internal void Publish()
            {
                Body.Clear(); Occ.Clear(); intent.Clear(); intentAt.Clear();
                foreach (BodyChunk b in Me.bodyChunks) { IntVector2 t = room.GetTilePosition(b.pos); if ((uint)t.x < (uint)g.W && (uint)t.y < (uint)g.H) { Body.Add(t.x * g.H + t.y); Occ[t.x * g.H + t.y] = 0; } }
                Airborne = jumpT >= 0 && Me.bodyMode == Player.BodyModeIndex.Default && (jump ?? Cur) != null;
                if (Airborne) { foreach (int c in Cells(g, jump ?? Cur)) if (!Occ.ContainsKey(c)) Occ[c] = 1; }
                else if (!reached) Walk(n => Best(n), Left, Occ, null);
                Moving = !reached && Occ.Count > Body.Count;
                foreach (int c in Body) { intent.Add(c); intentAt[c] = 0; }
                if (!reached || Waiting) Walk(FreeBest, FreeLeft, intentAt, intent);
            }

            // a 妨碍 b：a 的身体或占用落在 b 的本意路线上，且 b 不是顺着 a 的占用同向跟随
            internal bool Hits(NavWalker b)
            {
                int last = -1; bool any = false, along = Moving;
                foreach (int c in b.intent)
                {
                    if (!Occ.TryGetValue(c, out int t)) continue;
                    any = true;
                    if (t < last) along = false;
                    last = t;
                }
                return any && !along;
            }

            internal float Loss(NavWalker other)
            {
                int last = 0; bool stays = false;
                foreach (int c in intent) if (other.Occ.TryGetValue(c, out int t)) { last = Math.Max(last, t); stays |= other.Arrived && other.Body.Contains(c); }
                return 2f * Leave(other) + (stays ? Never : last);
            }
            private const float Never = 1e5f;

            private float Leave(NavWalker other)
            {
                if (!((Now ?? At) is IntVector2 from) || !g.Id.TryGetValue(from, out int s0)) return 1e6f;
                var dist = new Dictionary<int, double> { [s0] = 0 }; var open = new Heap(); open.Push(0, s0);
                while (open.Pop(out double d, out int u))
                {
                    if (d > dist[u]) continue;
                    if (d > 400) break;
                    IntVector2 n = g.Pos[u];
                    if (!other.Occ.ContainsKey(g.CellOf(n)) && g.Stops(n)) return (float)d;
                    if (!g.Out.TryGetValue(n, out var outs)) continue;
                    foreach (Edge e in outs)
                    {
                        if (Array.Exists(e.Cells, c => other.Body.Contains(c))) continue;
                        int v = g.ETo[e.Id]; double nd = d + FreeCost(e);
                        if (dist.TryGetValue(v, out double o) && o <= nd) continue;
                        dist[v] = nd; open.Push(nd, v);
                    }
                }
                return 1e6f;
            }

            // 排在前面的猫对这条边的约束：只能顺着它的占用往前（拍数不减），在空中的猫和停着的猫的格子不能进
            private static bool Banned(NavGraph g, List<Ahead> ups, Edge e, bool loose)
            {
                foreach (Ahead h in ups)
                {
                    int last = -1; bool first = true, fromIn = false;
                    foreach (int c in Cells(g, e))
                    {
                        bool body = h.Body.Contains(c);
                        if (!h.Occ.TryGetValue(c, out int t)) { first = false; continue; }
                        if (loose) { if (body) return true; continue; }
                        if (h.Airborne || !h.Moving) return true;
                        if (first) fromIn = true;
                        if (!fromIn && t != 0 && last < 0) return true;
                        if (t < last) return true;
                        last = t; first = false;
                    }
                }
                return false;
            }

            private sbyte[] ban;
            private float Lane(Edge e)
            {
                if (up.Count == 0) return 0f;
                if (ban == null || ban.Length != g.EFrom.Length) ban = new sbyte[g.EFrom.Length];
                if (ban[e.Id] == 0) ban[e.Id] = Banned(g, up, e, loose) ? (sbyte)1 : (sbyte)2;
                return ban[e.Id] == 1 ? float.PositiveInfinity : 0f;
            }

            // 前面猫的占用与本意路线的交集有新格时在后台重算受约束的场，交集清空就解除
            internal bool Constrain(List<NavWalker> higher, bool may)
            {
                if (plan != null && plan.IsCompleted) Apply();
                var seen = new HashSet<long>(); Blocker = null;
                foreach (NavWalker h in higher) if (h.Me != Contact) foreach (int c in intent) if (h.Occ.ContainsKey(c)) { seen.Add((long)c << 32 | (uint)h.Me.abstractCreature.ID.number); Blocker = Blocker ?? h; }
                if (plan != null) return false;
                if (seen.Count == 0)
                {
                    if (upSeen.Count > 0 || up.Count > 0 || relane) { Release(); Walking(fleft, fneed, goal); }
                    return false;
                }
                if (!relane && seen.IsSubsetOf(upSeen) || !may) return false;
                upSeen = seen; relane = false;
                var ups = higher.Where(h => h.Me != Contact).Select(h => new Ahead { W = h, Occ = new Dictionary<int, int>(h.Occ), Body = new HashSet<int>(h.Body), Moving = h.Moving, Airborne = h.Airborne }).ToList();
                NavGraph gg = g; HashSet<IntVector2> to = goal; IntVector2? here = Now ?? At; var mine = intent.ToList(); var body = Body.ToList(); double[] fl = fleft;
                float[] ex = (float[])extra.Clone(); OccView v = view; float[] hz = Haz; string id = Id(Blocker);
                plan = NavThreads.Run(() => Replan(gg, to, here, mine, body, ups, e => Free(gg, ex, v, hz, e), fl, id));
                return true;
            }

            private void Apply()
            {
                var r = plan.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? plan.Result : null; plan = null;
                if (r == null || r.G != g || r.Goal != goal) { relane = true; return; }
                up = r.Up; ban = null; waitAt = r.WaitAt; Waiting = r.Waiting; NoLegal = r.NoLegal; loose = r.Loose; laneWhy = r.Why;
                Walking(r.Left, r.Need, waitAt ?? goal);
            }

            private static Plan Replan(NavGraph g, HashSet<IntVector2> goal, IntVector2? here, List<int> intent, List<int> body, List<Ahead> ups, Func<Edge, float> free, double[] fleft, string id)
            {
                double At(double[] f, IntVector2? n) => f != null && n is IntVector2 x && g.Id.TryGetValue(x, out int i) ? f[i] : double.PositiveInfinity;
                var r = new Plan { G = g, Goal = goal, Up = ups };
                r.Loose = ups.Exists(h => body.Exists(c => h.Occ.TryGetValue(c, out int t) && t > 0 && !h.Body.Contains(c)));
                Func<Edge, float> cost = e => free(e) + (Banned(g, ups, e, r.Loose) ? float.PositiveInfinity : 0f);
                (r.Left, r.Need) = Solve(g, goal, cost);
                double c0 = At(r.Left, here), f0 = At(fleft, here);
                float wait = 0f; foreach (Ahead h in ups) foreach (int c in intent) if (h.Occ.TryGetValue(c, out int t) && t > wait) wait = t;
                r.Waiting = !r.Loose && (double.IsInfinity(c0) || c0 > f0 + wait + Span);
                r.Why = "让" + id;
                if (r.Waiting || r.Loose)
                {
                    r.Why = (r.Loose ? "离开" : "等") + id;
                    if (WaitSpot(g, here, ups, r.Loose, free, n => At(fleft, n)) is IntVector2 w) { r.WaitAt = new HashSet<IntVector2>(Cmp) { w }; (r.Left, r.Need) = Solve(g, r.WaitAt, cost); }
                    else if (double.IsInfinity(c0)) { r.NoLegal = true; r.Why = "无让法" + id; }
                }
                return r;
            }

            private static string Id(NavWalker w) => w?.Me?.abstractCreature.ID.number.ToString() ?? "-";

            private static IntVector2? WaitSpot(NavGraph g, IntVector2? here, List<Ahead> ups, bool loose, Func<Edge, float> free, Func<IntVector2, double> freeLeft)
            {
                if (!(here is IntVector2 from) || !g.Id.TryGetValue(from, out int s0)) return null;
                var dist = new Dictionary<int, double> { [s0] = 0 }; var open = new Heap(); open.Push(0, s0);
                while (open.Pop(out double d, out int u))
                {
                    if (d > dist[u]) continue;
                    if (d > 600) break;
                    IntVector2 n = g.Pos[u]; int cell = g.CellOf(n);
                    if (g.Stops(n) && !ups.Exists(h => h.Occ.ContainsKey(cell)) && !double.IsInfinity(freeLeft(n))) return n;
                    if (!g.Out.TryGetValue(n, out var outs)) continue;
                    foreach (Edge e in outs)
                    {
                        if (Banned(g, ups, e, loose)) continue;
                        int v = g.ETo[e.Id]; double nd = d + free(e);
                        if (dist.TryGetValue(v, out double o) && o <= nd) continue;
                        dist[v] = nd; open.Push(nd, v);
                    }
                }
                return null;
            }

            private bool Gate(IntVector2 n, Edge e, int t)
            {
                if (Me == null) return false;
                Lanes lanes = Lanes.Of(room);
                if (e.T != null && lanes.Body(T(e.To), Me, Contact) is Creature c) { laneWhy = $"落点有{c.Template.type}{c.abstractCreature.ID.number}"; Cur = null; still = 0; bestT = t; return true; }
                if (PipeOf(e) is IntVector2 m && !lanes.PipeTake(this, m, t)) { laneWhy = "管等"; Cur = null; still = 0; bestT = t; return true; }
                return false;
            }

            private IntVector2? PipeOf(Edge e)
            {
                if (e.Kind == "ShortCut" || e.Kind == "NPC管") return e.Door;
                IntVector2 to = T(e.To);
                if (Door is IntVector2 d && Zone(d, to)) return d;
                bool near = false;
                for (int dx = -1; dx <= 1 && !near; dx++) for (int dy = -1; dy <= 1 && !near; dy++) near = g.Fronts.Contains(new IntVector2(to.x + dx, to.y + dy));
                if (!near) return null;
                Edge x = Best(e.To);
                for (int k = 0; k < 3 && x != null; k++)
                {
                    if (x.Kind == "ShortCut" || x.Kind == "NPC管") return Zone(x.Door, to) ? x.Door : (IntVector2?)null;
                    x = Best(x.To);
                }
                return null;
            }

            private bool Zone(IntVector2 door, IntVector2 t) { IntVector2 f = door + room.ShorcutEntranceHoleDirection(door); return Math.Abs(t.x - f.x) <= 1 && Math.Abs(t.y - f.y) <= 1; }

            internal string LaneDbg => (Stalled ? "僵 " : "") + $"序{Lanes.Of(room).Rank(this) switch { int.MaxValue => "-", int r => r.ToString() }}" + (laneWhy == null ? "" : " " + laneWhy) + (waitAt != null ? " 暂往" + Nm(waitAt.First()) : "");
        }

    }
}
