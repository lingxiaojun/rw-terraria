using System;
using System.Collections.Generic;
using System.Linq;
using RwTerraria.Tribes;
using RWCustom;
using UnityEngine;

// 模拟器里的一间房：照游戏载入，逐拍调原版整拍更新；猫的按键由控制器给。
static class Sim
{
    internal static Room room; internal static Player cat; internal static Keys ks;
    internal static NavCat nav;

    // 按导航键从 GCACHE/nav_键/ 读图（文件名须同 CatRoute.StorePath），没有或读不了才建
    internal static NavGraph Graph()
    {
        string dir = Environment.GetEnvironmentVariable("GCACHE"), key = Environment.GetEnvironmentVariable("NAVKEY");
        if (dir == null || key == null) return NavGen.Build(nav);
        string path = System.IO.Path.Combine(dir, "nav_" + key, $"{room.abstractRoom.name}_{cat.SlugCatClass.value}{(cat.isSlugpup ? "_pup" : "")}.nav");
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        if (NavStore.Load(nav, path) is NavGraph g) return g;
        g = NavGen.Build(nav); NavWorms.Bind(g); NavStore.Save(g, nav, path);
        return g;
    }

    internal static void Open(string name, string cls)
    {
        room = Run.RealRoom(name);
        // 图一律按避难所门开着建，同 NavStore.Hash
        if (room.shelterDoor is ShelterDoor d && !d.isAncient && d.closeTiles != null)
        {
            d.closedFac = 0f; d.lastClosed = false;
            foreach (IntVector2 t in d.closeTiles) room.GetTile(t).Terrain = Room.Tile.TerrainType.Air;
        }
        cat = NewCat(cls, 1); ks = (Keys)cat.controller; nav = new NavCat(cat);
    }

    internal static Player NewCat(string cls, int seed)
    {
        var at = new WorldCoordinate(room.abstractRoom.index, room.TileWidth / 2, room.TileHeight / 2, -1);
        AbstractCreature abs = Slugcats.Create(room.world, at, new EntityID(-1, seed), new SlugcatStats.Name(cls), cls != "Slugpup");
        room.abstractRoom.AddEntity(abs);
        abs.RealizeInRoom();
        var p = (Player)abs.realizedCreature;
        p.controller = new Keys();
        return p;
    }

    static bool measure;
    internal static bool Measure { get => measure; set { measure = value; if (value) MeasureOn(); } }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static void MeasureOn() { }   // 宿主的 PROF 从这里起算
    static double catMs;
    internal static double Waited;   // 不走拍地等图的毫秒，不算进度量
    static readonly List<(double step, double cats, bool gc)> ticks = new List<(double, double, bool)>();
    static bool hooked;
    static readonly List<double> oneCat = new List<double>();
    internal static void Step()
    {
        if (!hooked)
        {
            hooked = true;
            Probe.Install();
            On.Player.Update += (orig, self, eu) => { if (!self.isNPC) { orig(self, eu); return; } var w = System.Diagnostics.Stopwatch.StartNew(); orig(self, eu); catMs += w.Elapsed.TotalMilliseconds; if (Measure) oneCat.Add(w.Elapsed.TotalMilliseconds); };
        }
        var sw = System.Diagnostics.Stopwatch.StartNew(); int gc = GC.CollectionCount(0); catMs = 0; Waited = 0;
        Run.game.Update();
        double ms = sw.Elapsed.TotalMilliseconds - Waited; catMs -= Waited;
        if (Measure) ticks.Add((ms, catMs, GC.CollectionCount(0) != gc));
        Probe.Flush(catMs, Run.game.clock);
        if (frame > 0) while (sw.Elapsed.TotalMilliseconds < frame) System.Threading.Thread.Sleep(1);
    }

    // FRAME=毫秒：每拍至少走这么久，让后台活像实机那样在拍间推进；缺省不等
    static readonly double frame = double.TryParse(Environment.GetEnvironmentVariable("FRAME"), out double f) ? f : 0;

    internal static void Report()
    {
        Probe.Report();
        if (ticks.Count == 0) return;
        string P(IEnumerable<double> v) { var l = v.OrderBy(x => x).ToList(); return l.Count == 0 ? "-" : $"{l[(int)(l.Count * 0.99)]:0.0}/{l.Last():0.0}"; }
        var no = ticks.Where(t => !t.gc).ToList();
        Console.WriteLine($"度量 拍{ticks.Count} GC拍{ticks.Count(t => t.gc)} 猫九九/最大{P(ticks.Select(t => t.cats))} 整拍九九/最大{P(ticks.Select(t => t.step))} 无GC拍:猫{P(no.Select(t => t.cats))} 整拍{P(no.Select(t => t.step))} 单猫每次九九/最大{P(oneCat)}");
    }

    internal static void Keys(int x, int y, bool j) { ks.Source = null; ks.X = x; ks.Y = y; ks.Jmp = j; Step(); }

    internal static string Settle()
    {
        for (int t = 0; t < 300; t++)
        {
            Vector2 a = cat.bodyChunks[0].pos, b = cat.bodyChunks[1].pos;
            Keys(0, 0, false);
            if (CatRoute.Here(cat) is string k && cat.stun == 0 && (cat.bodyChunks[0].pos - a).sqrMagnitude < 0.25f && (cat.bodyChunks[1].pos - b).sqrMagnitude < 0.25f) return k;
        }
        return null;
    }

    internal static void Put(Player q, string node)
    {
        var t = NavPose.Tile(node); var st = NavPhys.At(new NavCat(q), node[0], t.x, t.y, 1);
        q.bodyChunks[0].pos = q.bodyChunks[0].lastPos = st.c0.pos; q.bodyChunks[1].pos = q.bodyChunks[1].lastPos = st.c1.pos;
        foreach (BodyChunk ch in q.bodyChunks) ch.vel = Vector2.zero;
    }

    internal static Creature Spawn(string type, int x, int y, Room r = null)
    {
        r = r ?? room;
        var ac = new AbstractCreature(r.world, StaticWorld.GetCreatureTemplate(new CreatureTemplate.Type(type, false)), null, r.GetWorldCoordinate(new IntVector2(x, y)), Run.game.GetNewID());
        r.abstractRoom.AddEntity(ac); ac.RealizeInRoom();
        return ac.realizedCreature;
    }
}

static class Host
{
    internal static void Go(string[] a)
    {
        // clan 默认让导航后台活当场做完，同种子逐拍一致；量性能或看后台时序时给 SYNC=0
        if (a[0] == "clan" && Environment.GetEnvironmentVariable("SYNC") != "0")
        {
            var exec = typeof(System.Threading.Tasks.TaskScheduler).GetMethod("TryExecuteTask", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            P.Stub(typeof(NavThreads), "QueueTask", null, new Action<Action<NavThreads, System.Threading.Tasks.Task>, NavThreads, System.Threading.Tasks.Task>((o, self, task) => exec.Invoke(self, new object[] { task })));
        }
        switch (a[0])
        {
            case "doors": Doors.Go(a); break;
            case "save": NavCmds.Save(a); break;
            case "clan": ClanRun.Go(a); break;
            case "throwcal": ThrowCal.Go(a); break;
            case "rooms": NavCmds.Rooms(a); break;
            case "upd": NavCmds.Upd(a); break;
            case "stress": NavCmds.Stress(a); break;
            case "bench": NavCmds.Bench(a); break;
            case "quick": NavCmds.QuickR(a); break;
            case "reach": NavCmds.Reach(a); break;
            case "shelter": NavCmds.Shelter(a); break;
            case "halts": Halts.Go(a); break;
            default: Console.WriteLine("命令见 tools/Clan/README.md"); break;
        }
    }
}

// 当前线程的 CPU 时间（100ns 单位）
static class ThreadCpu
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr h, out ulong cycles);
    static ulong Cycles() { QueryThreadCycleTime(GetCurrentThread(), out ulong c); return c; }
    static readonly double perTick = Calibrate();
    static double Calibrate()
    {
        double best = 0, x = 0;
        for (int k = 0; k < 10; k++)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); ulong c0 = Cycles();
            while (sw.ElapsedMilliseconds < 20) x += Math.Sqrt(x + 1);
            best = Math.Max(best, (Cycles() - c0) / (sw.Elapsed.TotalMilliseconds * 1e4));
        }
        return best + x * 0;
    }
    internal static long Now() => (long)(Cycles() / perTick);
}
