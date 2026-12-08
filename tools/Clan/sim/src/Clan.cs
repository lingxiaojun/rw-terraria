using System;
using System.Collections.Generic;
using System.Linq;
using RwTerraria.Tribes;
using static RwTerraria.Tribes.CatNav;
using RWCustom;
using UnityEngine;

// clan 房 拍数 怪,x,y[,叼第几只][@房][;怪...]|- 职业:x,y[:空]...：按游戏生成一族照游戏跑，每 10 拍打一行规划和各猫状态。
// 叼第几只：开局让怪叼住那只猫；-：无怪；空：不发矛。FOOD=n 猫的食物（缺省 10）；NOFOOD=1 拿掉房里的果子等；SPEAR=x,y[;x,y...] 在那些格放矛。
// ROOMS=房,房 也实体化这些房，@房 用到的房要列进来。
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
        // TIMER=n：从周期第 n 拍开始，负数为离下雨还有 -n 拍
        if (int.TryParse(Environment.GetEnvironmentVariable("TIMER"), out int timer))
        {
            if (timer < 0) timer += Run.world.rainCycle.cycleLength;
            Run.world.rainCycle.timer = timer;
            if (room.shelterDoor != null) room.shelterDoor.closedFac = Mathf.InverseLerp(430f, 80f, timer);
        }
        var rooms = new List<Room> { room };
        if (Environment.GetEnvironmentVariable("ROOMS") is string rs) rooms.AddRange(rs.Split(',').Select(r => Run.Realize(Run.world.GetAbstractRoom(r))));
        Run.NoCreatures();
        var clan = new Clan { Id = 99, Region = name.Split('_')[0], Room = name };
        var specs = a.Skip(4).Select(s => s.Split(':')).ToList();
        foreach (var (s, i) in specs.Select((s, i) => (s, i)))
            clan.Cats.Add(new Cat { Clan = clan, Seed = 1000 + i, Class = s[0], Food = int.Parse(Environment.GetEnvironmentVariable("FOOD") ?? "10"), Adult = s[0] != "Slugpup" });
        // 建图时不走拍、等它建好，等满 30 秒报错
        P.Stub(typeof(CatRoute), "Graph", new[] { typeof(Player) }, new Func<Func<Player, NavGraph>, Player, NavGraph>((o, p) =>
        {
            NavGraph g; var sw = System.Diagnostics.Stopwatch.StartNew();
            while ((g = o(p)) == null && p.room != null && sw.ElapsedMilliseconds < 30000) System.Threading.Thread.Sleep(10);
            if (g == null && p.room != null) throw new TimeoutException($"{p.room.abstractRoom.name} {p.SlugCatClass.value} 的导航图 30 秒没建好");
            Sim.Waited += sw.Elapsed.TotalMilliseconds;
            return g;
        }));
        int mainId = Environment.CurrentManagedThreadId; double inBg = 0, mainNow = 0;
        var builds = new List<double>(); var alongs = new List<double>(); var hazs = new List<double>(); var navMain = new List<double>();
        X Bg<X>(List<double> l, Func<X> f) { var sw = System.Diagnostics.Stopwatch.StartNew(); try { return f(); } finally { double ms = sw.Elapsed.TotalMilliseconds; lock (l) l.Add(ms); if (Environment.CurrentManagedThreadId == mainId) inBg += ms; } }
        X Main<X>(Func<X> f) { double b0 = inBg; var sw = System.Diagnostics.Stopwatch.StartNew(); try { return f(); } finally { mainNow += sw.Elapsed.TotalMilliseconds - (inBg - b0); } }
        P.Stub(typeof(CatRoute), "Drive", null, new Func<Func<MoreSlugcats.SlugNPCAI, Cat, bool>, MoreSlugcats.SlugNPCAI, Cat, bool>((o, ai, c) => Main(() => o(ai, c))));
        P.Stub(typeof(Lanes), "ScanAll", null, new Action<Action<RainWorldGame>, RainWorldGame>((o, g) => Main(() => { o(g); return 0; })));
        P.Stub(typeof(CatNav), "Build", new[] { typeof(Room), typeof(Kit), typeof(Grass) }, new Func<Func<Room, Kit, Grass, NavGraph>, Room, Kit, Grass, NavGraph>((o, r, k, gr) => Bg(builds, () => o(r, k, gr))));
        P.Stub(typeof(Peril), "Along", null, new Func<Func<Peril, IntVector2, long, float, (Dictionary<IntVector2, Peril.Trip>, Dictionary<IntVector2, float>, Dictionary<IntVector2, Edge>)>, Peril, IntVector2, long, float, (Dictionary<IntVector2, Peril.Trip>, Dictionary<IntVector2, float>, Dictionary<IntVector2, Edge>)>((o, pr, at, now, lead) => Bg(alongs, () => o(pr, at, now, lead))));
        P.Stub(typeof(Peril), "Field", null, new Func<Func<Peril, Peril.HazField>, Peril, Peril.HazField>((o, pr) => Bg(hazs, () => o(pr))));
        var bodies = new List<Player>();
        // JAMPROBE：边没走成时有身体挡着的每一次判定（被挡不记 / 互挡赢等 / 互挡输记 / 静止记）
        if (Environment.GetEnvironmentVariable("JAMPROBE") != null)
            P.Stub(typeof(CatNav.NavWalker), "Jammed", null, new Func<Func<CatNav.NavWalker, Edge, bool>, CatNav.NavWalker, Edge, bool>((o, w, e) =>
            {
                bool r = o(w, e); Player me = w.Me;
                if (me?.room == null || e.Cells == null) return r;
                Room rm = me.room; int H = rm.TileHeight; Vector2 to = rm.MiddleOfTile(e.To.x / 8, e.To.y); float mine = (me.mainBodyChunk.pos - to).sqrMagnitude;
                Creature c = r ? w.BlockedBy : rm.abstractRoom.creatures.Select(a => a.realizedCreature).FirstOrDefault(x => x != null && x != me && x.room == rm && !x.inShortcut && x.CollideWithObjects && x.grabbedBy.Count == 0 && !(x is Player ob && ob.onBack != null)
                    && x.bodyChunks.Any(b => Array.IndexOf(e.Cells, rm.GetTilePosition(b.pos).x * H + rm.GetTilePosition(b.pos).y) >= 0 && (b.pos - to).sqrMagnitude < mine));
                if (c == null) return r;
                bool mutual = c is Player q && Lanes.Of(rm).Walker(q)?.BlockedBy == me;
                string Who(Creature x) => x is Player pl && bodies.IndexOf(pl) >= 0 ? $"{bodies.IndexOf(pl)}" : x.GetType().Name + (x.dead ? "尸" : "");
                Console.WriteLine($"JAM {rm.game.clock} {Who(me)} 挡{Who(c)}在{T(c)} {(r ? (mutual ? "互挡赢等" : "被挡不记") : (mutual ? "互挡输记" : "静止记"))} 边{e.Kind}{e.From.x / 8},{e.From.y}->{e.To.x / 8},{e.To.y} 失败{w.Fails}");
                return r;
            }));
        // STUCK=x,y[;...]：建图前放插在墙上的横矛
        foreach (string sp in Environment.GetEnvironmentVariable("STUCK")?.Split(';') ?? new string[0])
        {
            var xy = sp.Split(',').Select(int.Parse).ToArray();
            var sa = new AbstractSpear(room.world, null, room.GetWorldCoordinate(new IntVector2(xy[0], xy[1])), Run.game.GetNewID(), false) { stuckInWallCycles = 5 };
            room.abstractRoom.AddEntity(sa); sa.RealizeInRoom();
            for (int k = 0; k < 3; k++) Sim.Step();
        }
        // 等后台读完避难所睡位
        ClanRooms.Prime(room.world).Wait();
        foreach (var (cat, s) in clan.Cats.Zip(specs, (c, s) => (c, s)))
        {
            var at = s[1].Split('@'); var xy = at[0].Split(',').Select(int.Parse).ToArray();
            Clans.Spawn(room.world, at.Length > 1 ? Run.world.GetAbstractRoom(at[1]) : room.abstractRoom, cat, new IntVector2(xy[0], xy[1]));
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
        // POLE=序号:x,y:朝向[;...]：图好后把那只猫直接摆成抱在竖杆那格上（朝向 1 右侧、-1 左侧）
        foreach (string pp in Environment.GetEnvironmentVariable("POLE")?.Split(';') ?? new string[0])
        {
            var f = pp.Split(':'); Player b = bodies[int.Parse(f[0])]; var xy = f[1].Split(',').Select(int.Parse).ToArray(); int side = int.Parse(f[2]);
            Vector2 mid = room.MiddleOfTile(new IntVector2(xy[0], xy[1]));
            b.bodyChunks[0].pos = b.bodyChunks[0].lastPos = mid + new Vector2(5f * side, 10f);
            b.bodyChunks[1].pos = b.bodyChunks[1].lastPos = mid + new Vector2(5f * side, -7f);
            foreach (var ch in b.bodyChunks) ch.vel = Vector2.zero;
            b.flipDirection = side; b.animation = Player.AnimationIndex.ClimbOnBeam; b.bodyMode = Player.BodyModeIndex.ClimbingOnBeam;
        }
        var stepNoGc = new List<double>(); int gcLast = GC.CollectionCount(0);
        var stepAll = new List<double>();
        var touching = new HashSet<(Creature, int)>(); var grabbedSet = new HashSet<(Creature, int)>();
        Sim.Measure = true;
        var foes = a[3] == "-" ? new List<Creature>() : a[3].Split(';').Select(f => f.Split('@')).Select(f => (f[0].Split(','), f.Length > 1 ? Run.world.GetAbstractRoom(f[1]).realizedRoom : room)).Select(f => Sim.Spawn(f.Item1[0], int.Parse(f.Item1[1]), int.Parse(f.Item1[2]), f.Item2)).ToList();
        // DEAD=1：怪生成后就死，当尸体
        if (Environment.GetEnvironmentVariable("DEAD") != null) foreach (Creature f in foes) f.Die();
        Creature foe = foes.FirstOrDefault();
        // 蜥蜴要有画面模块，腿才抓地，扑咬才可能发生
        foreach (Creature f in foes) if (f is Lizard) f.InitiateGraphicsModule();
        // 小针虫要认场景里的母虫
        foreach (Creature f in foes) if (f.abstractCreature.abstractAI is NeedleWormAbstractAI na && f is SmallNeedleWorm) na.mother = foes.FirstOrDefault(m => m is BigNeedleWorm)?.abstractCreature;
        // LIFE=去处[:来处] 锁定去处，给了来处就当刚从那间进来；CAMP=1 去处当营地，没给 LIFE 就自己挑
        string[] life = Environment.GetEnvironmentVariable("LIFE")?.Split(':');
        if (life != null) { clan.Life.Probe(Run.world.GetAbstractRoom(life.Length > 1 ? life[1] : name), Run.world.GetAbstractRoom(life[0])); clan.Life.ForcedGoal = Run.world.GetAbstractRoom(life[0]); }
        else clan.Life.Probe(room.abstractRoom, null);   // 先认世界，免得第一拍重置清掉 CAMP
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
        var laneT = new List<double>(); var driveT = new List<double>(); var laneNg = new List<double>(); var driveNg = new List<double>(); int gcFull = GC.CollectionCount(2);
        int ticks = int.Parse(a[2]); var thrown = new HashSet<Spear>(); var tick = new List<double>(); var tA = new List<double>(); var tb = new List<double>(); int gc0 = GC.CollectionCount(0), gcMax0 = GC.CollectionCount(GC.MaxGeneration); long heap0 = GC.GetTotalMemory(true), heapPeak = heap0;
        int left = -1, enter = -1;
        // TRACE=文件（NOTRACE=1 不写）：同实机 ClanRec 的 trace.csv
        var bfs = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var rec = typeof(Clans).Assembly.GetType("RwTerraria.AutoTest.ClanRec"); var rows = rec?.GetMethod("Rows", bfs);
        string trace = rows == null || Environment.GetEnvironmentVariable("NOTRACE") == "1" ? null : Environment.GetEnvironmentVariable("TRACE");
        if (trace != null)
        {
            System.IO.File.WriteAllText(trace, (string)rec.GetField("Head", bfs).GetValue(null));
            rec.GetMethod("Hook", bfs).Invoke(null, new object[] { new Func<Clan>(() => clan), new Action<string>(x => System.IO.File.AppendAllText(trace, x)) });
        }
        int n0 = bodies.Count; var ate = new int[n0]; var took = new int[n0]; var worm = new int[n0]; var inGrass = new int[n0]; var lastRet = new string[n0]; var stuck = new int[n0];
        var hazT = new int[n0]; var hazHi = new int[n0]; var hazMax = new float[n0]; var hazShare = new List<float>(); var hazVers = new HashSet<float[]>();
        var walksF = typeof(CatRoute).GetField("walks", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
        CatNav.NavWalker WalkerOf(Player q) { var a = new object[] { q, null }; if (!(bool)walksF.GetType().GetMethod("TryGetValue").Invoke(walksF, a)) return null; return (CatNav.NavWalker)a[1].GetType().GetField("Walker", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public).GetValue(a[1]); }
        var food = bodies.Select(b => b.playerState.foodInStomach * 4 + b.playerState.quarterFoodPoints).ToArray(); var held = bodies.Select(b => b.grasps.Select(g => g?.grabbed).ToArray()).ToArray();
        var dirty = new Dictionary<string, int>(); var moves = bodies.Select(_ => new List<string>()).ToArray(); var where = bodies.Select(b => b.room?.abstractRoom.name).ToArray();
        // GOALPROBE=1：开局列各物件的取物点，之后每只猫换目标、拿起东西、被虫缠上或脱开时各打一行
        bool gp = Environment.GetEnvironmentVariable("GOALPROBE") == "1"; var lastKey = new string[n0]; var wormed = new bool[n0];
        string Need(NavGraph g, IEnumerable<IntVector2> ns) => ns.Any() ? $"{ns.Max(n => g.Exit(n, 0)):0}/{ns.Max(n => g.Exit(n, 1)):0.00}/{ns.Max(n => g.Exit(n, 2)):0.00}" : "-";
        if (gp)
            foreach (var o in room.updateList.OfType<PhysicalObject>().Where(o => !(o is Creature)).ToList())
                for (int ci = 0; ci < n0; ci++)
                {
                    var sp = CatRoute.GrabSpots(bodies[ci], o); var g = CatRoute.Peek(bodies[ci]).graph; if (g == null) continue;
                    Console.WriteLine($"ITEM {o.GetType().Name} {T(o)} 猫{ci} 取物点{sp.Count} 干净{sp.Count(g.Clean)} 出来所需(气/缠/拉)最大{Need(g, sp)} 行程{(CatRoute.GrabTrip(bodies[ci], o) is var (gn, gt) ? Nm(gn) + " " + gt.Ticks.ToString("0") + "拍" : "无")}");
                }
        var sleepLast = new string[n0];
        for (int t = 0; t < ticks; t++)
        {
            mainNow = 0;
            double before = CatHunt.AssignMs + Peril.SnapMs, b1 = CatHunt.AssignMs, b2 = Peril.SnapMs;
            var tickWatch = System.Diagnostics.Stopwatch.StartNew();
            double lane0 = CatNav.Lanes.ScanMs, drive0 = CatRoute.DriveMs;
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
                    IntVector2? here = pk.graph?.Near(pk.at);
                    float e = here is IntVector2 h0 && pk.trips != null && pk.trips.TryGetValue(h0, out Peril.Trip tr0) ? Peril.Loss(cp.Lives(Run.game.clock, tr0, Peril.Head(pk.graph, h0), 40f)) : -1f;
                    Console.WriteLine($"PCAT {t} {ci} 格{at.x},{at.y} 节{(here is IntVector2 hn ? CatNav.Nm(hn) : "-")} {cb.bodyMode} {cb.AI?.behaviorType} 键{cb.input[0].x},{cb.input[0].y}{(cb.input[0].jmp ? "跳" : "")} 速{cb.mainBodyChunk.vel.x:0.0} 到{string.Join("/", foes.Select(f => cp.Contact(f, at, Run.game.clock) is float ar && ar < 1e9f ? ar.ToString("0") : "-"))} 当拍{Peril.Loss(cp.Now(at, Run.game.clock)):0.000} 待40{e:0.00} 快照龄{Run.game.clock - cp.Origin} 意{Clans.CatOf(cb.abstractCreature).Mind.Goal} 位{(Clans.CatOf(cb.abstractCreature).Mind.Aim is IntVector2 ai ? Nm(ai) : "-")} 组{(Clans.CatOf(cb.abstractCreature).Mind.Aims is HashSet<IntVector2> ag ? $"{ag.Count}{(here is IntVector2 hc && ag.Contains(hc) ? "含此" : "")}[{string.Join(" ", ag.Take(6).Select(Nm))}]" : "-")} 导[{(CatRoute.Dbg(cb) is string dg ? dg.Substring(0, Math.Min(dg.Length, 260)) : "")}] 投判{(CatHunt.Target(Clans.CatOf(cb.abstractCreature), room) is Creature tg ? $"{CatHunt.Shot(cb, false, tg)}/{CatHunt.Shot(cb, true, tg)}" : "-")} 靶{CatHunt.Target(Clans.CatOf(cb.abstractCreature), room)?.Template.type.value ?? "-"} 食{CatHunt.Food(Clans.CatOf(cb.abstractCreature), room)?.GetType().Name ?? "-"} 捡{cb.AI?.grabTarget?.GetType().Name ?? "-"}{(cb.AI?.grabTarget != null ? T(cb.AI.grabTarget) : "")} 原目{(cb.AI?.pathFinder?.GetDestination is WorldCoordinate wd && wd.TileDefined ? $"{wd.x},{wd.y}" : "-")} 选项{Clans.CatOf(cb.abstractCreature).Mind.Options?.Split(new[] { " 实测" }, StringSplitOptions.None)[0]} {System.Text.RegularExpressions.Regex.Match(CatRoute.Dbg(cb), "目标.*$").Value}");
                }
            }
            navMain.Add(mainNow);
            for (int ci = 0; ci < n0; ci++)
            {
                Player cb = bodies[ci]; if (cb.dead) continue;
                int f = cb.playerState.foodInStomach * 4 + cb.playerState.quarterFoodPoints; if (f > food[ci]) ate[ci]++; food[ci] = f;
                var hs = cb.grasps.Select(g => g?.grabbed).ToArray(); foreach (var h in hs) if (h != null && !held[ci].Contains(h)) { took[ci]++; if (gp) Console.WriteLine($"TAKE {t} {ci} {h.GetType().Name} 物{T(h)} 猫{T(cb)} {cb.bodyMode}/{cb.animation} 剂{Peril.Grass(cb):0.00}"); } held[ci] = hs;
                string rn = cb.inShortcut ? null : cb.room?.abstractRoom.name; if (rn != null && rn != where[ci]) { moves[ci].Add($"{t}{rn}"); where[ci] = rn; }
                if (cb.room == null || cb.inShortcut) continue;
                if (Peril.Grass(cb) > 0f) worm[ci]++;
                if (Environment.GetEnvironmentVariable("RETPROBE") != null && t % 10 == 0)
                    Console.WriteLine($"POS {t} {ci} 在{T(cb)} 怪[{string.Join(" ", room.abstractRoom.creatures.Where(a => a.realizedCreature is Lizard).Select(a => $"{T(a.realizedCreature)}{(a.realizedCreature.stun > 0 ? "晕" : "")}"))}] {System.Text.RegularExpressions.Regex.Match(CatRoute.Dbg(cb), @"边\S+ .*目标档\S+ 目标\S+").Value}");
                if (Environment.GetEnvironmentVariable("RETPROBE") != null && CatRoute.RetreatWhy(cb) is string rw && rw != lastRet[ci])
                {
                    lastRet[ci] = rw;
                    Console.WriteLine($"RET {t} {ci} 在{T(cb)} 怪[{string.Join(" ", room.abstractRoom.creatures.Where(a => a.realizedCreature is Lizard).Select(a => $"{T(a.realizedCreature)}{(a.realizedCreature.stun > 0 ? "晕" : "")}"))}] 档{(Clans.CatOf(cb.abstractCreature) is Cat rc ? rc.Mind.Goal.ToString() : "-")} {rw}");
                }
                if (WalkerOf(cb) is CatNav.NavWalker hw && hw.Haz is float[] hz && hw.Cur is CatNav.Edge he)
                {
                    float hv = hz[he.Id]; hazT[ci]++; hazVers.Add(hz); if (hv > 0.1f) hazHi[ci]++; hazMax[ci] = Math.Max(hazMax[ci], hv);
                    if (ci == 0 && t % 50 == 0) hazShare.Add(hz.Count(x => x > 0.1f) / (float)hz.Length);
                }
                var pk = CatRoute.Peek(cb); NavGraph gk = pk.graph; if (gk == null) continue;
                if (gp)
                {
                    string key = System.Text.RegularExpressions.Regex.Match(CatRoute.Dbg(cb), @"目标档(\S+) 目标(\S+)").Value;
                    var gs = CatRoute.Goal(cb);
                    if (key != lastKey[ci] && gs != null) Console.WriteLine($"GOAL {t} {ci} {key} 点{gs.Count} 干净{gs.Count(gk.Clean)} 出来所需{Need(gk, gs.Where(gk.Id.ContainsKey))} 例[{string.Join(" ", gs.Take(4).Select(Nm))}] 在{(CatNav.Here(cb, cb.room, gk) is IntVector2 hh ? Nm(hh) : T(cb))} 剂{Peril.Grass(cb):0.00}");
                    lastKey[ci] = key;
                    if (Peril.Grass(cb) > 0f != wormed[ci]) { wormed[ci] = !wormed[ci]; Console.WriteLine($"WORM {t} {ci} {(wormed[ci] ? "缠上" : "脱开")} 在{T(cb)} {cb.bodyMode} 导[{CatRoute.Dbg(cb)}]"); }
                }
                if (CatRoute.Unreachable(cb)) stuck[ci]++;
                if (CatRoute.Arrived(cb) && CatRoute.Goal(cb) is HashSet<IntVector2> sg && sg.All(gk.Clean) && CatNav.Here(cb, cb.room, gk) is IntVector2 hn && !gk.Clean(hn)) inGrass[ci]++;
                if (CatRoute.Goal(cb) is HashSet<IntVector2> goal && goal.Any(n => gk.Id.ContainsKey(n) && !gk.Clean(n)))
                {
                    string key = System.Text.RegularExpressions.Regex.Match(CatRoute.Dbg(cb), @"目标档(\S+)").Groups[1].Value;
                    dirty[key] = dirty.TryGetValue(key, out int dn) ? dn + 1 : 1;
                }
            }
            for (int ci = 0; ci < n0; ci++)
            {
                Player cb = bodies[ci];
                if (cb.dead || cb.inShortcut || !(cb.room is Room sr) || !sr.abstractRoom.shelter) continue;
                string st = $"向{(CatRoute.Bed(Clans.CatOf(cb.abstractCreature), sr) is IntVector2 bd ? Nm(bd) : "-")} {(CatRoute.Arrived(cb) ? "到" : "走")}";
                if (st != sleepLast[ci] || t % 100 == 0) { sleepLast[ci] = st; Console.WriteLine($"SLEEP {t} {ci} {st} 在{(CatRoute.Here(cb) is IntVector2 h ? Nm(h) : "-")} DBG占{(CatRoute.Bed(Clans.CatOf(cb.abstractCreature), sr) is IntVector2 zz9 && (CatRoute.Peek(cb).graph?.Rest(zz9) is var (zh, zf) && (Lanes.Of(sr).Taken(sr.GetTilePosition(zh), cb) || Lanes.Of(sr).Taken(sr.GetTilePosition(zf), cb))) ? 1 : 0)} 身[{string.Join(" ", bodies.Select(q => q.room == sr ? string.Join("/", q.bodyChunks.Select(k => sr.GetTilePosition(k.pos).x + ";" + sr.GetTilePosition(k.pos).y)) : "-"))}] 程{CatRoute.Trips(cb).trips?.Count}"); }
            }
            if (bodies[0].abstractCreature.Room == room.abstractRoom) enter = bodies[0].inShortcut ? (enter < 0 ? t : enter) : -1;
            else if (left < 0) left = enter < 0 ? t : enter;
            if (t % 20 == 0) heapPeak = Math.Max(heapPeak, GC.GetTotalMemory(false));
            tick.Add(CatHunt.AssignMs + Peril.SnapMs - before); int gc2 = GC.CollectionCount(2); laneT.Add(CatNav.Lanes.ScanMs - lane0); driveT.Add(CatRoute.DriveMs - drive0); if (gc2 == gcFull) { laneNg.Add(laneT[laneT.Count - 1]); driveNg.Add(driveT[driveT.Count - 1]); } gcFull = gc2; stepAll.Add(tickWatch.Elapsed.TotalMilliseconds); { int gcn = GC.CollectionCount(0); if (gcn == gcLast) stepNoGc.Add(tickWatch.Elapsed.TotalMilliseconds); gcLast = gcn; } tA.Add(CatHunt.AssignMs - b1); tb.Add(Peril.SnapMs - b2);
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
                        IntVector2? here = pk.graph?.Near(pk.at);
                        float e = here is IntVector2 h0 && pk.trips.TryGetValue(h0, out Peril.Trip tr0) ? Peril.Loss(cp.Lives(Run.game.clock, tr0, Peril.Head(pk.graph, h0), 40f)) : 1f;
                        foreach (var lf in foes.OfType<Lizard>()) Console.WriteLine($"LIZ {t} {ci} {foes.IndexOf(lf)} {lf.AI?.behavior} {(lf.AI?.preyTracker?.MostAttractivePrey?.representedCreature == cb.abstractCreature ? 1 : 0)} 动{lf.animation} 速{lf.mainBodyChunk.vel.x:0.0},{lf.mainBodyChunk.vel.y:0.0} 重{lf.applyGravity} 迹{CatFoe.ArriveTrace(lf, room.GetTilePosition(cb.mainBodyChunk.pos))?.ToString("0") ?? "-"} 地{lf.mainBodyChunk.contactPoint.y} 猫姿{cb.bodyMode} 猫下格迹{CatFoe.ArriveTrace(lf, room.GetTilePosition(cb.mainBodyChunk.pos) + new IntVector2(0, -1))?.ToString("0") ?? "-"} 挂虫{room.updateList.OfType<WormGrass>().Sum(g => g.patches.Sum(pt => pt.worms.Count(w => w.attachedChunk?.owner == lf)))} 身[{string.Join(" ", lf.bodyChunks.Select(bc => room.GetTilePosition(bc.pos)).Select(bt => (bt.x < 0 || bt.y < 0 || bt.x >= room.TileWidth || bt.y >= room.TileHeight) ? $"{bt.x},{bt.y}:外" : $"{bt.x},{bt.y}:{(lf.Template.AccessibilityResistance(room.aimap.map[bt.x, bt.y].acc).Allowed ? "可" : "否")}{room.aimap.map[bt.x, bt.y].outgoingPaths.Count(m => room.aimap.ConnectionCostForCreature(m, lf.Template).Allowed)}"))}]");
                        Console.WriteLine($"CAL {t} {ci} {T(cb)} {e:0.000} " + string.Join(" ", foes.Select(f => (cp.Contact(f, room.GetTilePosition(cb.mainBodyChunk.pos), Run.game.clock) is float ar && ar < 1e9f ? ar.ToString("0") : "-") + ((f as Lizard)?.AI?.focusCreature?.representedCreature == cb.abstractCreature ? "*" : ""))));
                    }
            }
            // HASH=1：每拍打各猫的位置和按键（找逐拍分歧用）
            if (Environment.GetEnvironmentVariable("HASH") == "1")
                Console.WriteLine($"H {t} " + string.Join(" ", bodies.Select((b, i) => $"{i}:{b.mainBodyChunk.pos.x:0.000},{b.mainBodyChunk.pos.y:0.000},{b.input[0].x}{b.input[0].y}{(b.input[0].jmp ? 1 : 0)}{(b.input[0].thrw ? 1 : 0)}{(b.input[0].pckp ? 1 : 0)},{b.AI?.behaviorType}")));
            if (t % 10 != 0) continue;
            string plan = CatHunt.Brief(clan, room) is var (pat, fight, leave, blind, stay) ? $"{(fight ? "打" : "撤")}{(leave ? " 走" : "")}{(blind ? " 盲" : "")} 留{stay:0.00} 计划于{pat} 分{string.Join("/", clan.Cats.Select(c => CatHunt.Assigned(c, room) is Creature ac ? c.Class[0] + ac.Template.type.value.Substring(0, 3) : null).Where(x => x != null))}" : "";
            string cats; try { cats = string.Join(" | ", bodies.Select((b, i) => $"{b.SlugCatClass.value[0]}{i} {T(b)} {b.AI?.behaviorType} 手{(b.grasps[0]?.grabbed?.GetType().Name ?? "空")}/{(b.grasps[1]?.grabbed?.GetType().Name ?? "空")}{(b.grabbedBy.Count > 0 ? " 被叼" : "")}{(b.dead ? " 死" : "")}{(b.room != null && CatRoute.Graph(b) is CatNav.NavGraph gg && CatNav.GrassAt(gg, b.bodyChunks[0].pos, b.bodyChunks[1].pos) > 0f ? " 虫" : "")}{(b.room == null ? " 无房" + Clans.CatOf(b.abstractCreature).Body?.Room?.name : b.room != room ? " 在" + b.room.abstractRoom.name : "")}{(b.inShortcut ? " 管" : "")}{(b.abstractCreature.InDen ? " 巢" : "")} 拿{b.AI?.grabTarget?.GetType().Name}{T(b.AI?.grabTarget)} 险{(b.room == null ? -1 : Math.Min(9f, CatHunt.Stay(b, Clans.CatOf(b.abstractCreature), 40f).v)):0.00} 惧{(b.AI == null ? 0 : b.AI.utilityComparer.GetUtilityTracker(b.AI.threatTracker).SmoothedUtility()):0.00} 位{(Clans.CatOf(b.abstractCreature).Mind.Aim is IntVector2 ai ? Nm(ai) : "-")} 退{(Clans.CatOf(b.abstractCreature).Mind.Refuge is IntVector2 rf ? Nm(rf) : "-")} 导{System.Text.RegularExpressions.Regex.Match(CatRoute.Dbg(b), "目标.*$").Value}{(Clans.CatOf(b.abstractCreature).Mind.Door is IntVector2 dd ? (CatRoute.Reached(b, CatRoute.DoorKey(dd)) is bool rr ? (rr ? "到" : "失") : "走") : "")}{(CatRoute.Unreachable(b) ? "失" : "")}")); } catch (NullReferenceException) { cats = "?"; }
            if (trace != null) System.IO.File.AppendAllText(trace, (string)rows.Invoke(null, new object[] { clan, Run.game }));
            Console.WriteLine($"CL {t} 族{clan.Life.Step}值{clan.Life.Stake:0.000} 领{clan.Cats.IndexOf(clan.Life.Head)} 先{clan.Cats.IndexOf(clan.Life.Van)} 怪{string.Join("/", foes.Select(f => T(f) + (f.dead ? "死" : "")))} 叼{((foe?.grasps?.Length > 0 ? foe.grasps[0]?.grabbed : null) is Player q ? bodies.IndexOf(q).ToString() : "-")} 晕{foe?.stun} | {cats} | {plan}");
        }
        { stepAll.Sort(); stepNoGc.Sort(); Console.WriteLine($"STEP 整拍九九{stepAll[(int)(stepAll.Count * 0.99)]:0.0}ms 最大{stepAll.Last():0.0} 无GC拍九九{stepNoGc[(int)(stepNoGc.Count * 0.99)]:0.0}/最大{stepNoGc.Last():0.0}"); }
        Sim.Report();
        string Q(List<double> l) { if (l.Count == 0) return "0次"; var o = l.OrderBy(x => x).ToList(); return $"{o.Count}次 中位{o[o.Count / 2]:0.0} 九九{o[(int)(o.Count * 0.99)]:0.0} 最大{o.Last():0.0}ms"; }
        Console.WriteLine($"NAVT 主线程导航每拍 九九{P99(navMain):0.000}ms 最大{navMain.Max():0.00}ms | 后台 建图{Q(builds)} Along{Q(alongs)} Haz{Q(hazs)}");
        for (int ci = 0; ci < n0; ci++) Console.WriteLine($"CAT {bodies[ci].SlugCatClass.value[0]}{ci}{(bodies[ci].dead ? " 死" : "")} 吃{ate[ci]} 拿起{took[ci]} 被虫{worm[ci]}拍 草里站{inGrass[ci]}拍 到不了{stuck[ci]}拍 进房[{string.Join(" ", moves[ci])}]");
        for (int ci = 0; ci < n0; ci++) Console.WriteLine($"HAZ {ci} 有边险时走了{hazT[ci]}拍 其中所在边险>0.1的{hazHi[ci]}拍 最大{hazMax[ci]:0.00}");
        Console.WriteLine($"HAZ 场版本{hazVers.Count}个 图里边险>0.1的边占 {(hazShare.Count == 0 ? "-" : string.Join(" ", hazShare.Select(x => (x * 100).ToString("0"))))}%");
        Console.WriteLine($"BEDS 模式{clan.Life.Now} 营地{clan.Life.Camp?.name}:{(clan.Life.Camp is AbstractRoom cr ? ClanRooms.Capacity(cr) : 0)} " + string.Join(" ", clan.Cats.Select((c, ci) => $"{bodies[ci].SlugCatClass.value[0]}{ci}:{clan.Life.Bed?.name}/{(bodies[ci].room is Room br ? $"床{(CatRoute.Bed(c, br) is IntVector2 bd ? CatNav.Nm(bd) : "-")} 在{br.abstractRoom.name}{br.GetTilePosition(bodies[ci].mainBodyChunk.pos)}" : "-")}")));
        Console.WriteLine($"GOALGRASS {(dirty.Count == 0 ? "0" : string.Join(" ", dirty.Select(kv => $"{kv.Key}:{kv.Value}")))}");
        if (laneT.Count > 0) Console.WriteLine($"LANESMS 占道九九{P99(laneT):0.00}/最大{laneT.Max():0.00} 驾驶九九{P99(driveT):0.00}/最大{driveT.Max():0.00} 无全回收拍:占道最大{laneNg.DefaultIfEmpty(0).Max():0.00} 驾驶最大{driveNg.DefaultIfEmpty(0).Max():0.00} 全回收{laneT.Count - laneNg.Count}次");
        Console.WriteLine($"CLAN 怪{(foe == null ? "无" : foe.dead ? "死" : "活")} 叼{((foe?.grasps?.Length > 0 ? foe.grasps[0]?.grabbed : null) is Player q2 ? bodies.IndexOf(q2).ToString() : "-")} 猫死{bodies.Count(b => b.dead)} 酋出房{(left < 0 ? "-" : left.ToString())} 规划{CatHunt.AssignMs:0}ms(去怪{CatHunt.WithoutMs:0}/{(typeof(CatHunt).GetField("Withouts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) ?? "-")}次 派{CatHunt.AllotMs:0} 估{CatHunt.ComputeMs:0}/{CatHunt.Computes}次 站{CatHunt.SpotsMs:0} 撤{CatHunt.ThenMs:0}/{CatHunt.Thens}次 候{CatHunt.Cands}) 快照{Peril.SnapMs:0}ms 每拍九九{P99(tick):0.00}ms 最大{tick.Max():0.00}ms 规划九九{P99(tA):0.00}/最大{tA.Max():0.00} 快照九九{P99(tb):0.00}/最大{tb.Max():0.00} GC{GC.CollectionCount(0) - gc0}/{GC.CollectionCount(GC.MaxGeneration) - gcMax0} 内存峰{heapPeak / 1048576}MB(开局{heap0 / 1048576}MB)");
    }
}
