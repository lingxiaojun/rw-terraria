using System;
using System.Collections.Generic;
using System.Linq;
using RwTerraria.Tribes;
using RWCustom;
using UnityEngine;

// clan 房 拍数 怪,x,y[,叼第几只][@房][;怪...]|- 职业:x,y[:空]...：按游戏生成一族（第一只是酋长）照游戏跑，每 10 拍打一行规划和各猫状态。
// 叼第几只：开局让怪叼住那只猫；-：无怪；空：不发矛。FOOD=n 猫的食物（缺省 10）；NOFOOD=1 拿掉房里的果子等；SPEAR=x,y[;x,y...] 在那些格放矛。
// ROOMS=房,房 也实体化这些房；NOGRAPH=房:拍 那间房到这一拍前没有导航图。
static class ClanRun
{
    static double P99(List<double> l) => l.OrderBy(x => x).ElementAt((int)(l.Count * 0.99));
    internal static void Go(string[] a)
    {
        string name = a[1].ToUpperInvariant();
        // AddFood 先取 Players[0]，模拟器里没有玩家，吃东西时临时放这只猫进去
        P.Stub(typeof(Player), "AddFood", null, new Action<Action<Player, int>, Player, int>((o, self, add) =>
        {
            var ps = Run.game.Players;
            if (ps.Count > 0) { o(self, add); return; }
            ps.Add(self.abstractCreature);
            try { o(self, add); } finally { ps.Clear(); }
        }));
        Sim.room = Run.RealRoom(name);
        Room room = Sim.room;
        var rooms = new List<Room> { room };
        if (Environment.GetEnvironmentVariable("ROOMS") is string rs) rooms.AddRange(rs.Split(',').Select(r => Run.Realize(Run.world.GetAbstractRoom(r))));
        Run.NoCreatures();
        var clan = new Clan { Id = 99, Region = name.Split('_')[0], Room = name };
        var specs = a.Skip(4).Select(s => s.Split(':')).ToList();
        foreach (var (s, i) in specs.Select((s, i) => (s, i)))
            clan.Cats.Add(new Cat { Clan = clan, Seed = 1000 + i, Class = s[0], Food = int.Parse(Environment.GetEnvironmentVariable("FOOD") ?? "10"), Adult = s[0] != "Slugpup", Chief = i == 0 });
        foreach (Room r in rooms)
            foreach (string cls in clan.Cats.Select(c => c.Class).Distinct())
            {
                Sim.room = r; Sim.cat = Sim.NewCat(cls, 77); Sim.nav = new NavCat(Sim.cat);
                string path = CatRoute.StorePath(r, Sim.cat); System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                if (!System.IO.File.Exists(path)) try { NavStore.Save(Sim.Graph(), Sim.nav, path); } catch (System.IO.IOException) { }   // 各局共用，别的局可能正读着
                Sim.cat.Destroy(); r.abstractRoom.RemoveEntity(Sim.cat.abstractCreature);
            }
        Sim.room = room;
        // 后台读图不走拍地等它好，拍数才确定；NOGRAPH 那间房到点前当没图
        string[] nq = Environment.GetEnvironmentVariable("NOGRAPH")?.Split(':'); long until = nq == null ? 0 : long.Parse(nq[1]);
        P.Stub(typeof(CatRoute), "Graph", new[] { typeof(Player) }, new Func<Func<Player, NavGraph>, Player, NavGraph>((o, p) =>
        {
            if (nq != null && p.room?.abstractRoom.name == nq[0] && Run.game.clock < until) { o(p); return null; }
            NavGraph g; var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int w = 0; ((g = o(p)) == null || CatRoute.Building(p)) && p.room != null && w < 30000; w++) System.Threading.Thread.Sleep(10);
            Sim.Waited += sw.Elapsed.TotalMilliseconds;
            return g;
        }));
        var bodies = new List<Player>();
        foreach (var (cat, s) in clan.Cats.Zip(specs, (c, s) => (c, s)))
        {
            var xy = s[1].Split(',').Select(int.Parse).ToArray();
            Clans.Spawn(room.world, room.abstractRoom, cat, new IntVector2(xy[0], xy[1]));
            if (s.Length > 2 && s[2] == "空") cat.Mind.Armed = true;
            bodies.Add((Player)cat.Body.realizedCreature);
        }
        if (Environment.GetEnvironmentVariable("NOFOOD") == "1")
            foreach (var e in room.abstractRoom.entities.OfType<AbstractPhysicalObject>().Where(o => !(o is AbstractCreature) && o.realizedObject is IPlayerEdible).ToList())
            { e.realizedObject.Destroy(); e.Destroy(); room.abstractRoom.RemoveEntity(e); }
        foreach (string sp in Environment.GetEnvironmentVariable("SPEAR")?.Split(';') ?? new string[0])
        {
            var xy = sp.Split(',').Select(int.Parse).ToArray();
            var sa = new AbstractSpear(room.world, null, room.GetWorldCoordinate(new IntVector2(xy[0], xy[1])), Run.game.GetNewID(), false);
            room.abstractRoom.AddEntity(sa); sa.RealizeInRoom();
        }
        // ITEM=类型,x,y;...：放可吃的东西（AbstractObjectType 名）
        foreach (string it in Environment.GetEnvironmentVariable("ITEM")?.Split(';') ?? new string[0])
        {
            var f = it.Split(',');
            var at = room.GetWorldCoordinate(new IntVector2(int.Parse(f[1]), int.Parse(f[2])));
            var ia = f[0] == "DangleFruit" ? new DangleFruit.AbstractDangleFruit(room.world, null, at, Run.game.GetNewID(), -1, -1, false, null)
                : new AbstractConsumable(room.world, new AbstractPhysicalObject.AbstractObjectType(f[0]), null, at, Run.game.GetNewID(), -1, -1, null);
            room.abstractRoom.AddEntity(ia); ia.RealizeInRoom();
        }
        // 等各猫的导航代价算好再放怪
        for (int t = 0; t < 600 && bodies.Any(b => CatRoute.Trips(b).trips == null); t++) { Sim.Step(); }
        var stepNoGc = new List<double>(); int gcLast = GC.CollectionCount(0);
        var stepAll = new List<double>();
        var touching = new HashSet<(Creature, int)>(); var grabbedSet = new HashSet<(Creature, int)>();
        Sim.Measure = true;
        var foes = a[3] == "-" ? new List<Creature>() : a[3].Split(';').Select(f => f.Split('@')).Select(f => (f[0].Split(','), f.Length > 1 ? Run.world.GetAbstractRoom(f[1]).realizedRoom : room)).Select(f => Sim.Spawn(f.Item1[0], int.Parse(f.Item1[1]), int.Parse(f.Item1[2]), f.Item2)).ToList();
        Creature foe = foes.FirstOrDefault();
        // 蜥蜴要有画面模块，腿才抓地，扑咬才可能发生
        foreach (Creature f in foes) if (f is Lizard) f.InitiateGraphicsModule();
        // 小针虫要认场景里的母虫
        foreach (Creature f in foes) if (f.abstractCreature.abstractAI is NeedleWormAbstractAI na && f is SmallNeedleWorm) na.mother = foes.FirstOrDefault(m => m is BigNeedleWorm)?.abstractCreature;
        // LIFE=去处[:来处] 锁定去处，给了来处就当刚从那间进来；CAMP=1（配 LIFE）去处当营地
        string[] life = Environment.GetEnvironmentVariable("LIFE")?.Split(':');
        if (life != null) { clan.Life.Probe(Run.world.GetAbstractRoom(life.Length > 1 ? life[1] : name), Run.world.GetAbstractRoom(life[0])); clan.Life.ForcedGoal = Run.world.GetAbstractRoom(life[0]); }
        clan.Life.ForcedCamp = Environment.GetEnvironmentVariable("CAMP") == "1";
        // MEM=房:险:几拍前;...：预置族群记忆
        foreach (string mm in Environment.GetEnvironmentVariable("MEM")?.Split(';') ?? new string[0])
        {
            var f = mm.Split(':'); float seen = float.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture), ago = float.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture);
            bool decay = typeof(ClanLife).GetMethod("Stretch", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) != null;
            var note = clan.Life.Memory.Visit(Run.world.GetAbstractRoom(f[0]), RwTerraria.Progression.Stages.Cycle(Run.game), Run.game.world.rainCycle.timer - ago);
            note.Rate = decay ? seen / Peril.Ahead : seen / CatHunt.Span(Run.game);
        }
        var fs = a[3].Split(';')[0].Split('@')[0].Split(',');
        if (fs.Length > 3)
        {
            Player v = bodies[int.Parse(fs[3])];
            foreach (BodyChunk ch in foe.bodyChunks) { ch.pos = ch.lastPos = v.mainBodyChunk.pos + Custom.RNV(); ch.vel = Vector2.zero; }
            foe.Grab(v, 0, 0, Creature.Grasp.Shareability.CanOnlyShareWithNonExclusive, 1f, true, true);
        }
        // 模拟器里没有玩家，AddQuarterFood 取 Players[0] 会越界
        On.Player.AddQuarterFood += (orig, self) =>
        {
            if (!self.isNPC || self.abstractCreature.world.game.Players.Count > 0 || self.redsIllness != null) { orig(self); return; }
            if (self.FoodInStomach >= self.MaxFoodInStomach) return;
            self.playerState.quarterFoodPoints++;
            if (self.playerState.quarterFoodPoints > 3) { self.playerState.quarterFoodPoints -= 4; self.AddFood(1); }
        };
        if (Environment.GetEnvironmentVariable("TICKPROBE") != null)
            Console.WriteLine($"SLERP {Vector3.Slerp(new Vector3(-60f, -1.8f, 0f), Vector3.up, 0.1f)} 角{Vector2.Angle(Vector3.Slerp(new Vector2(-60f, -1.8f), Vector2.up, 0.1f), new Vector2(-0.42f, -0.91f))} 原版式{Vector2.Angle(new Vector2(-60f, -1.8f), new Vector2(-0.42f, -0.91f))}");
        // TICKPROBE：蜥蜴每次挨打时打印受击方向、部位与张嘴
        if (Environment.GetEnvironmentVariable("TICKPROBE") != null)
            On.Lizard.Violence += (orig, self, src, dir, ch, app, type, dmg, stun) =>
            {
                var bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                bool sh = dir.HasValue && (bool)typeof(Lizard).GetMethod("HitHeadShield", bf).Invoke(self, new object[] { dir.Value });
                bool mo = dir.HasValue && (bool)typeof(Lizard).GetMethod("HitInMouth", bf).Invoke(self, new object[] { dir.Value });
                var c0 = self.bodyChunks[0]; int rc = Array.IndexOf(self.bodyChunks, c0.rotationChunk);
                Console.WriteLine($"VIO {self.room?.game.clock} 节{ch?.index} 来{(dir.HasValue ? dir.Value.normalized.ToString("0.00") : "-")} 朝{c0.Rotation.ToString("0.00")} 参照{rc} 头尾{(c0.pos - self.bodyChunks[2].pos).normalized.ToString("0.00")} 头颈{(c0.pos - self.bodyChunks[1].pos).normalized.ToString("0.00")} 嘴{self.JawOpen:0.00} 盾{(sh ? 1 : 0)} 嘴中{(mo ? 1 : 0)} 伤{dmg:0.00} {type}");
                orig(self, src, dir, ch, app, type, dmg, stun);
            };
        if (Environment.GetEnvironmentVariable("TICKPROBE") != null)
            Console.WriteLine("EXITS " + string.Join(" ", room.shortcuts.Where(sc => sc.shortCutType == ShortcutData.Type.RoomExit).Select(sc => $"{sc.StartTile.x},{sc.StartTile.y}->{(sc.destNode >= 0 && sc.destNode < room.abstractRoom.connections.Length && room.abstractRoom.connections[sc.destNode] >= 0 ? Run.world.GetAbstractRoom(room.abstractRoom.connections[sc.destNode])?.name : "?")}")) + $" 房宽{room.TileWidth}高{room.TileHeight}");
        string T(PhysicalObject o) => o == null ? "-" : room.GetTilePosition(o.firstChunk.pos).ToString().Replace(" ", "");
        int ticks = int.Parse(a[2]); var thrown = new HashSet<Spear>(); var tick = new List<double>(); var tA = new List<double>(); var tb = new List<double>(); int gc0 = GC.CollectionCount(0), gcMax0 = GC.CollectionCount(GC.MaxGeneration); long heap0 = GC.GetTotalMemory(true), heapPeak = heap0;
        int left = -1, enter = -1;
        var hist = new Dictionary<int, List<int>>(); var calp = new List<(int t0, long clk, int ci, Peril cp)>();
        // TRACE=文件（NOTRACE=1 不写）：同实机 ClanRec 的 trace.csv
        var bfs = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var rec = typeof(Clans).Assembly.GetType("RwTerraria.AutoTest.ClanRec"); var rows = rec?.GetMethod("Rows", bfs);
        string trace = rows == null || Environment.GetEnvironmentVariable("NOTRACE") == "1" ? null : Environment.GetEnvironmentVariable("TRACE");
        if (trace != null)
        {
            System.IO.File.WriteAllText(trace, (string)rec.GetField("Head", bfs).GetValue(null));
            rec.GetMethod("Hook", bfs).Invoke(null, new object[] { new Func<Clan>(() => clan), new Action<string>(x => System.IO.File.AppendAllText(trace, x)) });
        }
        for (int t = 0; t < ticks; t++)
        {
            double before = CatHunt.AssignMs + Peril.SnapMs, b1 = CatHunt.AssignMs, b2 = Peril.SnapMs;
            var tickWatch = System.Diagnostics.Stopwatch.StartNew();
            Sim.Step();
            // TICKPROBE=起拍:末拍：逐拍打印各猫与蜥蜴的状态
            if (Environment.GetEnvironmentVariable("TICKPROBE")?.Split(':') is string[] pr && t >= int.Parse(pr[0]) && t <= int.Parse(pr[1]))
                foreach (Player pq in bodies) if (pq.room != null)
                    Console.WriteLine($"PROBE {t} {bodies.IndexOf(pq)} 头{pq.bodyChunks[0].pos.x:0},{pq.bodyChunks[0].pos.y:0} 脚{pq.bodyChunks[1].pos.x:0},{pq.bodyChunks[1].pos.y:0} 速{pq.mainBodyChunk.vel.x:0.0},{pq.mainBodyChunk.vel.y:0.0} 键{pq.input[0].x},{pq.input[0].y}{(pq.input[0].jmp ? "跳" : "")} {pq.bodyMode}/{pq.animation} 氧{pq.aerobicLevel:0.00} 瘫{(pq.gourmandExhausted ? 1 : 0)} 手{pq.grasps[0]?.grabbed?.GetType().Name ?? "-"}");
            if (Environment.GetEnvironmentVariable("TICKPROBE")?.Split(':') is string[] pr2 && t >= int.Parse(pr2[0]) && t <= int.Parse(pr2[1]))
            {
                foreach (var lq in foes.OfType<Lizard>())
                {
                    Vector2 mouth = lq.mainBodyChunk.pos + (lq.mainBodyChunk.pos - lq.bodyChunks[1].pos).normalized * lq.lizardParams.biteInFront;
                    var bd = typeof(Lizard).GetField("biteDelay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(lq);
                    Console.WriteLine($"PLIZ {t} 头{lq.mainBodyChunk.pos.x:0},{lq.mainBodyChunk.pos.y:0} 速{lq.mainBodyChunk.vel.x:0.0},{lq.mainBodyChunk.vel.y:0.0} 动{lq.animation} {lq.AI?.behavior} 盯{bodies.FindIndex(b => b.abstractCreature == lq.AI?.focusCreature?.representedCreature)} 嘴开{lq.JawOpen:0.00} 冷{bd} 能咬{(lq.JawReadyForBite ? 1 : 0)} 晕{lq.stun} 握{lq.grasps[0]?.grabbed?.GetType().Name ?? "-"} 嘴距[{string.Join(" ", bodies.Select(b => b.room == room ? b.bodyChunks.Min(ch => (mouth - ch.pos).magnitude - Mathf.Max(8f, ch.rad) - lq.lizardParams.biteRadBonus).ToString("0") : "-"))}] 盯龄{lq.AI?.focusCreature?.age} 主距焦[{(lq.AI?.focusCreature?.representedCreature?.realizedCreature is Creature fc ? string.Join(" ", fc.bodyChunks.Select(ch => (ch.pos - lq.mainBodyChunk.pos).magnitude.ToString("0"))) : "-")}] 朝{(lq.bodyChunks[0].pos - lq.bodyChunks[1].pos).normalized.x:0.0},{(lq.bodyChunks[0].pos - lq.bodyChunks[1].pos).normalized.y:0.0} 挡左来{((bool)typeof(Lizard).GetMethod("HitHeadShield", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(lq, new object[] { Vector2.left }) ? 1 : 0)} 血{(lq.State as LizardState)?.health:0.00} 矛[{string.Join(" ", room.updateList.OfType<Spear>().Select(sp => T(sp) + (sp.grabbedBy.Count > 0 ? "持" : sp.mode == Weapon.Mode.StuckInCreature ? "插" : sp.mode == Weapon.Mode.StuckInWall ? "墙" : "")))}] 咬率{CatFoe.Grip(lq.Template):0.000} 吞距{lq.lizardParams.attemptBiteRadius:0}");
                }
                for (int ci = 0; ci < bodies.Count; ci++)
                {
                    Player cb = bodies[ci];
                    var pk = CatRoute.Peek(cb);
                    if (cb.room != room || cb.dead || !(pk.peril is Peril cp)) continue;
                    var at = room.GetTilePosition(cb.mainBodyChunk.pos);
                    string here = pk.at != null && pk.graph != null ? pk.graph.Near(pk.at) : null;
                    float e = here != null && pk.trips != null && pk.trips.TryGetValue(here, out Peril.Trip tr0) ? Peril.Loss(cp.Lives(Run.game.clock, tr0, Peril.Head(pk.graph, here), 40f)) : -1f;
                    Console.WriteLine($"PCAT {t} {ci} 格{at.x},{at.y} 节{here} {cb.bodyMode} {cb.AI?.behaviorType} 键{cb.input[0].x},{cb.input[0].y}{(cb.input[0].jmp ? "跳" : "")} 速{cb.mainBodyChunk.vel.x:0.0} 到{string.Join("/", foes.Select(f => cp.Contact(f, at, Run.game.clock) is float ar && ar < 1e9f ? ar.ToString("0") : "-"))} 当拍{Peril.Loss(cp.Now(at, Run.game.clock)):0.000} 待40{e:0.00} 快照龄{Run.game.clock - cp.Origin} 意{Clans.CatOf(cb.abstractCreature).Mind.Goal} 位{Clans.CatOf(cb.abstractCreature).Mind.Aim ?? "-"} 组{(Clans.CatOf(cb.abstractCreature).Mind.Aims is HashSet<string> ag ? $"{ag.Count}{(here != null && ag.Contains(here) ? "含此" : "")}[{string.Join(" ", ag.Take(6))}]" : "-")} 导[{(CatRoute.Dbg(cb) is string dg ? dg.Substring(0, Math.Min(dg.Length, 260)) : "")}] 投判{(CatHunt.Target(Clans.CatOf(cb.abstractCreature), room) is Creature tg ? $"{CatHunt.Shot(cb, false, tg)}/{CatHunt.Shot(cb, true, tg)}" : "-")} 靶{CatHunt.Target(Clans.CatOf(cb.abstractCreature), room)?.Template.type.value ?? "-"} 食{CatHunt.Food(Clans.CatOf(cb.abstractCreature), room)?.GetType().Name ?? "-"} 捡{cb.AI?.grabTarget?.GetType().Name ?? "-"}{(cb.AI?.grabTarget != null ? T(cb.AI.grabTarget) : "")} 原目{(cb.AI?.pathFinder?.GetDestination is WorldCoordinate wd && wd.TileDefined ? $"{wd.x},{wd.y}" : "-")} 选项{Clans.CatOf(cb.abstractCreature).Mind.Options?.Split(new[] { " 实测" }, StringSplitOptions.None)[0]} {System.Text.RegularExpressions.Regex.Match(CatRoute.Dbg(cb), "目标.*$").Value}");
                }
            }
            if (bodies[0].abstractCreature.Room == room.abstractRoom) enter = bodies[0].inShortcut ? (enter < 0 ? t : enter) : -1;
            else if (left < 0) left = enter < 0 ? t : enter;
            if (t % 20 == 0) heapPeak = Math.Max(heapPeak, GC.GetTotalMemory(false));
            tick.Add(CatHunt.AssignMs + Peril.SnapMs - before); stepAll.Add(tickWatch.Elapsed.TotalMilliseconds); { int gcn = GC.CollectionCount(0); if (gcn == gcLast) stepNoGc.Add(tickWatch.Elapsed.TotalMilliseconds); gcLast = gcn; } tA.Add(CatHunt.AssignMs - b1); tb.Add(Peril.SnapMs - b2);
            Clans.Tick(clan);
            foreach (Spear s in room.updateList.OfType<Spear>().Where(s => s.mode == Weapon.Mode.Thrown && s.thrownBy is Player).ToList())
                if (thrown.Add(s)) Console.WriteLine($"  {t} 投矛 {bodies.IndexOf((Player)s.thrownBy)} 自{T(s)} 怪{T(foe)}");
            thrown.RemoveWhere(s => s.mode != Weapon.Mode.Thrown);
            // CAL=1：记怪嘴够得着、叼住，以及各猫的预测到达拍和待 40 拍被抓的可能
            if (Environment.GetEnvironmentVariable("CAL") == "1")
            {
                foreach (Creature f in foes) for (int ci = 0; ci < bodies.Count; ci++)
                {
                    Player cb = bodies[ci];
                    var k2 = (f, ci);
                    if (!cb.grabbedBy.Exists(g => g.grabber == f)) grabbedSet.Remove(k2);
                    else if (grabbedSet.Add(k2)) Console.WriteLine($"GRAB {t} {ci} {foes.IndexOf(f)}");
                    if (cb.room != room || cb.dead) continue;
                    bool near = f is Lizard lz && !f.dead && cb.bodyChunks.Any(ch => (lz.mainBodyChunk.pos + (lz.mainBodyChunk.pos - lz.bodyChunks[1].pos).normalized * lz.lizardParams.biteInFront - ch.pos).magnitude < Mathf.Max(8f, ch.rad) + lz.lizardParams.biteRadBonus);
                    if (near && !touching.Contains(k2)) { var lz2 = (Lizard)f; Console.WriteLine($"TOUCH {t} {ci} {foes.IndexOf(f)} 嘴{lz2.JawOpen:0.00} 能咬{(lz2.JawReadyForBite ? 1 : 0)} {lz2.AI?.behavior} 盯{(lz2.AI?.focusCreature?.representedCreature == cb.abstractCreature ? 1 : 0)} 看见{(lz2.AI?.focusCreature?.VisualContact == true ? 1 : 0)} 动{lz2.animation}"); }
                    if (near) touching.Add(k2); else touching.Remove(k2);
                }
                if (t % 10 == 0)
                    for (int ci = 0; ci < bodies.Count; ci++)
                    {
                        Player cb = bodies[ci];
                        var pk = CatRoute.Peek(cb);   // 只读，不改变猫的行为
                        if (cb.room != room || cb.dead || !(pk.peril is Peril cp) || pk.trips == null) continue;
                        string here = pk.at != null && pk.graph != null ? pk.graph.Near(pk.at) : null;
                        float e = here != null && pk.trips.TryGetValue(here, out Peril.Trip tr0) ? Peril.Loss(cp.Lives(Run.game.clock, tr0, Peril.Head(pk.graph, here), 40f)) : 1f;
                        foreach (var lf in foes.OfType<Lizard>()) Console.WriteLine($"LIZ {t} {ci} {foes.IndexOf(lf)} {lf.AI?.behavior} {(lf.AI?.preyTracker?.MostAttractivePrey?.representedCreature == cb.abstractCreature ? 1 : 0)} 动{lf.animation} 速{lf.mainBodyChunk.vel.x:0.0},{lf.mainBodyChunk.vel.y:0.0} 重{lf.applyGravity} 迹{CatFoe.ArriveTrace(lf, room.GetTilePosition(cb.mainBodyChunk.pos))?.ToString("0") ?? "-"} 地{lf.mainBodyChunk.contactPoint.y} 猫姿{cb.bodyMode} 猫下格迹{CatFoe.ArriveTrace(lf, room.GetTilePosition(cb.mainBodyChunk.pos) + new IntVector2(0, -1))?.ToString("0") ?? "-"} 挂虫{room.updateList.OfType<WormGrass>().Sum(g => g.patches.Sum(pt => pt.worms.Count(w => w.attachedChunk?.owner == lf)))} 身[{string.Join(" ", lf.bodyChunks.Select(bc => room.GetTilePosition(bc.pos)).Select(bt => (bt.x < 0 || bt.y < 0 || bt.x >= room.TileWidth || bt.y >= room.TileHeight) ? $"{bt.x},{bt.y}:外" : $"{bt.x},{bt.y}:{(lf.Template.AccessibilityResistance(room.aimap.map[bt.x, bt.y].acc).Allowed ? "可" : "否")}{room.aimap.map[bt.x, bt.y].outgoingPaths.Count(m => room.aimap.ConnectionCostForCreature(m, lf.Template).Allowed)}"))}]");
                        Console.WriteLine($"CAL {t} {ci} {T(cb)} {e:0.000} " + string.Join(" ", foes.Select(f => (cp.Contact(f, room.GetTilePosition(cb.mainBodyChunk.pos), Run.game.clock) is float ar && ar < 1e9f ? ar.ToString("0") : "-") + ((f as Lizard)?.AI?.focusCreature?.representedCreature == cb.abstractCreature ? "*" : ""))));
                    }
            }
            // 每只怪的被抓风险沿猫此后 40 拍实际走的格算，到点打 CALP
            if (Environment.GetEnvironmentVariable("CAL") == "1")
            {
                for (int ci = 0; ci < bodies.Count; ci++)
                {
                    Player cb = bodies[ci];
                    if (!hist.TryGetValue(ci, out var hl)) hist[ci] = hl = new List<int>();
                    var tt = room.GetTilePosition(cb.bodyChunks[0].pos); hl.Add((tt.x & 0xFFFF) | (tt.y << 16));
                    if (t % 10 == 0 && cb.room == room && !cb.dead && !foes.Any(f => cb.grabbedBy.Exists(g => g.grabber == f)) && CatRoute.Peek(cb).peril is Peril cp0) calp.Add((t, Run.game.clock, ci, cp0));
                }
                foreach (var pe in calp.ToList())
                {
                    Player cb = bodies[pe.ci];
                    if (t < pe.t0 + 40 && !foes.Any(f => cb.grabbedBy.Exists(g => g.grabber == f)) && !cb.dead && t < ticks - 1) continue;
                    calp.Remove(pe);
                    var rl = new List<int>();
                    foreach (int k in hist[pe.ci].Skip(pe.t0).Take(t - pe.t0)) { if (rl.Count > 0 && rl[rl.Count - 2] == k) rl[rl.Count - 1]++; else { rl.Add(k); rl.Add(1); } }
                    if (rl.Count == 0) continue;
                    float[] parts = pe.cp.Parts(rl.ToArray(), pe.clk); int nc = pe.cp.Count;
                    for (int si = 0; si < nc; si++) if (pe.cp.Source(si) is Creature sc && foes.IndexOf(sc) is int fi && fi >= 0)
                        Console.WriteLine($"CALP {pe.t0} {t} {pe.ci} {fi} {parts[si]:0.0000} {parts[nc + si]:0.0000}");
                }
            }
            // HASH=1：每拍打各猫的位置和按键（找逐拍分歧用）
            if (Environment.GetEnvironmentVariable("HASH") == "1")
                Console.WriteLine($"H {t} " + string.Join(" ", bodies.Select((b, i) => $"{i}:{b.mainBodyChunk.pos.x:0.000},{b.mainBodyChunk.pos.y:0.000},{b.input[0].x}{b.input[0].y}{(b.input[0].jmp ? 1 : 0)}{(b.input[0].thrw ? 1 : 0)}{(b.input[0].pckp ? 1 : 0)},{b.AI?.behaviorType}")));
            if (t % 10 != 0) continue;
            string plan = CatHunt.Brief(clan, room) is var (pat, fight, leave, blind, stay) ? $"{(fight ? "打" : "撤")}{(leave ? " 走" : "")}{(blind ? " 盲" : "")} 留{stay:0.00} 计划于{pat} 分{string.Join("/", clan.Cats.Select(c => CatHunt.Assigned(c, room) is Creature ac ? c.Class[0] + ac.Template.type.value.Substring(0, 3) : null).Where(x => x != null))}" : "";
            string cats; try { cats = string.Join(" | ", bodies.Select((b, i) => $"{b.SlugCatClass.value[0]}{i} {T(b)} {b.AI?.behaviorType} 手{(b.grasps[0]?.grabbed?.GetType().Name ?? "空")}{(b.grabbedBy.Count > 0 ? " 被叼" : "")}{(b.dead ? " 死" : "")}{(b.room != null && CatRoute.Graph(b) is NavGraph gg && NavWorms.Shares(gg.Cat, b.bodyChunks[0].pos, b.bodyChunks[1].pos) > 0f ? " 虫" : "")}{(b.room == null ? " 无房" + Clans.CatOf(b.abstractCreature).Body?.Room?.name : b.room != room ? " 在" + b.room.abstractRoom.name : "")}{(b.inShortcut ? " 管" : "")}{(b.abstractCreature.InDen ? " 巢" : "")} 拿{b.AI?.grabTarget?.GetType().Name}{T(b.AI?.grabTarget)} 险{(b.room == null ? -1 : Math.Min(9f, CatHunt.Stay(b, Clans.CatOf(b.abstractCreature), 40f).v)):0.00} 惧{(b.AI == null ? 0 : b.AI.utilityComparer.GetUtilityTracker(b.AI.threatTracker).SmoothedUtility()):0.00} 位{Clans.CatOf(b.abstractCreature).Mind.Aim ?? "-"} 退{Clans.CatOf(b.abstractCreature).Mind.Refuge ?? "-"} 导{System.Text.RegularExpressions.Regex.Match(CatRoute.Dbg(b), "目标.*$").Value}{(Clans.CatOf(b.abstractCreature).Mind.Door is IntVector2 dd ? (CatRoute.Reached(b, CatRoute.DoorKey(dd)) is bool rr ? (rr ? "到" : "失") : "走") : "")}{(CatRoute.Unreachable(b) ? "失" : "")}")); } catch (NullReferenceException) { cats = "?"; }
            if (trace != null) System.IO.File.AppendAllText(trace, (string)rows.Invoke(null, new object[] { clan, Run.game }));
            Console.WriteLine($"CL {t} 族{clan.Life.Step}值{clan.Life.Stake:0.000} 酋{clan.Cats.IndexOf(clan.Lead)} 先{clan.Cats.IndexOf(clan.Life.Van)} 怪{string.Join("/", foes.Select(f => T(f) + (f.dead ? "死" : "")))} 叼{((foe?.grasps?.Length > 0 ? foe.grasps[0]?.grabbed : null) is Player q ? bodies.IndexOf(q).ToString() : "-")} 晕{foe?.stun} | {cats} | {plan}");
        }
        { stepAll.Sort(); stepNoGc.Sort(); Console.WriteLine($"STEP 整拍九九{stepAll[(int)(stepAll.Count * 0.99)]:0.0}ms 最大{stepAll.Last():0.0} 无GC拍九九{stepNoGc[(int)(stepNoGc.Count * 0.99)]:0.0}/最大{stepNoGc.Last():0.0}"); }
        Sim.Report();
        Console.WriteLine($"CLAN 怪{(foe == null ? "无" : foe.dead ? "死" : "活")} 叼{((foe?.grasps?.Length > 0 ? foe.grasps[0]?.grabbed : null) is Player q2 ? bodies.IndexOf(q2).ToString() : "-")} 猫死{bodies.Count(b => b.dead)} 酋出房{(left < 0 ? "-" : left.ToString())} 规划{CatHunt.AssignMs:0}ms(去怪{CatHunt.WithoutMs:0}/{(typeof(CatHunt).GetField("Withouts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) ?? "-")}次 派{CatHunt.AllotMs:0} 估{CatHunt.ComputeMs:0}/{CatHunt.Computes}次 站{CatHunt.SpotsMs:0} 撤{CatHunt.ThenMs:0}/{CatHunt.Thens}次 候{CatHunt.Cands}) 快照{Peril.SnapMs:0}ms 每拍九九{P99(tick):0.00}ms 最大{tick.Max():0.00}ms 规划九九{P99(tA):0.00}/最大{tA.Max():0.00} 快照九九{P99(tb):0.00}/最大{tb.Max():0.00} GC{GC.CollectionCount(0) - gc0}/{GC.CollectionCount(GC.MaxGeneration) - gcMax0} 决策{NavWalker.Decided}次 均{(NavWalker.Decided == 0 ? 0 : NavWalker.DecideMs / NavWalker.Decided):0.00}ms 最大{NavWalker.DecideMax:0.0}ms 内存峰{heapPeak / 1048576}MB(开局{heap0 / 1048576}MB)");
    }
}
