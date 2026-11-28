using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 剩余估计：从某条边落地或某个节点到目标的最小代价。
    internal static partial class NavPlan
    {

        internal sealed class Est
        {
            internal NavGraph.Index ix; internal HashSet<string> goal;
            internal (float g, float r, int v, int next, NavEdge o)[] labs; internal int[] head, after;
            internal float Of(NavEdge e, string n, float left = float.MaxValue)
            {
                if (n != null && goal.Contains(n)) return 0f;
                int k = Best(ix.Of(e, n), left);
                return k < 0 ? float.MaxValue : labs[k].g;
            }
            internal float Of(string n) => Of(null, n);
            private int Best(int v, float left)
            {
                int b = -1;
                if (v >= 0) for (int k = head[v]; k >= 0; k = after[k]) if (labs[k].r <= left && (b < 0 || labs[k].g < labs[b].g)) b = k;
                return b;
            }
            internal List<NavEdge> Route(NavEdge e, string n, float left = float.MaxValue)
            {
                var l = new List<NavEdge>();
                if (n != null && goal.Contains(n)) return l;
                for (int k = Best(ix.Of(e, n), left); k >= 0 && labs[k].next >= 0; k = labs[k].next) l.Add(labs[k].o);
                return l;
            }
            internal bool Reaches(string n) => Of(n) < float.MaxValue;
        }

        internal static Est ToGoal(NavGraph g, HashSet<string> goal, Func<NavEdge, bool> blocked = null, Func<string, float> pen = null, Func<NavEdge, float> extra = null, bool breath = true, bool worms = true)
        {
            var ix = g.Ix;
            int ne = ix.edge.Length, n = ne + ix.node.Length;
            string N(int v) => v < ne ? ix.edge[v].To : ix.node[v - ne];
            float drain = g.Drain, full = (1f - NavAir.Drown) / drain;
            var req = breath ? ix.req ?? (ix.req = Req(g, ix)) : null;
            float[] pens = pen == null ? null : new float[n];
            if (pen != null) for (int v = 0; v < n; v++) pens[v] = pen(N(v));
            var (labs, gone, after, open) = scratch ?? (new (float, float, int, int, NavEdge)[Math.Max(n, 16)], new bool[Math.Max(n, 16)], new int[Math.Max(n, 16)], new Heap());
            scratch = null; open.Clear(); Array.Clear(gone, 0, gone.Length); int count = 0;
            var head = new int[n]; for (int v = 0; v < n; v++) head[v] = -1;
            void Put(int v, float d, float r, int next, NavEdge o)
            {
                if (r > full) return;
                for (int k = head[v]; k >= 0; k = after[k]) { ref var x = ref labs[k]; if (x.g <= d && x.r <= r) return; }
                int last = -1;
                for (int k = head[v]; k >= 0; k = after[k])
                {
                    ref var x = ref labs[k];
                    if (x.g >= d && x.r >= r) { gone[k] = true; if (last < 0) head[v] = after[k]; else after[last] = after[k]; }
                    else last = k;
                }
                if (count == labs.Length) { Array.Resize(ref labs, count * 2); Array.Resize(ref gone, count * 2); Array.Resize(ref after, count * 2); }
                labs[count] = (d, r, v, next, o); after[count] = -1;
                if (last < 0) head[v] = count; else after[last] = count;
                open.Push((d, r, count++));
            }
            for (int v = 0; v < n; v++) if (goal.Contains(N(v))) Put(v, 0f, req == null ? 0f : Mathf.Max(0f, req[v]), -1, null);
            while (open.Count > 0)
            {
                var (d, r, id) = open.Pop();
                if (gone[id]) continue;
                gone[id] = true;
                foreach (var (u, c, o) in ix.before[labs[id].v])
                {
                    if (blocked != null && blocked(o)) continue;
                    float nd = d + c + (worms ? NavWorms.Price(o.Danger) : 0f) + (extra == null ? 0f : extra(o)) + (pens == null ? 0f : pens[u]);
                    Put(u, nd, req == null || req[u] < 0f ? 0f : Mathf.Max(req[u], NavAir.Spend(o, drain, g.Cat) + r), id, o);
                }
            }
            var done = new (float g, float r, int v, int next, NavEdge o)[count]; var links = new int[count];
            Array.Copy(labs, done, count); Array.Clear(labs, 0, count); Array.Copy(after, links, count);
            scratch = (labs, gone, after, open);
            return new Est { ix = ix, goal = goal, labs = done, head = head, after = links };
        }
        [ThreadStatic] private static ((float g, float r, int v, int next, NavEdge o)[], bool[], int[], Heap)? scratch;

        internal static float[] Req(NavGraph g, NavGraph.Index ix)
        {
            int ne = ix.edge.Length; var req = new float[ne + ix.node.Length];
            for (int v = 0; v < req.Length; v++)
            {
                string n = v < ne ? ix.edge[v].To : ix.node[v - ne];
                if (!g.Wet(n)) { req[v] = -1f; continue; }
                float need = g.Need(v < ne ? ix.edge[v] : null, n);
                req[v] = need == float.MaxValue ? need : need * NavAir.Slack + NavAir.Surface;
            }
            return req;
        }

        internal sealed class Heap
        {
            private (float g, float r, int id)[] a = new (float, float, int)[64];
            internal int Count { get; private set; }
            internal void Clear() => Count = 0;
            private static bool Less(in (float g, float r, int id) x, in (float g, float r, int id) y) => x.g < y.g || x.g == y.g && (x.r < y.r || x.r == y.r && x.id < y.id);
            internal void Push((float, float, int) x)
            {
                if (Count == a.Length) Array.Resize(ref a, Count * 2);
                a[Count++] = x;
                for (int i = Count - 1; i > 0 && Less(a[i], a[(i - 1) / 2]); i = (i - 1) / 2) (a[i], a[(i - 1) / 2]) = (a[(i - 1) / 2], a[i]);
            }
            internal (float g, float r, int id) Pop()
            {
                var top = a[0]; a[0] = a[--Count];
                for (int i = 0; ;)
                {
                    int l = 2 * i + 1, m = i;
                    if (l < Count && Less(a[l], a[m])) m = l;
                    if (l + 1 < Count && Less(a[l + 1], a[m])) m = l + 1;
                    if (m == i) break;
                    (a[i], a[m]) = (a[m], a[i]); i = m;
                }
                return top;
            }
        }

    }
}
