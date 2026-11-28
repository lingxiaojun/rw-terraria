using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 建图：从各节点的标准姿势或真实状态算出全部动作。
    internal static class NavGen
    {
        private static bool Is(Room room, char m, int x, int y)
        {
            bool Solid(int a, int b) => a < 0 || b < 0 || a >= room.TileWidth || b >= room.TileHeight || room.Tiles[a, b].Terrain == Room.Tile.TerrainType.Solid;
            bool Under(int a, int b) => Solid(a, b) || room.GetTile(a, b).Terrain == Room.Tile.TerrainType.Floor || room.GetTile(a, b).Terrain == Room.Tile.TerrainType.Slope;
            bool Water(int b) => room.water && b <= room.defaultWaterLevel;
            bool Corridor(int a, int b) => Solid(a - 1, b) && Solid(a + 1, b) || Solid(a, b - 1) && Solid(a, b + 1);
            int surface = room.defaultWaterLevel + 1;
            Room.Tile t = room.GetTile(x, y);
            if (Solid(x, y)) return false;
            switch (m)
            {
                case 'G': return !Water(y) && !Solid(x, y + 1) && (Under(x, y - 1) || t.Terrain == Room.Tile.TerrainType.Slope || Solid(x - 1, y - 1) && !Solid(x - 1, y) || Solid(x + 1, y - 1) && !Solid(x + 1, y));
                case 'P': return t.verticalBeam && !Water(y);
                case 'H': return t.horizontalBeam && !Solid(x, y - 1) && !Water(y);
                case 'S': return t.horizontalBeam && !Solid(x, y + 1) && !Water(y);
                case 'T': return room.GetTile(x, y - 1).verticalBeam && !t.verticalBeam && !Water(y);
                case 'V': return room.GetTile(x, y + 1).verticalBeam && !t.verticalBeam && !Water(y);
                case 'C': return Corridor(x, y) && !Water(y);
                case 'K': return Corridor(x, y + 1) && !Solid(x, y + 1) && !Water(y);
                case 'W': return room.water && y == surface;
                case 'D': return Water(y);
            }
            return false;
        }

        internal static NavGraph Build(NavCat cat)
        {
            Room room = cat.Room;
            var g = new NavGraph { Cat = cat };
            var seen = new HashSet<string>();
            var batch = new List<string>();
            void Enqueue(string n) { if (Inside(room, n) && seen.Add(n)) batch.Add(n); }
            foreach (string n in Seeds(cat)) Enqueue(n);
            while (batch.Count > 0)
            {
                string[] now = batch.ToArray(); batch.Clear();
                var got = new (List<NavEdge> edges, int[] span)[now.Length];
                System.Threading.Tasks.Parallel.For(0, now.Length, NavThreads.Options, i => got[i] = Cand(cat, now[i]));
                for (int i = 0; i < now.Length; i++)
                {
                    g.Span[now[i]] = got[i].span;
                    foreach (NavEdge e in got[i].edges) { g.Add(e); Enqueue(e.To); }
                }
            }
            Pairs(g, g.Out.Keys.Concat(g.Edges.Select(e => e.To)).Distinct().ToList(), true);
            Bridge(g, cat);
            g.Relink();
            Drown(g);
            g.Tidy();
            return g;
        }

        private static void Drown(NavGraph g)
        {
            var ix = g.Ix; int ne = ix.edge.Length;
            float full = (1f - NavAir.Drown) / g.Drain;
            var req = NavPlan.Req(g, ix);
            var live = new HashSet<string>();
            for (int v = 0; v < req.Length; v++) if (!(req[v] > full)) live.Add(v < ne ? ix.edge[v].To : ix.node[v - ne]);
            var gone = new HashSet<string>(ix.node.Where(n => !live.Contains(n)));
            g.Reindex();
            if (gone.Count == 0) return;
            foreach (NavEdge e in g.Edges.Where(e => gone.Contains(e.From)).ToList()) g.Drop(e);
            foreach (var kv in g.After.ToList()) if (gone.Contains(kv.Key.To)) g.After[kv.Key] = new List<NavGraph.Step>();
            foreach (var kv in g.Trials.ToList()) if (gone.Contains(kv.Key.To) && kv.Value != null) g.Trials[kv.Key] = new List<NavGraph.Step>();
            g.Drowned.UnionWith(gone);
            g.Relink();
        }

        private static bool Inside(Room room, string n)
        {
            IntVector2 t = NavPose.Tile(n);
            return t.x >= 0 && t.y >= 0 && t.x < room.TileWidth && t.y < room.TileHeight;
        }

        private static List<string> Seeds(NavCat cat)
        {
            Room room = cat.Room;
            var l = new List<string>();
            for (int x = 0; x < room.TileWidth; x++)
                for (int y = 0; y < room.TileHeight; y++)
                    foreach (char m in "GPHSTVCKWD")
                        if (Is(room, m, x, y)) l.Add(NavPose.Name(m, new IntVector2(x, y)));
            if (cat.Vines is NavVines vines)
                for (int i = 0; i < vines.Count; i++)
                {
                    NavVine v = vines.line[i].First;
                    for (int j = 0; j < v.TotalPositions() - 1 && !vines.foreign[i]; j++)
                        for (float f = 0f; f < 1f; f += 0.1f)
                        {
                            Vector2 at = Vector2.Lerp(v.Pos(j), v.Pos(j + 1), f);
                            if (!room.GetTile(at).Solid) l.Add(NavPose.Name('R', room.GetTilePosition(at)));
                        }
                }
            return l.Where(n => Inside(room, n)).Distinct().ToList();
        }

        private static (List<NavEdge> edges, int[] span) Cand(NavCat cat, string n)
        {
            var rec = Around(n);
            var pool = Lend.Mine;
            var all = Starts(cat, n, rec) is Func<int, NavPhys> start ? Moves(n, start, true, false, pool) : new List<NavEdge>();
            float drain = NavAir.Drain(cat);
            var kept = all.GroupBy(e => e.To).Select(l => Order(l, drain, cat).Find(Robust)).Where(e => e != null).ToList();
            pool.Keep(kept);
            foreach (NavEdge e in kept) Unrecord(e);
            return (kept, rec.Blocks());
        }

        private static NavReads Around(string n) { var rec = new NavReads(); IntVector2 at = NavPose.Tile(n); for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) rec.Add(at.x + x, at.y + y); return rec; }

        private static Func<int, NavPhys> Starts(NavCat cat, string n, NavReads rec)
        {
            char m = n[0]; IntVector2 at = NavPose.Tile(n);
            if (!new[] { 1, -1 }.Any(f => NavPhys.At(cat, m, at.x, at.y, f).Key() == n)) return null;
            return face => { NavPhys s = NavPhys.At(cat, m, at.x, at.y, face); s.reads = rec; return s; };
        }

        private static List<NavEdge> Order(IEnumerable<NavEdge> group, float drain, NavCat cat)
        {
            var l = group.ToList();
            return l.OrderBy(e => NavAir.Spend(e, drain, cat)).ThenBy(e => e.Move == null && l.Any(x => x.Move != null && x.P.Keys.SequenceEqual(e.P.Keys))).ToList();
        }

        private static void Unrecord(NavEdge e) { if (e?.Done is NavPath x) { x.Start.reads = null; x.End.reads = null; } }

        private static Rect Tile(string n) { IntVector2 t = NavPose.Tile(n); return new Rect(t.x * 20f, t.y * 20f, 20f, 20f); }

        private static bool Bridged(NavEdge e) => e.Move?.Name == "连招";

        private const float Margin = 40f;

        private static bool Same(NavEdge o, NavEdge e)
        {
            if (!(o.To == e.To && o.Ticks == e.Ticks && o.Len == e.Len && o.Kick == e.Kick && (o.Move == e.Move || o.Move?.Npc != null && o.Move.Npc == e.Move?.Npc) && Print(o) == Print(e))) return false;
            o.Broke = -1;
            return true;
        }

        internal static uint Print(NavEdge e)
        {
            if (!(e.Done is NavPath x)) return e.Trace;
            uint h = 2166136261;
            foreach (Vector2[] l in new[] { x.Head, x.Foot }) foreach (Vector2 v in l) { h = (h ^ (uint)BitConverter.ToInt32(BitConverter.GetBytes(v.x), 0)) * 16777619; h = (h ^ (uint)BitConverter.ToInt32(BitConverter.GetBytes(v.y), 0)) * 16777619; }
            return h;
        }

        private static Rect Own(NavEdge e) => e.Bound || e.Src != null ? e.Reach : NavTraffic.Box(e.P.Head, e.P.Foot);

        internal static Rect Exact(NavEdge e) { NavPath x = e.P; var t = NavWalker.Trail(x.End, x.Head, x.Foot, x.Head.Length, null); return NavTraffic.Box(t.head, t.foot); }

        private const int QuickRadius = 5;
        private static bool Near(IntVector2 t, List<IntRect> edits, int r) => edits.Exists(e => t.x >= e.left - r && t.x <= e.right + r && t.y >= e.bottom - r && t.y <= e.top + r);

        // 地形改动后先交的粗图，精确的 Update 随后在后台做
        internal static NavGraph Quick(NavGraph old, NavCat cat, List<IntRect> edits)
        {
            Room room = cat.Room; float drain = NavAir.Drain(cat);
            Rect[] boxes = Boxes(edits);
            bool Hit(Rect b) => Array.Exists(boxes, h => h.Overlaps(b));
            int reach = Mathf.CeilToInt(Margin / 20f);
            IntRect[] near = edits.Select(r => new IntRect(r.left - reach, r.bottom - reach, r.right + reach, r.top + reach)).ToArray();
            var hit = NavReads.Of(edits);
            NavGraph g = old.Copy(cat);
            var redo = new HashSet<string>(g.Span.Where(kv => NavReads.Meets(kv.Value, hit)).Select(kv => kv.Key));
            redo.RemoveWhere(n => !Near(NavPose.Tile(n), edits, QuickRadius));
            redo.UnionWith(Seeds(cat).Where(n => !g.Span.ContainsKey(n)));
            var fresh = new Dictionary<string, List<NavEdge>>();
            var queued = new HashSet<string>(redo.Where(n => Inside(room, n)));
            var batch = queued.ToList();
            while (batch.Count > 0)
            {
                string[] now = batch.ToArray(); batch.Clear();
                var got = new List<NavEdge>[now.Length]; var spans = new int[now.Length][];
                System.Threading.Tasks.Parallel.For(0, now.Length, NavThreads.Quick, i =>
                {
                    string n = now[i]; var olds = g.From(n).ToList();
                    var rec = Around(n);
                    var pool = Lend.Mine;
                    var all = Starts(cat, n, rec) is Func<int, NavPhys> start ? Moves(n, start, true, false, pool) : new List<NavEdge>();
                    spans[i] = rec.Blocks();
                    bool Moved(NavEdge e) => e.P.Head.Concat(e.P.Foot).Any(v => Array.Exists(near, r => v.x >= r.left * 20f && v.x < (r.right + 1) * 20f && v.y >= r.bottom * 20f && v.y < (r.top + 1) * 20f));
                    // 同精确更新和整张建图：每个落点按省排，取第一条起点稍偏也照样到得了的（Robust），免得收进临界跳
                    got[i] = all.GroupBy(e => e.To).Select(l =>
                    {
                        NavEdge r = olds.Exists(o => o.To == l.Key) || l.Any(Moved) ? Order(l, drain, cat).Find(Robust) : null;
                        return r != null && olds.FirstOrDefault(o => Same(o, r)) is NavEdge o ? Adopt(o, r) : r;
                    }).Where(e => e != null).ToList();
                    pool.Keep(got[i]);
                    foreach (NavEdge e in got[i]) Unrecord(e);
                    got[i].AddRange(olds.Where(e => Bridged(e) && g.Alive(e) && !Hit(Own(e)) && !Hit(Tile(n))));
                });
                for (int i = 0; i < now.Length; i++)
                {
                    fresh[now[i]] = got[i]; g.Span[now[i]] = spans[i];
                    foreach (NavEdge e in got[i]) if (Inside(room, e.To) && !g.Span.ContainsKey(e.To) && queued.Add(e.To)) batch.Add(e.To);
                }
            }
            var into = new HashSet<string>(); var added = new List<NavEdge>();
            foreach (var kv in fresh)
            {
                var olds = g.From(kv.Key).ToList();
                if (olds.Count == kv.Value.Count && kv.Value.All(olds.Contains)) continue;
                foreach (NavEdge o in olds.Where(o => !kv.Value.Contains(o))) g.Drop(o);
                g.Out.Remove(kv.Key);
                foreach (NavEdge e in kv.Value)
                {
                    g.Add(e);
                    if (!olds.Contains(e)) { added.Add(e); e.Unchecked = true; }
                }
                into.Add(kv.Key); g.Rests.Remove(kv.Key);
            }
            var newOuts = new HashSet<NavEdge>(added);
            List<NavGraph.Step> Fill(NavEdge i, IEnumerable<NavEdge> outs, NavPhys end, Dictionary<int, Pose> poses, List<NavEdge> next)
            {
                var l = new List<NavGraph.Step>();
                foreach (NavEdge o in outs)
                {
                    NavEdge r = o.Move == null || o.Move.Swim ? Replay(o, end) : Aligned(o, end, poses);
                    if (r == null || r.To == i.To) continue;
                    if (r.To != o.To) r.Unchecked = true;
                    l.Add(new NavGraph.Step { o = r.To == o.To ? o : r, ticks = r.Ticks, to = r.To, next = next.Find(x => x.To == r.To) });
                }
                return l;
            }
            var work = g.Edges.Where(i => added.Contains(i) || into.Contains(i.To)).ToList();
            var res = new List<NavGraph.Step>[work.Count]; var reads = new int[work.Count][];
            System.Threading.Tasks.Parallel.For(0, work.Count, NavThreads.Quick, k =>
            {
                NavEdge i = work[k];
                var outs = g.Out.TryGetValue(i.To, out var ol) ? ol : new List<NavEdge>();
                g.After.TryGetValue(i, out var had);
                bool fresh = added.Contains(i) || had == null;
                var l = fresh ? new List<NavGraph.Step>() : had.Where(st => !(IsGraph(old, st.o) && !IsGraph(g, st.o))).ToList();
                var pair = fresh ? outs.Where(o => !Bridged(o)).ToList() : outs.Where(o => newOuts.Contains(o) && !Bridged(o)).ToList();
                if (pair.Count == 0) { res[k] = l; return; }
                // 后台正算时地形又被改了就会对不上，当过时去掉
                NavPhys end = i.P.End; if (i.Broke == int.MaxValue) { res[k] = null; return; }
                var rec = new NavReads(); end.reads = rec;
                var add = Fill(i, pair, end, new Dictionary<int, Pose>(), outs);
                foreach (var st in add) { Unrecord(st.o); if (!l.Exists(x => x.to == st.to)) l.Add(st); }
                res[k] = l; reads[k] = rec.Blocks();
            });
            for (int k = 0; k < work.Count; k++)
            {
                if (res[k] == null) { g.Drop(work[k]); continue; }
                if (res[k].Count > 0) g.After[work[k]] = res[k]; else g.After.Remove(work[k]);
                if (reads[k] != null) g.Cont[work[k].To] = NavReads.Union(g.Cont.TryGetValue(work[k].To, out var c) ? c : null, reads[k]);
            }
            g.Relink();
            return g;
        }

        private static NavEdge Checked(NavEdge e) { e.Unchecked = false; return e; }

        // Same 只比各拍位置：新地形可能只改了落地时的速度或起步姿态。旧边对象留着（接续、试算都引用它），轨迹和由轨迹算出的都换成刚在新地形上算的
        private static NavEdge Adopt(NavEdge o, NavEdge e)
        {
            o.P = e.P; o.Src = null; o.BindTo = null;
            o.Land = e.Land ?? NavEdge.Landing.Of(e.P.End); o.Runs = e.Runs; o.Feet = e.Feet;
            o.Bound = false;
            return Checked(o);
        }

        private static bool IsGraph(NavGraph g, NavEdge e) => g.Alive(e);

        internal static (NavGraph now, Func<NavGraph> rest) Update(NavGraph old, NavCat cat, List<IntRect> edits, Func<bool> stale = null)
        {
            void Check() { if (stale?.Invoke() == true) throw new OperationCanceledException(); }
            Room room = cat.Room;
            Rect[] boxes = Boxes(edits);
            bool Hit(Rect b) => Array.Exists(boxes, h => h.Overlaps(b));
            var hit = NavReads.Of(edits);
            NavGraph g = old.Copy(cat);
            List<string> seeds = Seeds(cat);
            var redo = new HashSet<string>(g.Span.Where(kv => NavReads.Meets(kv.Value, hit)).Select(kv => kv.Key));
            redo.UnionWith(g.Edges.Where(e => Bridged(e) && Hit(Own(e))).Select(e => e.From));
            redo.UnionWith(seeds.Where(n => !g.Span.ContainsKey(n)));
            var fresh = new Dictionary<string, List<NavEdge>>();
            var queued = new HashSet<string>(redo.Where(n => Inside(room, n)));
            var batch = queued.ToList();
            while (batch.Count > 0)
            {
                Check();
                string[] now = batch.ToArray(); batch.Clear();
                var got = new (List<NavEdge> edges, int[] span)[now.Length];
                System.Threading.Tasks.Parallel.For(0, now.Length, NavThreads.Patch, i =>
                {
                    got[i] = Cand(cat, now[i]);
                    var olds = g.From(now[i]).ToList();
                    got[i].edges = got[i].edges.Select(e => olds.FirstOrDefault(o => Same(o, e)) is NavEdge o ? Adopt(o, e) : e).ToList();
                });
                for (int i = 0; i < now.Length; i++) { fresh[now[i]] = got[i].edges; g.Span[now[i]] = got[i].span; }
                foreach (NavEdge e in got.SelectMany(x => x.edges))
                    if (Inside(room, e.To) && !g.Span.ContainsKey(e.To) && queued.Add(e.To)) batch.Add(e.To);
            }
            var changed = new HashSet<string>(); var pairs = new HashSet<string>();
            foreach (var kv in fresh)
            {
                var olds = g.From(kv.Key).ToList();
                var keep = olds.Where(e => Bridged(e) && !Hit(Own(e)) && !Hit(Tile(kv.Key))).ToList();
                var gone = olds.Where(o => !kv.Value.Contains(o) && !keep.Contains(o)).ToList();
                if (gone.Count == 0 && kv.Value.All(olds.Contains)) continue;
                changed.Add(kv.Key); pairs.Add(kv.Key);
                foreach (NavEdge o in gone) { g.Drop(o); pairs.Add(o.To); }
                g.Out.Remove(kv.Key);
                foreach (NavEdge e in kv.Value.Concat(keep)) { g.Add(e); if (!olds.Contains(e)) pairs.Add(e.To); }
                g.Rests.Remove(kv.Key);
            }
            var live = new HashSet<string>(seeds); var q = new Queue<string>(live);
            while (q.Count > 0) foreach (NavEdge e in g.From(q.Dequeue())) if (live.Add(e.To)) q.Enqueue(e.To);
            foreach (string n in g.Span.Keys.Where(n => !live.Contains(n)).ToList())
            {
                foreach (NavEdge e in g.From(n).ToList()) { g.Drop(e); pairs.Add(e.To); }
                g.Span.Remove(n); g.Cont.Remove(n); g.Rests.Remove(n);
            }
            var hot = new HashSet<string>(g.Cont.Where(kv => NavReads.Meets(kv.Value, hit)).Select(kv => kv.Key));
            pairs.UnionWith(hot);
            pairs.IntersectWith(live);
            bool Reuse(NavEdge i) => g.Trials.TryGetValue(i, out var t) && t != null && !changed.Contains(i.To) && !hot.Contains(i.To);
            Check();
            Pairs(g, pairs.ToList(), true, Reuse, NavThreads.Patch);
            var ends = new HashSet<string>(g.Edges.Where(Bridged).SelectMany(e => new[] { e.From, e.To }));
            Pairs(g, pairs.Where(ends.Contains).ToList(), false, null, NavThreads.Patch);
            g.Failed = g.Failed.Where(kv => !NavReads.Meets(kv.Value, hit)).ToDictionary(kv => kv.Key, kv => kv.Value);
            g.Tidy();
            NavGraph ready = g.Copy(); ready.Relink();
            return (ready, () =>
            {
                Check();
                int n = g.Edges.Count();
                Bridge(g, cat, stale, NavThreads.Patch);
                g.Tidy();
                if (g.Edges.Count() == n) { ready.Failed = g.Failed; return ready; }
                g.Relink();
                return g;
            });
        }

        private static Rect[] Boxes(List<IntRect> edits) =>
            edits.Select(r => Rect.MinMaxRect(r.left * 20f - Margin, r.bottom * 20f - Margin, (r.right + 1) * 20f + Margin, (r.top + 1) * 20f + Margin)).ToArray();

        internal static void Break(NavGraph g, List<IntRect> edits, int version)
        {
            Rect[] boxes = Boxes(edits);
            var near = g.ByBlock ?? Near(g);
            foreach (Rect h in boxes)
                for (int x = Mathf.FloorToInt(h.xMin / 80f); x <= Mathf.FloorToInt(h.xMax / 80f); x++)
                    for (int y = Mathf.FloorToInt(h.yMin / 80f); y <= Mathf.FloorToInt(h.yMax / 80f); y++)
                        if (near.TryGetValue(NavReads.Key(x, y), out var l))
                            foreach (NavEdge e in l) if (e.Broke < version && h.Overlaps(Own(e))) e.Broke = version;
        }

        internal static Dictionary<int, NavEdge[]> Near(NavGraph g)
        {
            var d = new Dictionary<int, List<NavEdge>>();
            foreach (NavEdge e in g.Moves)
            {
                Rect r = Own(e);
                for (int x = Mathf.FloorToInt(r.xMin / 80f); x <= Mathf.FloorToInt(r.xMax / 80f); x++)
                    for (int y = Mathf.FloorToInt(r.yMin / 80f); y <= Mathf.FloorToInt(r.yMax / 80f); y++)
                    {
                        int k = NavReads.Key(x, y);
                        if (!d.TryGetValue(k, out var l)) d[k] = l = new List<NavEdge>();
                        l.Add(e);
                    }
            }
            return g.ByBlock = d.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray());
        }

        private static void Pairs(NavGraph g, List<string> nodes, bool main, Func<NavEdge, bool> reuse = null, System.Threading.Tasks.ParallelOptions opt = null)
        {
            opt = opt ?? NavThreads.Options;
            if (nodes.Count == 0) return;
            var set = new HashSet<string>(nodes);
            var cand = (main ? g.Edges.Where(i => !Bridged(i)) : g.Edges).Where(i => set.Contains(i.To)).ToList();
            var keep = new HashSet<NavEdge>(main && reuse != null ? cand.Where(reuse) : Enumerable.Empty<NavEdge>());
            System.Threading.Tasks.Parallel.ForEach(cand.Where(i => !keep.Contains(i)).ToList(), opt, i => { _ = i.P; });
            var into = cand.Where(i => keep.Contains(i) || i.P.End.Key() == i.To).ToLookup(i => i.To);
            var outsOf = nodes.Select(n => g.Out.TryGetValue(n, out var ol) ? ol.Where(o => !main || !Bridged(o)).ToList() : new List<NavEdge>()).ToArray();
            var work = nodes.SelectMany((n, k) => into[n].Select(i => (k, i))).ToArray();
            var arrive = g.Edges.Where(e => !main || !Bridged(e)).ToLookup(e => e.To);
            var land = arrive.SelectMany(l => l).ToDictionary(e => e, e => e.Land ?? NavEdge.Landing.Of(e.P.End));
            NavEdge Then(NavEdge r, NavEdge dflt)
            {
                NavPhys end = r.P.End; NavEdge best = dflt; float gap = dflt != null && land.TryGetValue(dflt, out var q0) ? NavGraph.Gap(q0, end) : float.MaxValue;
                foreach (NavEdge e in arrive[r.To]) { float d = NavGraph.Gap(land[e], end); if (d < gap) { gap = d; best = e; } }
                return best;
            }
            var res = new (List<NavGraph.Step> steps, int[] cells)[work.Length];
            int[] order = Enumerable.Range(0, work.Length).OrderBy(w => outsOf[work[w].k].Count > 0).ToArray();
            System.Threading.Tasks.Parallel.For(0, work.Length, opt, x =>
            {
                int w = order[x];
                var (k, i) = work[w]; string node = nodes[k]; var outs = outsOf[k];
                if (keep.Contains(i)) { res[w] = (g.Trials[i], null); return; }
                NavPhys end = i.P.End; var rec = Around(node); end.reads = rec;
                var poses = new Dictionary<int, Pose>(); var l = new List<NavGraph.Step>(); var calm = new Dictionary<NavEdge, Calm>();
                Calm C(NavEdge e) { if (!calm.TryGetValue(e, out Calm c)) calm[e] = c = new Calm(); return c; }
                var sure = new HashSet<string>();
                var seen = new Dictionary<(int, bool, NavMove, object, int, int), string>(); var posed = new Dictionary<int, Dictionary<int, Pose>>();
                string Redo(NavEdge e, bool align, NavPhys q, int at)
                {
                    var h = e.Move == null ? e.Hold ?? e.P.Keys[0] : default;
                    var key = (at, align, e.Move, (object)e.Kick, h.x, h.y);
                    if (seen.TryGetValue(key, out string to)) return to;
                    if (!posed.TryGetValue(at, out var ps)) posed[at] = ps = new Dictionary<int, Pose>();
                    return seen[key] = align ? AlignedTo(e, q, ps) : ReplayTo(e, q);
                }
                foreach (NavEdge o in outs)
                {
                    bool raw = o.Move == null || o.Move.Swim;
                    NavEdge Do(NavPhys from, Dictionary<int, Pose> ps) => raw ? Replay(o, from) : Aligned(o, from, ps);
                    string To(NavPhys from, int at) => Redo(o, !raw, from, at);
                    NavEdge r = Do(end, poses);
                    if (r == null || r.To == node || !Steady(node, end, r, To, false, C(r))) continue;
                    l.Add(new NavGraph.Step { o = r.To == o.To ? o : r, ticks = r.Ticks, to = r.To, next = Then(r, outs.Find(x => x.To == r.To)) });
                    if (!raw || Steady(node, end, r, To, true, C(r))) sure.Add(r.To);
                }
                var direct = (outs.Count == 0 ? Moves(node, f => end, false) : Dirs.Select(d => Hold(node, end, d.Item1, d.Item2))
                    .Concat(node[0] == 'C' || node[0] == 'K' ? NavMoves.For(node[0]).Select(mv => Replay(new NavEdge { From = node, Move = mv }, end)) : Enumerable.Empty<NavEdge>()))
                    .Append(Hold(node, end, 0, 0)).Where(r => r != null).ToList();
                foreach (var to in direct.Where(r => r.To != node).GroupBy(r => r.To))
                {
                    var ways = to.OrderBy(r => r.Ticks).ToList();
                    void Add(NavEdge r) => l.Add(new NavGraph.Step { o = r, ticks = r.Ticks, to = r.To, next = Then(r, outs.Find(o => o.To == r.To)) });
                    if (!l.Exists(s => s.to == to.Key) && ways.FirstOrDefault(r => Steady(node, end, r, (q, at) => Redo(r, false, q, at), false, C(r))) is NavEdge fast)
                    {
                        Add(fast);
                        if (Steady(node, end, fast, (q, at) => Redo(fast, false, q, at), true, C(fast))) sure.Add(to.Key);
                    }
                    if (l.Exists(s => s.to == to.Key) && !sure.Contains(to.Key) && ways.FirstOrDefault(r => Steady(node, end, r, (q, at) => Redo(r, false, q, at), true, C(r))) is NavEdge safe) Add(safe);
                }
                foreach (var st in l) Unrecord(st.o);
                res[w] = (l, rec.Blocks());
            });
            var got = nodes.Select(_ => new List<(NavEdge i, List<NavGraph.Step> steps, int[] cells)>()).ToArray();
            for (int w = 0; w < work.Length; w++) got[work[w].k].Add((work[w].i, res[w].steps, res[w].cells));
            for (int n = 0; n < nodes.Count; n++)
                foreach (var (i, steps, cells) in got[n])
                {
                    if (steps.Count > 0) g.After[i] = steps;
                    else if (main) g.After.Remove(i);
                    if (cells == null) continue;
                    if (main) g.Trials[i] = steps; else if (!g.Trials.ContainsKey(i)) g.Trials[i] = null;
                    g.Cont[nodes[n]] = NavReads.Union(g.Cont.TryGetValue(nodes[n], out var c) ? c : null, cells);
                }
        }

        private static bool Doable(NavEdge e, ILookup<string, NavEdge> arrive)
        {
            var arrivals = arrive[e.From].Where(i => i.P.End.Key() == e.From).ToList();
            return arrivals.Count == 0 || arrivals.Exists(i => Aligned(e, i.P.End, new Dictionary<int, Pose>())?.To == e.To);
        }

        private static void Bridge(NavGraph g, NavCat cat, Func<bool> stale = null, System.Threading.Tasks.ParallelOptions opt = null)
        {
            opt = opt ?? NavThreads.Options;
            var failed = new Dictionary<string, int[]>(g.Failed);
            var found = failed.ToDictionary(kv => kv.Key, kv => (NavEdge)null);
            var used = new HashSet<string>();
            for (int round = 0; round < 8; round++)
            {
                if (stale?.Invoke() == true) throw new OperationCanceledException();
                var nodes = new HashSet<string>(g.Out.Keys);
                var (from, into) = Core(g.Ix);
                var main = new HashSet<string>(from.Where(into.Contains));
                var cantEnter = new HashSet<string>(nodes.Where(n => !from.Contains(n)));
                var cantLeave = new HashSet<string>(nodes.Where(n => !into.Contains(n)));
                var added = new List<NavEdge>();
                foreach (var (src, dst, enter) in new[] { (main, cantEnter, true), (cantLeave, main, false) })
                {
                    var jobs = new List<(HashSet<string> goal, string[] keys)>();
                    foreach (var part in enter ? Parts(g, dst) : Parts(g, src))
                    {
                        var goal = enter ? part : dst;
                        var goalTiles = goal.Select(NavPose.Tile).ToList();
                        string tag = ">" + string.Join(",", goal.OrderBy(x => x).Take(3));
                        jobs.Add((goal, (enter ? src : part).OrderBy(n => goalTiles.Min(t => t.FloatDist(NavPose.Tile(n)))).Take(6).Select(n => n + tag).Where(k => !used.Contains(k)).ToArray()));
                    }
                    var arrive = g.Edges.ToLookup(x => x.To);
                    var tasks = jobs.SelectMany(j => j.keys.Select(k => (j.goal, k))).Where(t => !found.ContainsKey(t.k)).ToArray();
                    var got = new NavEdge[tasks.Length]; var seen = new int[tasks.Length][];
                    System.Threading.Tasks.Parallel.For(0, tasks.Length, opt, x =>
                    {
                        string n = tasks[x].k.Substring(0, tasks[x].k.IndexOf('>'));
                        got[x] = Search(cat, n, tasks[x].goal, new System.Random(n.Aggregate(17, (h, c) => h * 31 + c)), e => Doable(e, arrive), out seen[x]);
                    });
                    for (int x = 0; x < tasks.Length; x++) { found[tasks[x].k] = got[x]; if (got[x] == null) failed[tasks[x].k] = seen[x]; }
                    foreach (var j in jobs)
                        if (j.keys.FirstOrDefault(k => found[k] != null) is string k) { g.Add(found[k]); added.Add(found[k]); used.Add(k); }
                }
                if (added.Count == 0) break;
                Pairs(g, added.SelectMany(e => new[] { e.From, e.To }).Distinct().ToList(), false, null, opt);
            }
            g.Failed = failed;
        }

        private static (HashSet<string> from, HashSet<string> into) Core(NavGraph.Index ix)
        {
            int n = ix.before.Length;
            string Node(int v) => v < ix.edge.Length ? ix.edge[v].To : ix.node[v - ix.edge.Length];
            var next = new List<int>[n];
            for (int v = 0; v < n; v++) next[v] = new List<int>();
            for (int v = 0; v < n; v++) foreach (var (u, _, _) in ix.before[v]) next[u].Add(v);
            int[] index = Enumerable.Repeat(-1, n).ToArray(), low = new int[n]; var on = new bool[n];
            var stack = new Stack<int>(); var call = new Stack<(int v, int i)>(); int count = 0;
            List<int> core = null; int coreNodes = 0;
            for (int s = 0; s < n; s++)
            {
                if (index[s] >= 0) continue;
                index[s] = low[s] = count++; stack.Push(s); on[s] = true; call.Push((s, 0));
                while (call.Count > 0)
                {
                    var (v, i) = call.Pop();
                    if (i < next[v].Count)
                    {
                        call.Push((v, i + 1));
                        int w = next[v][i];
                        if (index[w] < 0) { index[w] = low[w] = count++; stack.Push(w); on[w] = true; call.Push((w, 0)); }
                        else if (on[w]) low[v] = Math.Min(low[v], index[w]);
                        continue;
                    }
                    if (call.Count > 0) { int p = call.Peek().v; low[p] = Math.Min(low[p], low[v]); }
                    if (low[v] != index[v]) continue;
                    var comp = new List<int>(); int x;
                    do { x = stack.Pop(); on[x] = false; comp.Add(x); } while (x != v);
                    int k = comp.Select(Node).Distinct().Count();
                    if (k > coreNodes) { core = comp; coreNodes = k; }
                }
            }
            HashSet<int> Flood(Func<int, IEnumerable<int>> step)
            {
                var seen = new HashSet<int>(core); var q = new Queue<int>(core);
                while (q.Count > 0) foreach (int w in step(q.Dequeue())) if (seen.Add(w)) q.Enqueue(w);
                return seen;
            }
            var ahead = Flood(v => next[v]); var back = Flood(v => ix.before[v].Select(b => b.u));
            return (new HashSet<string>(ahead.Select(Node)), new HashSet<string>(ix.node.Where(m => back.Contains(ix.nid[m]))));
        }

        private static IEnumerable<HashSet<string>> Parts(NavGraph g, HashSet<string> set)
        {
            var left = new HashSet<string>(set);
            var parts = new List<HashSet<string>>();
            var near = g.Edges.SelectMany(e => new[] { (e.From, e.To), (e.To, e.From) }).ToLookup(x => x.Item1, x => x.Item2);
            while (left.Count > 0)
            {
                var part = new HashSet<string>(); var q = new Queue<string>(); q.Enqueue(left.First());
                while (q.Count > 0)
                {
                    string u = q.Dequeue();
                    if (!left.Remove(u)) continue;
                    part.Add(u);
                    foreach (string v in near[u]) q.Enqueue(v);
                }
                if (part.Count >= 3) parts.Add(part);
            }
            return parts.OrderByDescending(p => p.Count);
        }

        private static NavEdge Search(NavCat cat, string from, HashSet<string> goal, System.Random rng, Func<NavEdge, bool> doable, out int[] cells)
        {
            char m = from[0]; IntVector2 at = NavPose.Tile(from);
            var rec = Around(from);
            var starts = new Dictionary<int, NavPhys>();
            NavEdge best = null;
            for (int n = 0; n < 5000 && !NavThreads.Stopping; n++)
            {
                int face = rng.Next(2) * 2 - 1, limit = best?.Move.Keys.Length ?? 160;
                if (!starts.TryGetValue(face, out NavPhys start)) { start = NavPhys.At(cat, m, at.x, at.y, face); start.reads = rec; starts[face] = start; }
                NavPhys p = start.Fork();
                var keys = new List<(int, int, bool)>();
                while (keys.Count < limit)
                {
                    int x = rng.Next(3) - 1, y = rng.Next(3) - 1, d = 1 + rng.Next(14); bool j = rng.Next(3) == 0;
                    string hit = null; bool lost = false;
                    for (int i = 0; i < d && keys.Count < limit && hit == null; i++)
                    {
                        keys.Add((x, y, j));
                        if (p.Step(x, y, j) < 0) { lost = true; break; }
                        if (goal.Contains(p.Key())) hit = "";
                    }
                    if (lost) break;
                    if (hit == null) continue;
                    var mv = new NavMove { Name = "连招", Keys = keys.ToArray(), Whole = true };
                    NavEdge e = Replay(new NavEdge { From = from, Move = mv }, start);
                    if (e != null && goal.Contains(e.To) && mv.Face == face && Robust(e) && doable(e)) best = e;
                    break;
                }
            }
            cells = rec.Blocks(); Unrecord(best);
            return best;
        }

        internal static List<NavEdge> Moves(string from, Func<int, NavPhys> start, bool bothFaces, bool merge = false, Lend pool = null)
        {
            char m = from?[0] ?? '\0';
            var found = new List<NavEdge>();
            Func<int, NavPhys> given = start;
            start = f => { NavPhys x = given(f); x.air = false; return x; };
            foreach (var (dx, dy) in Dirs)
            {
                NavEdge e = Hold(from, start(dx != 0 ? dx : 1), dx, dy);
                if (e != null && (!bothFaces || dx != 0 || Hold(from, start(-1), dx, dy)?.To == e.To)) found.Add(e);
            }
            if (from != null)
                foreach (NavMove mv in NavMoves.Npc(start(1).cat.Room, NavPose.Tile(from)))
                    if (Replay(new NavEdge { From = from, Move = mv }, start(1)) is NavEdge e) found.Add(e);
            if (NavMoves.Modes.IndexOf(m) < 0) return found;
            foreach (NavMove mv in NavMoves.For(m).Where(mv => mv.Whole || mv.Swim))
                if (Replay(new NavEdge { From = from, Move = mv }, start(mv.Face)) is NavEdge e) found.Add(e);
            var parts = new[] { 1, -1 }.SelectMany(face => { NavPhys s = start(face); return moveTrees[(m, face)].Kids.Select(k => (s, t: KeyTree.Only(k))); }).ToArray();
            if (!merge)
            {
                foreach (var (s, t) in parts) Walk(s, t, from, found, null, null, pool);
                return found;
            }
            var got = new (List<NavEdge> found, HashSet<(ulong, ulong, int)> seen)[parts.Length];
            System.Threading.Tasks.Parallel.For(0, parts.Length, NavThreads.Options, i =>
            {
                got[i] = (new List<NavEdge>(), new HashSet<(ulong, ulong, int)>());
                Walk(parts[i].s, parts[i].t, from, got[i].found, null, got[i].seen);
            });
            var seen = new HashSet<(ulong, ulong, int)>();
            for (int i = 0; i < parts.Length; i++)
            {
                if (!seen.Overlaps(got[i].seen)) { found.AddRange(got[i].found); seen.UnionWith(got[i].seen); }
                else Walk(parts[i].s, parts[i].t, from, found, null, seen);
            }
            return found;
        }

        private static readonly (int, int)[] Dirs = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) };

        private static NavEdge Hold(string from, NavPhys p, int dx, int dy) => Cycle(from, p, new[] { (dx, dy, false) }, null);

        private static NavEdge Cycle(string from, NavPhys p, (int x, int y, bool j)[] keys, NavMove move)
        {
            NavPhys start = p; p = p.Fork();
            var head = new List<Vector2>(); var foot = new List<Vector2>(); var pressed = new List<(int, int, bool)>();
            for (int t = 0; t < 120; t++)
            {
                var k = keys[t % keys.Length];
                if (p.Step(k.x, k.y, k.j) < 0) return null;
                head.Add(p.c0.pos); foot.Add(p.c1.pos); pressed.Add(k);
                string to = p.Key();
                if (to != null && to != from)
                    return NavEdge.Of(from, to, move, null, pressed.ToArray(), start, p, t + 1 + p.pipeTicks - start.pipeTicks, head.ToArray(), foot.ToArray());
            }
            return null;
        }

        internal static NavEdge Wait(string from, NavPhys start, int n)
        {
            NavPhys p = start.Fork(); var head = new Vector2[n]; var foot = new Vector2[n];
            for (int t = 0; t < n; t++)
            {
                if (p.Step(0, 0, false) < 0) return null;
                head[t] = p.c0.pos; foot[t] = p.c1.pos;
            }
            string to = p.Key();
            return to == null ? null : NavEdge.Of(from, to, null, null, new (int, int, bool)[n], start, p, n + p.pipeTicks - start.pipeTicks, head, foot);
        }

        internal static NavEdge Aligned(NavEdge e, NavPhys start, Dictionary<int, Pose> poses)
        {
            if (e.Move == null) return null;
            if (e.Move.Npc != null) return Replay(e, start);
            int face = e.Move.Face;
            Pose a;
            lock (poses) if (!poses.TryGetValue(face, out a)) poses[face] = a = Align(e.From, face, start);
            if (a == null) return null;
            NavEdge then = Replay(e, a.r);
            if (then == null) return null;
            NavPath x = then.P;
            NavEdge r = NavEdge.Of(e.From, then.To, e.Move, then.Kick, Join(a.keys, x.Keys), start, x.End, a.keys.Count + then.Ticks, Join(a.head, x.Head), Join(a.foot, x.Foot));
            r.Aligns = true;
            return r;
        }

        internal static T[] Join<T>(ICollection<T> a, ICollection<T> b) { var r = new T[a.Count + b.Count]; a.CopyTo(r, 0); b.CopyTo(r, a.Count); return r; }

        internal sealed class Pose { internal NavPhys r; internal List<(int, int, bool)> keys; internal List<Vector2> head, foot; }

        private static Pose Align(string node, int face, NavPhys start)
        {
            NavPhys r = start.Fork(); r.air = false;
            var keys = new List<(int, int, bool)>(); var head = new List<Vector2>(); var foot = new List<Vector2>();
            if (!NavDrive.Align(ref r, node, face, NavPhys.Offset(NavPhys.Shift(r.cat, node, face)), (k, h, f) => { keys.Add(k); head.Add(h); foot.Add(f); })) return null;
            return r.Key() != node ? null : new Pose { r = r, keys = keys, head = head, foot = foot };
        }

        internal static NavEdge Replay(NavEdge e, NavPhys start)
        {
            start.air = false;
            if (e.Move == null) { var k = e.Hold ?? e.P.Keys[0]; return Hold(e.From, start, k.x, k.y); }
            if (e.Move.Swim) return Cycle(e.From, start, e.Move.Keys, e.Move);
            if (e.Move.Whole)
            {
                NavPhys r = start.Fork(); var head = new List<Vector2>(); var foot = new List<Vector2>();
                if (e.Move.Npc is IntVector2 dst && !(r.Foot == NavPose.Tile(e.From) && r.EnterNpc(NavPose.Tile(e.From), dst))) return null;
                string to = r.Run(e.Move.Keys, null, head, foot, true);
                return to == null || to == e.From ? null : NavEdge.Of(e.From, to, e.Move, null, Join(e.Move.Keys, new (int, int, bool)[head.Count - e.Move.Keys.Length]), start, r, head.Count + r.pipeTicks - start.pipeTicks, head.ToArray(), foot.ToArray());
            }
            var found = new List<NavEdge>();
            KeyTree path = e.Move.Line ?? System.Threading.Interlocked.CompareExchange(ref e.Move.Line, KeyTree.Of(new[] { (e.Move.Keys, e.Move, ((int, int, bool)[])null) }), null) ?? e.Move.Line;
            Walk(start, path, e.From, found, e.Kick == null ? noKicks : kickLines[e.Kick]);
            return found.FirstOrDefault(f => f.Kick == e.Kick);
        }

        private static string ReplayTo(NavEdge e, NavPhys start)
        {
            start.air = false;
            if (e.Move == null) { var k = e.Hold ?? e.P.Keys[0]; return CycleTo(e.From, start, new[] { (k.x, k.y, false) }); }
            if (e.Move.Swim) return CycleTo(e.From, start, e.Move.Keys);
            if (e.Move.Whole)
            {
                NavPhys r = start.Fork();
                if (e.Move.Npc is IntVector2 dst && !(r.Foot == NavPose.Tile(e.From) && r.EnterNpc(NavPose.Tile(e.From), dst))) return null;
                string to = r.Run(e.Move.Keys, null, null, null, true);
                return to == null || to == e.From ? null : to;
            }
            KeyTree path = e.Move.Line ?? System.Threading.Interlocked.CompareExchange(ref e.Move.Line, KeyTree.Of(new[] { (e.Move.Keys, e.Move, ((int, int, bool)[])null) }), null) ?? e.Move.Line;
            return WalkTo(start, path, e.From, e.Kick == null ? noKicks : kickLines[e.Kick], e.Kick);
        }

        private static string AlignedTo(NavEdge e, NavPhys start, Dictionary<int, Pose> poses)
        {
            if (e.Move == null) return null;
            if (e.Move.Npc != null) return ReplayTo(e, start);
            int face = e.Move.Face;
            if (!poses.TryGetValue(face, out Pose a)) poses[face] = a = Align(e.From, face, start);
            return a == null ? null : ReplayTo(e, a.r);
        }

        private static string CycleTo(string from, NavPhys p, (int x, int y, bool j)[] keys)
        {
            p = p.Fork();
            for (int t = 0; t < 120; t++)
            {
                var k = keys[t % keys.Length];
                if (p.Step(k.x, k.y, k.j) < 0) return null;
                string to = p.Key();
                if (to != null && to != from) return to;
            }
            return null;
        }

        // 须和 Walk 同一深度优先次序
        private static string WalkTo(NavPhys start, KeyTree root, string from, KeyTree kicks, (int x, int y, bool j)[] want)
        {
            var (todo, at, mates) = spareTo ?? (new Stack<(KeyTree t, int i, NavMove move, int flip, bool touched, int depth)>(), new NavPhys[MaxDepth + 1], new NavPhys.Mate[MaxDepth + 1][]);
            spareTo = null;
            todo.Clear();
            at[0] = start;
            todo.Push((root, 0, null, 1, false, 0));
            try
            {
                while (todo.Count > 0)
                {
                    var (t, i, move, flip, touched, depth) = todo.Pop();
                    if (i == t.Kids.Count) continue;
                    todo.Push((t, i + 1, move, flip, touched, depth));
                    KeyTree c = t.Kids[i];
                    ref NavPhys q = ref at[depth + 1];
                    at[depth].ForkTo(ref q, mates[depth + 1]); mates[depth + 1] = q.others;
                    int st = q.Step(c.Key.x * flip, c.Key.y, c.Key.j);
                    if (st > 0)
                    {
                        string to = q.Key();
                        if (to != from && (move == null ? null : c.Kick) == want) return to;
                    }
                    else if (st == 0 && depth < MaxDepth - 1)
                    {
                        todo.Push((c, 0, move, flip, touched || q.Kickable, depth + 1));
                        if (move == null && !touched && q.Kickable) todo.Push((kicks ?? kickTree, 0, c.Move, Math.Sign(q.canWallJump), true, depth + 1));
                    }
                }
                return null;
            }
            finally { todo.Clear(); spareTo = (todo, at, mates); }
        }
        [ThreadStatic] private static (Stack<(KeyTree t, int i, NavMove move, int flip, bool touched, int depth)>, NavPhys[], NavPhys.Mate[][])? spareTo;

        private static readonly Dictionary<(int x, int y, bool j)[], KeyTree> kickLines = NavMoves.Kicks.ToDictionary(k => k, k => KeyTree.Of(new[] { (k, (NavMove)null, k) }));
        private static readonly KeyTree noKicks = new KeyTree();

        internal sealed class KeyTree
        {
            internal (int x, int y, bool j) Key;
            internal NavMove Move;
            internal (int x, int y, bool j)[] Kick;
            internal readonly List<KeyTree> Kids = new List<KeyTree>();
            internal int Id;

            internal KeyTree Number(Dictionary<string, int> ids) { Content(ids); return this; }

            internal static KeyTree Only(KeyTree k) { var t = new KeyTree(); t.Kids.Add(k); return t; }

            private int Content(Dictionary<string, int> ids)
            {
                string c = string.Join(",", Kids.Select(k => k.Key + "#" + k.Content(ids)));
                if (!ids.TryGetValue(c, out Id)) ids[c] = Id = ids.Count;
                return Id;
            }

            internal static KeyTree Of(IEnumerable<((int x, int y, bool j)[] keys, NavMove move, (int x, int y, bool j)[] kick)> all)
            {
                var root = new KeyTree();
                foreach (var (keys, move, kick) in all)
                {
                    KeyTree t = root;
                    foreach (var k in keys)
                    {
                        KeyTree next = t.Kids.Find(c => c.Key == k);
                        if (next == null) { next = new KeyTree { Key = k, Move = move, Kick = kick }; t.Kids.Add(next); }
                        t = next;
                    }
                }
                return root;
            }
        }

        private static readonly Dictionary<string, int> treeIds = new Dictionary<string, int>();
        private static readonly Dictionary<(char, int), KeyTree> moveTrees = NavMoves.Modes.SelectMany(m => new[] { 1, -1 }.Select(f => (m, f)))
            .ToDictionary(k => k, k => KeyTree.Of(NavMoves.For(k.m).Where(mv => mv.Face == k.f && !mv.Whole && !mv.Swim).Select(mv => (mv.Keys, mv, ((int, int, bool)[])null))).Number(treeIds));
        private static readonly KeyTree kickTree = KeyTree.Of(NavMoves.Kicks.Select(k => (k, (NavMove)null, k))).Number(treeIds);
        private static IEnumerable<(Vector2 d, Vector2 dv)> Nudges(string node)
        {
            Vector2 along = "PTV".IndexOf(node[0]) >= 0 ? Vector2.up : Vector2.right, across = new Vector2(along.y, along.x);
            foreach (float k in new[] { 1f, -1f })
            {
                yield return (along * (k * NavDrive.AlignOk), Vector2.zero);
                yield return (across * (k * NavDrive.Drift), Vector2.zero);
                yield return (Vector2.zero, Vector2.up * (k * 0.5f));
            }
        }
        private static Vector2[] Span(string node, NavPhys s)
        {
            char m = node[0];
            bool up = "PVW".IndexOf(m) >= 0 || (m == 'C' || m == 'K') && Mathf.Abs(s.c0.pos.y - s.c1.pos.y) > Mathf.Abs(s.c0.pos.x - s.c1.pos.x);
            if (!up && "GHSC".IndexOf(m) < 0) return new Vector2[0];
            Vector2 at = NavPose.HeadNamed(m) ? s.c0.pos : s.c1.pos;
            float v = up ? at.y : at.x, low = Mathf.Floor(v / 20f) * 20f;
            return new[] { low + 1f - v, low + 19f - v }.Select(d => up ? new Vector2(0f, d) : new Vector2(d, 0f)).ToArray();
        }

        private sealed class Calm { internal bool? nudge, span, tide; }

        private static bool Steady(string node, NavPhys end, NavEdge r, Func<NavPhys, int, string> redo, bool span, Calm m)
        {
            if (r.Move != null && r.Move.Swim || node[0] == 'D') return true;
            if (m.nudge == null) m.nudge = Nudged(node, end, r, redo);
            if (!m.nudge.Value) return false;
            if (span && m.span == null) m.span = Spanned(node, end, r, redo);
            if (span && !m.span.Value) return false;
            if (m.tide == null) m.tide = Tided(end, r, redo);
            return m.tide.Value;
        }

        private static bool Nudged(string node, NavPhys end, NavEdge r, Func<NavPhys, int, string> redo)
        {
            int at = 0;
            foreach (var (d, dv) in Nudges(node))
            {
                NavPhys q = end.Fork(); q.Nudge(d, dv);
                if (redo(q, at++) != r.To) return false;
            }
            return true;
        }

        private static bool Spanned(string node, NavPhys end, NavEdge r, Func<NavPhys, int, string> redo)
        {
            int at = 10;
            foreach (Vector2 d in Span(node, end))
            {
                NavPhys q = end.Fork(); q.Nudge(d, Vector2.zero);
                if (q.Key() == node && redo(q, at) != r.To) return false;
                at++;
            }
            return true;
        }

        private static bool Tided(NavPhys end, NavEdge r, Func<NavPhys, int, string> redo)
        {
            int at = 20;
            foreach (float tide in Tides(r))
            {
                NavPhys q = end.Fork(); q.tide = tide;
                if (redo(q, at++) != r.To) return false;
            }
            return true;
        }

        private static float[] Tides(NavEdge e) => e.P.Sure < e.P.Head.Length && e.P.Start.cat.Tide > 0f ? new[] { e.P.Start.cat.Tide, -e.P.Start.cat.Tide } : new float[0];

        private static bool Robust(NavEdge e)
        {
            NavPhys s0 = e.P.Start;
            if (e.P.End.guessAge > 0)
            {
                foreach (float r in new[] { -1f, -0.5f, 0.5f, 1f })
                {
                    NavPhys q = s0; q.push = r;
                    if (ReplayTo(e, q) != e.To) return false;
                }
                for (int s = 1; s <= 5; s++)
                {
                    NavPhys q = s0; q.turnSeed = s;
                    if (ReplayTo(e, q) != e.To) return false;
                }
            }
            if (e.Move == null || e.Move.Swim) return true;
            string rest = s0.Fork().Run(e.Move.Keys, e.Kick, null, null, e.Move.Whole);
            if (rest == null) return false;
            foreach (var (d, dv) in Nudges(e.From))
            {
                NavPhys q = s0.Fork(); q.Nudge(d, dv);
                if (q.Run(e.Move.Keys, e.Kick, null, null, e.Move.Whole) != rest) return false;
            }
            bool byHead = "PHV".IndexOf(e.From[0]) >= 0;
            foreach (float d in new[] { NavDrive.AlignOk, -NavDrive.AlignOk })
            {
                NavPhys q = s0.Fork();
                if (byHead) { q.c1.pos.x += d; q.c1.lastPos.x += d; } else { q.c0.pos.x += d; q.c0.lastPos.x += d; }
                if (q.Run(e.Move.Keys, e.Kick, null, null, e.Move.Whole) != rest) return false;
            }
            foreach (float tide in Tides(e))
            {
                NavPhys q = s0.Fork(); q.tide = tide;
                if (q.Run(e.Move.Keys, e.Kick, null, null, e.Move.Whole) != rest) return false;
            }
            IntVector2 t = NavPose.Tile(e.From);
            NavPhys turned = NavPhys.At(s0.cat, e.From[0], t.x, t.y, e.Move.Face, -e.Move.Face); turned.reads = s0.reads;
            if (turned.Run(e.Move.Keys, e.Kick, null, null, e.Move.Whole) != rest) return false;
            return true;
        }

        internal sealed class Lend
        {
            [ThreadStatic] private static Lend mine;
            internal static Lend Mine => mine ?? (mine = new Lend());
            private readonly Dictionary<int, Stack<(int, int, bool)[]>> keys = new Dictionary<int, Stack<(int, int, bool)[]>>();
            private readonly Dictionary<int, Stack<Vector2[]>> pos = new Dictionary<int, Stack<Vector2[]>>();
            private readonly List<NavEdge> lent = new List<NavEdge>();
            private static T[] Take<T>(Dictionary<int, Stack<T[]>> d, List<T> from)
            {
                T[] a = d.TryGetValue(from.Count, out var st) && st.Count > 0 ? st.Pop() : new T[from.Count];
                from.CopyTo(a);
                return a;
            }
            private static void Give<T>(Dictionary<int, Stack<T[]>> d, T[] a) { if (!d.TryGetValue(a.Length, out var st)) d[a.Length] = st = new Stack<T[]>(); st.Push(a); }
            internal NavEdge Of(string from, string to, NavMove move, (int x, int y, bool j)[] kick, List<(int, int, bool)> k, NavPhys start, NavPhys end, int ticks, List<Vector2> head, List<Vector2> foot)
            {
                NavEdge e = NavEdge.Of(from, to, move, kick, Take(keys, k), start, end, ticks, Take(pos, head), Take(pos, foot));
                lent.Add(e);
                return e;
            }
            internal void Keep(IEnumerable<NavEdge> kept)
            {
                var keep = new HashSet<NavEdge>(kept);
                foreach (NavEdge e in lent)
                    if (!keep.Contains(e)) { NavPath x = e.Done; Give(keys, x.Keys); Give(pos, x.Head); Give(pos, x.Foot); }
                lent.Clear();
            }
        }

        private sealed class Track
        {
            internal readonly List<(int, int, bool)> Keys = new List<(int, int, bool)>();
            internal readonly List<Vector2> Head = new List<Vector2>(), Foot = new List<Vector2>();
        }

        private static void Walk(NavPhys start, KeyTree root, string from, List<NavEdge> found, KeyTree kicks = null, HashSet<(ulong, ulong, int)> seen = null, Lend pool = null)
        {
            var (rec, todo, at, mates) = spare ?? (new Track(), new Stack<(KeyTree t, int i, NavMove move, int flip, bool touched, int depth)>(), new NavPhys[MaxDepth + 1], new NavPhys.Mate[MaxDepth + 1][]);
            spare = null;
            rec.Keys.Clear(); rec.Head.Clear(); rec.Foot.Clear(); todo.Clear();
            at[0] = start;
            todo.Push((root, 0, null, 1, false, 0));
            try { while (todo.Count > 0)
            {
                var (t, i, move, flip, touched, depth) = todo.Pop();
                if (i == t.Kids.Count) continue;
                todo.Push((t, i + 1, move, flip, touched, depth));
                KeyTree c = t.Kids[i];
                rec.Keys.RemoveRange(depth, rec.Keys.Count - depth); rec.Head.RemoveRange(depth, rec.Head.Count - depth); rec.Foot.RemoveRange(depth, rec.Foot.Count - depth);
                ref NavPhys q = ref at[depth + 1];
                at[depth].ForkTo(ref q, mates[depth + 1]); mates[depth + 1] = q.others;
                var key = (c.Key.x * flip, c.Key.y, c.Key.j);
                int st = q.Step(key.Item1, key.Item2, key.Item3);
                if (seen != null && depth % 4 == 3)
                {
                    var (a, b) = NavHash.Of(q);
                    if (!seen.Add((a, b, c.Id * 8 + (flip > 0 ? 1 : 0) + (touched ? 2 : 0) + (move == null ? 4 : 0)))) continue;
                }
                rec.Keys.Add(key); rec.Head.Add(q.c0.pos); rec.Foot.Add(q.c1.pos);
                NavMove mv = move ?? c.Move;
                if (st > 0)
                {
                    string to = q.Key();
                    if (to != from)
                    {
                        NavPhys end = q; if (end.others != null) end.others = (NavPhys.Mate[])end.others.Clone();
                        var kick = move == null ? null : c.Kick;
                        int ticks = depth + 1 + q.pipeTicks - start.pipeTicks;
                        found.Add(pool != null ? pool.Of(from, to, mv, kick, rec.Keys, start, end, ticks, rec.Head, rec.Foot) : NavEdge.Of(from, to, mv, kick, rec.Keys.ToArray(), start, end, ticks, rec.Head.ToArray(), rec.Foot.ToArray()));
                    }
                }
                else if (st == 0 && depth < MaxDepth - 1)
                {
                    todo.Push((c, 0, move, flip, touched || q.Kickable, depth + 1));
                    if (move == null && !touched && q.Kickable) todo.Push((kicks ?? kickTree, 0, c.Move, Math.Sign(q.canWallJump), true, depth + 1));
                }
            } }
            finally { todo.Clear(); spare = (rec, todo, at, mates); }
        }
        private const int MaxDepth = 200;
        [ThreadStatic] private static (Track, Stack<(KeyTree t, int i, NavMove move, int flip, bool touched, int depth)>, NavPhys[], NavPhys.Mate[][])? spare;
    }
}
