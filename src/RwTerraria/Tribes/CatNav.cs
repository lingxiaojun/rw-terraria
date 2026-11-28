using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 房内导航图：节点是停稳的姿势，边是一个动作及其拍数和危险。
    internal sealed class NavEdge
    {
        internal string From, To;
        internal NavMove Move;
        internal Tuple<Vector2[], Vector2[], int> Tail;
        internal (int x, int y, bool j)[] Kick;
        internal int Ticks;
        internal volatile int Broke = -1;
        internal bool Unchecked;
        internal int Len;
        internal float Danger;
        internal Tuple<int, float> PlantMemo;
        internal Tuple<int[], int, int, float> RunShape;
        internal bool Aligns;
        internal bool Bound;
        internal uint Trace;
        internal Rect Reach;
        // 读进来、用到轨迹才重放的边：起点来源（站定出边是猫，接续是上一条边的终态，停法是图）；BindTo 给了就重放后算虫草
        internal object Src; internal sbyte Face, Arrive; internal NavCat BindTo;
        internal (int x, int y, bool j)? Hold;
        private volatile NavPath path;
        private WeakReference<NavPath> replayed;
        private int[] runs, feet;

        internal NavPath P
        {
            get
            {
                NavPath x = path;
                if (x != null) return x;
                if (replayed != null && replayed.TryGetTarget(out x)) return x;
                x = NavStore.Make(this);
                if (BindTo != null) NavWorms.Bind(x, BindTo, Ticks);
                if (Broke != int.MaxValue) replayed = new WeakReference<NavPath>(x);
                if (runs == null) runs = NavThreat.Runs(x.Head);
                if (feet == null) feet = NavThreat.Runs(x.Foot);
                if (Land == null) Land = Landing.Of(x.End);
                return x;
            }
            set => path = value;
        }
        internal NavPath Done => path;
        internal NavPhys Start => path is NavPath x ? x.Start : Src != null ? NavStore.Start(this) : P.Start;
        internal Landing Land;
        internal sealed class Landing
        {
            internal char anim, body; internal Vector2 h, f, hv, fv;
            internal static Landing Of(in NavPhys q) => new Landing { anim = q.anim, body = q.body, h = q.c0.pos, f = q.c1.pos, hv = q.c0.vel, fv = q.c1.vel };
        }
        internal int[] Runs { get => runs ?? (runs = NavThreat.Runs(P.Head)); set => runs = value; }
        internal bool HasCells => runs != null && feet != null;
        internal int[] Feet { get => feet ?? (feet = NavThreat.Runs(P.Foot)); set => feet = value; }
        internal int StartCell => startCell != int.MinValue ? startCell : startCell = NavThreat.Cell(Start.c0.pos);
        private int startCell = int.MinValue;
        internal string Kind => kind ?? (kind = NavGraph.Kind(this));
        private string kind;

        internal static NavEdge Of(string from, string to, NavMove move, (int x, int y, bool j)[] kick, (int x, int y, bool j)[] keys, NavPhys start, NavPhys end, int ticks, Vector2[] head, Vector2[] foot) =>
            new NavEdge { From = from, To = to, Move = move, Kick = kick, Ticks = ticks, Len = head.Length, path = new NavPath { Keys = keys, Start = start, End = end, Head = head, Foot = foot } };

        internal bool RunsPending => runs == null;
    }

    internal sealed class NavPath
    {
        internal (int x, int y, bool j)[] Keys;
        internal NavPhys Start, End;
        internal Vector2[] Head, Foot;
        internal int Sure;
        internal float Danger;
    }

    internal sealed class NavGraph
    {
        internal readonly Dictionary<string, List<NavEdge>> Out = new Dictionary<string, List<NavEdge>>();
        internal IEnumerable<NavEdge> Edges => Out.Values.SelectMany(l => l);
        internal readonly Dictionary<string, int[]> Span = new Dictionary<string, int[]>(), Cont = new Dictionary<string, int[]>();
        internal readonly Dictionary<NavEdge, List<Step>> Trials = new Dictionary<NavEdge, List<Step>>();
        internal Dictionary<string, int[]> Failed = new Dictionary<string, int[]>();
        internal readonly Dictionary<string, (Vector2 head, Vector2 foot)> Rests = new Dictionary<string, (Vector2, Vector2)>();
        internal readonly Dictionary<NavEdge, List<Step>> After = new Dictionary<NavEdge, List<Step>>();
        internal readonly HashSet<string> Drowned = new HashSet<string>();
        internal NavEdge[] Moves => moves ?? (moves = Edges.Concat(After.Values.SelectMany(l => l.Select(x => x.o))).Distinct().ToArray());
        private NavEdge[] moves;

        internal float Need(NavEdge e, string n)
        {
            if (!Wet(n)) return 0f;
            if (Drowned.Contains(n)) return float.MaxValue;
            var est = airEst ?? (airEst = NavPlan.ToGoal(this, new HashSet<string>(Out.Keys.Concat(Edges.Select(x => x.To)).Where(k => !Wet(k))), null, null, x => NavAir.Spend(x, Drain, Cat) - x.Ticks, false, false));
            float v = est.Of(e, n);
            return v < float.MaxValue || !(Near(n) is string m) ? v : est.Of(m);
        }
        private NavPlan.Est airEst;
        internal NavCat Cat;
        internal int Version;
        internal Dictionary<int, NavEdge[]> ByBlock;
        internal float Drain => NavAir.Drain(Cat);

        internal bool Wet(string n) => n != null && Cat.Room.water && (!Out.ContainsKey(n) ? n[0] == 'W' || NavPose.Tile(n).y <= Cat.Room.defaultWaterLevel : wet.GetOrAdd(n, k =>
        {
            var t = NavPose.Tile(k); NavPhys p = NavPhys.At(Cat, k[0], t.x, t.y, 1);
            for (int i = 0; i < 20 && p.Step(0, 0, false) >= 0 && p.Key() == k; i++) { }
            return p.submerged;
        }));
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> wet = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();

        internal static float Gap(NavEdge.Landing q, in NavPhys r) => (q.anim != r.anim || q.body != r.body ? 1000f : 0f) + (q.h - r.c0.pos).magnitude + (q.f - r.c1.pos).magnitude + 8f * ((q.hv - r.c0.vel).magnitude + (q.fv - r.c1.vel).magnitude);

        internal NavEdge Match(NavEdge x) => Ix.id.ContainsKey(x) ? x : Match(x.P.End, x.To);

        internal NavEdge Match(in NavPhys r, string at)
        {
            if (at == null) return null;
            var ix = Ix; NavEdge best = null; float gap = float.MaxValue;
            foreach (NavEdge e in ix.into.GetOrAdd(at, n => ix.edge.Where(k => k.To == n).ToArray()))
            {
                float d = Gap(e.Land ?? NavEdge.Landing.Of(e.P.End), r);
                if (d < gap) { gap = d; best = e; }
            }
            return best;
        }

        internal NavEdge[] Tries(string n)
        {
            var ix = Ix;
            return ix.moves.GetOrAdd(n, k => From(k).Concat(ix.into.GetOrAdd(k, m => ix.edge.Where(e => e.To == m).ToArray()).SelectMany(e => Next(e, k)).Select(st => st.o).Where(o => o.From == k))
                .GroupBy(o => o.Kind).Select(l => l.First()).ToArray());
        }

        internal static string Kind(NavEdge o) => o.Move == null ? presses.GetOrAdd(o.Hold ?? o.P.Keys[0], k => "按" + k) : o.Move.Kind(o.Kick);
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int, int, bool), string> presses = new System.Collections.Concurrent.ConcurrentDictionary<(int, int, bool), string>();

        internal bool Deep(string n) => Wet(n) && Need(null, n) * NavAir.Slack + NavAir.Surface > (1f - NavAir.Drown) / Drain;

        internal struct Step { internal NavEdge o; internal float ticks; internal string to; internal NavEdge next; }

        internal void Add(NavEdge e)
        {
            if (!Out.TryGetValue(e.From, out List<NavEdge> l)) Out[e.From] = l = new List<NavEdge>();
            l.Add(e);
            Reindex();
        }

        internal void Reindex() { ix = null; moves = null; byTile = null; airEst = null; stops.Clear(); }

        private void Unlist(NavEdge e)
        {
            if (Out.TryGetValue(e.From, out List<NavEdge> l) && l.Remove(e) && l.Count == 0) Out.Remove(e.From);
            After.Remove(e);
            Reindex();
        }

        internal void Drop(NavEdge e) { Unlist(e); Trials.Remove(e); }

        internal void Relink()
        {
            foreach (var kv in After.ToList())
            {
                var outs = Out.TryGetValue(kv.Key.To, out List<NavEdge> l) ? l : null;
                var steps = kv.Value.Select(st => { if (!(st.next?.To == st.to && Out.TryGetValue(st.next.From, out var ol) && ol.Contains(st.next))) st.next = outs?.Find(x => x.To == st.to); return st; }).ToList();
                if (steps.Where((st, k) => st.next != kv.Value[k].next).Any()) After[kv.Key] = steps;
            }
        }

        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Threading.Tasks.Task<NavPlan.Est>> ests = new System.Collections.Concurrent.ConcurrentDictionary<string, System.Threading.Tasks.Task<NavPlan.Est>>();
        internal NavPlan.Est Est(HashSet<string> goal) => Cached(goal, () => System.Threading.Tasks.Task.FromResult(NavPlan.ToGoal(this, goal))).Result;
        internal void Preset(HashSet<string> goal, NavPlan.Est est) => Cached(goal, () => System.Threading.Tasks.Task.FromResult(est));
        private System.Threading.Tasks.Task<NavPlan.Est> Cached(HashSet<string> goal, Func<System.Threading.Tasks.Task<NavPlan.Est>> make)
        {
            string key = string.Join("|", goal.OrderBy(n => n, StringComparer.Ordinal));
            if (ests.Count >= MaxEsts && !ests.ContainsKey(key)) ests.Clear();
            return ests.GetOrAdd(key, _ => make());
        }
        private const int MaxEsts = 32;

        internal bool Alive(NavEdge e) => Out.TryGetValue(e.From, out List<NavEdge> l) && l.Contains(e);

        internal IEnumerable<NavEdge> From(string n) =>
            Out.TryGetValue(n, out List<NavEdge> a) ? a : Enumerable.Empty<NavEdge>();

        // 固定先后：同样内容的图不论怎么增删出来，后续建图和存盘才一样
        internal void Tidy()
        {
            object Node(string n) { IntVector2 t = NavPose.Tile(n); return (n[0], t.x, t.y); }
            void Sort<K, V>(Dictionary<K, V> d, Func<K, object> key) { var l = d.OrderBy(kv => key(kv.Key)).ToList(); d.Clear(); foreach (var kv in l) d[kv.Key] = kv.Value; }
            Sort(Out, Node); Sort(Span, Node); Sort(Cont, Node);
            var at = new Dictionary<NavEdge, int>();
            foreach (NavEdge e in Edges) at[e] = at.Count;
            Sort(After, e => at.TryGetValue(e, out int i) ? i : int.MaxValue); Sort(Trials, e => at.TryGetValue(e, out int i) ? i : int.MaxValue);
            Failed = Failed.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToDictionary(kv => kv.Key, kv => kv.Value);
            Reindex();
        }

        internal NavGraph Copy(NavCat cat = null)
        {
            var g = new NavGraph { Failed = new Dictionary<string, int[]>(Failed), Cat = cat ?? Cat };
            g.Drowned.UnionWith(Drowned);
            foreach (var kv in Trials) g.Trials[kv.Key] = kv.Value;
            foreach (var kv in Out) g.Out[kv.Key] = new List<NavEdge>(kv.Value);
            foreach (var kv in After) g.After[kv.Key] = kv.Value;
            foreach (var kv in Span) g.Span[kv.Key] = kv.Value;
            foreach (var kv in Cont) g.Cont[kv.Key] = kv.Value;
            lock (Rests) foreach (var kv in Rests) g.Rests[kv.Key] = kv.Value;
            return g;
        }

        internal (Vector2 head, Vector2 foot) Rest(string node)
        {
            lock (Rests)
            {
                if (Rests.TryGetValue(node, out var r)) return r;
                Vector2 c = NavPose.Tile(node).ToVector2() * 20f + new Vector2(10f, 10f);
                if (!Out.TryGetValue(node, out var outs)) return Rests[node] = (c + new Vector2(0f, 8f), c - new Vector2(0f, 8f));
                NavPhys st = outs[0].Start;
                return Rests[node] = (st.c0.pos, st.c1.pos);
            }
        }

        internal Steps Next(NavEdge e, string at) => e != null && After.TryGetValue(e, out var l) ? new Steps(l, null) : new Steps(null, Out.TryGetValue(at, out var outs) ? outs : null);

        internal readonly struct Steps : IEnumerable<Step>
        {
            private readonly List<Step> after; private readonly List<NavEdge> outs;
            internal Steps(List<Step> after, List<NavEdge> outs) { this.after = after; this.outs = outs; }
            public Enumerator GetEnumerator() => new Enumerator(after, outs);
            IEnumerator<Step> IEnumerable<Step>.GetEnumerator() => GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
            internal struct Enumerator : IEnumerator<Step>
            {
                private readonly List<Step> after; private readonly List<NavEdge> outs; private int i;
                internal Enumerator(List<Step> after, List<NavEdge> outs) { this.after = after; this.outs = outs; i = -1; }
                public Step Current => after != null ? after[i] : new Step { o = outs[i], ticks = outs[i].Ticks, to = outs[i].To, next = outs[i] };
                object System.Collections.IEnumerator.Current => Current;
                public bool MoveNext() => ++i < (after?.Count ?? outs?.Count ?? 0);
                public void Reset() => i = -1;
                public void Dispose() { }
            }
        }

        internal sealed class Index
        {
            internal NavEdge[] edge; internal Dictionary<NavEdge, int> id; internal string[] node; internal Dictionary<string, int> nid;
            internal (int u, float cost, NavEdge o)[][] before;
            private (int v, float cost, NavEdge o)[][] after;
            internal (int v, float cost, NavEdge o)[][] After
            {
                get
                {
                    if (after != null) return after;
                    var a = Sized<(int, float, NavEdge)>(before.Length, add => { for (int v = 0; v < before.Length; v++) foreach (var (u, c, o) in before[v]) add(u, (v, c, o)); });
                    return after = a;
                }
            }
            internal int Of(NavEdge e, string n) => e != null && id.TryGetValue(e, out int i) ? i : n != null && nid.TryGetValue(n, out int k) ? k : -1;
            internal float[] req; internal bool[] deep; internal Dictionary<string, (float dose, float cost)> linger; internal int lingerAt;

            internal static T[][] Sized<T>(int n, Action<Action<int, T>> each)
            {
                var count = new int[n];
                each((k, _) => count[k]++);
                var r = new T[n][];
                for (int k = 0; k < n; k++) { r[k] = new T[count[k]]; count[k] = 0; }
                each((k, item) => r[k][count[k]++] = item);
                return r;
            }
            internal readonly System.Collections.Concurrent.ConcurrentDictionary<string, NavEdge[]> into = new System.Collections.Concurrent.ConcurrentDictionary<string, NavEdge[]>(), moves = new System.Collections.Concurrent.ConcurrentDictionary<string, NavEdge[]>();
        }
        private Index ix;

        internal Index Ix
        {
            get
            {
                if (ix == null)
                {
                    var edge = Edges.ToArray(); var id = new Dictionary<NavEdge, int>();
                    for (int i = 0; i < edge.Length; i++) id[edge[i]] = i;
                    var node = Out.Keys.Concat(edge.Select(e => e.To)).Concat(After.Values.SelectMany(l => l.Select(x => x.to))).Distinct().ToArray();
                    var nid = new Dictionary<string, int>();
                    for (int k = 0; k < node.Length; k++) nid[node[k]] = edge.Length + k;
                    var x = new Index { edge = edge, id = id, node = node, nid = nid };
                    var halts = Halts.ToArray();
                    System.Threading.Tasks.Parallel.For(0, halts.Length, NavThreads.Options, i => Stop(halts[i]));
                    x.before = Index.Sized<(int, float, NavEdge)>(edge.Length + node.Length, add =>
                    {
                        void From(int u, NavEdge e, string at) { foreach (Step st in Next(e, at)) add(x.Of(st.next, st.to), (u, st.ticks, st.o)); }
                        for (int i = 0; i < edge.Length; i++) { From(i, edge[i], edge[i].To); if (After.ContainsKey(edge[i]) && Stop(edge[i].To) is NavEdge w) add(nid[w.To], (i, w.Ticks, w)); }
                        for (int k = 0; k < node.Length; k++) From(edge.Length + k, null, node[k]);
                    });
                    ix = x;
                }
                return ix;
            }
        }

        // 接续列表里没有带速落地后停下这一步，借这条原地停的边接到站定出边
        // 索引要停法的点：有接续的边的终点
        internal IEnumerable<string> Halts => Edges.Where(e => After.ContainsKey(e)).Select(e => e.To).Distinct();
        // 读图时放进存好的停法，不再逐点模拟
        internal void Halt(string n, NavEdge w) => stops[n] = w;
        // 读图时随图存下的穿房平均拍数（出口和计价对得上才有）
        internal bool CrossKnown; internal float? Cross;
        internal NavEdge Stop(string n) => stops.GetOrAdd(n, k => Out.TryGetValue(k, out var l) && l.Count > 0 && NavGen.Wait(k, l[0].Start, NavWalker.Pause) is NavEdge w && w.To == k ? Bound(w) : null);
        private NavEdge Bound(NavEdge w) { NavWorms.Bind(w, Cat); w.Bound = true; return w; }
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, NavEdge> stops = new System.Collections.Concurrent.ConcurrentDictionary<string, NavEdge>();

        internal Dictionary<IntVector2, List<string>> ByTile
        {
            get
            {
                if (byTile != null) return byTile;
                var d = new Dictionary<IntVector2, List<string>>();
                foreach (string n in Out.Keys) { IntVector2 t = NavPose.Tile(n); if (!d.TryGetValue(t, out var l)) d[t] = l = new List<string>(); l.Add(n); }
                return byTile = d;
            }
        }
        private Dictionary<IntVector2, List<string>> byTile;

        internal HashSet<string> Around(IntVector2 at, float near)
        {
            var s = new HashSet<string>(); int r = (int)near; var by = ByTile;
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                    if (dx * dx + dy * dy <= near * near && by.TryGetValue(new IntVector2(at.x + dx, at.y + dy), out var l)) s.UnionWith(l);
            return s;
        }

        internal string Near(string key)
        {
            if (key == null || Out.ContainsKey(key)) return key;
            IntVector2 t = NavPose.Tile(key);
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    string k = NavPose.Name(key[0], new IntVector2(t.x + dx, t.y + dy));
                    if (Out.ContainsKey(k)) return k;
                }
            return null;
        }
    }

    internal static class NavPose
    {
        internal static bool HeadNamed(char m) => m == 'H' || m == 'P' || m == 'V' || m == 'W' || m == 'D' || m == 'R' || m == 'K';

        internal static IntVector2 Place(Room room, char m, IntVector2 t) =>
            m == 'W' ? new IntVector2(t.x, room.defaultWaterLevel + 1) : m == 'D' ? new IntVector2(t.x, Math.Min(t.y, room.defaultWaterLevel)) : t;

        internal static string Name(char m, IntVector2 t)
        {
            long k = ((long)m << 40) | ((long)(t.x & 0xFFFFF) << 20) | (uint)(t.y & 0xFFFFF);
            if (names.TryGetValue(k, out string s)) return s;
            return names.GetOrAdd(k, m + t.x.ToString() + "," + t.y);
        }
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<long, string> names = new System.Collections.Concurrent.ConcurrentDictionary<long, string>();

        internal static IntVector2 Tile(string key)
        {
            int i = key.IndexOf(',');
            return new IntVector2(Int(key, 1, i), Int(key, i + 1, key.Length));
        }

        private static int Int(string s, int a, int b)
        {
            bool neg = s[a] == '-'; int v = 0;
            for (int k = neg ? a + 1 : a; k < b; k++) v = v * 10 + (s[k] - '0');
            return neg ? -v : v;
        }

        internal static bool Bad(Player p) => p.dead || p.bodyChunks[1].pos.y < 0f || p.drown > 0f;
    }
}
