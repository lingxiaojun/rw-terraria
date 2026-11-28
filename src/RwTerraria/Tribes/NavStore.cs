using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 导航图存成文件：只存骨架，逐拍轨迹用到时重放。
    internal static class NavStore
    {
        private const int Format = 30;
        private const int PresetDeep = 3000;

        private const int Count = 0, Mode = 1, X = 2, Y = 3, Box = 4, From = 5, Pose = 6, Align = 7, Of = 8, Steps = 9, Ref = 10, Dt = 11, Gone = 12, Est = 13, EstF = 14, Live = 15;
        private const int Move = 16, Npc = 16, Keys = 17, Kick = 18, To = 19, Ticks = 20, Len = 21, Hot = 22, Danger = 23, Inline = 8, Kind = Move + 2 * Inline, Rep = Kind + 1;
        private const int SpanAt = Rep + 1, Area = Rep + 2, TrialOf = Rep + 3, TrialHas = Rep + 4, FailKey = Rep + 5, ReachF = Rep + 6, Trace = Rep + 7, RunsAt = Rep + 8, FeetAt = Rep + 10, Next = Rep + 12, HaltAt = Rep + 13, HaltHas = Rep + 14, CrossAt = Rep + 15, CrossF = Rep + 16, Cols = Rep + 17;

        internal static void Save(NavGraph g, NavCat cat, string path)
        {
            if (g.Edges.Any(e => !e.Bound)) throw new InvalidOperationException("saving an unbound graph");
            var w = new Writer(); var zone = NavWorms.Zone(cat.Room, Mathf.Max(cat.Rad0, cat.Rad1));
            var edges = g.Edges.ToList();
            var eid = new Dictionary<NavEdge, int>();
            for (int i = 0; i < edges.Count; i++) eid[edges[i]] = i;
            var inline = new List<(NavEdge parent, NavEdge o)>();
            foreach (var kv in g.After) foreach (var st in kv.Value) if (!eid.ContainsKey(st.o)) inline.Add((kv.Key, st.o));
            bool Storable(NavEdge i, List<NavGraph.Step> l) => l.All(st => st.to == st.o.To && st.ticks == (int)st.ticks && (eid.ContainsKey(st.o) || st.o.From == i.To && (int)st.ticks == st.o.Ticks));
            int Has(NavEdge i, List<NavGraph.Step> l) => l == null || !Storable(i, l) ? 0 : l.Count == 0 ? 1
                : g.After.TryGetValue(i, out var now) && now.Count == l.Count && now.Select((x, j) => x.o == l[j].o && x.ticks == l[j].ticks && x.to == l[j].to).All(b => b) ? 2 : 3;
            var tried = g.Trials.Select(kv => (i: kv.Key, steps: kv.Value, has: Has(kv.Key, kv.Value))).ToList();

            var boxes = new Dictionary<string, Rect>();
            foreach (NavEdge e in edges.Concat(inline.Select(x => x.o)))
            {
                Rect b = NavGen.Exact(e);
                boxes[e.From] = boxes.TryGetValue(e.From, out Rect r) ? Rect.MinMaxRect(Mathf.Min(r.xMin, b.xMin), Mathf.Min(r.yMin, b.yMin), Mathf.Max(r.xMax, b.xMax), Mathf.Max(r.yMax, b.yMax)) : b;
            }
            var names = Sorted(edges.Concat(inline.Select(x => x.o)).Concat(tried.Where(t => t.has == 3).SelectMany(t => t.steps.Select(st => st.o))).SelectMany(e => new[] { e.From, e.To }));
            var nid = new Dictionary<string, int>();
            for (int i = 0; i < names.Count; i++) nid[names[i]] = i;

            w.U(Count, names.Count); w.U(Count, edges.Count); w.U(Count, g.After.Count);
            Names(w, names);
            foreach (string n in names)
            {
                if (!boxes.TryGetValue(n, out Rect b)) { w.U(Box, 0); continue; }
                IntVector2 t = NavPose.Tile(n); int x0 = Mathf.FloorToInt(b.xMin), y0 = Mathf.FloorToInt(b.yMin);
                w.U(Box, 1); w.I(Box, x0 - t.x * 20); w.I(Box, y0 - t.y * 20); w.U(Box, Mathf.CeilToInt(b.xMax) - x0); w.U(Box, Mathf.CeilToInt(b.yMax) - y0);
            }
            int last = 0;
            for (int i = 0; i < edges.Count; i++)
            {
                NavEdge e = edges[i];
                w.I(From, nid[e.From] - last); last = nid[e.From];
                w.B(Pose, PoseOf(e, cat));
                Edge(w, 0, e, nid, zone);
                w.N(Trace, (int)NavGen.Print(e));
            }
            var seen = new Dictionary<string, Dictionary<string, int>>();
            var arrive = edges.ToLookup(e => e.To);
            // 0 是缺省（本节点出边里去同一节点的那条），否则是进入该节点的图边序号 + 1
            void Then(NavEdge i, NavGraph.Step st)
            {
                NavEdge dflt = g.Out.TryGetValue(i.To, out var ol) ? ol.Find(x => x.To == st.to) : null;
                w.U(Next, st.next == dflt ? 0 : arrive[st.to].ToList().IndexOf(st.next) + 1);
            }
            void Put(NavEdge i, List<NavGraph.Step> l)
            {
                if (!Storable(i, l)) throw new InvalidOperationException($"steps after {i.From}>{i.To} can't be stored");
                w.U(Steps, l.Count);
                var from = g.From(i.To).ToList();
                if (!seen.TryGetValue(i.To, out var table)) seen[i.To] = table = new Dictionary<string, int>();
                int prev = 0;
                foreach (var st in l)
                {
                    Then(i, st);
                    int li = from.IndexOf(st.o);
                    if (li >= 0) { w.B(Kind, 0); w.I(Ref, li + 1 - prev); prev = li + 1; w.I(Dt, (int)st.ticks - st.o.Ticks); continue; }
                    if (eid.TryGetValue(st.o, out int gi)) { w.B(Kind, 1); w.U(Ref, gi); w.I(Dt, (int)st.ticks - st.o.Ticks); continue; }
                    var one = new Writer(); one.B(Align, st.o.Aligns ? 1 : 0); Edge(one, Inline, st.o, nid, zone);
                    string same = one.Key();
                    if (table.TryGetValue(same, out int at)) { w.B(Kind, 3); w.U(Rep, at); continue; }
                    table[same] = table.Count;
                    w.B(Kind, 2); w.B(Align, st.o.Aligns ? 1 : 0); Edge(w, Inline, st.o, nid, zone);
                }
            }
            int lastOf = 0;
            foreach (var kv in g.After) { int k = eid[kv.Key]; w.I(Of, k - lastOf); lastOf = k; Put(kv.Key, kv.Value); }
            var gone = Sorted(g.Drowned);
            w.U(Count, gone.Count); Names(w, gone, Gone);
            // 按原样的先后存
            foreach (var d in new[] { g.Span, g.Cont })
            {
                var keys = d.Keys.ToList();
                w.U(Count, keys.Count); Names(w, keys, SpanAt);
                foreach (string n in keys) Cells(w, d[n], NavPose.Tile(n));
            }
            w.U(Count, tried.Count); int lastTrial = 0;
            foreach (var t in tried)
            {
                int k = eid[t.i]; w.I(TrialOf, k - lastTrial); lastTrial = k;
                w.B(TrialHas, t.has); if (t.has == 3) Put(t.i, t.steps);
            }
            w.U(Count, g.Failed.Count);
            foreach (var kv in g.Failed)
            {
                w.U(FailKey, kv.Key.Length); foreach (char ch in kv.Key) w.U(FailKey, ch);
                Cells(w, kv.Value, NavPose.Tile(kv.Key.Substring(0, kv.Key.IndexOf('>'))));
            }
            Presets(w, g, cat, edges.Concat(inline.Select(x => x.o)).Select((e, i) => (e, i)).ToDictionary(x => x.e, x => x.i));
            var halts = g.Halts.ToList();
            w.U(Count, halts.Count); int lastHalt = 0;
            foreach (string n in halts)
            {
                NavEdge s = g.Stop(n);
                w.I(HaltAt, nid[n] - lastHalt); lastHalt = nid[n]; w.B(HaltHas, s == null ? 0 : 1);
                if (s != null) Edge(w, Inline, s, nid, zone);
            }
            // 穿房平均拍数连同算它时的出口和计价存下，读时对得上才用
            var doors = CatRoute.Exits(cat.Room).Select(e => e.door).ToList();
            w.U(CrossAt, doors.Count); foreach (IntVector2 d in doors) { w.I(CrossAt, d.x); w.I(CrossAt, d.y); }
            w.F(CrossF, CatHunt.W("clutchTick")); w.F(CrossF, CatRoute.CrossOf(g, cat.Room, doors) ?? float.NaN);

            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream f = File.Create(tmp)) w.Save(f, Hash(cat), Worms(cat.Room));
            try { if (File.Exists(path)) File.Delete(path); File.Move(tmp, path); }
            catch { File.Delete(tmp); throw; }
        }

        private static void Cells(Writer w, int[] blocks, IntVector2 t)
        {
            w.U(Area, blocks.Length); int x = t.x >> 2, y = t.y >> 2;
            foreach (int b in blocks) { int bx = b >> 16, by = (short)(b & 0xffff); w.I(Area, bx - x); w.I(Area, by - y); x = bx; y = by; }
        }

        private static int[] Cells(Reader r, IntVector2 t)
        {
            var a = new int[r.U(Area)]; int x = t.x >> 2, y = t.y >> 2;
            for (int k = 0; k < a.Length; k++) { x += r.I(Area); y += r.I(Area); a[k] = NavReads.Key(x, y); }
            return a;
        }

        private static List<string> Sorted(IEnumerable<string> names) => names.Distinct().OrderBy(n => n[0]).ThenBy(n => NavPose.Tile(n).x).ThenBy(n => NavPose.Tile(n).y).ToList();

        private static void Names(Writer w, List<string> names, int col = -1)
        {
            int x = 0, y = 0;
            foreach (string n in names)
            {
                IntVector2 t = NavPose.Tile(n);
                w.B(col < 0 ? Mode : col, n[0]); w.I(col < 0 ? X : col, t.x - x); w.I(col < 0 ? Y : col, t.y - y); x = t.x; y = t.y;
            }
        }

        private static string[] Names(Reader r, int count, int col = -1)
        {
            var names = new string[count]; int x = 0, y = 0;
            for (int i = 0; i < count; i++)
            {
                char m = (char)r.B(col < 0 ? Mode : col); x += r.I(col < 0 ? X : col); y += r.I(col < 0 ? Y : col);
                names[i] = NavPose.Name(m, new IntVector2(x, y));
            }
            return names;
        }

        private static int PoseOf(NavEdge e, NavCat cat)
        {
            IntVector2 at = NavPose.Tile(e.From);
            NavPhys st = e.Start;
            int pose = 3;
            foreach (int f in new[] { 1, -1 })
                foreach (int a in new[] { 1, -1 })
                {
                    NavPhys s = NavPhys.At(cat, e.From[0], at.x, at.y, f, a);
                    if (s.c0.pos == st.c0.pos && s.c1.pos == st.c1.pos && s.flip == st.flip) pose = (f > 0 ? 2 : 0) + (a > 0 ? 1 : 0);
                }
            return pose;
        }

        private static void Edge(Writer w, int c, NavEdge e, Dictionary<string, int> nid, HashSet<int> zone)
        {
            int mi = e.Move == null ? -1 : NavMoves.For(e.From[0]).IndexOf(e.Move);
            w.I(Move + c, e.Move == null ? -1 : mi >= 0 ? mi : e.Move.Npc != null ? -3 : -2);
            if (e.Move?.Npc is IntVector2 to) { w.I(Npc + c, to.x); w.I(Npc + c, to.y); }
            var keys = e.Move == null ? new[] { e.Hold ?? e.P.Keys[0] } : mi < 0 && e.Move.Npc == null ? e.Move.Keys : null;
            if (keys != null) { w.U(Keys + c, keys.Length); foreach (var k in keys) w.B(Keys + c, (k.x + 1) * 6 + (k.y + 1) * 2 + (k.j ? 1 : 0)); }
            if (c == 0 && e.Move != null && mi < 0 && e.Move.Npc == null) { w.F(ReachF, e.Reach.xMin); w.F(ReachF, e.Reach.yMin); w.F(ReachF, e.Reach.xMax); w.F(ReachF, e.Reach.yMax); }
            w.I(Kick + c, e.Kick == null ? -1 : Array.IndexOf(NavMoves.Kicks, e.Kick));
            w.I(To + c, nid[e.To] - nid[e.From]); w.U(Ticks + c, e.Ticks); w.I(Len + c, e.Len - e.Ticks);
            float d = e.Bound ? e.Danger : float.NaN;
            w.B(Hot + c, Bits(d) != 0 ? 1 : 0); if (Bits(d) != 0) w.F(Danger + c, d);
            // 经过的格存下来，省得读进来逐条重放
            Cells(w, RunsAt + (c == 0 ? 0 : 1), e.Runs, NavPose.Tile(e.From));
            bool far = zone != null && Far(e, zone);
            if (far && e.Danger > 0f) Say($"{e.From}>{e.To}: outside the worm zone but danger {e.Danger} (zone bound too small)");
            Offsets(w, FeetAt + (c == 0 ? 0 : 1), e.Runs, far ? new int[0] : e.Feet);
        }

        private static bool Far(NavEdge e, HashSet<int> zone)
        {
            for (int i = 0; i < e.Runs.Length; i += 2) if (zone.Contains(e.Runs[i])) return false;
            for (int i = 0; i < e.Feet.Length; i += 2) if (zone.Contains(e.Feet[i])) return false;
            return true;
        }

        // 脚格按相对同一拍头格的偏移逐拍连续计；离虫草远的边记 0 段
        private static void Offsets(Writer w, int col, int[] head, int[] foot)
        {
            if (foot.Length == 0) { w.U(col, 0); return; }
            int[] h = PerTick(head), f = PerTick(foot);
            var l = new List<(int dx, int dy, int n)>();
            for (int t = 0; t < h.Length; t++)
            {
                int dx = (short)(f[t] & 0xFFFF) - (short)(h[t] & 0xFFFF), dy = (f[t] >> 16) - (h[t] >> 16);
                if (l.Count > 0 && l[l.Count - 1].dx == dx && l[l.Count - 1].dy == dy) l[l.Count - 1] = (dx, dy, l[l.Count - 1].n + 1);
                else l.Add((dx, dy, 1));
            }
            w.U(col, l.Count);
            foreach (var (dx, dy, n) in l) { w.I(col, dx); w.I(col, dy); w.U(col, n); }
        }

        private static int[] Feet(Reader r, int col, int[] head)
        {
            int count = r.U(col);
            if (count == 0) return new int[0];
            int[] h = PerTick(head); var f = new int[h.Length]; int t = 0;
            for (int k = count; k > 0; k--)
            {
                int dx = r.I(col), dy = r.I(col), n = r.U(col);
                for (; n > 0; n--, t++) f[t] = ((short)(h[t] & 0xFFFF) + dx) & 0xFFFF | ((h[t] >> 16) + dy) << 16;
            }
            var runs = new List<int>();
            foreach (int c in f) { if (runs.Count > 0 && runs[runs.Count - 2] == c) runs[runs.Count - 1]++; else { runs.Add(c); runs.Add(1); } }
            return runs.ToArray();
        }

        private static int[] PerTick(int[] runs)
        {
            int n = 0; for (int i = 1; i < runs.Length; i += 2) n += runs[i];
            var t = new int[n]; int k = 0;
            for (int i = 0; i < runs.Length; i += 2) for (int j = 0; j < runs[i + 1]; j++) t[k++] = runs[i];
            return t;
        }

        private static void Cells(Writer w, int col, int[] runs, IntVector2 prev)
        {
            w.U(col, runs.Length / 2);
            for (int i = 0; i < runs.Length; i += 2)
            {
                var cell = new IntVector2((short)(runs[i] & 0xFFFF), runs[i] >> 16);
                w.I(col, cell.x - prev.x); w.I(col, cell.y - prev.y); w.U(col, runs[i + 1]); prev = cell;
            }
        }

        private static int[] Cells(Reader r, int col, IntVector2 prev)
        {
            var runs = new int[2 * r.U(col)];
            for (int i = 0; i < runs.Length; i += 2)
            {
                prev = new IntVector2(prev.x + r.I(col), prev.y + r.I(col));
                runs[i] = prev.x & 0xFFFF | prev.y << 16; runs[i + 1] = r.U(col);
            }
            return runs;
        }

        private static NavEdge Edge(Reader r, int c, string from, string[] names, int fi, NavCat cat)
        {
            int mi = r.I(Move + c);
            IntVector2? npc = mi == -3 ? new IntVector2(r.I(Npc + c), r.I(Npc + c)) : (IntVector2?)null;
            (int x, int y, bool j)[] keys = null;
            if (mi == -1 || mi == -2)
            {
                keys = new (int, int, bool)[r.U(Keys + c)];
                for (int k = 0; k < keys.Length; k++) { int v = r.B(Keys + c); keys[k] = (v / 6 - 1, v % 6 / 2 - 1, v % 2 == 1); }
            }
            Rect? reach = c == 0 && mi == -2 ? Rect.MinMaxRect(r.F(ReachF), r.F(ReachF), r.F(ReachF), r.F(ReachF)) : (Rect?)null;
            int ki = r.I(Kick + c);
            var e = new NavEdge
            {
                From = from, Kick = ki >= 0 ? NavMoves.Kicks[ki] : null,
                Move = mi >= 0 ? NavMoves.For(from[0])[mi] : mi == -2 ? new NavMove { Name = "连招", Keys = keys, Whole = true } : mi == -3 ? NavMoves.Npc(cat.Room, NavPose.Tile(from)).First(m => m.Npc == npc) : null,
                Hold = mi == -1 ? keys[0] : ((int, int, bool)?)null,
                To = names[fi + r.I(To + c)], Ticks = r.U(Ticks + c)
            };
            e.Len = e.Ticks + r.I(Len + c);
            if (reach is Rect b) e.Reach = b;
            e.Danger = r.B(Hot + c) == 0 ? 0f : r.F(Danger + c);
            e.Runs = Cells(r, RunsAt + (c == 0 ? 0 : 1), NavPose.Tile(from));
            e.Feet = Feet(r, FeetAt + (c == 0 ? 0 : 1), e.Runs);
            return e;
        }

        private static NavEdge Clone(NavEdge e)
        {
            var c = new NavEdge
            {
                From = e.From, To = e.To, Kick = e.Kick, Hold = e.Hold, Ticks = e.Ticks, Len = e.Len, Danger = e.Danger, Aligns = e.Aligns,
                Move = e.Move == null || e.Move.Npc == null && e.Move.Name != "连招" ? e.Move : new NavMove { Name = e.Move.Name, Keys = e.Move.Keys, Whole = e.Move.Whole, Swim = e.Move.Swim, Npc = e.Move.Npc },
            };
            if (e.HasCells) { c.Runs = e.Runs; c.Feet = e.Feet; }
            return c;
        }

        internal static NavPhys Start(NavEdge e)
        {
            switch (e.Src)
            {
                case NavCat cat: { NavPhys s = At(e, cat); s.air = false; return s; }
                case Lazy<NavPhys> end: { NavPhys s = end.Value; if (!(e.Aligns && e.Move?.Npc == null)) s.air = false; return s; }
                default: return ((NavGraph)e.Src).Out[e.From][0].Start;
            }
        }

        internal static NavPath Make(NavEdge e)
        {
            switch (e.Src)
            {
                case NavCat cat: { NavPhys s = At(e, cat); return Check(e, NavGen.Replay(e, s), s); }
                case Lazy<NavPhys> end: return Check(e, e.Aligns ? NavGen.Aligned(e, end.Value, new Dictionary<int, NavGen.Pose>()) : NavGen.Replay(e, end.Value), end.Value);
                default: { NavPhys s = ((NavGraph)e.Src).Out[e.From][0].Start; return Check(e, NavGen.Wait(e.From, s, NavWalker.Pause), s); }
            }
        }

        private static NavPhys At(NavEdge e, NavCat cat) { IntVector2 t = NavPose.Tile(e.From); return NavPhys.At(cat, e.From[0], t.x, t.y, e.Face, e.Arrive); }

        private static NavPath Check(NavEdge e, NavEdge x, NavPhys start)
        {
            if (x != null && x.To == e.To && x.Ticks == e.Ticks && x.Len == e.Len) return x.P;
            e.Broke = int.MaxValue;
            return new NavPath { Keys = new[] { (0, 0, false) }, Start = start, End = start, Head = new[] { start.c0.pos }, Foot = new[] { start.c1.pos } };
        }

        private static List<IntVector2> Exits(Room room) => room.shortcuts.Where(c => c.shortCutType == ShortcutData.Type.RoomExit).Select(c => c.StartTile).ToList();

        private static void Presets(Writer w, NavGraph g, NavCat cat, Dictionary<NavEdge, int> oid)
        {
            var doors = g.Out.Keys.Count(n => n[0] == 'D') < PresetDeep ? new List<(IntVector2, NavPlan.Est)>() : Exits(cat.Room).Select(d => (d, g.Est(CatRoute.Mouth(g, cat.Room, d)))).ToList();
            w.U(Est, doors.Count); w.F(EstF, CatHunt.W("clutchTick"));
            foreach (var (door, est) in doors)
            {
                var live = new bool[est.labs.Length];
                foreach (int h in est.head) for (int k = h; k >= 0; k = est.after[k]) live[k] = true;
                w.I(Est, door.x); w.I(Est, door.y); w.U(Est, est.head.Length); w.U(Est, est.labs.Length);
                for (int k = 0; k < est.labs.Length; k++)
                {
                    var (d, r, v, next, o) = est.labs[k];
                    w.F(EstF, d); w.F(EstF, r); w.U(Est, v); w.I(Est, next); w.I(Est, o == null ? -1 : oid.TryGetValue(o, out int oi) ? oi : -2); w.B(Live, live[k] ? 1 : 0);
                }
            }
        }

        private static void Presets(Reader r, NavGraph g, NavCat cat, List<NavEdge> all, string path)
        {
            var ix = g.Ix;
            // 虫草按存盘时的 clutchTick 计价，和现在的对不上就不用门估计
            int count = r.U(Est); bool priced = count == 0 || r.F(EstF) == CatHunt.W("clutchTick");
            if (!priced) Say($"{path}: door estimates were priced with another clutchTick, skipped");
            for (int d = count; d > 0; d--)
            {
                var door = new IntVector2(r.I(Est), r.I(Est));
                int n = r.U(Est);
                var labs = new (float g, float r, int v, int next, NavEdge o)[r.U(Est)];
                var head = Enumerable.Repeat(-1, n).ToArray(); var tail = new int[n]; var after = new int[labs.Length];
                for (int k = 0; k < labs.Length; k++)
                {
                    labs[k] = (r.F(EstF), r.F(EstF), r.U(Est), r.I(Est), null); int o = r.I(Est); if (o >= 0) labs[k].o = all[o]; else if (o == -2) labs[k].o = g.Stop(ix.edge[labs[k].v].To);
                    after[k] = -1;
                    if (r.B(Live) == 0 || labs[k].v >= n) continue;
                    int v = labs[k].v;
                    if (head[v] < 0) head[v] = k; else after[tail[v]] = k;
                    tail[v] = k;
                }
                if (!priced) continue;
                if (n != ix.before.Length || !Exits(cat.Room).Contains(door)) { Say($"{path}: estimate to door {door} doesn't fit the graph, skipped"); continue; }
                var goal = CatRoute.Mouth(g, cat.Room, door);
                g.Preset(goal, new NavPlan.Est { ix = ix, goal = goal, labs = labs, head = head, after = after });
            }
        }

        // 区域包随模组发布，在程序集上一级的 navcache/；游戏里现场建的图和缓存存本机数据目录，不混进模组文件夹（只在主线程取）
        internal static string PackDir => Path.Combine(Path.Combine(Path.GetDirectoryName(typeof(NavStore).Assembly.Location), ".."), "navcache");
        internal static string CacheDir => Path.Combine(Path.Combine(Application.persistentDataPath, Saves.TerraSession.DefaultRootName), "navcache");

        // original：按存档改动写回前的原始地形核对，读出的图对应原始地形，调用方再把改动补上
        internal static NavGraph Load(NavCat cat, string path, bool original = false)
        {
            string key = Path.GetFileNameWithoutExtension(path), pack = Path.Combine(PackDir, key.Split('_')[0] + ".navpack");
            bool single = File.Exists(path), packed = File.Exists(pack);
            if (!single && !packed) { Say($"{path} not found, nor {pack}"); return null; }
            return single && Read(cat, path, () => Single(path), original) is NavGraph g ? g : packed ? Read(cat, $"{pack} [{key}]", () => Unpack(pack, key), original) : null;
        }

        private static (ulong bones, ulong worms, byte[][] cols)? Single(string path)
        {
            byte[] file = File.ReadAllBytes(path);
            int format = BitConverter.ToInt32(file, 0);
            if (format != Format) { Say($"{path} is format {format}, not {Format}"); return null; }
            var cols = new byte[Cols][]; int at = 20;
            for (int k = 0; k < Cols; k++)
            {
                int raw = BitConverter.ToInt32(file, at), z = BitConverter.ToInt32(file, at + 4);
                using (var d = new DeflateStream(new MemoryStream(file, at + 8, z), CompressionMode.Decompress)) cols[k] = Inflate(d, raw);
                at += 8 + z;
            }
            return (BitConverter.ToUInt64(file, 4), BitConverter.ToUInt64(file, 12), cols);
        }

        private static byte[] Inflate(Stream d, int len)
        {
            var o = new byte[len];
            for (int got = 0; got < len;) { int n = d.Read(o, got, len - got); if (n == 0) throw new EndOfStreamException(); got += n; }
            return o;
        }

        // 区域包：Format、份数、索引（每份的名字、骨架哈希、虫哈希、各列原始字节数、压缩字节数），之后每份各列首尾相接单独 deflate，读一份只解压这一份
        private static (ulong bones, ulong worms, byte[][] cols)? Unpack(string pack, string key)
        {
            using (FileStream f = File.OpenRead(pack))
            {
                var r = new BinaryReader(f);
                int format = r.ReadInt32();
                if (format != Format) { Say($"{pack} is format {format}, not {Format}"); return null; }
                int n = r.ReadInt32(), z = -1; long skip = 0; ulong bones = 0, worms = 0;
                var len = new int[Cols];
                for (int i = 0; i < n; i++)
                {
                    string name = r.ReadString(); ulong b = r.ReadUInt64(), w = r.ReadUInt64(); bool mine = z < 0 && name == key;
                    for (int k = 0; k < Cols; k++) { int raw = r.ReadInt32(); if (mine) len[k] = raw; }
                    int size = r.ReadInt32();
                    if (mine) { z = size; bones = b; worms = w; } else if (z < 0) skip += size;
                }
                if (z < 0) { Say($"{key} not in {pack}"); return null; }
                long at = f.Position + skip;
                if (at + z > f.Length) { Say($"{pack}: {key} runs past the end (file {f.Length}B), pack damaged"); return null; }
                f.Position = at;
                var cols = new byte[Cols][];
                using (var d = new DeflateStream(new MemoryStream(r.ReadBytes(z)), CompressionMode.Decompress))
                    for (int k = 0; k < Cols; k++) cols[k] = Inflate(d, len[k]);
                return (bones, worms, cols);
            }
        }

        internal static void Check()
        {
            string dir = PackDir;
            string[] packs = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.navpack") : new string[0];
            if (packs.Length == 0) Say($"no region pack in {dir}: every room's graph will be built in game");
            foreach (string pack in packs)
                try
                {
                    using (FileStream f = File.OpenRead(pack))
                    {
                        var r = new BinaryReader(f);
                        int format = r.ReadInt32();
                        if (format != Format) { Say($"{pack} is format {format}, not {Format}: its rooms will be built in game"); continue; }
                        long blobs = 0;
                        for (int n = r.ReadInt32(); n > 0; n--) { r.ReadString(); f.Seek(16 + 4 * Cols, SeekOrigin.Current); blobs += r.ReadInt32(); }
                        if (f.Position + blobs != f.Length) throw new InvalidDataException($"index says {blobs}B of rooms, file has {f.Length - f.Position}B");
                    }
                }
                catch (Exception e) { Say($"{pack} damaged ({e.GetType().Name}: {e.Message}): rooms that fail to read from it will be built in game"); }
        }

        internal static long Ms() => System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency;

        // 只有虫对不上时照读骨架、重算危险；门估计含危险，不读
        private static NavGraph Read(NavCat cat, string path, Func<(ulong bones, ulong worms, byte[][] cols)?> bytes, bool original)
        {
            try
            {
                if (!(bytes() is var (had, worms, cols))) return null;
                ulong want = Hash(cat, original);
                if (had != want) { Say($"{path} hash {had:X16} isn't {want:X16} (code, room, moves or cat changed)"); return null; }
                bool rebind = worms != Worms(cat.Room);
                var r = new Reader(cols);
                var g = new NavGraph { Cat = cat };
                string[] names = Names(r, r.U(Count));
                var box = new Rect[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    if (r.U(Box) == 0) continue;
                    IntVector2 t = NavPose.Tile(names[i]); float x0 = r.I(Box) + t.x * 20, y0 = r.I(Box) + t.y * 20;
                    box[i] = Rect.MinMaxRect(x0, y0, x0 + r.U(Box), y0 + r.U(Box));
                }
                var all = new List<NavEdge>();
                int ne = r.U(Count), fi = 0;
                for (int i = 0; i < ne; i++)
                {
                    fi += r.I(From); string from = names[fi];
                    int pose = r.B(Pose), face = pose >= 2 ? 1 : -1, arrive = pose % 2 == 1 ? 1 : -1;
                    NavEdge e = Edge(r, 0, from, names, fi, cat);
                    e.Trace = (uint)r.N(Trace);
                    if (e.Move?.Name != "连招") e.Reach = box[fi];
                    (e.Src, e.Face, e.Arrive) = (cat, (sbyte)face, (sbyte)arrive);
                    all.Add(e);
                    g.Add(e);
                }
                var nid = new Dictionary<string, int>();
                for (int k = 0; k < names.Length; k++) nid[names[k]] = k;
                var inline = new List<NavEdge>(); var spare = new List<NavEdge>(); int ofs = 0;
                var tables = new Dictionary<string, List<NavEdge>>();
                ILookup<string, NavEdge> into = null;
                List<NavGraph.Step> Take(NavEdge i, List<NavEdge> made)
                {
                    if (into == null) into = all.ToLookup(e => e.To);
                    var from = g.From(i.To).ToList(); var outs = g.Out.TryGetValue(i.To, out var ol) ? ol : null;
                    if (!tables.TryGetValue(i.To, out var table)) tables[i.To] = table = new List<NavEdge>();
                    var end = new Lazy<NavPhys>(() => i.P.End);
                    var steps = new List<NavGraph.Step>();
                    int prev = 0;
                    for (int c = r.U(Steps); c > 0; c--)
                    {
                        int then = r.U(Next), kind = r.B(Kind), dt = 0;
                        NavEdge o;
                        if (kind == 0) { o = from[(prev += r.I(Ref)) - 1]; dt = r.I(Dt); }
                        else if (kind == 1) { o = all[r.U(Ref)]; dt = r.I(Dt); }
                        else
                        {
                            NavEdge x = o = kind == 2 ? Edge(r, Inline, i.To, names, nid[i.To], cat) : Clone(table[r.U(Rep)]);
                            if (kind == 2) { x.Aligns = r.B(Align) == 1; table.Add(Clone(x)); }
                            x.Reach = box[nid[i.To]];
                            x.Src = end;
                            made.Add(x);
                        }
                        steps.Add(new NavGraph.Step { o = o, ticks = o.Ticks + dt, to = o.To, next = then == 0 ? outs?.Find(x => x.To == o.To) : into[o.To].ElementAt(then - 1) });
                    }
                    return steps;
                }
                for (int a = r.U(Count); a > 0; a--) { NavEdge i = all[ofs += r.I(Of)]; g.After[i] = Take(i, inline); }
                g.Drowned.UnionWith(Names(r, r.U(Count), Gone));
                foreach (var d in new[] { g.Span, g.Cont }) foreach (string n in Names(r, r.U(Count), SpanAt)) d[n] = Cells(r, NavPose.Tile(n));
                int trial = 0;
                for (int a = r.U(Count); a > 0; a--)
                {
                    NavEdge i = all[trial += r.I(TrialOf)]; int has = r.B(TrialHas);
                    g.Trials[i] = has == 0 ? null : has == 1 ? new List<NavGraph.Step>() : has == 2 ? g.After[i] : Take(i, spare);
                }
                for (int a = r.U(Count); a > 0; a--)
                {
                    var key = new char[r.U(FailKey)];
                    for (int k = 0; k < key.Length; k++) key[k] = (char)r.U(FailKey);
                    string fk = new string(key);
                    g.Failed[fk] = Cells(r, NavPose.Tile(fk.Substring(0, fk.IndexOf('>'))));
                }
                var halts = new List<NavEdge>(); int halt = 0;
                for (int a = r.U(Count); a > 0; a--)
                {
                    string n = names[halt += r.I(HaltAt)];
                    NavEdge h = r.B(HaltHas) == 0 ? null : Edge(r, Inline, n, names, halt, cat);
                    if (h != null)
                    {
                        h.Src = g;
                        halts.Add(h);
                    }
                    g.Halt(n, h);
                }
                var doors = new List<IntVector2>();
                for (int a = r.U(CrossAt); a > 0; a--) doors.Add(new IntVector2(r.I(CrossAt), r.I(CrossAt)));
                float clutch = r.F(CrossF), cross = r.F(CrossF);
                g.CrossKnown = !rebind && clutch == CatHunt.W("clutchTick") && doors.SequenceEqual(CatRoute.Exits(cat.Room).Select(e => e.door));
                g.Cross = float.IsNaN(cross) ? (float?)null : cross;
                if (rebind) { Say($"{path}: worm grass placed differently, recomputing danger and dropping door estimates (at {Ms()} ms)"); NavWorms.Rebind(all.Concat(inline).Concat(spare).Concat(halts), cat); Say($"{path}: danger recomputed (at {Ms()} ms)"); }
                else Presets(r, g, cat, all.Concat(inline).ToList(), path);
                return g;
            }
            catch (Exception e) { Say($"{path} unreadable: {e.GetType().Name} {e.Message}"); return null; }
        }

        private static void Say(string what) => Log.Warn("NavStore: " + what);

        private static int Bits(float f) => new Same { f = f }.i;
        private static float Float(int i) => new Same { i = i }.f;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct Same { [System.Runtime.InteropServices.FieldOffset(0)] internal int i; [System.Runtime.InteropServices.FieldOffset(0)] internal float f; }

        private sealed class Writer
        {
            private readonly MemoryStream[] c = Enumerable.Range(0, Cols).Select(_ => new MemoryStream()).ToArray();
            internal void U(int k, long v) { var m = c[k]; ulong u = (ulong)v; for (; u >= 0x80; u >>= 7) m.WriteByte((byte)(u | 0x80)); m.WriteByte((byte)u); }
            internal void I(int k, long v) => U(k, v << 1 ^ v >> 63);
            internal void B(int k, int b) => c[k].WriteByte((byte)b);
            internal void F(int k, float f) => N(k, Bits(f));
            internal void N(int k, int i) { for (int s = 0; s < 32; s += 8) c[k].WriteByte((byte)(i >> s)); }
            internal string Key() => string.Join("|", c.Select(m => Convert.ToBase64String(m.ToArray())));
            internal void Save(Stream f, ulong bones, ulong worms)
            {
                var h = new BinaryWriter(f); h.Write(Format); h.Write(bones); h.Write(worms);
                foreach (MemoryStream m in c)
                {
                    var z = new MemoryStream();
                    using (var d = new DeflateStream(z, CompressionLevel.Optimal, true)) m.WriteTo(d);
                    h.Write((int)m.Length); h.Write((int)z.Length); h.Write(z.GetBuffer(), 0, (int)z.Length);
                }
                h.Flush();
            }
        }

        private sealed class Reader
        {
            private readonly byte[][] c; private readonly int[] p = new int[Cols];
            internal Reader(byte[][] cols) { c = cols; }
            internal int U(int k) { byte[] b = c[k]; uint u = 0; for (int s = 0; ; s += 7) { byte x = b[p[k]++]; u |= (uint)(x & 0x7f) << s; if (x < 0x80) return (int)u; } }
            internal int I(int k) { int u = U(k); return (int)((uint)u >> 1) ^ -(u & 1); }
            internal int B(int k) => c[k][p[k]++];
            internal float F(int k) => Float(N(k));
            internal int N(int k) { int i = BitConverter.ToInt32(c[k], p[k]); p[k] += 4; return i; }
        }

        // 导航键由 tools/NavKey 编译时算好放在程序集旁；读不到就旧图一律不认
        internal static readonly string NavKey = ReadKey();
        private static string ReadKey()
        {
            try { return File.ReadAllLines(Path.Combine(Path.GetDirectoryName(typeof(NavStore).Assembly.Location), "RwTerraria.navkey"))[0].Trim(); }
            catch (Exception) { return "无键" + DateTime.UtcNow.Ticks; }
        }

        private static ulong Hash(NavCat cat, bool original = false)
        {
            Room room = cat.Room;
            ulong h = 14695981039346656037;
            void Mix(long v) { h = (h ^ (ulong)v) * 1099511628211; }
            void F(float v) => Mix(BitConverter.DoubleToInt64Bits(v));
            void S(string v) { Mix(v.Length); foreach (char c in v) Mix(c); }
            void K((int x, int y, bool j)[] keys) { Mix(keys.Length); foreach (var k in keys) Mix(k.x * 6 + k.y * 2 + (k.j ? 1 : 0)); }
            S(NavKey); Mix(room.TileWidth); Mix(room.TileHeight);
            // 避难所门格只在周期开头和入睡时是实心，图一律按门开着算
            var door = room.shelterDoor is ShelterDoor d && !d.isAncient && d.closeTiles != null ? new HashSet<IntVector2>(d.closeTiles) : null;
            var orig = original ? WorldSys.AimapSync.Original(room) : null;
            for (int x = 0; x < room.TileWidth; x++)
                for (int y = 0; y < room.TileHeight; y++)
                {
                    Room.Tile t = room.Tiles[x, y];
                    var o = orig != null ? orig[x, y] : new WorldSys.AimapSync.Orig { Terrain = t.Terrain, V = t.verticalBeam, H = t.horizontalBeam, Worm = t.wormGrass, Shortcut = t.shortCut };
                    Mix((int)(door != null && door.Contains(new IntVector2(x, y)) ? Room.Tile.TerrainType.Air : o.Terrain) | (o.V ? 0x100 : 0) | (o.H ? 0x200 : 0) | (o.Worm ? 0x400 : 0) | o.Shortcut << 11);
                }
            foreach (ShortcutData s in room.shortcuts) { Mix(s.StartTile.x); Mix(s.StartTile.y); Mix(s.DestTile.x); Mix(s.DestTile.y); Mix(s.length); S(s.shortCutType.value); }
            Mix(room.water ? 1 : 0); Mix(room.defaultWaterLevel); F(room.floatWaterLevel);
            foreach (Vector2 c in room.cameraPositions) { F(c.x); F(c.y); }
            if (NavVines.Of(room) is NavVines v)
                for (int i = 0; i < v.Count; i++) { F(v.stuckA[i].x); F(v.stuckA[i].y); F(v.stuckB[i].x); F(v.stuckB[i].y); Mix(v.foreign[i] ? 1 : 0); Mix(v.line[i].First.p0.Length); }
            F(room.game.setupValues.lungs);
            foreach (var (left, right, flow) in cat.Falls) { F(left); F(right); F(flow); }
            foreach (float f in new[] { cat.RunFac, cat.PoleFac, cat.CorridorFac, cat.LungsFac, cat.StunSpeed, cat.DieSpeed, cat.Mass0, cat.Mass1 }) F(f);
            Mix((cat.IsSlugpup ? 1 : 0) | (cat.ShortLink ? 2 : 0) | (cat.IsGourmand ? 4 : 0) | (cat.Mmf ? 8 : 0) | (cat.WallPounce ? 16 : 0));
            foreach (float f in new[] { cat.Tide, cat.SwimFac, cat.BoostForce, cat.BoostCost, cat.BoostMin }) F(f);
            Mix(cat.BoostCool);
            foreach (char m in NavMoves.Modes) foreach (NavMove mv in NavMoves.For(m)) { S(mv.Name); Mix(mv.Whole ? 1 : mv.Swim ? 2 : 0); K(mv.Keys); }
            foreach (var k in NavMoves.Kicks) K(k);
            return h;
        }

        // 虫键在 navkey 文件第二行：虫草算法一改旧图只重算危险
        internal static readonly string WormKey = ReadWormKey();
        private static string ReadWormKey()
        {
            try { var l = File.ReadAllLines(Path.Combine(Path.GetDirectoryName(typeof(NavStore).Assembly.Location), "RwTerraria.navkey")); return l.Length > 1 ? l[1].Trim() : ""; }
            catch (Exception) { return ""; }
        }

        // 虫按房间在已载入世界里的序号摆
        private static ulong Worms(Room room)
        {
            ulong h = 14695981039346656037;
            void F(float v) => h = (h ^ (ulong)BitConverter.DoubleToInt64Bits(v)) * 1099511628211;
            foreach (char c in WormKey) F(c);
            if (NavWorms.Real(room) is WormGrass wg)
                foreach (WormGrass.Worm w in wg.worms) { F(w.basePos.x); F(w.basePos.y); F(w.length); }
            return h;
        }
    }
}
