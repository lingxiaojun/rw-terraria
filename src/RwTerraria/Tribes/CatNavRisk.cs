using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    internal static partial class NavWorms
    {
        internal const float Overshoot = 40f;

        private sealed class Grass
        {
            internal readonly WormGrass wg;
            internal readonly Vector2[] root; internal readonly float[] len; internal readonly float maxLen;
            internal readonly System.Collections.Concurrent.ConcurrentDictionary<float, Dictionary<int, int[]>> cells = new System.Collections.Concurrent.ConcurrentDictionary<float, Dictionary<int, int[]>>();

            internal Grass(WormGrass wg)
            {
                this.wg = wg;
                var ws = wg.worms.OrderBy(w => w.basePos.x).ToArray();
                root = ws.Select(w => w.basePos).ToArray(); len = ws.Select(w => w.length).ToArray(); maxLen = len.Length > 0 ? len.Max() : 0f;
            }

            internal int From(float x)
            {
                int lo = 0, hi = root.Length;
                while (lo < hi) { int m = (lo + hi) / 2; if (root[m].x < x) lo = m + 1; else hi = m; }
                return lo;
            }
        }

        private static readonly GameTable<Room, StrongBox<Grass>> grasses = new GameTable<Room, StrongBox<Grass>>();

        internal static void Remember(Room room) =>
            grasses.GetValue(room, r => r.updateList.OfType<WormGrass>().FirstOrDefault() is WormGrass wg ? new StrongBox<Grass>(new Grass(wg)) : new StrongBox<Grass>(null));

        private static Grass GrassOf(Room room) => grasses.TryGetValue(room, out var g) ? g.Value : null;

        internal static WormGrass Real(Room room) => GrassOf(room)?.wg;

        internal static void Bind(NavGraph g, bool warm = true)
        {
            NavCat p = g.Cat;
            NavEdge[] all = g.Moves.Where(e => !e.Bound).ToArray();
            var lazy = all.Where(e => e.Done == null).ToArray();
            foreach (NavEdge e in lazy) e.BindTo = p;
            System.Threading.Tasks.Parallel.ForEach(lazy.Where(e => float.IsNaN(e.Danger)).ToArray(), NavThreads.Options, e => { NavPath x = e.P; e.Danger = x.Danger; });
            foreach (NavEdge e in lazy) e.Bound = true;
            RwTerraria.Core.Log.Info($"NavWorms: {p.Room.abstractRoom.name} lazy danger of {lazy.Length} edges done at {NavStore.Ms()} ms");
            System.Threading.Tasks.Parallel.ForEach(all.Where(e => !e.Bound).ToArray(), NavThreads.Options, e =>
            {
                Bind(e, p); var t = NavWalker.Tail(e, p); e.Reach = NavTraffic.Box(t.head, t.foot); e.Land = NavEdge.Landing.Of(e.P.End);
                e.Bound = true;
            });
            RwTerraria.Core.Log.Info($"NavWorms: {p.Room.abstractRoom.name} {all.Length} edges bound at {NavStore.Ms()} ms");
            if (!warm) return;
            System.Threading.Tasks.Parallel.ForEach(g.Out.Keys.ToList(), NavThreads.Options, n => { try { g.Tries(n); } catch (InvalidOperationException) { } });
            var keys = new Dictionary<(int x, int y, bool j)[], (int x, int y, bool j)[]>(SameKeys.Instance);
            foreach (NavEdge e in g.Moves) if (e.Done is NavPath x) x.Keys = keys.TryGetValue(x.Keys, out var k) ? k : keys[x.Keys] = x.Keys;
            RwTerraria.Core.Log.Info($"NavWorms: {p.Room.abstractRoom.name} tries warmed at {NavStore.Ms()} ms");
        }

        private sealed class SameKeys : IEqualityComparer<(int x, int y, bool j)[]>
        {
            internal static readonly SameKeys Instance = new SameKeys();
            public bool Equals((int x, int y, bool j)[] a, (int x, int y, bool j)[] b) => a.Length == b.Length && a.SequenceEqual(b);
            public int GetHashCode((int x, int y, bool j)[] a) { int h = a.Length; foreach (var k in a) h = h * 31 + k.x * 9 + k.y * 3 + (k.j ? 1 : 0); return h; }
        }

        internal static void Bind(NavEdge e, NavCat p) { Bind(e.P, p, e.Ticks); e.Danger = e.P.Danger; }

        internal static void Rebind(IEnumerable<NavEdge> edges, NavCat p)
        {
            if (GrassOf(p.Room) is Grass grass) Table(grass, p);
            RwTerraria.Core.Log.Info($"NavWorms: {p.Room.abstractRoom.name} worm cells ready at {NavStore.Ms()} ms, {edges.Count(e => !e.HasCells)} of {edges.Count()} edges without stored cells");
            System.Threading.Tasks.Parallel.ForEach(edges.ToArray(), NavThreads.Options, e => e.Danger = Danger(e.Runs, e.Feet, p));
        }

        internal static void Bind(NavPath x, NavCat p, int ticks)
        {
            x.Sure = x.Start.Wet ? 0 : x.End.guessAge > 0 ? Math.Max(0, x.Head.Length - x.End.guessAge) : x.Head.Length;
            WaterLine line = x.Start.w == null ? x.Start.wline : null;
            float top = p.Room.waterObject != null ? WaterLine.Top(p.Room.waterObject) : p.Room.water ? p.Room.floatWaterLevel : float.MinValue;
            for (int t = 0; t < x.Head.Length && x.Sure == x.Head.Length; t++)
            {
                float hb = x.Head[t].y - p.Rad0, fb = x.Foot[t].y - p.Rad1;
                if (Mathf.Min(hb, fb) > top) continue;
                if (line == null) { x.Sure = t; break; }
                var ws = line.State(x.Start.wk + t + 1);
                if (hb <= line.Level(ws.w, ws.sin, x.Head[t].x) + NavPhys.WetMargin || fb <= line.Level(ws.w, ws.sin, x.Foot[t].x) + NavPhys.WetMargin) x.Sure = t;
            }

            x.Danger = Danger(x, p);
        }

        // 虫草危险：沿途每拍够得着的份数之和；不进导航键（另算虫键），改它读图时只重算危险、不用重建。
        internal static float Danger(NavPath x, NavCat p) => GrassOf(p.Room) == null ? 0f : Danger(NavThreat.Runs(x.Head), NavThreat.Runs(x.Foot), p);

        internal static float Danger(int[] head, int[] foot, NavCat p)
        {
            Grass grass = GrassOf(p.Room);
            float d = 0f;
            if (grass == null || head.Length == 0 || foot.Length == 0) return d;
            var table = Table(grass, p);
            int i = 0, j = 0, hl = head[1], fl = foot[1];
            while (i < head.Length && j < foot.Length)
            {
                int n = Math.Min(hl, fl);
                table.TryGetValue(head[i], out int[] a); table.TryGetValue(foot[j], out int[] b);
                d += n * Union(a, b);
                hl -= n; fl -= n;
                if (hl == 0 && (i += 2) < head.Length) hl = head[i + 1];
                if (fl == 0 && (j += 2) < foot.Length) fl = foot[j + 1];
            }
            return d;
        }

        private const float HalfDiag = 14.2f;

        // 虫可能够到的格（不管虫怎么摆）：存图时这片以外的边不存脚格，读图重算时危险就是 0
        internal static HashSet<int> Zone(Room room, float rad)
        {
            var z = new HashSet<int>();
            if (!(room.updateList.OfType<WormGrass>().FirstOrDefault() is WormGrass wg)) return z;
            foreach (WormGrass.WormGrassPatch pt in wg.patches)
                for (int k = 0; k < pt.tiles.Count; k++)
                {
                    float top = float.MinValue;
                    for (int j = Math.Max(0, k - 1); j <= Math.Min(pt.tiles.Count - 1, k + 1); j++) top = Math.Max(top, room.MiddleOfTile(pt.tiles[j]).y + pt.sizes[j, 0] * 30f);
                    Vector2 mid = room.MiddleOfTile(pt.tiles[k]); float y0 = mid.y - 10f, r = Mathf.Max(0f, top - y0) + Overshoot + rad + HalfDiag;
                    int span = Mathf.CeilToInt((r + 14f) / 20f);
                    for (int x = pt.tiles[k].x - span; x <= pt.tiles[k].x + span; x++)
                        for (int y = pt.tiles[k].y - span; y <= pt.tiles[k].y + span; y++)
                        {
                            Vector2 c = room.MiddleOfTile(x, y);
                            float dx = Mathf.Max(0f, Mathf.Abs(c.x - mid.x) - 14f), dy = c.y - y0;
                            if (dx * dx + dy * dy <= r * r) z.Add((x & 0xFFFF) | (y << 16));
                        }
                }
            return z;
        }

        private static Dictionary<int, int[]> Table(Grass grass, NavCat p) => grass.cells.GetOrAdd(Mathf.Max(p.Rad0, p.Rad1), r => Cells(grass, p, r));

        private static Dictionary<int, int[]> Cells(Grass grass, NavCat p, float rad)
        {
            var l = new Dictionary<int, List<int>>(); Room room = p.Room;
            for (int w = 0; w < grass.root.Length; w++)
            {
                Vector2 root = grass.root[w]; float r = grass.len[w] + Overshoot + rad + HalfDiag;
                IntVector2 tr = room.GetTilePosition(root), lo = room.GetTilePosition(root - new Vector2(r, r)), hi = room.GetTilePosition(root + new Vector2(r, r));
                for (int x = Math.Max(0, lo.x); x <= Math.Min(room.TileWidth - 1, hi.x); x++)
                    for (int y = Math.Max(0, lo.y); y <= Math.Min(room.TileHeight - 1, hi.y); y++)
                    {
                        if (!Custom.DistLess(root, room.MiddleOfTile(x, y), r) || !p.Sees(tr, new IntVector2(x, y))) continue;
                        int k = (x & 0xFFFF) | (y << 16);
                        if (!l.TryGetValue(k, out var ws)) l[k] = ws = new List<int>();
                        ws.Add(w);
                    }
            }
            return l.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray());
        }

        private static int Union(int[] a, int[] b)
        {
            if (a == null) return b?.Length ?? 0;
            if (b == null || a == b) return a.Length;
            int n = 0, i = 0, j = 0;
            while (i < a.Length && j < b.Length) { n++; if (a[i] == b[j]) { i++; j++; } else if (a[i] < b[j]) i++; else j++; }
            return n + a.Length - i + b.Length - j;
        }

        internal const float Lethal = 1e5f;
        // 险的统一尺度是风险率 H × Lethal（可加，按拍计）
        internal static float Rate(float h) => h * Lethal;

        internal static float Price(float danger) => Price(danger, CatHunt.W("clutchTick"));
        internal static float Price(float danger, float clutch) => float.IsNaN(danger) || danger <= 0f ? danger : danger * clutch;

        internal static float Shares(NavCat p, Vector2 head, Vector2 foot) { Grass grass = GrassOf(p.Room); return grass == null ? 0f : Shares(grass, p, head, foot); }

        private static float Shares(Grass grass, NavCat p, Vector2 head, Vector2 foot)
        {
            float d = Overshoot + Mathf.Max(p.Rad0, p.Rad1), reach = grass.maxLen + d + 1f, n = 0f;
            float lo = Mathf.Min(head.x, foot.x) - reach, hi = Mathf.Max(head.x, foot.x) + reach;
            IntVector2 th = p.Room.GetTilePosition(head), tf = p.Room.GetTilePosition(foot);
            for (int i = grass.From(lo); i < grass.root.Length && grass.root[i].x <= hi; i++)
            {
                float r = grass.len[i] + d;
                IntVector2 tr = p.Room.GetTilePosition(grass.root[i]);
                if (Custom.DistLess(grass.root[i], head, r) && p.Sees(tr, th) || Custom.DistLess(grass.root[i], foot, r) && p.Sees(tr, tf)) n++;
            }
            return n;
        }
    }

    internal struct NavAir
    {
        internal const float Drown = 1f / 3f;
        internal const int Surface = 45;
        internal const float Slack = 1.2f;
        internal const float Full = 0.9f;
        internal float air, floor; internal bool under, ex;

        internal static NavAir Of(NavPhys st, float floor) => new NavAir { air = st.breath, floor = floor, under = st.submerged, ex = st.lungsEx };

        internal static float Drain(NavCat cat) => cat.LungsFac / (40f * 9f * (cat.Room.game.setupValues.lungs / 100f));

        internal float Left(float drain) => (air - floor) / (ex ? drain * 2f : drain);

        internal int Bucket => (int)(air * 10f);

        internal static float Spend(NavEdge e, float drain, NavCat cat) => e.Len + (e.Move != null && e.Move.Swim && e.Move.Keys[0].j ? ((e.Len - 1) / cat.BoostCool + 1) * cat.BoostCost / drain : 0f);
    }
}
