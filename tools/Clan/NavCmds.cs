using System;
using System.Collections.Generic;
using System.Linq;
using RwTerraria.Tribes;
using RWCustom;
using UnityEngine;

// 建图、检查导航图的 sim 命令（由 nav.sh 调）
static class NavCmds
{
    // save 房[,房...] 职业[,职业...]：各房各体型建图存进 gcache，读得中就跳过
    internal static void Save(string[] a)
    {
        foreach (string room in a[1].Split(','))
            foreach (string cls in a[2].Split(','))
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Sim.Open(room.ToUpperInvariant(), cls);
                NavGraph g = Sim.Graph();
                Console.WriteLine($"SAVE {Sim.room.abstractRoom.name}_{cls} 边{g.Edges.Count()} {sw.Elapsed.TotalSeconds:0}s");
                // 走得到却没有站定出边、标准姿势摆不回原节点的点，按"节点类>摆成的类"计数
                var miss = g.Edges.Select(e => e.To).Distinct().Where(n => !g.Out.ContainsKey(n)).Select(n =>
                {
                    IntVector2 t = NavPose.Tile(n);
                    string k = new[] { 1, -1 }.Select(f => NavPhys.At(Sim.nav, n[0], t.x, t.y, f).Key()).FirstOrDefault(x => x == n) ?? NavPhys.At(Sim.nav, n[0], t.x, t.y, 1).Key();
                    return (n, k);
                }).Where(x => x.k != x.n).ToList();
                Console.WriteLine($"   摆不回{miss.Count} " + string.Join(" ", miss.GroupBy(x => $"{x.n[0]}>{(x.k == null ? '?' : x.k[0])}").OrderByDescending(l => l.Count()).Select(l => l.Key + l.Count())));
            }
    }

    // rooms 输出文件：白猫从故事起点沿业力门走得到的房间，每行"房名 房间文件字节数"；不含门房、白猫时间线隐藏的房和 Followers.Barred 的禁区
    internal static void Rooms(string[] a)
    {
        var timeline = SlugcatStats.SlugcatToTimeline(SlugcatStats.Name.White);
        string start = SaveState.GetStoryDenPosition(SlugcatStats.Name.White, out _).Split('_')[0];
        var seen = new List<string> { start }; var lines = new List<string>();
        for (int i = 0; i < seen.Count; i++)
        {
            string reg = seen[i]; World w = Run.LoadRegion(reg);
            var rooms = w.abstractRooms.Where(r => !r.offScreenDen && !r.gate && !w.DisabledMapRooms.Contains(r.name)).ToList();
            var barred = rooms.Where(RwTerraria.PlayerSys.Followers.Barred).ToList();
            Console.WriteLine($"REGION {reg} {rooms.Count} 隐藏 {string.Join(",", w.DisabledMapRooms)} 禁区 {string.Join(",", barred.Select(r => r.name))}");
            foreach (AbstractRoom r in rooms.Except(barred)) lines.Add($"{r.name} {new System.IO.FileInfo(WorldLoader.FindRoomFile(r.name, false, ".txt")).Length}");
            foreach (AbstractRoom g in w.abstractRooms.Where(r => r.gate && !w.DisabledMapRooms.Contains(r.name)))
            {
                string there = Region.GetProperRegionAcronym(timeline, RwTerraria.Progression.Gates.OtherRegion(g.name, reg) ?? "");
                Run.Realize(g);
                string need = RwTerraria.Progression.Gates.NavigationRequirement(Run.game, g.name, reg);
                bool open = int.TryParse(need, out _) && Run.game.overWorld.regions.Any(r => r.name == there);
                Console.WriteLine($"GATE {g.name} {reg}->{there} {need}{(open ? "" : " 不通")}");
                if (open && !seen.Contains(there)) seen.Add(there);
            }
        }
        System.IO.File.WriteAllLines(a[1], lines);
        Console.WriteLine($"ROOMS {lines.Count} 区域 {string.Join(",", seen)}");
    }

    // upd 目录 房 职业 x0,y0,x1,y1,s|a ...：按给的格改成实心(s)或空(a)，会话图和读回图各做一次局部更新，存成 a.nav、b.nav 逐字节比
    internal static void Upd(string[] a)
    {
        Sim.Open(a[2].ToUpperInvariant(), a[3]);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        NavGraph g0 = NavGen.Build(Sim.nav); NavWorms.Bind(g0);
        string P(string n) => System.IO.Path.Combine(a[1], n);
        System.IO.Directory.CreateDirectory(a[1]);
        string f0 = P($"{Sim.room.abstractRoom.name}_{Sim.cat.SlugCatClass.value}{(Sim.cat.isSlugpup ? "_pup" : "")}.nav");
        NavStore.Save(g0, Sim.nav, f0);
        Console.WriteLine($"BUILD 节点{g0.Out.Count} 边{g0.Edges.Count()} 接续{g0.After.Count} 连招{g0.Edges.Count(e => e.Move?.Name == "连招")} 文件{new System.IO.FileInfo(f0).Length}B {sw.Elapsed.TotalSeconds:0.0}s");
        sw.Restart(); NavGraph gl = NavStore.Load(Sim.nav, f0); NavWorms.Bind(gl);

        Console.WriteLine($"LOAD {sw.Elapsed.TotalMilliseconds:0}ms 跨度{gl.Span.Count}/{g0.Span.Count} 试{gl.Trials.Count}/{g0.Trials.Count} 败{gl.Failed.Count}/{g0.Failed.Count}");
        // 读回的边重放出的落点和新建时是否一致
        {
            var built = g0.Edges.GroupBy(e => $"{e.From}>{e.To}:{e.Kind.GetHashCode():X8}:{e.Ticks}").ToDictionary(x => x.Key, x => x.First());
            int same = 0, pos = 0, vel = 0, other = 0, none = 0; var ex = new List<string>();
            foreach (NavEdge e in gl.Edges)
            {
                if (!built.TryGetValue($"{e.From}>{e.To}:{e.Kind.GetHashCode():X8}:{e.Ticks}", out NavEdge o)) { none++; continue; }
                NavPhys x = e.P.End, y = o.P.End;
                bool p = (x.c0.pos - y.c0.pos).magnitude > 0.5f || (x.c1.pos - y.c1.pos).magnitude > 0.5f, v = (x.c0.vel - y.c0.vel).magnitude > 0.5f || (x.c1.vel - y.c1.vel).magnitude > 0.5f, s2 = x.body != y.body || x.anim != y.anim || x.standing != y.standing;
                if (p) pos++; else if (v) vel++; else if (s2) other++; else same++;
                if ((p || v || s2) && ex.Count < 5) ex.Add($"{e.From}>{e.To}({e.Move?.Name ?? "键"} {e.Ticks}) 读回 头{x.c0.pos} 脚{x.c1.pos} 体{x.body} | 新建 头{y.c0.pos} 脚{y.c1.pos} 体{y.body}");
            }
            Console.WriteLine($"REPLAY 读回落点 一致{same} 位置不同{pos} 仅速度不同{vel} 仅姿态不同{other} 对不上{none}");
            foreach (string t in ex) Console.WriteLine("  " + t);
        }
        var edits = new List<IntRect>();
        var grounds = g0.Out.Keys.Where(n => n[0] == 'G').OrderBy(n => n, StringComparer.Ordinal).ToList();
        foreach (string e0 in a.Skip(4))
        {
            // g:k / h:k / c:k：第 k 个 G 节点上方放 2×2 实心 / 脚下两格挖空 / 以它为中心清空 6×6
            string e = e0;
            if (e0[1] == ':') { IntVector2 t = NavPose.Tile(grounds[int.Parse(e0.Substring(2)) % grounds.Count]); e = e0[0] == 'g' ? $"{t.x},{t.y},{t.x + 1},{t.y + 1},s" : e0[0] == 'h' ? $"{t.x},{t.y - 1},{t.x + 1},{t.y - 1},a" : $"{t.x - 2},{t.y - 3},{t.x + 3},{t.y + 2},a"; Console.WriteLine($"EDIT {e0} -> {e}"); }
            var v = e.Split(','); var r = new IntRect(int.Parse(v[0]), int.Parse(v[1]), int.Parse(v[2]), int.Parse(v[3])); edits.Add(r);
            for (int x = r.left; x <= r.right; x++) for (int y = r.bottom; y <= r.top; y++) Sim.room.Tiles[x, y].Terrain = v[4] == "s" ? Room.Tile.TerrainType.Solid : Room.Tile.TerrainType.Air;
        }
        NavCat.Edited(Sim.room);
        var nav = new NavCat(Sim.cat);
        var fins = new List<NavGraph>();
        foreach (var (g, name) in new[] { (g0, "a.nav"), (gl, "b.nav") })
        {
            sw.Restart();
            var cpu = System.Diagnostics.Process.GetCurrentProcess(); TimeSpan c0 = cpu.TotalProcessorTime;
            NavGraph quick = NavGen.Quick(g, nav, edits); double tq = sw.Elapsed.TotalSeconds; NavWorms.Bind(quick); double tb = sw.Elapsed.TotalSeconds; _ = quick.Ix; NavPlan.Linger(quick);
            foreach (var c in Sim.room.shortcuts.Where(c => c.shortCutType == ShortcutData.Type.RoomExit)) quick.Est(CatRoute.Mouth(quick, Sim.room, c.StartTile));
            double t1 = sw.Elapsed.TotalSeconds; cpu.Refresh(); double cpu1 = (cpu.TotalProcessorTime - c0).TotalSeconds; c0 = cpu.TotalProcessorTime; sw.Restart();
            Console.WriteLine($"QUICK {name} 修补{tq:0.00}s 绑定{tb - tq:0.00}s 就绪{t1 - tb:0.00}s CPU{cpu1:0.00}s");
            NavGraph fin = NavGen.Update(g, nav, edits).rest(); NavWorms.Bind(fin);
            double t2 = sw.Elapsed.TotalSeconds; cpu.Refresh(); double cpu2 = (cpu.TotalProcessorTime - c0).TotalSeconds;
            int bad = 0;
            foreach (NavEdge e in fin.Edges.Concat(fin.After.Values.SelectMany(l => l.Select(st => st.o))).Distinct()) try { _ = e.P; } catch { bad++; }
            NavStore.Save(fin, nav, P(name)); fins.Add(fin);
            Console.WriteLine($"UPDATE {name} 第一步{t1:0.00}s(边{quick.Edges.Count()}) 第二步{t2:0.00}s(CPU{cpu2:0.0}s) 边{fin.Edges.Count()} 接续{fin.After.Count} 重放不符{bad}");
        }
        byte[] x0 = System.IO.File.ReadAllBytes(P("a.nav")), x1 = System.IO.File.ReadAllBytes(P("b.nav"));
        Console.WriteLine($"SAME {x0.SequenceEqual(x1)} {x0.Length}B {x1.Length}B");
        if (Environment.GetEnvironmentVariable("FULL") == "1")
        {
            var sw2 = System.Diagnostics.Stopwatch.StartNew();
            NavGraph full = NavGen.Build(nav); NavWorms.Bind(full);
            NavGraph upd = NavGen.Update(g0, nav, edits).rest(); NavWorms.Bind(upd);
            string K(NavEdge e) => $"{e.From}>{e.To}:{e.Kind.GetHashCode():X8}:{e.Ticks}";
            var hit = NavReads.Of(edits);
            string Note(NavGraph mine, NavGraph other, NavEdge e)
            {
                string k = K(e);
                bool otherHasFrom = other.Out.ContainsKey(e.From);
                bool redone = g0.Span.TryGetValue(e.From, out var sp) && NavReads.Meets(sp, hit);
                bool hotTo = g0.Cont.TryGetValue(e.To, out var ct) && NavReads.Meets(ct, hit);
                return $"{e.From}>{e.To}({e.Move?.Name ?? "键"} {e.Ticks}) 对方{(otherHasFrom ? "没有这条" : "没这节点")} 起点重算{redone} 终点接续受影响{hotTo}";
            }
            var ku = new HashSet<string>(upd.Edges.Select(K)); var kf = new HashSet<string>(full.Edges.Select(K));
            var onlyU = upd.Edges.Where(e => !kf.Contains(K(e))).ToList(); var onlyF = full.Edges.Where(e => !ku.Contains(K(e))).ToList();
            Console.WriteLine($"FULL 重建{sw2.Elapsed.TotalSeconds:0.0}s 更新边{ku.Count} 重建边{kf.Count} 只在更新{onlyU.Count} 只在重建{onlyF.Count}");
            // 逐条边连同落点、接续比：补会话图(a)、补读回图(b)各自和整张重建差在哪
            string D(NavGraph g, NavEdge e) => $"{K(e)} 长{e.Len} 齐{e.Aligns} 踢{(e.Kick == null ? "" : string.Join("", e.Kick.Select(k => $"{k.x}{k.y}{(k.j ? 1 : 0)}")))} 险{e.Danger:0.###} 续[{(g.After.TryGetValue(e, out var l) ? string.Join(" ", l.Select(st => $"{st.to}/{st.ticks}")) : "-")}]";
            var df = new HashSet<string>(full.Edges.Select(e => D(full, e)));
            foreach (var (fin, name) in new[] { (fins[0], "a"), (fins[1], "b") })
            {
                var dm = new HashSet<string>(fin.Edges.Select(e => D(fin, e)));
                var mine = dm.Where(x => !df.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList(); var theirs = df.Where(x => !dm.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                Console.WriteLine($"DIFF {name} 对重建 不同{mine.Count}/{theirs.Count} 试{fin.Trials.Count}/{full.Trials.Count} 败{fin.Failed.Count}/{full.Failed.Count}");
                foreach (string x in mine.Take(8)) Console.WriteLine("  " + name + " 有 " + x);
                foreach (NavEdge e in fin.Edges.Where(e => !full.Edges.Any(f => K(f) == K(e))).Take(5))
                    Console.WriteLine($"  边 {name} 多 {e.From}>{e.To}({e.Move?.Name ?? "键"} {e.Ticks}) 旧图有{g0.Edges.Any(o => K(o) == K(e))} 碰改动{edits.Exists(r => e.Reach.Overlaps(UnityEngine.Rect.MinMaxRect(r.left * 20f, r.bottom * 20f, (r.right + 1) * 20f, (r.top + 1) * 20f)))}");
                foreach (string k in fin.Failed.Keys.Where(k => !full.Failed.ContainsKey(k)).Take(5))
                    Console.WriteLine($"  败 {name} 多 {k} 碰改动{NavReads.Meets(fin.Failed[k], hit)} 旧图有{g0.Failed.ContainsKey(k)} 重建搜过{full.Failed.ContainsKey(k)}");
                foreach (string k in full.Failed.Keys.Where(k => !fin.Failed.ContainsKey(k)).Take(5))
                    Console.WriteLine($"  败 重建多 {k} 旧图有{g0.Failed.ContainsKey(k)}");
                string Endq(NavEdge x) { var q = x.P.End; return $"头{q.c0.pos}{q.c0.vel} 脚{q.c1.pos}{q.c1.vel} 体{q.body} 动{q.anim} 站{q.standing} 落{(x.Land == null ? "-" : $"{x.Land.h}{x.Land.hv}{x.Land.body}{x.Land.anim}")}"; }
                foreach (NavEdge e in fin.Edges.Where(e => !df.Contains(D(fin, e))).Take(4))
                    if (full.Edges.FirstOrDefault(f => K(f) == K(e)) is NavEdge f)
                        Console.WriteLine($"  落点 {K(e)}\n    {name}: {Endq(e)} 旧边对象{g0.Edges.Contains(e) || gl.Edges.Contains(e)}\n    重建: {Endq(f)}");
                foreach (string x in theirs.Take(8)) Console.WriteLine("  重建有 " + x);
            }
            foreach (var e in onlyU.Take(15)) Console.WriteLine("  只在更新 " + Note(upd, full, e));
            foreach (var e in onlyF.Take(15))
            {
                Console.WriteLine("  只在重建 " + Note(full, upd, e));
                foreach (var kv in full.After.Where(kv => kv.Value.Exists(st => st.o == e)).Take(4))
                {
                    var mine = upd.Edges.FirstOrDefault(x => K(x) == K(kv.Key));
                    string steps = mine == null ? "更新图里没这条进入边" : upd.After.TryGetValue(mine, out var ul) ? string.Join(" ", ul.Select(st => $"{st.to}/{st.ticks}{(upd.Edges.Contains(st.o) ? "" : "*")}")) : "更新图里它没有接续";
                    bool wasHot = g0.Cont.TryGetValue(kv.Key.To, out var ct) && NavReads.Meets(ct, hit);
                    string Endf(NavEdge x) { var q = x.P.End; return $"头{q.c0.pos}{q.c0.vel} 脚{q.c1.pos}{q.c1.vel} 体{q.body} 动{q.anim} 站{q.standing} 向{q.flip}"; }
                    if (mine != null) Console.WriteLine($"    落点 重建:{Endf(kv.Key)} | 更新:{Endf(mine)} 出边数 重建{full.From(kv.Key.To).Count()} 更新{upd.From(kv.Key.To).Count()}");
                    Console.WriteLine($"    重建里用它的进入边 {kv.Key.From}>{kv.Key.To}({kv.Key.Move?.Name ?? "键"}) 存活{full.Alive(kv.Key)} 重建接续:{string.Join(" ", kv.Value.Select(st => $"{st.to}/{st.ticks}"))} | 更新接续:{steps} 旧图里有{g0.From(kv.Key.From).Any(x => K(x) == K(kv.Key))}");
                }
            }
        }
    }

    // quick 房 编辑...：第一步修补比精确更新少的边、多出没核验的边，各段耗时与分配，以及真猫按没核验的边走失败的比例
    internal static void QuickR(string[] a)
    {
        Sim.Open(a[1].ToUpperInvariant(), "White"); Run.NoCreatures();
        var cats = new List<Player> { Sim.cat, Sim.NewCat("Gourmand", 2), Sim.NewCat("Slugpup", 3) };
        var graphs = new List<NavGraph>(); var names = new[] { "白猫", "美食家", "幼崽" };
        foreach (Player c in cats) { Sim.cat = c; Sim.nav = new NavCat(c); NavGraph g = Sim.Graph(); NavWorms.Bind(g); graphs.Add(g); }
        Sim.cat = cats[0]; Sim.nav = new NavCat(cats[0]);
        var grounds = graphs[0].Out.Keys.Where(n => n[0] == 'G').OrderBy(n => n, StringComparer.Ordinal).ToList();
        var edits = new List<IntRect>();
        foreach (string e0 in a.Skip(2))
        {
            string e = e0;
            if (e0[1] == ':') { IntVector2 t = NavPose.Tile(grounds[int.Parse(e0.Substring(2)) % grounds.Count]); e = e0[0] == 'g' ? $"{t.x},{t.y},{t.x + 1},{t.y + 1},s" : e0[0] == 'h' ? $"{t.x},{t.y - 1},{t.x + 1},{t.y - 1},a" : $"{t.x - 2},{t.y - 3},{t.x + 3},{t.y + 2},a"; }
            Console.WriteLine($"EDIT {e0} -> {e}");
            var v = e.Split(','); var r = new IntRect(int.Parse(v[0]), int.Parse(v[1]), int.Parse(v[2]), int.Parse(v[3])); edits.Add(r);
            for (int x = r.left; x <= r.right; x++) for (int y = r.bottom; y <= r.top; y++) Sim.room.Tiles[x, y].Terrain = v[4] == "s" ? Room.Tile.TerrainType.Solid : Room.Tile.TerrainType.Air;
        }
        NavCat.Edited(Sim.room);
        var navs = cats.Select(c => new NavCat(c)).ToList();
        foreach (Player c in cats.Skip(1)) c.Destroy();
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        string K(NavEdge e) => $"{e.From}>{e.To}:{e.Kind.GetHashCode():X8}:{e.Ticks}";
        var exact = new List<NavGraph>();
        for (int k = 0; k < 3; k++) { NavGraph x = NavGen.Update(graphs[k], navs[k], edits).rest(); NavWorms.Bind(x); exact.Add(x); }
        GC.Collect(); long m0 = GC.GetTotalMemory(false); int g0n = GC.CollectionCount(0), g2n = GC.CollectionCount(2);
        proc.Refresh(); var cpu0 = proc.TotalProcessorTime; var all = System.Diagnostics.Stopwatch.StartNew();
        var jobs = Enumerable.Range(0, 3).Select(k => NavThreads.Run(() =>
        {
            NavGraph q = NavGen.Quick(graphs[k], navs[k], edits); NavWorms.Bind(q, false);
            _ = q.Ix; q.Around(default, 0f); NavPlan.Linger(q); NavGen.Near(q);
            foreach (var c in Sim.room.shortcuts.Where(c => c.shortCutType == ShortcutData.Type.RoomExit)) q.Est(CatRoute.Mouth(q, Sim.room, c.StartTile));
            return (q, ms: all.Elapsed.TotalMilliseconds);
        })).ToArray();
        System.Threading.Tasks.Task.WaitAll(jobs);
        proc.Refresh(); double cpuAll = (proc.TotalProcessorTime - cpu0).TotalSeconds;
        Console.WriteLine($"QR 三种并行 第一步 最慢{jobs.Max(j => j.Result.ms):0}ms（白猫{jobs[0].Result.ms:0} 美食家{jobs[1].Result.ms:0} 幼崽{jobs[2].Result.ms:0}） CPU合计{cpuAll * 1000:0}ms 分配{(GC.GetTotalMemory(false) - m0) / 1048576.0:0.0}MB GC0={GC.CollectionCount(0) - g0n} GC2={GC.CollectionCount(2) - g2n}");
        for (int k = 0; k < 3; k++)
        {
            NavGraph q = jobs[k].Result.q;
            var kq = new HashSet<string>(q.Edges.Select(K)); var ke = new HashSet<string>(exact[k].Edges.Select(K));
            var miss = exact[k].Edges.Where(e => !kq.Contains(K(e))).ToList();
            int longMiss = miss.Count(e => { IntVector2 f = NavPose.Tile(e.From), t = NavPose.Tile(e.To); return Math.Max(Math.Abs(f.x - t.x), Math.Abs(f.y - t.y)) >= 5; });
            Console.WriteLine($"QR {names[k]} 比精确结果少{miss.Count}（长跳{longMiss}） 多{q.Edges.Count(e => !ke.Contains(K(e)))}（没核验{q.Edges.Count(e => e.Unchecked)}）");
        }
        NavGraph quickWhite = jobs[0].Result.q;
        Player cat = cats[0]; var ks0 = (Keys)cat.controller;
        int setupBad = 0;
        bool? Walk(NavEdge e)
        {
            NavPhys st = e.P.Start;
            for (int t = 0; t < 2; t++) { var ch = cat.bodyChunks[t]; var s2 = t == 0 ? st.c0 : st.c1; ch.pos = ch.lastPos = s2.pos; ch.vel = s2.vel; }
            cat.flipDirection = st.flip;
            for (int t = 0; t < 20; t++) { ks0.Source = null; ks0.X = 0; ks0.Y = 0; ks0.Jmp = false; Sim.Step(); }
            if (CatRoute.Here(cat) != e.From) { setupBad++; return null; }
            foreach (var k in e.P.Keys) { ks0.Source = null; ks0.X = k.x; ks0.Y = k.y; ks0.Jmp = k.j; Sim.Step(); }
            for (int t = 0; t < 3 && CatRoute.Here(cat) != e.To; t++) { ks0.X = 0; ks0.Y = 0; ks0.Jmp = false; Sim.Step(); }
            return CatRoute.Here(cat) == e.To;
        }
        var ke0 = new HashSet<string>(exact[0].Edges.Select(K));
        var unverified = quickWhite.Edges.Where(e => e.Unchecked).Take(200).ToList();
        var verified = exact[0].Edges.Where(e => edits.Exists(r => { IntVector2 f = NavPose.Tile(e.From); return f.x >= r.left - 6 && f.x <= r.right + 6 && f.y >= r.bottom - 6 && f.y <= r.top + 6; })).Take(150).ToList();
        var robust = typeof(NavGen).GetMethod("Robust", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        bool One(NavEdge e)
        {
            if (e.Move == null || e.Move.Swim) return true;
            NavPhys s0 = e.P.Start; string rest = s0.Fork().Run(e.Move.Keys, e.Kick, null, null, e.Move.Whole);
            NavPhys q = s0.Fork(); q.Nudge(("PTV".IndexOf(e.From[0]) >= 0 ? Vector2.up : Vector2.right) * NavDrive.AlignOk, Vector2.zero);
            return rest != null && q.Run(e.Move.Keys, e.Kick, null, null, e.Move.Whole) == rest;
        }
        var swc = System.Diagnostics.Stopwatch.StartNew(); var one = unverified.ToDictionary(e => e, One); double tOne = swc.Elapsed.TotalMilliseconds;
        swc.Restart(); var full = unverified.ToDictionary(e => e, e => (bool)robust.Invoke(null, new object[] { e })); double tFull = swc.Elapsed.TotalMilliseconds;
        var walked = unverified.ToDictionary(e => e, Walk);
        bool Bad(Dictionary<NavEdge, bool?> d, NavEdge e) => d[e] == false;
        var vw = verified.ToDictionary(e => e, Walk);
        int fu = walked.Count(kv => kv.Value == false), fv = vw.Count(kv => kv.Value == false);
        Console.WriteLine("QR 对照组按动作 失败/总数：" + string.Join(" ", verified.GroupBy(e => e.Move?.Name ?? "按住").OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count(e => vw[e] == false)}/{g.Count(e => vw[e] != null)}")));
        Console.WriteLine("QR (a)组按动作 失败/总数：" + string.Join(" ", unverified.Where(e => new HashSet<string>(exact[0].Edges.Select(x => $"{x.From}>{x.To}:{x.Kind.GetHashCode():X8}")).Contains($"{e.From}>{e.To}:{e.Kind.GetHashCode():X8}")).GroupBy(e => e.Move?.Name ?? "按住").OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count(e => walked[e] == false)}/{g.Count(e => walked[e] != null)}")));
        string Rate(IEnumerable<NavEdge> l) { var x = l.Where(e => walked[e] != null).ToList(); return x.Count == 0 ? "-" : $"{x.Count(e => walked[e] == false)}/{x.Count}（{100.0 * x.Count(e => walked[e] == false) / x.Count:0}%）"; }
        string KK(NavEdge e) => $"{e.From}>{e.To}:{e.Kind.GetHashCode():X8}";
        string KF(NavEdge e) => $"{e.From}:{e.Kind.GetHashCode():X8}";
        var keepA = new HashSet<string>(exact[0].Edges.Select(KK)); var sameFrom = new HashSet<string>(exact[0].Edges.Select(KF));
        var ga = unverified.Where(e => keepA.Contains(KK(e))).ToList();
        var gb1 = unverified.Where(e => !keepA.Contains(KK(e)) && sameFrom.Contains(KF(e))).ToList();
        var gb2 = unverified.Where(e => !keepA.Contains(KK(e)) && !sameFrom.Contains(KF(e))).ToList();
        Console.WriteLine($"QR 分组 (a)精确结果里还在 {Rate(ga)}；(b1)同起点同动作、终点或拍数变了 {Rate(gb1)}；(b2)精确结果里没有 {Rate(gb2)}");
        var freshCat = new NavCat(cats[0]); int stale = 0; var staleEx = new List<string>();
        foreach (NavEdge e in unverified)
        {
            IntVector2 t = NavPose.Tile(e.From);
            NavEdge r = NavGen.Replay(new NavEdge { From = e.From, Move = e.Move, Kick = e.Kick, Hold = e.Move == null ? e.P.Keys[0] : ((int, int, bool)?)null }, NavPhys.At(freshCat, e.From[0], t.x, t.y, e.P.Start.flip));
            if (r == null || r.To != e.To || r.Ticks != e.Ticks || NavGen.Print(r) != NavGen.Print(e)) { stale++; if (staleEx.Count < 5) staleEx.Add($"{e.From}>{e.To}/{e.Ticks}→{r?.To}/{r?.Ticks}"); }
        }
        Console.WriteLine($"QR 全新状态重放 和第一步结果不同的{stale}/{unverified.Count} {string.Join(" ", staleEx)}");
        Console.WriteLine("QR 没核验的边按动作 失败/总数：" + string.Join(" ", unverified.GroupBy(e => e.Move?.Name ?? "按住").OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {Rate(g)}")));
        Console.WriteLine($"QR 便宜核验（只挪一个方向） 通过的{Rate(unverified.Where(e => one[e]))} 被筛掉的{Rate(unverified.Where(e => !one[e]))} 耗时{tOne:0}ms/{unverified.Count}条；完整 Robust 通过的{Rate(unverified.Where(e => full[e]))} 被筛掉的{Rate(unverified.Where(e => !full[e]))} 耗时{tFull:0}ms");
        Console.WriteLine($"QR 起点摆不准、不计入的 {setupBad}");
        int nu = walked.Count(kv => kv.Value != null), nv = vw.Count(kv => kv.Value != null);
        Console.WriteLine($"QR 真猫照按（只算能停到起点的） 没核验的边{nu}/{unverified.Count}条有效 失败{fu}（{(nu == 0 ? 0 : 100.0 * fu / nu):0}%）；对照：改动附近核验过的边{nv}/{verified.Count}条有效 失败{fv}（{(nv == 0 ? 0 : 100.0 * fv / nv):0}%）");
    }

    // stress 房 秒数 每秒次数：三处地形轮流反复炸开/填上，记改动到出新图的拍数、每拍取图耗时、收敛拍数，最后和整张重建的图比
    // bench 房 [职业]：量边重放每拍、身体碰撞每拍、不在节点时现推走法一次的耗时
    internal static void Bench(string[] a)
    {
        Sim.Open(a[1].ToUpperInvariant(), a.Length > 2 ? a[2] : "White"); Run.NoCreatures();
        NavGraph g = null; var wait = System.Diagnostics.Stopwatch.StartNew();
        while (wait.Elapsed.TotalMinutes < 10 && (g = CatRoute.Graph(Sim.cat)) == null) { Sim.Step(); System.Threading.Thread.Sleep(5); }
        if (g == null) { Console.WriteLine("BENCH 图没好"); return; }
        var edges = g.Out.Values.SelectMany(x => x).Where(e => e.Ticks > 0).Take(3000).ToList();
        for (int warm = 0; warm < 2; warm++) foreach (var e in edges.Take(200)) NavGen.Replay(e, e.Start);
        long ticks = 0; int ok = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
        foreach (var e in edges) { if (NavGen.Replay(e, e.Start) != null) ok++; ticks += e.Ticks; }
        double replay = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"BENCH 重放 {edges.Count} 条边 {ticks} 拍：共 {replay:0.0} ms，每条 {replay * 1000 / edges.Count:0} µs，每拍 {replay * 1e6 / ticks:0} ns（成 {ok}）");
        var rnd = new System.Random(1);
        foreach (int k in new[] { 0, 5, 10, 20 })
        {
            var pos = Enumerable.Range(0, k).Select(_ => new Vector2((float)rnd.NextDouble() * 60f, (float)rnd.NextDouble() * 60f)).ToArray();
            var rad = Enumerable.Range(0, k).Select(_ => 5f + (float)rnd.NextDouble() * 8f).ToArray();
            var mass = Enumerable.Range(0, k).Select(_ => 0.1f + (float)rnd.NextDouble()).ToArray();
            Vector2 c0 = new Vector2(30f, 30f), c1 = new Vector2(30f, 20f), v0 = Vector2.zero, v1 = Vector2.zero; float r0 = 9f, r1 = 8f, m0 = 0.35f, m1 = 0.35f;
            int n = 2000000; sw.Restart();
            for (int t = 0; t < n; t++)
            {
                float x0 = Mathf.Min(c0.x, c1.x) - 20f, x1 = Mathf.Max(c0.x, c1.x) + 20f, y0 = Mathf.Min(c0.y, c1.y) - 20f, y1 = Mathf.Max(c0.y, c1.y) + 20f;
                for (int i = 0; i < k; i++)
                {
                    Vector2 p = pos[i];
                    if (p.x < x0 || p.x > x1 || p.y < y0 || p.y > y1) continue;
                    for (int c = 0; c < 2; c++)
                    {
                        Vector2 q = c == 0 ? c0 : c1; float rr = (c == 0 ? r0 : r1) + rad[i], d2 = (q - p).sqrMagnitude;
                        if (d2 >= rr * rr) continue;
                        float d = Mathf.Sqrt(d2), w = mass[i] / ((c == 0 ? m0 : m1) + mass[i]); Vector2 push = (d > 0f ? (q - p) / d : Vector2.up) * ((rr - d) * w * 1e-6f);
                        if (c == 0) { c0 += push; v0 += push; } else { c1 += push; v1 += push; }
                    }
                }
            }
            double ms = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine($"BENCH 身体碰撞 邻近{k}块：每拍 {ms * 1e6 / n:0.0} ns（{c0.x + v1.y:0.0}）");
        }
        var ends = edges.Where(e => e.P.End.Key() != null).Take(300).ToList();
        int moves = 0; sw.Restart();
        foreach (var e in ends) { NavPhys end = e.P.End; end.c0.pos += new Vector2(0f, 6f); end.c1.pos += new Vector2(0f, 6f); moves += NavGen.Moves(null, f => end, false, true).Count; }
        double mv = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"BENCH 现推走法（起点不在节点，8 个方向各按住至多 120 拍）{ends.Count} 次：每次 {mv / ends.Count:0.00} ms，平均得 {(float)moves / ends.Count:0.0} 条");
    }

    internal static void Stress(string[] a)
    {
        Sim.Open(a[1].ToUpperInvariant(), "White"); Run.NoCreatures();
        var cats = new List<Player> { Sim.cat, Sim.NewCat("Gourmand", 2), Sim.NewCat("Slugpup", 3) };
        int secs = int.Parse(a[2]), every = Math.Max(1, (int)(40 / float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture)));
        long Clock() => Run.game.clock;
        var gms = new List<double>();
        bool All(Func<(int now, int done, int exact, int mark), bool> f) => cats.All(c => f(CatRoute.Versions(c)));
        var gcTicks = new List<double>(); var cpuMs = new List<double>();
        double Tick() { Sim.Step(); int gc0 = GC.CollectionCount(0); long c0 = ThreadCpu.Now(); var sw = System.Diagnostics.Stopwatch.StartNew(); foreach (Player c in cats) CatRoute.Graph(c); double ms = sw.Elapsed.TotalMilliseconds; cpuMs.Add((ThreadCpu.Now() - c0) / 1e4); if (GC.CollectionCount(0) != gc0) { gcTicks.Add(ms); return -1; } return ms; }
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (wait.Elapsed.TotalMinutes < 15 && !(cats.All(c => CatRoute.Graph(c) is NavGraph gg && gg != null) && All(v => v.exact >= 0))) { Tick(); System.Threading.Thread.Sleep(5); }
        gcTicks.Clear(); cpuMs.Clear();
        NavGraph g0 = CatRoute.Graph(Sim.cat);
        if (g0 == null) { Console.WriteLine("STRESS 图没好"); return; }
        var grounds = g0.Out.Keys.Where(n => n[0] == 'G').OrderBy(n => NavPose.Tile(n).x).ToList();
        var sites = new[] { 1, 3, 5 }.Select(k => NavPose.Tile(grounds[grounds.Count * k / 6])).ToArray();
        Console.WriteLine($"STRESS 图好了 拍{Clock()} 版本{RwTerraria.WorldSys.AimapSync.Version(Sim.room)} 三处 {string.Join(" ", sites)}");
        var grid = RwTerraria.WorldSys.FineGrid.For(Sim.room);
        var pending = new List<(int at, int ver)>(); var lat = new List<int>(); var trimLat = new List<int>(); var exactLat = new List<int>();
        var open = new List<(int at, int ver, bool done, bool trim)>();
        int ticks = secs * 40, n = 0; var pace = System.Diagnostics.Stopwatch.StartNew();
        for (int t = 0; ; t++)
        {
            int ahead = t * 25 - (int)pace.ElapsedMilliseconds; if (ahead > 0) System.Threading.Thread.Sleep(ahead);
            if (t < ticks && t % every == 0)
            {
                var site = sites[n % 3]; bool bomb = n / 3 % 2 == 0; n++;
                for (int x = site.x; x <= site.x + 2; x++) for (int y = site.y - 1; y <= site.y; y++) grid.SetStructure(x, y, bomb ? Room.Tile.TerrainType.Air : Room.Tile.TerrainType.Solid, null, null);
                open.Add((t, -1, false, false));
            }
            double ms = Tick(); if (ms >= 0) gms.Add(ms);
            int ver = RwTerraria.WorldSys.AimapSync.Version(Sim.room);
            for (int i = 0; i < open.Count; i++)
            {
                var o = open[i];
                if (o.ver < 0) o.ver = ver;
                if (!o.trim && All(v => v.mark >= o.ver || v.done >= o.ver)) { o.trim = true; trimLat.Add(t - o.at); }
                if (!o.done && All(v => v.done >= o.ver)) { o.done = true; lat.Add(t - o.at); }
                open[i] = o;
            }
            open.RemoveAll(o => o.done && o.trim);
            if (t >= ticks && open.Count == 0 && All(v => v.exact == ver)) { Console.WriteLine($"STRESS 停手后{t - ticks}拍收敛（{(t - ticks) / 40.0:0.0}s） 版本{ver}"); break; }
            if (t >= ticks + 40 * 600) { Console.WriteLine($"STRESS 停手后 600s 仍没收敛 {string.Join(" ", cats.Select(c => CatRoute.Versions(c)))} 版本{ver}"); break; }
        }
        string D(List<int> l) { var x = l.OrderBy(v => v).ToList(); return x.Count == 0 ? "-" : $"中位{x[x.Count / 2]} 九成{x[(int)(x.Count * 0.9)]} 最大{x.Last()}拍"; }
        var gm = gms.OrderBy(v => v).ToList();
        var cm = cpuMs.OrderBy(v => v).ToList();
        Console.WriteLine($"STRESS 主线程Graph的线程CPU 九九{cm[(int)(cm.Count * 0.99)]:0.00}ms 最大{cm.Last():0.00}ms（按线程周期折算；墙钟里多出来的是被系统调度出去的时间）");
        Console.WriteLine($"STRESS 改动{n}次 禁用穿过改动处的边延迟 {D(trimLat)} 新图延迟 {D(lat)} 主线程Graph(无GC拍)九九{gm[(int)(gm.Count * 0.99)]:0.00}ms 最大{gm.Last():0.00}ms；有GC的拍{gcTicks.Count}个 最大{(gcTicks.Count > 0 ? gcTicks.Max() : 0):0.00}ms");
        System.IO.Directory.CreateDirectory(a[4]);
        foreach (Player c in cats)
        {
            NavGraph fin = CatRoute.Graph(c); var nav = new NavCat(c);
            NavGraph full = NavGen.Build(nav); NavWorms.Bind(full);
            string p1 = System.IO.Path.Combine(a[4], c.SlugCatClass.value + (c.isSlugpup ? "_pup" : "") + "_upd.nav"), p2 = p1.Replace("_upd", "_full");
            NavStore.Save(fin, nav, p1); NavStore.Save(full, nav, p2);
            string K(NavEdge e) => $"{e.From}>{e.To}:{e.Kind}:{e.Ticks}";
            var ka = new HashSet<string>(fin.Edges.Select(K)); var kb = new HashSet<string>(full.Edges.Select(K));
            var ver = CatRoute.Versions(c);
            foreach (NavEdge e in fin.Edges.Where(e => !kb.Contains(K(e))).Take(6)) Console.WriteLine($"  只在收敛图 {e.From}>{e.To}({e.Move?.Name ?? "键"} {e.Ticks}) 重建里{(full.Out.ContainsKey(e.From) ? "没有" : "没这节点")}");
            foreach (NavEdge e in full.Edges.Where(e => !ka.Contains(K(e))).Take(6)) Console.WriteLine($"  只在重建 {e.From}>{e.To}({e.Move?.Name ?? "键"} {e.Ticks}) 收敛图里{(fin.Out.ContainsKey(e.From) ? "没有" : "没这节点")}");
            Console.WriteLine($"  版本 地形{ver.now} 交出{ver.done} 精确{ver.exact}");
            Console.WriteLine($"STRESS {c.SlugCatClass.value}{(c.isSlugpup ? "幼崽" : "")} 收敛图边{ka.Count} 重建边{kb.Count} 只在收敛图{ka.Count(k => !kb.Contains(k))} 只在重建{kb.Count(k => !ka.Contains(k))} 逐字节同{System.IO.File.ReadAllBytes(p1).SequenceEqual(System.IO.File.ReadAllBytes(p2))}");
        }
    }

    // reach 房 职业：读图后列出各出口之间通不通；REACHMAP=目录 时另存地形和各门可达节点，供 reachmap.py 画图
    internal static void Reach(string[] a)
    {
        Sim.Open(a[1].ToUpperInvariant(), a[2]); NavGraph g = Sim.Graph(); NavWorms.Bind(g);
        var room = Sim.room;
        var doors = room.shortcuts.Where(s => s.shortCutType == ShortcutData.Type.RoomExit).Select(s => s.StartTile).ToList();
        var near = doors.Select(d => g.Around(d, 3f)).ToList();
        var sets = new List<HashSet<string>>();
        Console.WriteLine($"REACH {room.abstractRoom.name} {a[2]} 节点{g.Out.Count} 门{doors.Count}");
        for (int i = 0; i < doors.Count; i++)
        {
            var seen = new HashSet<string>(near[i]); var used = new HashSet<NavEdge>(); var q = new Queue<NavEdge>();
            void From(NavEdge e, string at) { foreach (var st in g.Next(e, at)) { seen.Add(st.to); if (used.Add(st.o)) q.Enqueue(st.o); } }
            foreach (string n in near[i]) From(null, n);
            while (q.Count > 0) { NavEdge e = q.Dequeue(); From(e, e.To); }
            sets.Add(seen);
            string row = string.Join(" ", near.Select(n => n.Count == 0 ? "空" : n.Overlaps(seen) ? "通" : "断"));
            Console.WriteLine($"门{i}({doors[i].x},{doors[i].y}) 近{near[i].Count} 可达{seen.Count} → {row}");
        }
        if (!(Environment.GetEnvironmentVariable("REACHMAP") is string dir)) return;
        var o = new List<string> { $"{room.TileWidth} {room.TileHeight} {room.defaultWaterLevel}" };
        for (int y = room.TileHeight - 1; y >= 0; y--)
            o.Add(new string(Enumerable.Range(0, room.TileWidth).Select(x => Glyph(room.GetTile(x, y))).ToArray()));
        foreach (var d in doors) o.Add($"DOOR {d.x} {d.y}");
        foreach (string n in g.Out.Keys.Union(g.Edges.Select(e => e.To)))
        {
            var t = NavPose.Tile(n);
            o.Add($"N {n} {t.x} {t.y} {string.Concat(sets.Select(z => z.Contains(n) ? "1" : "0"))}");
        }
        System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, $"{room.abstractRoom.name}_{a[2]}.map"), o);
    }

    // 避难所睡位试算：按文件估的容量、这个体型能睡的点、同体型身体互不重叠挑出的睡位（地图上 Z 是睡位、z 是能睡没挑上、O 是入口）
    internal static void Shelter(string[] a)
    {
        Sim.Open(a[1].ToUpperInvariant(), a[2]); NavGraph g = Sim.Graph(); var room = Sim.room;
        ClanRooms.Capacity(room.abstractRoom); int cap = ClanRooms.Capacity(room.abstractRoom);
        var spots = CatRoute.SleepSpots(g, room) ?? new List<string>();
        float rh = Sim.cat.bodyChunks[0].rad, rf = Sim.cat.bodyChunks[1].rad;
        var taken = new List<(Vector2 h, Vector2 f, float rh, float rf)>(); var picked = new List<string>();
        foreach (string n in spots) { var (h, f) = g.Rest(n); if (taken.Exists(t => CatRoute.Overlap((h, f, rh, rf), t))) continue; taken.Add((h, f, rh, rf)); picked.Add(n); }
        var entries = ClanRooms.Entries(room);
        Console.WriteLine($"SHELTER {room.abstractRoom.name} {a[2]} 文件容量{cap} 能睡的点{spots.Count} 睡位{picked.Count} 入口{string.Join(" ", entries.Select(e => $"{e.x},{e.y}"))} 睡位[{string.Join(" ", picked)}]");
        var grid = Enumerable.Range(0, room.TileHeight).Select(y => Enumerable.Range(0, room.TileWidth).Select(x => Glyph(room.GetTile(x, y))).ToArray()).ToArray();
        foreach (string n in spots) { var t = NavPose.Tile(n); grid[t.y][t.x] = picked.Contains(n) ? 'Z' : 'z'; }
        foreach (var e in entries) grid[e.y][e.x] = 'O';
        for (int y = room.TileHeight - 1; y >= 0; y--) Console.WriteLine("  " + new string(grid[y]));
    }

    static char Glyph(Room.Tile t) =>
        t.Terrain == Room.Tile.TerrainType.Solid ? '#' : t.Terrain == Room.Tile.TerrainType.Slope ? '/' : t.Terrain == Room.Tile.TerrainType.Floor ? '_'
        : t.Terrain == Room.Tile.TerrainType.ShortcutEntrance ? 'O' : t.verticalBeam || t.horizontalBeam ? '|' : '.';
}
