using System;
using System.Collections.Generic;
using System.Linq;
using RWCustom;
using UnityEngine;
using RwTerraria.Core;

namespace RwTerraria.Tribes
{
    // 导航：按身体状态和格子建动作图，按距离场寻路
    internal static partial class CatNav
    {
        internal sealed class Tmpl
        {
            internal string Kind; internal int Hold, Air, Sw; internal float Vx0;
            internal float Lift = 8f;
            internal bool Run => Kind == "跑"; internal bool OnPole => Kind == "杆" || Kind == "背杆"; internal bool Pole => OnPole || Kind == "藤"; internal bool Launches(int st) => st == (OnPole ? P : Kind == "藤" ? V : Kind == "水" ? W : Kind == "倾" ? B : Kind == "墙" ? Q : G) || st == B && (Kind == "站" || WalkOff); internal bool WalkOff => Kind == "走下"; internal bool Charge => Kind == "蓄"; internal bool Flip => Kind == "翻";
            internal readonly List<Vector2> Feet = new List<Vector2>(), Head = new List<Vector2>(), HeadHit = new List<Vector2>();   // 身体约束拉回之前的头位置
            internal string Fam => Kind + Hold + "/" + Sw;
        }

        internal sealed class Edge
        {
            internal IntVector2 From, To, Door, Hole; internal int Ticks; internal string Kind; internal Tmpl T; internal float Aim, Pen; internal Exp X; internal float Danger => X.Danger; internal bool Catch; internal int Id, Dir;
            internal int[] Cells;
        }

        internal sealed partial class NavGraph
        {
            internal readonly Dictionary<IntVector2, List<Edge>> Out = new Dictionary<IntVector2, List<Edge>>(Cmp);
            internal Kit Kit;
            internal HashSet<IntVector2> Nodes;
            internal Dictionary<IntVector2, ClimbableVinesSystem.VinePosition> Vines; internal Vector2[][] VineShape; internal List<VSeg>[] VineSeg;
            internal bool[] Walls; internal ushort[] Fl; internal int W, H;
            internal bool Wl(int x, int y) => (uint)x >= (uint)W || (uint)y >= (uint)H || Walls[x * H + y];
            internal int F(int x, int y) => (uint)x >= (uint)W || (uint)y >= (uint)H ? 0 : Fl[x * H + y];
            internal bool NearVine(int x, int y) => (F(x, y) & VineNear) != 0;
            internal bool NearVine(Vector2 v) => NearVine((int)Math.Floor(v.x / 20f), (int)Math.Floor(v.y / 20f));
            internal void Add(Edge e) { if (!Out.TryGetValue(e.From, out var l)) Out[e.From] = l = new List<Edge>(); l.Add(e); }
            internal Dictionary<IntVector2, int> Id; internal IntVector2[] Pos; internal int[] InAt, EFrom, ETo; internal Edge[] InE; internal float[] EUse; internal bool[] NFree;
            internal void Index()
            {
                Id = new Dictionary<IntVector2, int>(Cmp); var all = new List<Edge>();
                foreach (IntVector2 q in Nodes) Id[q] = Id.Count;
                foreach (var l in Out.Values) foreach (Edge e in l) { e.Id = all.Count; all.Add(e); if (!Id.ContainsKey(e.From)) Id[e.From] = Id.Count; if (!Id.ContainsKey(e.To)) Id[e.To] = Id.Count; }
                int n = Id.Count, m = all.Count;
                Pos = new IntVector2[n]; foreach (var kv in Id) Pos[kv.Value] = kv.Key;
                NFree = new bool[Budgets * n]; for (int v = 0; v < n; v++) for (int i = 0; i < Budgets; i++) NFree[Budgets * v + i] = Free(this, Pos[v], i);
                EFrom = new int[m]; ETo = new int[m]; EUse = new float[Budgets * m]; InAt = new int[n + 1]; InE = new Edge[m];
                foreach (Edge e in all) { EFrom[e.Id] = Id[e.From]; ETo[e.Id] = Id[e.To]; InAt[ETo[e.Id] + 1]++; for (int i = 0; i < Budgets; i++) EUse[Budgets * e.Id + i] = Use(this, e, i); }
                for (int v = 0; v < n; v++) InAt[v + 1] += InAt[v];
                var fill = new int[n]; foreach (Edge e in all) { int v = ETo[e.Id]; InE[InAt[v] + fill[v]++] = e; }
                Lookups(all);
            }
            internal float[] exits;
            internal float Exit(IntVector2 n, int i)
            {
                if (exits == null)
                {
                    int m = Pos.Length; var ex = new float[Budgets * m];
                    for (int j = 0; j < Budgets; j++)
                    {
                        var open = new Heap();
                        for (int v = 0; v < m; v++) { ex[Budgets * v + j] = float.PositiveInfinity; if (NFree[Budgets * v + j]) { ex[Budgets * v + j] = 0f; open.Push(0, v); } }
                        while (open.Pop(out double d, out int u))
                        {
                            if (ex[Budgets * u + j] < d) continue;
                            for (int k = InAt[u]; k < InAt[u + 1]; k++) { Edge e = InE[k]; int v = EFrom[e.Id]; float nd = Hold(this, e, j, ex[Budgets * u + j]); if (ex[Budgets * v + j] <= nd) continue; ex[Budgets * v + j] = nd; open.Push(nd, v); }
                        }
                    }
                    exits = ex;
                }
                return Id.TryGetValue(n, out int x) ? exits[Budgets * x + i] : float.PositiveInfinity;
            }
            internal float ToAir(IntVector2 n) => Exit(n, 0);
            internal float[,] Pulls; internal bool[,] Holds; internal byte[,] Acts;
            internal int CW, CH;
            internal int ActAt(Vector2 p) { if (Acts == null) return 0; int x = (int)(p.x / Cell), y = (int)(p.y / Cell); return (uint)x < (uint)CW && (uint)y < (uint)CH ? Acts[x, y] : 0; }
            internal float PullAt(Vector2 p) { if (Pulls == null) return 0f; int x = (int)(p.x / Cell), y = (int)(p.y / Cell); return (uint)x >= (uint)CW || (uint)y >= (uint)CH ? 0f : Pulls[x, y]; }
            internal bool Held(Vector2 p) { if (Holds == null) return false; int x = (int)(p.x / Cell), y = (int)(p.y / Cell); return (uint)x < (uint)CW && (uint)y < (uint)CH && Holds[x, y]; }
        }

        internal sealed class Heap
        {
            internal double[] k = new double[256]; internal int[] v = new int[256]; internal int n;
            internal int Count => n;
            internal void Clear() => n = 0;
            private bool Less(double ka, int va, double kb, int vb) => ka < kb || ka == kb && va < vb;
            internal void Push(double key, int val)
            {
                if (n == k.Length) { Array.Resize(ref k, n * 2); Array.Resize(ref v, n * 2); }
                int i = n++;
                while (i > 0) { int p = (i - 1) / 2; if (!Less(key, val, k[p], v[p])) break; k[i] = k[p]; v[i] = v[p]; i = p; }
                k[i] = key; v[i] = val;
            }
            internal bool Pop(out double key, out int val)
            {
                if (n == 0) { key = 0; val = -1; return false; }
                key = k[0]; val = v[0]; n--;
                double lk = k[n]; int lv = v[n], i = 0;
                while (true) { int c = 2 * i + 1; if (c >= n) break; if (c + 1 < n && Less(k[c + 1], v[c + 1], k[c], v[c])) c++; if (!Less(k[c], v[c], lk, lv)) break; k[i] = k[c]; v[i] = v[c]; i = c; }
                k[i] = lk; v[i] = lv; return true;
            }
        }

        internal struct Exp
        {
            internal float Drag, Pull, Cut;
            internal float Danger => Drag / DragCap + Pull / PullCap;
            public static Exp operator +(Exp a, Exp b) => new Exp { Drag = a.Drag + b.Drag, Pull = a.Pull + b.Pull, Cut = Mathf.Max(a.Cut, b.Cut + a.Pull) };
        }

        internal const float Cell = 10f, WormWeight = 300f;

        internal static void GrassField(Room room, NavGraph g, Grass wg)
        {
            if (wg == null || wg.patches.Length == 0) return;
            g.CW = Mathf.CeilToInt(room.PixelWidth / Cell) + 1; g.CH = Mathf.CeilToInt(room.PixelHeight / Cell) + 1;
            g.Pulls = new float[g.CW, g.CH]; g.Holds = new bool[g.CW, g.CH];
            foreach (WormGrass.Worm w in wg.worms)
            {
                if (w.cosmeticOnly) continue;
                float r = 4f * w.length;
                int x0 = Math.Max(0, (int)((w.basePos.x - r) / Cell)), x1 = Math.Min(g.CW - 1, (int)((w.basePos.x + r) / Cell));
                int y0 = Math.Max(0, (int)((w.basePos.y - r) / Cell)), y1 = Math.Min(g.CH - 1, (int)((w.basePos.y + r) / Cell));
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        if ((new Vector2((x + 0.5f) * Cell, (y + 0.5f) * Cell) - w.basePos).sqrMagnitude <= r * r) g.Holds[x, y] = true;
            }
            foreach (var pt in wg.patches)
                for (int i = 0; i < pt.tiles.Count; i++)
                {
                    float s0 = pt.sizes[i, 0], s1 = pt.sizes[i, 1], bottom = room.MiddleOfTile(pt.tiles[i]).y - 10f;
                    if (s1 <= 0f) continue;
                    int x0 = pt.tiles[i].x * 2, y0 = Math.Max(0, (int)(bottom / Cell)), y1 = Math.Min(g.CH - 1, (int)((bottom + s0 * 50f + 9f) / Cell));
                    for (int x = x0; x < x0 + 2 && x < g.CW; x++)
                        for (int y = y0; y <= y1; y++)
                            g.Pulls[x, y] = Mathf.Max(g.Pulls[x, y], Mathf.Pow(Mathf.Pow(Mathf.InverseLerp(s0 * 50f, s0 * 25f, (y + 0.5f) * Cell - 8.5f - bottom), 6f) * s1, 1f + g.Kit.Mass));
                }
            Reaches(g, wg.worms);
            g.Acts = new byte[g.CW, g.CH];
            for (int x = 0; x < g.CW; x++)
                for (int y = 0; y < g.CH; y++)
                    g.Acts[x, y] = (byte)(g.Reach[x * g.CH + y] is int[] r ? Math.Min(r.Length, WormSat) : g.Holds[x, y] ? 1 : 0);
        }
        internal static float Inc(NavGraph g, float f) => f > 0f ? 1f / Mathf.Lerp(800f, 140f, f / g.Kit.Mass) : 0f;

        // 每拍拖力增量，单位是“一条虫停住一拍”
        internal static float DragRate(Kit k, float v) => Mathf.Max(1f / Mathf.Max(v, 1f), 250f / Mathf.Lerp(4000f, 100f, DragOnset)) / (k.Mass * 1.43f);

        // 身上拽着的虫数（建图时按格算好）
        internal static int Acting(NavGraph g, Vector2 f, Vector2 h) => Math.Max(g.ActAt(f), g.ActAt(h));
        internal const float HeadHold = 3.1f;
        internal const int Loose = 0, Standing = 1, Climbing = 2;
        internal static Exp Expose(NavGraph g, Vector2 pa, Vector2 pb, int ticks, float v, int sup)
        {
            var x = new Exp();
            if (g.Pulls == null) return x;
            float r = DragRate(g.Kit, v);
            for (int k = 1; k <= ticks; k++)
            {
                Vector2 f = Vector2.Lerp(pa, pb, k / (float)ticks), h = f + new Vector2(0f, 17f);
                float ff = g.PullAt(f), fh = g.PullAt(h);
                x.Drag += Acting(g, f, h) * r;
                x.Pull += Inc(g, ff) + Inc(g, fh);
                float drag = sup == Standing ? fh / HeadHold : sup == Climbing ? (ff + fh) / g.Kit.Climb : 0f;
                if (drag > 0f) x.Cut = Mathf.Max(x.Cut, PullCap - 1f / (10f * drag) + x.Pull);
            }
            return x;
        }
        internal static Exp LineExp(Room room, NavGraph g, IntVector2 a, IntVector2 b, int ticks)
        {
            Vector2 pa = room.MiddleOfTile(T(a)) - new Vector2(0f, 5f), pb = room.MiddleOfTile(T(b)) - new Vector2(0f, 5f);
            int sup = S(a) == G && S(b) == G ? Standing : S(a) != G && S(a) != K && S(a) != W && T(b).y > T(a).y ? Climbing : Loose;
            return Expose(g, pa, pb, ticks, Mathf.Min(2.5f, Mathf.Max(Mathf.Abs(pb.x - pa.x), Mathf.Abs(pb.y - pa.y)) / ticks), sup);
        }
        internal const float Miss = 10f;
        internal static Exp AirExp(Room room, NavGraph g, IntVector2 L, Hop h, Col col)
        {
            var x = new Exp();
            if (g.Pulls == null) return x;
            float tpc = h.K / (float)Math.Max(1, h.NPath), gr = DragRate(g.Kit, 20f / tpc) * tpc, s = 0f, d0 = 0f;
            for (int i = 0; i < h.NPath; i++)
            {
                Vector2 c = room.MiddleOfTile(L + col.Path[i]); float f = g.PullAt(c), w = 10f * f * tpc * (h.K - (i + 0.5f) * tpc);
                x.Drag += Acting(g, c, c) * gr;
                x.Pull += 2f * Inc(g, f) * tpc;
                s += w; d0 += w * x.Pull;
            }
            if (s > 0f) x.Cut = PullCap - (Miss - d0) / s;
            return x;
        }
        internal const int RunUp = 3, Land = 4, FlipTurn = 10, PoleSettle = 15;
        internal const int MaxBeamFall = 10;

        internal sealed class Kit
        {
            internal readonly string Cls;
            internal readonly List<Tmpl> Tmpls = new List<Tmpl>();
            internal float AirFull = 360f, Mass = 0.75f, Climb = 1f;
            internal float Rad0 = 9f, Rad1 = 8f; internal bool Measured;
            internal int WalkT = 5, CrawlT = 8, Tire;
            internal System.Threading.Tasks.Task<(Dictionary<string, List<Col>[]> hops, List<(string, Tmpl)> fams)> Table;
            internal Dictionary<string, List<Col>[]> Hops => Table.Result.hops;
            internal List<(string, Tmpl)> Fams => Table.Result.fams;
            internal readonly Dictionary<int, (Tmpl t, List<Col>[] tab)?> Chutes = new Dictionary<int, (Tmpl, List<Col>[])?>();
            internal float Stun => (Cls == "Gourmand" ? 40f : 35f) - 4f;
            internal Kit(string cls) { Cls = cls; }
            internal string File => System.IO.Path.Combine(TmplDir, Cls + ".txt");
        }
        internal static readonly Dictionary<string, Kit> Kits = new Dictionary<string, Kit>();
        internal static Kit KitOf(string cls)
        {
            lock (Kits) { if (!Kits.TryGetValue(cls, out Kit k)) { k = Kits[cls] = new Kit(cls); Load(k); } return k; }
        }
        internal static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        internal static void Load(Kit k)
        {
            if (!System.IO.File.Exists(k.File)) return;
            List<Vector2> Pts(string t) => t.Split(';').Select(q => q.Split(',')).Select(q => new Vector2(float.Parse(q[0], Inv), float.Parse(q[1], Inv))).ToList();
            foreach (string line in System.IO.File.ReadAllLines(k.File))
            {
                if (line.StartsWith("BODY ")) { var f = line.Split(' '); k.WalkT = int.Parse(f[1]); k.CrawlT = int.Parse(f[2]); continue; }
                var c = line.Split('|'); if (c.Length < 9) continue;
                var m = new Tmpl { Kind = c[0], Hold = int.Parse(c[1]), Air = int.Parse(c[2]), Sw = int.Parse(c[3]), Vx0 = float.Parse(c[4], Inv), Lift = float.Parse(c[5], Inv) };
                m.Feet.AddRange(Pts(c[6])); m.Head.AddRange(Pts(c[7])); m.HeadHit.AddRange(Pts(c[8])); k.Tmpls.Add(m);
            }
            Derive(k);
            var list = k.Tmpls.ToList(); k.Table = System.Threading.Tasks.Task.Run(() => MakeAllHops(k, list));
        }

        private static void Derive(Kit k)
        {
            foreach (Tmpl m in k.Tmpls.Where(m => m.Feet.Count >= 2))
            {
                int n = m.Feet.Count;
                Vector2 v = m.Feet[n - 1] - m.Feet[n - 2], off = m.Head[n - 1] - m.Feet[n - 1], hit = m.HeadHit[n - 1] - m.Feet[n - 1], f = m.Feet[n - 1];
                for (int i = 0; i < 80; i++) { v.y = (v.y - Gravity) * AirFriction; if (m.Air == 0) v.x *= AirFriction; f += v; m.Feet.Add(f); m.Head.Add(f + off); m.HeadHit.Add(f + hit); }
            }
        }
        internal const float Gravity = 0.9f, AirFriction = 0.999f;
        // 贴墙 n 拍累计抬高的距离
        internal static float WallLift(int n) { float s = 0f; for (int i = 0; i < Math.Min(n, 30); i++) s += 0.8f * Gravity * (1f - i / 30f); return s; }

        // IntVector2 的字典、集合都用它：默认哈希很慢
        internal sealed class TileCmp : IEqualityComparer<IntVector2>
        {
            public bool Equals(IntVector2 a, IntVector2 b) => a.x == b.x && a.y == b.y;
            public int GetHashCode(IntVector2 v) => v.x * 73856093 ^ v.y * 19349663;
        }
        internal static readonly TileCmp Cmp = new TileCmp();

        internal sealed class Ctl
        {
            internal Player.InputPackage In;
            internal IntVector2? Enter;
        }

        internal static bool Near(IntVector2 a, IntVector2 b) => Math.Abs(a.x - b.x) <= 1 && Math.Abs(a.y - b.y) <= 1;

        // G 站或趴在地上，P 竖杆，K 两侧夹住的竖井或窄道，W 水里，V 藤，H 吊在横杆下，B 站在横杆上或杆顶，Q 贴墙
        internal const int G = 0, P = 1, K = 2, W = 3, V = 4, H = 5, B = 6, Q = 7, States = 8;
        internal static IntVector2 N(int x, int y, int st) => new IntVector2(x * 8 + st, y);
        internal static IntVector2 N(IntVector2 t, int st) => N(t.x, t.y, st);
        internal const float DragOnset = 0.3f, DragCap = DragOnset * 250f, PullCap = 0.6f;
        internal const int WormSat = 8;
        // 预算：0 憋气 1 虫拖慢计 2 地块下拉计
        internal const int Budgets = 3;
        internal const int SwimTicks = 10;
        internal static float Cap(NavGraph g, int i) => i == 0 ? g.Kit.AirFull * 0.5f : i == 1 ? DragCap : PullCap;
        internal static void Body(Kit k, Player p) { var st = new SlugcatStats(new SlugcatStats.Name(k.Cls), false); k.AirFull = 360f * p.room.game.setupValues.lungs / 100f / st.lungsFac; k.Mass = p.TotalMass; k.Climb = st.poleClimbSpeedFac; k.Tire = k.Cls == "Gourmand" ? 33 : 0; k.Rad0 = p.bodyChunks[0].rad; k.Rad1 = p.bodyChunks[1].rad; }
        internal static bool Under(NavGraph g, IntVector2 n)
        {
            int x = T(n).x, y = T(n).y + (S(n) == K ? 0 : 1);
            return (g.F(x, y) & 128) != 0;
        }
        internal static bool Free(NavGraph g, IntVector2 n, int i)
        {
            if (i == 0) return !Under(g, n);
            if (g.Pulls == null) return true;
            Vector2 f = new Vector2(T(n).x * 20f + 10f, T(n).y * 20f + 5f), h = f + new Vector2(0f, 17f);
            if (i == 1) return !g.Held(f) && !g.Held(h);
            for (int d = -20; d <= 20; d += 20) if (g.PullAt(f + new Vector2(d, 0f)) + g.PullAt(h + new Vector2(d, 0f)) > 0f) return false;
            return true;
        }
        internal static float Use(NavGraph g, Edge e, int i) => i == 0 ? (Under(g, e.From) || Under(g, e.To) ? e.Ticks : 0f) : i == 1 ? e.X.Drag : e.X.Pull;
        internal static float Hold(NavGraph g, Edge e, int i, float after)
        {
            float h = g.EUse[Budgets * e.Id + i] + (g.NFree[Budgets * g.ETo[e.Id] + i] ? 0f : after);
            return i == 2 ? Mathf.Max(h, e.X.Cut) : h;
        }

        internal static IntVector2 T(IntVector2 n) => new IntVector2(n.x >> 3, n.y);
        internal static int S(IntVector2 n) => n.x & 7;

        // 图里的藤按第一次静下来时的形状算
        private sealed class VineCalm { internal long Start = -1, At; internal Vector2[][] Last, Rest; internal int Quiet; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Room, VineCalm> calm = new System.Runtime.CompilerServices.ConditionalWeakTable<Room, VineCalm>();
        private const int CalmEvery = 20, CalmSamples = 3, CalmLimit = 1200; private const float CalmMove = 3f;
        private static Vector2[][] LiveVines(Room room) => room.climbableVines.vines.Select(v => Enumerable.Range(0, v.TotalPositions()).Select(v.Pos).ToArray()).ToArray();
        internal static Vector2[][] VineShape(Room room)
        {
            if (room.climbableVines == null) return new Vector2[0][];
            return calm.TryGetValue(room, out VineCalm c) && c.Rest != null && c.Rest.Length == room.climbableVines.vines.Count ? c.Rest : LiveVines(room);
        }
        internal static bool VinesSettled(Room room)
        {
            if (room.climbableVines == null || room.climbableVines.vines.Count == 0) return true;
            VineCalm c = calm.GetOrCreateValue(room);
            long now = room.game.clock;
            if (c.Rest != null || c.Start >= 0 && now - c.At < CalmEvery) return c.Rest != null;
            var pos = LiveVines(room);
            if (c.Start < 0) c.Start = now;
            else if (c.Last.Length == pos.Length)
            {
                float move = pos.Zip(c.Last, (a, b) => a.Length == b.Length ? a.Zip(b, (x, y) => (x - y).magnitude).Max() : float.MaxValue).Max() * CalmEvery / (now - c.At);
                c.Quiet = move < CalmMove ? c.Quiet + 1 : 0;
            }
            c.Last = pos; c.At = now;
            if (c.Quiet >= CalmSamples || now - c.Start >= CalmLimit) c.Rest = pos;
            return c.Rest != null;
        }

        // 沿藤每 5 像素取点：f 是按长度的比例
        private static IEnumerable<(float f, Vector2 at)> Along(Vector2[] pts)
        {
            float len = 0f; for (int i = 0; i < pts.Length - 1; i++) len += (pts[i + 1] - pts[i]).magnitude;
            int seg = 0; float segStart = 0f;
            for (float d = 0f; d <= len; d += 5f)
            {
                while (seg < pts.Length - 2 && segStart + (pts[seg + 1] - pts[seg]).magnitude < d) { segStart += (pts[seg + 1] - pts[seg]).magnitude; seg++; }
                float sl = pts.Length > 1 ? (pts[seg + 1] - pts[seg]).magnitude : 0f;
                yield return (len > 0f ? d / len : 0f, pts.Length > 1 ? Vector2.Lerp(pts[seg], pts[seg + 1], sl > 0f ? (d - segStart) / sl : 0f) : pts[0]);
            }
        }

        internal static Dictionary<IntVector2, ClimbableVinesSystem.VinePosition> VineTiles(Room room, Vector2[][] shape)
        {
            var set = new Dictionary<IntVector2, ClimbableVinesSystem.VinePosition>(Cmp); var near = new Dictionary<IntVector2, float>(Cmp);
            for (int i = 0; i < shape.Length; i++)
                foreach (var (f, at) in Along(shape[i]))
                {
                    IntVector2 t = room.GetTilePosition(at); float d = (at - room.MiddleOfTile(t)).sqrMagnitude;
                    if (!near.TryGetValue(t, out float old) || d < old) { near[t] = d; set[t] = new ClimbableVinesSystem.VinePosition(room.climbableVines.vines[i], f); }
                }
            return set;
        }

        internal static bool VineReach(Room room, NavGraph g, IntVector2 a, IntVector2 b)
        {
            IClimbableVine va = g.Vines[a].vine, vb = g.Vines[b].vine;
            if (va == vb) return true;
            var vines = room.climbableVines.vines; Vector2[] pa = g.VineShape[vines.IndexOf(va)], pb = g.VineShape[vines.IndexOf(vb)];
            foreach (var (_, at) in Along(pa))
            {
                IntVector2 t = room.GetTilePosition(at);
                if (t != a && t != b) continue;
                for (int j = 0; j < pb.Length - 1; j++)
                    if (Vector2.Distance(at, Custom.ClosestPointOnLineSegment(pb[j], pb[j + 1], at)) < vb.Rad(j) + g.Kit.Rad0) return true;
            }
            return false;
        }

        // 头从上拍挪到本拍途中抓到的藤格
        internal static IntVector2? VineAt(NavGraph g, Vector2 last, Vector2 now)
        {
            if (!g.NearVine(last) && !g.NearVine(now)) return null;
            float dx = now.x - last.x, dy = now.y - last.y;
            int n = Custom.IntClamp((int)(Mathf.Sqrt(dx * dx + dy * dy) / 5f), 1, 10);
            for (int m = 0; m < n; m++)
            {
                float f = n > 1 ? m / (float)(n - 1) : 0f, px = last.x + dx * f, py = last.y + dy * f;
                int tx = (int)Math.Floor(px / 20f), ty = (int)Math.Floor(py / 20f);
                var segs = (uint)tx < (uint)g.W && (uint)ty < (uint)g.H ? g.VineSeg[tx * g.H + ty] : null;
                if (segs == null) continue;
                float best = float.MaxValue, bx = 0f, by = 0f;
                foreach (VSeg s in segs)
                {
                    float ex = s.Bx - s.Ax, ey = s.By - s.Ay, l2 = ex * ex + ey * ey, u = l2 > 0f ? Mathf.Clamp01(((px - s.Ax) * ex + (py - s.Ay) * ey) / l2) : 0f;
                    float cx = s.Ax + ex * u - px, cy = s.Ay + ey * u - py, d2 = cx * cx + cy * cy, r = s.Ra + (s.Rb - s.Ra) * u + g.Kit.Rad0;
                    if (d2 < r * r && d2 < best) { best = d2; bx = px + cx; by = py + cy; }
                }
                if (best < float.MaxValue) { var t = new IntVector2((int)Math.Floor(bx / 20f), (int)Math.Floor(by / 20f)); return g.Vines.ContainsKey(t) ? t : (IntVector2?)null; }
            }
            return null;
        }

        internal static Room.Tile.TerrainType Ter(Room room, int x, int y) => room.IsPositionInsideBoundries(new IntVector2(x, y)) ? room.GetTile(x, y).Terrain : Room.Tile.TerrainType.Solid;
        internal static bool Wall(Room room, int x, int y) { var t = Ter(room, x, y); return t == Room.Tile.TerrainType.Solid || t == Room.Tile.TerrainType.ShortcutEntrance; }
        internal static bool Low(Room room, IntVector2 t) => Wall(room, t.x, t.y + 1);
        // 格子四组对边（上下、左右、两条对角）里两格都实心的组数；平台、斜坡不算
        internal static int Pinch(Room room, int x, int y)
        {
            bool So(int a, int b) => Ter(room, a, b) == Room.Tile.TerrainType.Solid;
            return (So(x, y + 1) && So(x, y - 1) ? 1 : 0) + (So(x - 1, y) && So(x + 1, y) ? 1 : 0) + (So(x - 1, y + 1) && So(x + 1, y - 1) ? 1 : 0) + (So(x + 1, y + 1) && So(x - 1, y - 1) ? 1 : 0);
        }

        // 用不含波浪的水位，图不随浪变
        internal static bool Sub(Room room, int x, int y) => room.waterInverted ? room.PointSubmerged(room.MiddleOfTile(x, y)) : room.water && room.MiddleOfTile(x, y).y < (room.waterObject != null ? room.waterObject.fWaterLevel : room.floatWaterLevel);
        internal static bool IsNode(Room room, NavGraph g, int x, int y, int st)
        {
            if (Wall(room, x, y)) return false;
            var below = y > 0 ? Ter(room, x, y - 1) : Room.Tile.TerrainType.Air;
            bool ground = below == Room.Tile.TerrainType.Solid || below == Room.Tile.TerrainType.Floor;
            switch (st)
            {
                case G: return ground && below != Room.Tile.TerrainType.Slope && !Sub(room, x, y);
                case P: return room.GetTile(x, y).verticalBeam && room.GetTile(x, y + 1).verticalBeam && Ter(room, x, y) != Room.Tile.TerrainType.Slope && !Wall(room, x, y + 1) && Ter(room, x, y + 1) != Room.Tile.TerrainType.Slope;
                case K: return !ground && (Wall(room, x - 1, y) && Wall(room, x + 1, y) || Wall(room, x - 1, y - 1) && Wall(room, x + 1, y - 1) && Wall(room, x - 1, y + 1) && Wall(room, x + 1, y + 1));
                case V: return g.Vines.ContainsKey(new IntVector2(x, y));
                case H: return room.GetTile(x, y).horizontalBeam && !Wall(room, x, y - 1);
                case B: return !ground && !Wall(room, x, y + 1) && (room.GetTile(x, y).horizontalBeam || !room.GetTile(x, y).verticalBeam && room.GetTile(x, y - 1).verticalBeam && Ter(room, x, y - 1) != Room.Tile.TerrainType.Slope);
                case Q: return !Wall(room, x, y - 1) && !Wall(room, x, y - 2) && !(room.water && y - 1 <= room.defaultWaterLevel) && (Wall(room, x - 1, y) && Wall(room, x - 1, y + 1)) != (Wall(room, x + 1, y) && Wall(room, x + 1, y + 1));
                default: return Sub(room, x, y);
            }
        }

        internal static IntVector2? Here(Player p, Room room, NavGraph g)
        {
            var bm = p.bodyMode;
            int st = bm == Player.BodyModeIndex.ClimbingOnBeam ? P : bm == Player.BodyModeIndex.CorridorClimb ? K : bm == Player.BodyModeIndex.WallClimb ? (p.bodyChunks[1].contactPoint.y < 0 ? G : Q) : bm == Player.BodyModeIndex.Swimming ? W
                : bm == Player.BodyModeIndex.Default || bm == Player.BodyModeIndex.Stunned || bm == Player.BodyModeIndex.Dead ? -1 : G;
            var an = p.animation;
            if (an == Player.AnimationIndex.VineGrab) st = V;
            else if (an == Player.AnimationIndex.LedgeGrab) st = Q;
            else if (an == Player.AnimationIndex.HangFromBeam) st = H;
            else if (an == Player.AnimationIndex.StandOnBeam || an == Player.AnimationIndex.BeamTip) st = B;
            else if (an == Player.AnimationIndex.HangUnderVerticalBeam)
            {
                IntVector2 pole = N(room.GetTilePosition(p.bodyChunks[0].pos) + new IntVector2(0, 1), P);
                return g.Out.ContainsKey(pole) ? pole : (IntVector2?)null;
            }
            else if (an == Player.AnimationIndex.GetUpOnBeam || an == Player.AnimationIndex.GetUpToBeamTip) st = -1;
            if (st < 0 && p.bodyChunks[1].contactPoint.y < 0) st = G;
            if (st < 0) return null;
            if (st == V && p.vinePos != null)
            {
                IntVector2? vt = null; float vd = float.MaxValue;
                foreach (var kv in g.Vines)
                    if (kv.Value.vine == p.vinePos.vine && Math.Abs(kv.Value.floatPos - p.vinePos.floatPos) < vd && g.Out.ContainsKey(N(kv.Key, V))) { vd = Math.Abs(kv.Value.floatPos - p.vinePos.floatPos); vt = kv.Key; }
                if (vt is IntVector2 v0) return N(v0, V);
            }
            IntVector2 f = room.GetTilePosition(p.bodyChunks[1].pos), h = room.GetTilePosition(p.bodyChunks[0].pos);
            if (st == K && !g.Out.ContainsKey(N(f, K)) && g.Out.ContainsKey(N(f, G))) return N(f, G);
            // 脚中心悬在台阶或平台角外时，认碰撞体压着的旁边一格
            if (st == G && p.bodyChunks[1].contactPoint.y < 0 && !g.Out.ContainsKey(N(f, G)))
            {
                float off = p.bodyChunks[1].pos.x - room.MiddleOfTile(f).x; IntVector2 nb = f + new IntVector2(Math.Sign(off), 0);
                if (10f - Mathf.Abs(off) < p.bodyChunks[1].rad && g.Out.ContainsKey(N(nb, G))) return N(nb, G);
            }
            // 贴墙时头中心可在墙下一格，所以也试头顶那格
            IntVector2 hu = room.GetTilePosition(p.bodyChunks[0].pos + new Vector2(0f, p.bodyChunks[0].rad - 1f));
            foreach (int s2 in st == G ? new[] { G, K, W, V } : new[] { st, G, K, P, W, V })
                foreach (IntVector2 c0 in st == Q ? new[] { h, hu, f } : st == V || st == H ? new[] { h, f } : st == K ? new[] { f, h } : new[] { f, h, f - new IntVector2(0, 1) })
                {
                    IntVector2 c = room.GetTile(c0).Terrain == Room.Tile.TerrainType.ShortcutEntrance ? c0 + room.ShorcutEntranceHoleDirection(c0) : c0;
                    if (g.Out.ContainsKey(N(c, s2))) return N(c, s2);
                }
            return null;
        }

        internal static NavGraph Build(Room room, Kit k, Grass grass = null)
        {
            var shape = VineShape(room); var g = new NavGraph { Kit = k, Room = room, VineShape = shape, Vines = VineTiles(room, shape) };
            GrassField(room, g, grass ?? GrassOf(room));
            var nodes = new HashSet<IntVector2>(Cmp); var jumpFrom = new List<IntVector2>();
            float headTop = k.Tmpls.Where(m => m.Kind == "站" && m.Hold == 20).Select(m => m.Lift + m.Head.Max(v => v.y) - 9f).DefaultIfEmpty(0f).Max();
            for (int x = 0; x < room.TileWidth; x++)
                for (int y = 0; y < room.TileHeight; y++)
                    for (int st = 0; st < States; st++) if (IsNode(room, g, x, y, st)) nodes.Add(N(x, y, st));
            bool Has(int x, int y, int st) => nodes.Contains(N(x, y, st));
            g.Nodes = nodes; g.W = room.TileWidth; g.H = room.TileHeight; g.Walls = new bool[g.W * g.H]; g.Fl = new ushort[g.W * g.H];
            for (int x = 0; x < room.TileWidth; x++)
                for (int y = 0; y < room.TileHeight; y++)
                {
                    g.Walls[x * g.H + y] = Wall(room, x, y);
                    bool vb = room.GetTile(x, y).verticalBeam;
                    g.Fl[x * g.H + y] = (ushort)((Has(x, y, G) ? 1 : 0) | (Has(x, y, P) || Has(x, y, H) || vb && Has(x, y - 1, P) ? 2 : 0) | (Has(x, y + 1, P) && !vb ? 4 : 0) | (vb ? 8 : 0)
                        | (Has(x, y, G) && Wall(room, x, y + 1) ? 16 : 0) | (Has(x, y, K) && Wall(room, x - 1, y) && Wall(room, x + 1, y) ? 32 : 0) | (Has(x, y, W) && !Has(x, y + 1, W) ? 64 : 0) | (Sub(room, x, y) ? 128 : 0) | (Has(x, y, Q) ? 256 : 0)
                        | (Ter(room, x, y) == Room.Tile.TerrainType.Slope ? SlopeT : 0) | SlopeCode(room, x, y) << 10 | (Ter(room, x, y) == Room.Tile.TerrainType.Floor ? Plat : 0));
                }
            g.VineSeg = new List<VSeg>[g.W * g.H];
            for (int i = 0; i < shape.Length; i++)
                for (int j = 0; j < shape[i].Length - 1; j++)
                {
                    Vector2 a = shape[i][j], b = shape[i][j + 1]; var seg = new VSeg { Ax = a.x, Ay = a.y, Bx = b.x, By = b.y, Ra = room.climbableVines.vines[i].Rad(j), Rb = room.climbableVines.vines[i].Rad(j + 1) };
                    float r = Mathf.Max(seg.Ra, seg.Rb) + k.Rad0; Vector2 lo = Vector2.Min(a, b), hi = Vector2.Max(a, b);
                    for (int x = Math.Max(0, Mathf.FloorToInt((lo.x - r - 20f) / 20f)); x <= Math.Min(g.W - 1, Mathf.FloorToInt((hi.x + r + 20f) / 20f)); x++)
                        for (int y = Math.Max(0, Mathf.FloorToInt((lo.y - r - 20f) / 20f)); y <= Math.Min(g.H - 1, Mathf.FloorToInt((hi.y + r + 20f) / 20f)); y++)
                        {
                            g.Fl[x * g.H + y] |= VineNear;
                            if (x * 20f <= hi.x + r && x * 20f + 20f >= lo.x - r && y * 20f <= hi.y + r && y * 20f + 20f >= lo.y - r) (g.VineSeg[x * g.H + y] ?? (g.VineSeg[x * g.H + y] = new List<VSeg>())).Add(seg);
                        }
                }
            void Link(IntVector2 a, IntVector2 b, int ticks, string kind, bool c = false)
            {
                if (Under(g, a) || Under(g, b)) ticks = Math.Max(ticks, SwimTicks * Math.Max(Math.Abs(T(a).x - T(b).x), Math.Abs(T(a).y - T(b).y)));
                g.Add(new Edge { From = a, To = b, Ticks = ticks, Kind = kind, Catch = c, X = LineExp(room, g, a, b, ticks) + (kind == "掉" && !c ? LineExp(room, g, b, b, Land) : new Exp()) });
            }
            void Fall(IntVector2 a, int x, int y, int side = 0)
            {
                for (int yy = y; yy >= 0 && !Wall(room, x, yy); yy--)
                {
                    if (side != 0)
                    {
                        if (Wall(room, x + side, yy)) { if (Has(x, yy, G) || Has(x, yy, W)) return; continue; }
                        int s1 = Has(x + side, yy, K) ? K : Has(x + side, yy, G) ? G : -1;
                        if (s1 >= 0 && Wall(room, x + side, yy - 1)) Link(a, N(x + side, yy, s1), 4 + (int)Mathf.Sqrt(2f * Math.Max(1, a.y - yy) * 20f / 0.9f), "掉");
                        return;
                    }
                    IntVector2? vt = VineAt(g, room.MiddleOfTile(x, yy) + new Vector2(0f, 10f), room.MiddleOfTile(x, yy) - new Vector2(0f, 10f));
                    int st = Has(x, yy, P) ? P : vt != null ? V : Has(x, yy, H) && a.y - yy <= MaxBeamFall ? H : Has(x, yy, W) ? W : Has(x, yy, K) ? K : Has(x, yy, G) ? G : -1;
                    if (st < 0) continue;
                    int dy = a.y - yy;
                    if ((st == G || st == K) && Mathf.Sqrt(2f * 0.9f * (a.y * 20f + RestFoot(k.Cls, S(a)) - yy * 20f - RestFoot(k.Cls, st))) > k.Stun) return;
                    Link(a, st == V ? N(vt.Value, V) : N(x, yy, st), 4 + (int)Mathf.Sqrt(2f * Math.Max(1, dy) * 20f / 0.9f), "掉", st == P || st == V || st == H);
                    return;
                }
            }
            foreach (IntVector2 n in nodes)
            {
                int x = n.x >> 3, y = n.y, st = S(n);
                switch (st)
                {
                    case G:
                    case B:
                        bool walks = st == G || room.GetTile(x, y).horizontalBeam;
                        foreach (int d in walks ? new[] { -1, 1 } : new int[0])
                        {
                            int to = st == B && Has(x + d, y, B) ? B : Has(x + d, y, G) ? G : -1;
                            if (to >= 0) Link(n, N(x + d, y, to), st == B ? 10 : Low(room, T(n)) || Low(room, new IntVector2(x + d, y)) ? k.CrawlT : k.WalkT, "走");
                            foreach (int dy in new[] { -1, 1 })
                                if (Has(x + d, y + dy, G) && (Ter(room, x, y) == Room.Tile.TerrainType.Slope || Ter(room, x + d, y + dy) == Room.Tile.TerrainType.Slope)) Link(n, N(x + d, y + dy, G), k.WalkT + 1, "走");
                            if (Has(x + d, y, K)) Link(n, N(x + d, y, K), k.CrawlT, "钻");
                            if (Has(x + d, y, W)) Link(n, N(x + d, y, W), 8, "游");
                            if (to < 0 && !Wall(room, x + d, y) && !Has(x + d, y, K)) Fall(n, x + d, y);
                            // 钻窄道不受重力，可悬在洞上爬过去
                            for (int w = 1; st == G && w <= 3 && !Wall(room, x + d * w, y) && !Has(x + d * w, y, G) && !Has(x + d * w, y, K); w++)
                            {
                                if (!Has(x + d * (w + 1), y, G)) continue;
                                if (Enumerable.Range(0, w + 1).All(i => Pinch(room, x + d * i, y) + Pinch(room, x + d * (i + 1), y) > 1)) Link(n, N(x + d * (w + 1), y, G), (w + 1) * k.CrawlT, "走");
                                break;
                            }
                        }
                        for (int h = 1; h <= 3 && !Wall(room, x, y + h); h++)
                        {
                            foreach (int d in new[] { -1, 1 })
                                // 地上朝一格台阶走会自己翻上去，不跳不累
                                if (Has(x + d, y + h, G) && Enumerable.Range(0, h).All(q => Wall(room, x + d, y + q)) && headTop > 20f * h - 19f) Link(n, N(x + d, y + h, G), h == 1 && st == G ? k.WalkT + k.CrawlT : 8 + 4 * h + k.Tire, "上");
                            if (Has(x, y + h, G) && Ter(room, x, y + h - 1) == Room.Tile.TerrainType.Floor && headTop > 20f * h) Link(n, N(x, y + h, G), 8 + 4 * h + k.Tire, "上");
                        }
                        for (int h = 0; h <= 3 && !Wall(room, x, y + h); h++)
                        {
                            int s2 = Has(x, y + h, P) ? P : h > 0 && Has(x, y + h, H) ? H : -1, reach = s2 == P ? 2 : 1;
                            if (s2 < 0 || h > reach) continue;
                            Link(n, N(x, y + h, s2), 6, "抓杆", true);
                            break;
                        }
                        if (st == B && room.GetTile(x, y).horizontalBeam && !Wall(room, x, y + 1) && Has(x, y + 2, H)) Link(n, N(x, y + 2, H), 6, "抓杆", true);
                        if (VineAt(g, Rest(room, k.Cls, n).head, Rest(room, k.Cls, n).head) is IntVector2 gv) Link(n, N(gv, V), 6, "抓杆", true);
                        if (Has(x, y + 1, K)) Link(n, N(x, y + 1, K), k.CrawlT, "钻");
                        if (Ter(room, x, y - 1) == Room.Tile.TerrainType.Floor || st == B && walks) Fall(n, x, y - 1);
                        jumpFrom.Add(n);
                        break;
                    case P:
                        foreach (int dy in new[] { -1, 1 }) { if (Has(x, y + dy, P)) Link(n, N(x, y + dy, P), dy > 0 ? 14 : 6, "爬"); if (Has(x, y + dy, K)) Link(n, N(x, y + dy, K), k.CrawlT, "钻"); }
                        foreach (int d in new[] { -1, 1 })
                        {
                            if (Has(x + d, y, P)) Link(n, N(x + d, y, P), 8, "爬");
                            if (Has(x + d, y, G)) Link(n, N(x + d, y, G), 10, "下杆");
                        }
                        if (Has(x, y, G)) Link(n, N(x, y, G), 4, "下杆");
                        if (Has(x, y + 1, B) && !Has(x, y + 1, P)) Link(n, N(x, y + 1, B), 14, "爬");
                        if (!Has(x, y + 1, P) && room.GetTile(x, y + 1).verticalBeam && Has(x, y + 2, B)) Link(n, N(x, y + 2, B), 28, "爬");
                        if (Has(x, y + 1, H)) Link(n, N(x, y + 1, H), 6, "换梁");
                        else if (Has(x, y, B)) Link(n, N(x, y, B), 6, "换梁");
                        if (!Has(x, y - 1, P) && !Has(x, y, G) && !Wall(room, x, y - 1)) Fall(n, x, y - 1);
                        jumpFrom.Add(n);
                        break;
                    case K:
                        foreach (var d in new[] { new IntVector2(1, 0), new IntVector2(-1, 0), new IntVector2(0, 1), new IntVector2(0, -1) })
                            for (int s2 = 0; s2 < States; s2++) if (Has(x + d.x, y + d.y, s2)) Link(n, N(x + d.x, y + d.y, s2), k.CrawlT, "钻");
                        if (!Wall(room, x, y + 1) && !Has(x, y + 1, K)) foreach (int d in new[] { -1, 1 }) if (Has(x + d, y + 1, G)) Link(n, N(x + d, y + 1, G), k.CrawlT * 3 / 2, "钻");
                        if (!Wall(room, x, y - 1) && !Has(x, y - 1, K) && !Has(x, y - 1, G)) Fall(n, x, y - 1);
                        break;
                    default:
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = -1; dy <= 1; dy++)
                                for (int s2 = 0; s2 < States; s2++) if ((dx != 0 || dy != 0 || s2 != W) && Has(x + dx, y + dy, s2)) Link(n, N(x + dx, y + dy, s2), 8, "游");
                        if (st == W && !Has(x, y + 1, W)) jumpFrom.Add(n);
                        break;
                    case H:
                        foreach (int d in new[] { -1, 1 }) if (Has(x + d, y, H)) Link(n, N(x + d, y, H), 12, "走");
                        if (Has(x, y, B)) Link(n, N(x, y, B), 12, "翻梁");
                        if (Has(x, y - 1, P) || Has(x, y, P)) Link(n, N(x, Has(x, y - 1, P) ? y - 1 : y, P), 6, "抓杆");
                        if (VineAt(g, Rest(room, k.Cls, n).head, Rest(room, k.Cls, n).head) is IntVector2 hv) Link(n, N(hv, V), 6, "抓杆");
                        Fall(n, x, y - 1);
                        break;
                    case V:
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = -1; dy <= 1; dy++)
                                if ((dx != 0 || dy != 0) && Has(x + dx, y + dy, V) && VineReach(room, g, new IntVector2(x, y), new IntVector2(x + dx, y + dy))) Link(n, N(x + dx, y + dy, V), dy > 0 ? 14 : 8, "爬藤");
                        if (Has(x, y - 1, P) || Has(x, y, P)) Link(n, N(x, Has(x, y - 1, P) ? y - 1 : y, P), 6, "抓杆");
                        if (Has(x, y, H)) Link(n, N(x, y, H), 6, "抓杆");
                        if (!Has(x, y - 1, V) && !Wall(room, x, y - 1)) Fall(n, x, y - 1);
                        jumpFrom.Add(n);
                        break;
                    case Q:
                        Fall(n, x, y - 1);
                        Fall(n, x, y, Wall(room, x - 1, y) && Wall(room, x - 1, y + 1) ? -1 : 1);
                        jumpFrom.Add(n);
                        break;
                }
            }
            if (k.Table != null)
            {
                k.Table.Wait();
                var found = new List<Edge>[jumpFrom.Count];
                System.Threading.Tasks.Parallel.For(0, jumpFrom.Count, NavThreads.Options, i => found[i] = Jumps(room, g, jumpFrom[i]));
                foreach (var l in found) foreach (Edge e in l) g.Add(e);
            }
            int Enter(IntVector2 t) { foreach (int q in new[] { G, K, P, V, W }) if (Has(t.x, t.y, q)) return q; return -1; }
            var npc = room.shortcuts.Where(c => c.shortCutType == ShortcutData.Type.NPCTransportation).ToList();
            foreach (ShortcutData a0 in npc) foreach (ShortcutData b0 in npc)
            {
                if (a0.StartTile == b0.StartTile) continue;
                IntVector2 ta = a0.StartTile + room.ShorcutEntranceHoleDirection(a0.StartTile), tb = b0.StartTile + room.ShorcutEntranceHoleDirection(b0.StartTile);
                int sb = Enter(tb); if (sb < 0) continue;
                int len = (int)Vector2.Distance(a0.DestTile.ToVector2(), b0.DestTile.ToVector2()) + a0.length + b0.length;
                for (int sa = 0; sa < States; sa++) if (Has(ta.x, ta.y, sa))
                    g.Add(new Edge { From = N(ta, sa), To = N(tb, sb), Door = a0.StartTile, Hole = b0.StartTile, Ticks = 20 + len * 3, Pen = NpcPen, Kind = "NPC管", X = LineExp(room, g, N(ta, sa), N(ta, sa), 5) + LineExp(room, g, N(tb, sb), N(tb, sb), 5) });
            }
            foreach (ShortcutData sc in room.shortcuts)
            {
                if (sc.shortCutType != ShortcutData.Type.Normal) continue;
                IntVector2 h0 = room.ShorcutEntranceHoleDirection(sc.StartTile), h1 = room.ShorcutEntranceHoleDirection(sc.DestTile);
                IntVector2 ta = sc.StartTile + h0, tb = sc.DestTile + h1;
                int sb = Enter(tb); if (sb < 0) continue;
                IntVector2 b = N(tb, sb);
                for (int sa = 0; sa < States; sa++) if (Has(ta.x, ta.y, sa))
                    g.Add(new Edge { From = N(ta, sa), To = b, Door = sc.StartTile, Hole = h0, Ticks = 20 + sc.length * 2, Kind = "ShortCut", X = LineExp(room, g, N(ta, sa), N(ta, sa), 5) + LineExp(room, g, b, b, 5) });
            }
            g.Index();
            return g;
        }

        internal const float NpcPen = 60f;

        internal struct VSeg { internal float Ax, Ay, Bx, By, Ra, Rb; }
        internal sealed class Hop { internal int Type, K; internal IntVector2 To; internal float Pen, Aim; internal int NPath => K; }
        internal sealed class Col
        {
            internal float Aim; internal int Shaft, Div; internal IntVector2[] Path, Head; internal bool[] Fall; internal float[] Pen; internal Vector2[] HeadP;
            internal IntVector2[] Cell; internal int[] CK; internal byte[] Op;
            internal IntVector2[] SlCell, SlU; internal int[] SlK, SlUK; internal byte[] SlBits;
        }
        private const byte CUp = 0, CDown = 1, CPlat = 2, CRight = 3, CLeft = 4, CFoot = 8, SlOwn = 16, SlStart = 32, SlFoot = 64;
        private const int SlopeT = 512, Plat = 8192; private const ushort VineNear = 16384;
        private static int SlopeCode(Room room, int x, int y)
        {
            var s = room.IdentifySlope(x, y);
            return s == Room.SlopeDirection.UpLeft ? 1 : s == Room.SlopeDirection.UpRight ? 2 : s == Room.SlopeDirection.DownLeft ? 3 : s == Room.SlopeDirection.DownRight ? 4 : 0;
        }
        internal static (Dictionary<string, List<Col>[]>, List<(string, Tmpl)>) MakeAllHops(Kit kit, List<Tmpl> list)
        {
            var h = new Dictionary<string, List<Col>[]>();
            foreach (var fam in list.GroupBy(m => m.Fam))
            {
                Tmpl fw = fam.FirstOrDefault(m => m.Air == 1), mid = fam.FirstOrDefault(m => m.Air == 0), bk = fam.FirstOrDefault(m => m.Air == -1);
                if (fw == null || mid == null || bk == null || fw.Kind == "冲") continue;
                foreach (string tb in fw.Kind == "站" || fw.WalkOff ? new[] { "", "@梁", "@顶", "@坡" } : fw.Charge ? new[] { "", "@坡", "@墙", "@坡@墙" } : fw.Launches(G) ? new[] { "", "@坡" } : new[] { "" })
                    h[fam.Key + tb] = MakeHops(kit, fw, mid, bk, Foot(kit, mid, tb), sx: Sx(kit, mid, tb));
            }
            var f = list.GroupBy(m => m.Fam).Where(q => h.ContainsKey(q.Key)).Select(q => (q.Key, q.First())).OrderBy(q => q.Item2.Sw > 0 || q.Item2.WalkOff ? 1 : 0).ToList();
            return (h, f);
        }

        internal static (Tmpl t, List<Col>[] tab)? ChuteHops(Kit kit, int h)
        {
            lock (kit.Chutes) if (kit.Chutes.TryGetValue(h, out var r)) return r;
            Tmpl Of(int air) => kit.Tmpls.FirstOrDefault(m => m.Kind == "冲" && m.Sw == h && m.Air == air);
            Tmpl fw = Of(1), mid = Of(0), bk = Of(-1);
            (Tmpl, List<Col>[])? res = fw == null || mid == null || bk == null ? ((Tmpl, List<Col>[])?)null : (mid, MakeHops(kit, fw, mid, bk, mid.Lift, h));
            lock (kit.Chutes) return kit.Chutes[h] = res;
        }

        internal const float FootBeam = 15f, FootTip = 10f;

        internal static string Table(Room room, NavGraph g, IntVector2 n, Tmpl fw, int dir) => S(n) == B && fw.Kind != "倾" ? (room.GetTile(T(n)).horizontalBeam ? "@梁" : "@顶") : S(n) == G ? ((g.F(T(n).x, T(n).y) & SlopeT) != 0 ? "@坡" : "") + (fw.Charge && g.Wl(T(n).x - dir, T(n).y) && Sx(g.Kit, fw, "@墙") > 0f ? "@墙" : "") : "";
        internal static float Foot(Kit kit, Tmpl t, string table) => table == "@梁" ? FootBeam : table == "@顶" ? FootTip : table.StartsWith("@坡") ? 10f + 2f * kit.Rad1 : t.OnPole ? Mathf.Repeat(t.Lift, 20f) : t.Lift;
        internal static float Sx(Kit kit, Tmpl t, string table) => table.EndsWith("@墙") ? kit.Rad1 - 10f - t.Feet[0].x : 0f;
        internal static Vector2 Start(Room room, NavGraph g, Edge e) { string tb = Table(room, g, e.From, e.T, e.Dir); return new Vector2(room.MiddleOfTile(T(e.From)).x + (e.T.Feet[0].x + Sx(g.Kit, e.T, tb)) * e.Dir, T(e.From).y * 20f + Foot(g.Kit, e.T, tb)); }

        internal static List<Col>[] MakeHops(Kit kit, Tmpl fw, Tmpl mid, Tmpl bk, float foot, int shaft = 0, float sx = 0f)
        {
            float lift = fw.Kind == "水" ? foot - 12f : foot;
            int Row(float v) => Mathf.FloorToInt(v / 20f);
            IntVector2 Tile(Vector2 v) => new IntVector2(Row(v.x), Row(v.y));
            int len = Math.Min(fw.Feet.Count, Math.Min(mid.Feet.Count, bk.Feet.Count));
            float lo = Enumerable.Range(0, len).Min(k => bk.Feet[k].x), hi = Enumerable.Range(0, len).Max(k => fw.Feet[k].x);
            var res = new List<Col>[2];
            for (int di = 0; di < 2; di++)
            {
                int dir = di == 0 ? -1 : 1;
                var cols = res[di] = new List<Col>(); float[] lastXs = null;
                for (int c = (int)Math.Floor(lo / 20f) - 1; c <= (int)Math.Ceiling(hi / 20f) + 1; c++)
                {
                    float rel = c * 20f;
                    float X(int k) => Mathf.Clamp(rel, Mathf.Min(bk.Feet[k].x, fw.Feet[k].x), Mathf.Max(bk.Feet[k].x, fw.Feet[k].x));
                    float[] xs = Enumerable.Range(0, len).Select(X).ToArray();
                    if (lastXs != null && xs.SequenceEqual(lastXs)) continue;
                    int div = 0; while (lastXs != null && div < len && xs[div] == lastXs[div]) div++;
                    lastXs = xs;
                    Vector2 Feet(int k) => new Vector2((xs[k] + sx) * dir + 10f, mid.Feet[k].y + lift);
                    Vector2 Head(int k) => Feet(k) + (mid.Head[k] - mid.Feet[k]) * new Vector2(dir, 1f);
                    Vector2 HeadHit(int k) => Feet(k) + (mid.HeadHit[k] - mid.Feet[k]) * new Vector2(dir, 1f);
                    var path = new List<IntVector2>(); var head = new List<IntVector2> { Tile(Head(0)) }; var hp = new List<Vector2> { Head(0) }; var fall = new List<bool> { false }; var pen = new List<float> { 0f };
                    var cell = new List<IntVector2>(); var ck = new List<int>(); var op = new List<byte>(); var seen = new HashSet<long>();
                    var sc = new List<IntVector2>(); var sk = new List<int>(); var sb = new List<byte>(); var su = new List<IntVector2>(); var suk = new List<int>(); var sus = new HashSet<long>();
                    int t = 0;
                    void Put(int x, int y, byte o)
                    {
                        if (shaft > 0 && Math.Abs(x) == 1 && y >= 0 && y < shaft) return;
                        if (seen.Add(((long)(x + 4096) << 20) | ((long)(y + 4096) << 4) | o)) { cell.Add(new IntVector2(x, y)); ck.Add(t); op.Add(o); }
                    }
                    void Slope(Vector2 p, float r, byte ft)
                    {
                        IntVector2 q = Tile(p); int n0 = sc.Count, any = 0;
                        void Add(IntVector2 v, bool own)
                        {
                            float xo = p.x - v.x * 20f, yb = v.y * 20f;
                            int m = (p.y <= xo + yb + 2f * r ? 1 : 0) | (p.y <= 20f - xo + yb + 2f * r ? 2 : 0) | (p.y >= 20f - xo + yb - 2f * r ? 4 : 0) | (p.y >= xo + yb - 2f * r ? 8 : 0);
                            any |= m; sc.Add(v); sk.Add(t); sb.Add((byte)(m | (own ? SlOwn : 0) | (sc.Count - 1 == n0 ? SlStart : 0) | (ft != 0 ? SlFoot : 0)));
                        }
                        Add(q, true);
                        if (p.x - r <= q.x * 20f) Add(new IntVector2(q.x - 1, q.y), false);
                        if (p.x + r >= q.x * 20f + 20f) Add(new IntVector2(q.x + 1, q.y), false);
                        if (p.y - r < q.y * 20f) Add(new IntVector2(q.x, q.y - 1), false);
                        else if (p.y + r > q.y * 20f + 20f) Add(new IntVector2(q.x, q.y + 1), false);
                        if (any == 0) { sc.RemoveRange(n0, sc.Count - n0); sk.RemoveRange(n0, sk.Count - n0); sb.RemoveRange(n0, sb.Count - n0); }
                        for (int i = n0; i < sc.Count; i++) if (sus.Add(((long)(sc[i].x + 4096) << 20) | (long)(sc[i].y + 4096))) { su.Add(sc[i]); suk.Add(t); }
                    }
                    void Chunk(Vector2 a, Vector2 b, float r, byte ft, int lowRow)
                    {
                        int x0 = Row(b.x - r + 1f), x1 = Row(b.x + r - 1f), ay = Row(a.y), ax = Row(a.x);
                        if (b.y > a.y) { for (int i = Row(a.y + r); i <= Row(b.y + r + 0.01f); i++) if (i > ay) for (int j = x0; j <= x1; j++) Put(j, i, (byte)(CUp | ft)); }
                        else if (b.y < a.y) { for (int i = Row(a.y - r); i >= Row(b.y - r - 0.01f); i--) if (i < ay) for (int j = x0; j <= x1; j++) Put(j, i, (byte)((lowRow > i ? CPlat : CDown) | ft)); }
                        Slope(b, r, ft);
                        int y0 = Row(b.y - r + 1f), y1 = Row(b.y + r - 1f);
                        if (b.x > a.x) { for (int i = Row(a.x + r); i <= Row(b.x + r + 0.01f); i++) if (i > ax) for (int j = y0; j <= y1; j++) Put(i, j, (byte)(CRight | ft)); }
                        else if (b.x < a.x) { for (int i = Row(a.x - r); i >= Row(b.x - r - 0.01f); i--) if (i < ax) for (int j = y0; j <= y1; j++) Put(i, j, (byte)(CLeft | ft)); }
                    }
                    for (t = 1; t < len; t++)
                    {
                        if (mid.Feet[t].y < -40 * 20f || mid.Feet[t - 1].y - mid.Feet[t].y > kit.Stun) break;
                        Vector2 f0 = Feet(t - 1), f1 = Feet(t), h0 = Head(t - 1), h1 = Head(t);
                        int low = Math.Min(Row(f0.y), Row(h0.y));
                        Chunk(h0, HeadHit(t), kit.Rad0, 0, low); Chunk(f0, f1, kit.Rad1, CFoot, low);
                        float a0 = Mathf.Min(bk.Feet[t].x, fw.Feet[t].x), a1 = Mathf.Max(bk.Feet[t].x, fw.Feet[t].x), m = Mathf.Min(rel - a0, a1 - rel) / 20f;
                        path.Add(Tile(f1)); head.Add(Tile(h1)); hp.Add(h1); fall.Add(t >= 3 && f1.y < f0.y); pen.Add(m < 0.5f ? 40f : m < 1f ? 15f : 0f);
                    }
                    cols.Add(new Col { Aim = (rel + sx) * dir, Shaft = shaft, Div = div, Path = path.ToArray(), Head = head.ToArray(), HeadP = hp.ToArray(), Fall = fall.ToArray(), Pen = pen.ToArray(), Cell = cell.ToArray(), CK = ck.ToArray(), Op = op.ToArray(), SlCell = sc.ToArray(), SlK = sk.ToArray(), SlBits = sb.ToArray(), SlU = su.ToArray(), SlUK = suk.ToArray() });
                }
            }
            return res;
        }

        // 头从上拍到本拍途中抓到的杆、横杆：途经的行只认横杆，本拍那行还认杆顶和杆底
        internal static (IntVector2 cell, IntVector2 node)? PoleGrab(NavGraph g, IntVector2 prev, IntVector2 head, Func<IntVector2, bool> skip)
        {
            bool Has(int x, int y, int st) => g.Nodes.Contains(N(x, y, st));
            for (int y = Math.Max(head.y, prev.y); y >= Math.Min(head.y, prev.y); y--)
            {
                var c = new IntVector2(head.x, y);
                if (skip != null && skip(c)) continue;
                if (y != head.y) { if (Has(c.x, y, H)) return (c, N(c.x, y, Has(c.x, y, P) ? P : H)); continue; }
                int f = g.F(c.x, y);
                if ((f & 2) != 0) return Has(c.x, y, P) ? (c, N(c.x, y, P)) : Has(c.x, y, H) ? (c, N(c.x, y, H)) : Has(c.x, y - 1, P) ? (c, N(c.x, y - 1, P)) : ((IntVector2, IntVector2)?)null;
                if ((f & 4) != 0) return (c, N(c.x, y + 1, P));
            }
            return null;
        }

        internal static List<Edge> Jumps(Room room, NavGraph g, IntVector2 n)
        {
            var res = new List<Edge>();
            bool Hs(int x, int y, int st) => g.Nodes.Contains(N(x, y, st));
            IntVector2 L = S(n) == Q ? T(n) - new IntVector2(0, 1) : T(n);
            Vector2 org = new Vector2(L.x * 20f, L.y * 20f);
            float ox = room.MiddleOfTile(L).x;
            bool fromPole = S(n) == P || S(n) == V;
            bool NoUp(IntVector2 c) => fromPole && Math.Abs(c.x - L.x) <= 1 && ((g.F(L.x, c.y) | g.F(L.x, c.y - 1)) & 8) != 0;
            Func<IntVector2, bool> noUp = NoUp;
            Dictionary<IntVector2, int> have = null;
            var best = new Dictionary<IntVector2, (Hop h, Exp x, Col c)>(Cmp);
            var prep = new Exp?[4]; var prepDone = new bool[4]; var turn = new Exp[4];
            void Have(IntVector2 to, int ticks) { if (!have.TryGetValue(to, out int t) || ticks < t) have[to] = ticks; }
            var cands = new List<(Tmpl, string, List<Col>[])>();
            foreach (var (key, fw) in g.Kit.Fams)
            {
                if (!fw.Launches(S(n)) || fw.Kind == "水" && Hs(L.x, L.y + 1, W) || fw.Kind == "倾" && room.GetTile(L).horizontalBeam || fw.OnPole && !room.GetTile(L.x, L.y - Mathf.FloorToInt(fw.Lift / 20f)).verticalBeam) continue;
                cands.Add((fw, key, null));
            }
            if (S(n) == G && g.Wl(L.x - 1, L.y) && g.Wl(L.x + 1, L.y) && Hs(L.x, L.y + 1, K))
            {
                int h = 1; while (Hs(L.x, L.y + h, K) && g.Wl(L.x - 1, L.y + h) && g.Wl(L.x + 1, L.y + h)) h++;
                var ct = ChuteHops(g.Kit, h);
                if (ct != null) cands.Add((ct.Value.t, null, ct.Value.tab));
            }
            foreach (var (fw, key, chute) in cands)
            {
                bool extra = fw.Sw > 0 || fw.WalkOff;
                if (extra && have == null) { have = new Dictionary<IntVector2, int>(Cmp); if (g.Out.TryGetValue(n, out var ol)) foreach (Edge e in ol) Have(e.To, e.Ticks); foreach (Edge e in res) Have(e.To, e.Ticks); }
                int Cost(int k) => g.Kit.Tire + k + (fw.Run || fw.Flip ? RunUp * 5 : fw.Charge ? 30 : fw.WalkOff ? 6 : 4) + 10;
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    int back = fw.Flip ? dir : -dir;
                    if (S(n) == Q && g.Wl(L.x + dir, L.y + 1)) continue;
                    if (fw.WalkOff && (g.Wl(L.x + dir, L.y) || Hs(L.x + dir, L.y, G) || Hs(L.x + dir, L.y, B) || Hs(L.x + dir, L.y, K))) continue;
                    if (!CanLaunch(room, g, fw, L, dir)) continue;
                    if (fw.OnPole && !PoleSide(room, g, L, fw, dir)) continue;
                    int cls = fw.Run || fw.Flip ? 1 + (back > 0 ? 1 : 0) : fw.Charge ? 3 : 0;
                    if (!prepDone[cls])
                    {
                        prepDone[cls] = true;
                        bool run = cls == 1 || cls == 2;
                        List<IntVector2> rp = null;
                        bool stuck = run && (g.Wl(L.x, L.y + 1) || (rp = RunPath(room, g, L, back)) == null);
                        var e0 = run ? new Exp() : LineExp(room, g, n, n, fw.Charge ? 30 : fw.OnPole ? PoleSettle : 10);
                        for (int q = 1; run && q <= RunUp && !stuck; q++) e0 += LineExp(room, g, N(rp[q], G), N(rp[q - 1], G), 5);
                        if (!stuck) { prep[cls] = e0; if (run) turn[cls] = LineExp(room, g, N(rp[RunUp], G), N(rp[RunUp], G), FlipTurn); }
                    }
                    if (!(prep[cls] is Exp wait)) continue;
                    if (fw.Flip) wait += turn[cls];
                    best.Clear();
                    void Try(int type, IntVector2 rel, int k, Col col, IntVector2 node = default)
                    {
                        if (fw.WalkOff ? rel.y >= 0 : Math.Abs(rel.x) <= 2 && rel.y <= 0) return;
                        IntVector2 t = L + rel, to; int ft = g.F(t.x, t.y);
                        if (type == 1) to = node;
                        else if (type == 6) to = N(t, V);
                        else if (type == 4) to = N(t, (ft & 16) != 0 ? G : K);
                        else if (type == 5) { if ((ft & 256) == 0) return; to = N(t, Q); }
                        else if (type == 2) { if ((ft & 1) == 0 || !g.Wl(t.x, t.y - 1) || g.Wl(t.x, t.y + 1) && (ft & 16) == 0) return; to = N(t, G); }
                        else if ((ft & 64) != 0) to = N(t, W);
                        else if ((ft & 1) != 0 && !g.Wl(t.x, t.y + 1)) to = N(t, G);
                        else return;
                        if (extra && have.TryGetValue(to, out int had) && had <= Cost(k)) return;
                        var h = new Hop { Type = type, K = k, To = rel, Pen = col.Pen[k], Aim = col.Aim };
                        Exp x = wait + AirExp(room, g, L, h, col) + LineExp(room, g, N(t, G), N(t, G), Land);
                        if (!best.TryGetValue(to, out var b) || h.K + h.Pen + WormWeight * x.Danger < b.h.K + b.h.Pen + WormWeight * b.x.Danger) best[to] = (h, x, col);
                    }
                    int ended = -1, same = 0;
                    foreach (Col col in (chute ?? g.Kit.Hops[key + Table(room, g, n, fw, dir)])[dir > 0 ? 1 : 0])
                    {
                        same = Math.Min(same, col.Div);
                        if (ended >= 0 && ended < same) continue;
                        bool slopes = false, away = S(n) != Q, touched = false; int k = 1;
                        for (int ci = 0, si = 0, ui = 0; k < col.Head.Length; k++)
                        {
                            bool bad = false, land = false, side = false; IntVector2 lc = default, sw = default; int ss = 0; IntVector2? step = null;
                            // 蹬墙跳的头离开起跳那一列之前，碰起跳那面墙不算撞墙
                            away |= col.Head[k - 1].x * dir > 0;
                            for (; ci < col.CK.Length && col.CK[ci] == k; ci++)
                            {
                                IntVector2 c = L + col.Cell[ci]; int o = col.Op[ci] & 7; bool foot = (col.Op[ci] & CFoot) != 0;
                                if (!away && col.Cell[ci].x == -dir && o == (dir > 0 ? CLeft : CRight)) continue;
                                bool Solid(int x, int y) => g.Wl(x, y) || o == CPlat && (g.F(x, y) & Plat) != 0;
                                if (!Solid(c.x, c.y)) continue;
                                bool hit = o == CUp ? !g.Wl(c.x, c.y - 1) : o == CRight ? !g.Wl(c.x - 1, c.y) : o == CLeft ? !g.Wl(c.x + 1, c.y) : !Solid(c.x, c.y + 1);
                                if (!hit) continue;
                                if (foot && (o == CDown || o == CPlat)) { if (!land || col.Cell[ci].x == col.Path[k - 1].x) lc = col.Cell[ci] + new IntVector2(0, 1); land = true; }
                                else if (!foot && (o == CRight || o == CLeft)) { if (!side) { sw = col.Cell[ci]; ss = o == CRight ? 1 : -1; } side = true; }
                                // 脚撞侧墙：头那行也是墙就贴墙，头已高过台阶且前上方空就爬上去
                                else if (o == CRight || o == CLeft) { if (g.Wl(c.x, L.y + col.Head[k].y)) { if (!side) { sw = new IntVector2(col.Cell[ci].x, col.Head[k].y); ss = o == CRight ? 1 : -1; } side = true; } else if (col.Head[k].y > col.Cell[ci].y && !g.Wl(c.x, c.y + 1)) { if (step == null) step = col.Cell[ci] + new IntVector2(0, 1); } else bad = true; }
                                else bad = true;
                            }
                            for (; ui < col.SlUK.Length && col.SlUK[ui] <= k; ui++) if (!slopes) { IntVector2 c = L + col.SlU[ui]; slopes = (g.F(c.x, c.y) & SlopeT) != 0; }
                            for (bool decided = false; si < col.SlK.Length && col.SlK[si] == k; si++)
                            {
                                if (!slopes) continue;
                                byte sb = col.SlBits[si]; if ((sb & SlStart) != 0) decided = false;
                                if (decided) continue;
                                IntVector2 c = L + col.SlCell[si]; int f = g.F(c.x, c.y), d = (f >> 10) & 7;
                                if ((sb & SlOwn) != 0 ? (f & SlopeT) == 0 : d == 0) continue;
                                decided = true;
                                if (d == 0 || (sb & (1 << (d - 1))) == 0) continue;
                                if ((sb & SlFoot) != 0 && d <= 2) { land = true; lc = col.SlCell[si]; } else bad = true;
                            }
                            if (bad) break;
                            if (land) { Try(0, lc, k, col); break; }
                            if (step is IntVector2 up) { Try(2, up, k, col); break; }
                            if (side)
                            {
                                // 贴墙上滑，到最高点前逐帧判扒沿
                                int ax = sw.x - ss; bool grab = false;
                                for (int j = k; j < col.HeadP.Length; j++)
                                {
                                    float y = col.HeadP[j].y + WallLift(j - k);
                                    if (j > k && y <= col.HeadP[j - 1].y + WallLift(j - 1 - k)) break;
                                    int row = Mathf.FloorToInt(y / 20f); IntVector2 a = L + new IntVector2(ax, row);
                                    if (g.Wl(a.x, a.y)) break;
                                    if (y > row * 20f + 10f && g.Wl(a.x + ss, a.y) && !g.Wl(a.x - ss, a.y) && !g.Wl(a.x, a.y - 2) && !g.Wl(a.x + ss, a.y + 1))
                                    { Try(2, new IntVector2(ax + ss, row + 1), j, col); grab = true; break; }
                                }
                                if (!grab && k > 2) Try(5, new IntVector2(ax, col.Head[k].y), k, col);
                                break;
                            }
                            IntVector2 ht = col.Head[k], pv = col.Head[k - 1], at = L + ht;
                            // 先判藤再判杆，跳离藤 10 拍内不抓藤；只在第一次碰到杆、藤处出抓的边，之后接着算落地
                            bool grabbed = false;
                            if (!touched && k > (S(n) == V ? 10 : 2) && (g.NearVine(at.x, at.y) || g.NearVine(L.x + pv.x, L.y + pv.y)) && VineAt(g, org + col.HeadP[k - 1], org + col.HeadP[k]) is IntVector2 vt && !NoUp(vt)) { Try(6, vt - L, k, col); grabbed = true; }
                            if (!touched && !grabbed && k > 2 && (ht.y != pv.y || (g.F(at.x, at.y) & 6) != 0) && PoleGrab(g, L + pv, at, noUp) is var pg && pg != null) { Try(1, pg.Value.cell - L, k, col, pg.Value.node); grabbed = true; }
                            touched |= grabbed;
                            int fl = g.F(at.x, at.y);
                            if (k > 2 && (fl & 48) != 0 && ht != pv && !(ht.x == 0 && ht.y < col.Shaft))
                            {
                                IntVector2 d = ht - pv;
                                if ((fl & 16) != 0 && d.y == 0 || (fl & 32) != 0 && d.x == 0) { Try(4, ht, k, col); break; }
                            }
                            IntVector2 fp = L + col.Path[k - 1];
                            if (col.Fall[k] && (g.F(fp.x, fp.y) & 64) != 0) { Try(0, col.Path[k - 1], k, col); break; }
                        }
                        ended = k; same = int.MaxValue;
                    }
                    foreach (var kv in best)
                    {
                        Hop h = kv.Value.h;
                        res.Add(new Edge { From = n, To = kv.Key, Ticks = Cost(h.K), Catch = true, Aim = ox + h.Aim, Dir = dir, Pen = h.Pen, Kind = fw.Kind + "跳" + (h.Type == 1 || h.Type == 6 ? "抓杆" : h.Type == 2 ? "扒沿" : h.Type == 4 ? "钻" : h.Type == 5 ? "贴墙" : ""), T = fw, X = kv.Value.x, Cells = HopCells(g, n, kv.Key, L, kv.Value.c, h) });
                        if (have != null) Have(kv.Key, Cost(h.K));
                    }
                }
            }
            return res;
        }

        internal static bool CanLaunch(Room room, NavGraph g, Tmpl fw, IntVector2 L, int dir)
        {
            if (fw.Kind == "倾")
            {
                // 倾和掉下杆顶时，起跳前身体扫过的格要空
                int x1 = Mathf.FloorToInt((10f + Mathf.Max(fw.Feet[0].x, fw.Head[0].x)) / 20f), y0 = Mathf.FloorToInt(fw.Lift / 20f), y1 = Mathf.FloorToInt((fw.Lift + fw.Head[0].y - fw.Feet[0].y) / 20f) + 1;
                for (int i = 1; i <= x1; i++) for (int j = y0; j <= y1; j++) if (g.Wl(L.x + i * dir, L.y + j)) return false;
                return true;
            }
            if (fw.Flip)
            {
                // 翻跳起跳时已冲出起点格几像素：脚、头连半径不能压进墙
                string tb = Table(room, g, N(L, G), fw, dir); float px = Sx(g.Kit, fw, tb), fy = Foot(g.Kit, fw, tb);
                foreach (var (x, y, r) in new[] { (fw.Feet[0].x, fy, g.Kit.Rad1), (fw.Head[0].x, fy + fw.Head[0].y - fw.Feet[0].y, g.Kit.Rad0) })
                {
                    float cx = 10f + (x + px) * dir; int row = L.y + Mathf.FloorToInt(y / 20f);
                    for (int tx = Mathf.FloorToInt((cx - r + 0.5f) / 20f); tx <= Mathf.FloorToInt((cx + r - 0.5f) / 20f); tx++) if (g.Wl(L.x + tx, row)) return false;
                }
            }
            if (fw.Kind != "站" && !fw.Charge) return true;
            if (g.Wl(L.x, L.y + 1)) return false;
            if (!fw.Charge) return true;
            if (!g.Nodes.Contains(N(L.x - 1, L.y, G)) && !g.Nodes.Contains(N(L.x + 1, L.y, G))) return false;   // 一格宽放不下趴着蓄力的身体
            if (g.Wl(L.x + dir, L.y)) return false;
            float sx = Sx(g.Kit, fw, Table(room, g, N(L, G), fw, dir));
            int pairs = 0;
            foreach (float x in new[] { fw.Feet[0].x + sx, fw.Head[0].x + sx })
            {
                var c = new IntVector2(L.x + Mathf.FloorToInt((10f + x) / 20f) * dir, L.y);
                if (g.Wl(c.x, c.y) || g.Wl(c.x - 1, c.y) && g.Wl(c.x + 1, c.y)) return false;
                foreach (IntVector2 d in new[] { new IntVector2(0, 1), new IntVector2(1, 1), new IntVector2(1, -1) })
                    if (g.Wl(c.x + d.x, c.y + d.y) && g.Wl(c.x - d.x, c.y - d.y)) pairs++;
            }
            return pairs <= 1;
        }

        // 杆跳坐哪侧起跳：优先"杆"（坐在起跳一侧直接跳），那侧贴墙坐不过去、或按方向会被横杆/相邻竖杆转走时，改用"背杆"（坐在另一侧）
        internal static bool PoleSide(Room room, NavGraph g, IntVector2 L, Tmpl fw, int dir)
        {
            float feet = L.y * 20f + Foot(g.Kit, fw, ""), head = feet + fw.Head[0].y - fw.Feet[0].y;
            int fy = Mathf.FloorToInt(feet / 20f), hy = Mathf.FloorToInt(head / 20f);
            bool Sits(int side) { for (int y = Mathf.FloorToInt((feet - g.Kit.Rad1) / 20f); y <= Mathf.FloorToInt((head + g.Kit.Rad0) / 20f); y++) if (g.Wl(L.x + side, y)) return false; return true; }
            bool front = Sits(dir) && !room.GetTile(L.x, hy).horizontalBeam && !room.GetTile(L.x, fy).horizontalBeam && !room.GetTile(L.x + dir, hy).verticalBeam;
            return fw.Kind == "杆" ? front : !front && Sits(-dir);
        }

        internal static List<IntVector2> RunPath(Room room, NavGraph g, IntVector2 L, int back)
        {
            var path = new List<IntVector2> { L }; IntVector2 c = L;
            for (int k = 1; k <= RunUp; k++)
            {
                bool found = false;
                for (int i = 0; i < 3 && !found; i++)
                {
                    var t = new IntVector2(c.x + back, c.y + (i == 0 ? 0 : i == 1 ? 1 : -1));
                    if (!IsNode(room, g, t.x, t.y, G) || Low(room, t)) continue;
                    if (t.y != c.y && Ter(room, c.x, c.y) != Room.Tile.TerrainType.Slope && Ter(room, t.x, t.y) != Room.Tile.TerrainType.Slope) continue;
                    path.Add(c = t); found = true;
                }
                if (!found) return null;
            }
            return path;
        }

        internal static string TmplDir => System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(CatNav).Assembly.Location), ".."), "navtmpl");

        internal static string Nm(IntVector2 n) => $"{"GPKWRHBQ"[S(n)]}{n.x >> 3},{n.y}";
        internal static string Nm(Tmpl m) => $"{m.Kind}跳h{m.Hold}a{m.Air}{(m.Sw > 0 ? "s" + m.Sw : "")}";

        internal static string KitName(Player p) => p.isSlugpup ? "Slugpup" : p.SlugCatClass == MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Gourmand ? "Gourmand" : "White";

        internal static Kit KitOf(Player p)
        {
            Kit k = KitOf(KitName(p));
            lock (k) if (!k.Measured) { Body(k, p); k.Measured = true; }
            return k;
        }

        internal static bool DoorShut(Room room) => room.shelterDoor is ShelterDoor d && !d.isAncient && room.GetTile(d.closeTiles[0]).Terrain == Room.Tile.TerrainType.Solid;

        internal sealed class Grass { internal WormGrass.Worm[] worms; internal WormGrass.WormGrassPatch[] patches; }
        internal static Grass GrassOf(Room room) => room.updateList.OfType<WormGrass>().FirstOrDefault() is WormGrass wg ? new Grass { worms = wg.worms.ToArray(), patches = wg.patches.ToArray() } : null;

        private static void Reaches(NavGraph g, WormGrass.Worm[] worms)
        {
            var l = new List<int>[g.CW * g.CH];
            for (int i = 0; i < worms.Length; i++)
            {
                WormGrass.Worm w = worms[i];
                if (w.cosmeticOnly) continue;
                float r = w.length + 10f;
                int x0 = Math.Max(0, (int)((w.basePos.x - r) / Cell)), x1 = Math.Min(g.CW - 1, (int)((w.basePos.x + r) / Cell));
                int y0 = Math.Max(0, (int)((w.basePos.y - r) / Cell)), y1 = Math.Min(g.CH - 1, (int)((w.basePos.y + r) / Cell));
                for (int x = x0; x <= x1; x++)
                    for (int y = y0; y <= y1; y++)
                        if ((new Vector2((x + 0.5f) * Cell, (y + 0.5f) * Cell) - w.basePos).sqrMagnitude <= r * r) (l[x * g.CH + y] ?? (l[x * g.CH + y] = new List<int>())).Add(i);
            }
            g.Reach = l.Select(x => x?.ToArray()).ToArray();
        }

        internal static int GrassAt(NavGraph g, Vector2 head, Vector2 foot)
        {
            int[] a = g?.ReachAt(head), b = g?.ReachAt(foot);
            if (a == null) return b?.Length ?? 0;
            if (b == null || a == b) return a.Length;
            return a.Union(b).Count();
        }

        private static int[] HopCells(NavGraph g, IntVector2 from, IntVector2 to, IntVector2 L, Col col, Hop h)
        {
            var s = new HashSet<int> { T(from).x * g.H + T(from).y, T(to).x * g.H + T(to).y };
            for (int i = 0; i < h.NPath && i < col.Path.Length; i++) { IntVector2 c = L + col.Path[i]; if ((uint)c.x < (uint)g.W && (uint)c.y < (uint)g.H) s.Add(c.x * g.H + c.y); }
            return s.ToArray();
        }

        internal static bool HeadNamed(int st) => st == H || st == V || st == Q;

        private static readonly Dictionary<(string cls, int st), (Vector2 head, Vector2 foot)> RestOff = new Dictionary<(string, int), (Vector2, Vector2)>();
        static CatNav()
        {
            foreach (string c in new[] { "White", "Gourmand", "Slugpup" })
            {
                RestOff[(c, G)] = (new Vector2(0f, 15f), new Vector2(0f, -2f));
                RestOff[(c, B)] = (new Vector2(0f, 22f), new Vector2(0f, 5f));
                RestOff[(c, P)] = (new Vector2(0f, 17f), new Vector2(0f, 0f));
                RestOff[(c, H)] = (new Vector2(0f, 0f), new Vector2(0f, -17f));
            }
        }
        internal static float RestFoot(string cls, int st) => 10f + (RestOff.TryGetValue((cls, st), out var o) ? o.foot.y : 0f);
        internal static (Vector2 head, Vector2 foot) Rest(Room room, string cls, IntVector2 n)
        {
            Vector2 mid = room.MiddleOfTile(T(n));
            return RestOff.TryGetValue((cls, S(n)), out var o) ? (mid + o.head, mid + o.foot) : (mid, mid);
        }

        internal sealed partial class NavGraph
        {
            internal Room Room;
            internal Dictionary<IntVector2, IntVector2[]> ByTile;
            internal int[][] Reach;
            internal int[] ReachAt(Vector2 p) { if (Reach == null) return null; int x = (int)(p.x / Cell), y = (int)(p.y / Cell); return (uint)x < (uint)CW && (uint)y < (uint)CH ? Reach[x * CH + y] : null; }
            internal HashSet<IntVector2> Fronts;
            internal float? Cross;
            internal Dictionary<(IntVector2 from, IntVector2 to), float> Pass;
            internal Dictionary<IntVector2, (IntVector2 at, int ticks, int stun, bool dies)> Falls;

            private void Lookups(List<Edge> all)
            {
                ByTile = Out.Keys.GroupBy(T, Cmp).ToDictionary(x => x.Key, x => x.ToArray(), Cmp);
                Fronts = new HashSet<IntVector2>(Room.shortcuts.Select(c => c.StartTile + Room.ShorcutEntranceHoleDirection(c.StartTile)), Cmp);
                foreach (Edge e in all)
                {
                    if (e.Cells != null) continue;
                    IntVector2 a = T(e.From), b = T(e.To);
                    if (e.Kind == "ShortCut" || e.Kind == "NPC管") { e.Cells = a == b ? new[] { a.x * H + a.y } : new[] { a.x * H + a.y, b.x * H + b.y }; continue; }
                    int k = Math.Max(Math.Abs(b.x - a.x), Math.Abs(b.y - a.y));
                    e.Cells = new int[k + 1];
                    for (int i = 0; i <= k; i++) e.Cells[i] = (a.x + (k == 0 ? 0 : (b.x - a.x) * i / k)) * H + a.y + (k == 0 ? 0 : (b.y - a.y) * i / k);
                }
                Segments(all);
            }

            internal HashSet<IntVector2> Around(IntVector2 at, float r)
            {
                var s = new HashSet<IntVector2>(Cmp); int k = (int)r;
                for (int dx = -k; dx <= k; dx++)
                    for (int dy = -k; dy <= k; dy++)
                        if (dx * dx + dy * dy <= r * r && ByTile.TryGetValue(new IntVector2(at.x + dx, at.y + dy), out var l)) s.UnionWith(l);
                return s;
            }

            internal HashSet<IntVector2> Mouth(IntVector2 door) => Around(door + Room.ShorcutEntranceHoleDirection(door), 1f);

            internal IntVector2? Near(IntVector2? key)
            {
                if (!(key is IntVector2 n)) return null;
                if (Out.ContainsKey(n)) return n;
                IntVector2 t = T(n);
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (Out.ContainsKey(N(t.x + dx, t.y + dy, S(n)))) return N(t.x + dx, t.y + dy, S(n));
                for (int st = 0; st < States; st++) if (Out.ContainsKey(N(t, st))) return N(t, st);
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int st = 0; st < States; st++) if (Out.ContainsKey(N(t.x + dx, t.y + dy, st))) return N(t.x + dx, t.y + dy, st);
                return null;
            }

            internal (Vector2 head, Vector2 foot) Rest(IntVector2 n) => CatNav.Rest(Room, Kit.Cls, n);

            internal bool Narrow(IntVector2 t) => (F(t.x, t.y) & 48) != 0 || Nodes.Contains(N(t, CatNav.W)) && (Wl(t.x - 1, t.y) && Wl(t.x + 1, t.y) || Wl(t.x, t.y - 1) && Wl(t.x, t.y + 1));

            internal bool Clean(IntVector2 n) => Id.TryGetValue(n, out int v) && Stands().Clean[v];
            internal bool Stops(IntVector2 n) => Id.TryGetValue(n, out int v) && Stands().Stops[v];
            internal bool Escapes(IntVector2 n) => Escape == null || Id.TryGetValue(n, out int v) && Escape[v];
            // 困在走不到出口处时，用不看出口的可停点
            internal bool Trapped(IntVector2? at) => at is IntVector2 n && !Escapes(n);
            internal bool Stops(IntVector2 n, bool trapped) => Id.TryGetValue(n, out int v) && (trapped ? Stands().Any : Stands().Stops)[v];
            internal HashSet<IntVector2> StopsFor(bool trapped) => trapped ? Stands().AllAny : Stands().All;

            // 走得到本房某个出口的节点；没有一处走得到出口时为 null，不限
            internal bool[] Escape;
            internal void FindEscapes(List<IntVector2> exits)
            {
                var seen = new bool[Pos.Length]; var queue = new Queue<int>();
                foreach (IntVector2 door in exits) foreach (IntVector2 n in Mouth(door)) if (Id.TryGetValue(n, out int v) && !seen[v]) { seen[v] = true; queue.Enqueue(v); }
                if (queue.Count == 0) return;
                while (queue.Count > 0)
                {
                    int u = queue.Dequeue();
                    for (int k = InAt[u]; k < InAt[u + 1]; k++) { int w = EFrom[InE[k].Id]; if (!seen[w]) { seen[w] = true; queue.Enqueue(w); } }
                }
                Escape = seen;
            }
            internal HashSet<IntVector2> AllStops => Stands().All;
            private sealed class Stand { internal int Ver; internal bool[] Clean, Stops, Any; internal HashSet<IntVector2> All, AllAny; }
            private volatile Stand stand;
            private Stand Stands()
            {
                var pl = NavWorms.PlantsOf(Room); var s = stand;
                if (s != null && s.Ver == pl.Version) return s;
                int m = Pos.Length; s = new Stand { Ver = pl.Version, Clean = new bool[m], Stops = new bool[m], Any = new bool[m], All = new HashSet<IntVector2>(Cmp), AllAny = new HashSet<IntVector2>(Cmp) };
                for (int v = 0; v < m; v++)
                {
                    IntVector2 n = Pos[v]; int st = S(n); var (h, f) = Rest(n);
                    s.Clean[v] = NFree[Budgets * v] && NFree[Budgets * v + 1] && NFree[Budgets * v + 2] && NavWorms.PlantShares(pl, Kit.Rad0, Kit.Rad1, h, f) == 0f;
                    s.Any[v] = s.Clean[v] && (st == G || st == B || st == P || st == H) && !NearNarrow(T(n)) && !Fronts.Contains(T(n));
                    s.Stops[v] = s.Any[v] && (Escape == null || Escape[v]);
                    if (s.Stops[v] && Out.ContainsKey(n)) s.All.Add(n);
                    if (s.Any[v] && Out.ContainsKey(n)) s.AllAny.Add(n);
                }
                return stand = s;
            }

            internal float Plant(Edge e, NavWorms.Plants pl, float clutch)
            {
                if (pl.Parts.Length == 0) return 0f;
                float sum = 0f;
                foreach (int c in e.Cells) { Vector2 m = Room.MiddleOfTile(c / H, c % H); sum += NavWorms.PlantShares(pl, Kit.Rad0, Kit.Rad1, m, m); }
                return sum * e.Ticks / e.Cells.Length * clutch;
            }

            internal void Crossing(List<IntVector2> exits)
            {
                float sum = 0f; int cnt = 0; var pass = new Dictionary<(IntVector2, IntVector2), float>();
                foreach (IntVector2 a in exits)
                {
                    var dist = Ticks(Mouth(a));
                    foreach (IntVector2 b in exits)
                    {
                        if (a == b) continue;
                        double m = Mouth(b).Select(x => Id.TryGetValue(x, out int i) ? dist[i] : double.PositiveInfinity).DefaultIfEmpty(double.PositiveInfinity).Min();
                        pass[(a, b)] = (float)m;
                        if (!double.IsInfinity(m)) { sum += (float)m; cnt++; }
                    }
                }
                Cross = cnt > 0 ? sum / cnt : (float?)null; Pass = pass;
            }

            internal double[] Ticks(IEnumerable<IntVector2> from)
            {
                var dist = Enumerable.Repeat(double.PositiveInfinity, Pos.Length).ToArray(); var open = new Heap();
                foreach (IntVector2 s in from) if (Id.TryGetValue(s, out int i)) { dist[i] = 0; open.Push(0, i); }
                while (open.Pop(out double d, out int u))
                {
                    if (d > dist[u] || !Out.TryGetValue(Pos[u], out var l)) continue;
                    foreach (Edge e in l) { int v = ETo[e.Id]; double nd = d + e.Ticks; if (nd < dist[v]) { dist[v] = nd; open.Push(nd, v); } }
                }
                return dist;
            }
        }


    }
}
