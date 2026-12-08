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

    internal static void Open(string name, string cls)
    {
        room = Run.RealRoom(name);
        cat = NewCat(cls, 1); ks = (Keys)cat.controller;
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

    internal static void Put(Player q, string node)
    {
        var xy = node.Substring(1).Split(',');
        var (h, f) = CatNav.Rest(room, q.SlugCatClass.value, CatNav.N(int.Parse(xy[0]), int.Parse(xy[1]), "GPKWRHBQ".IndexOf(node[0])));
        q.bodyChunks[0].pos = q.bodyChunks[0].lastPos = h; q.bodyChunks[1].pos = q.bodyChunks[1].lastPos = f;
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
        if ((a[0] == "clan" || a[0] == "nav") && Environment.GetEnvironmentVariable("SYNC") != "0")
        {
            var exec = typeof(System.Threading.Tasks.TaskScheduler).GetMethod("TryExecuteTask", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            P.Stub(typeof(NavThreads), "QueueTask", null, new Action<Action<NavThreads, System.Threading.Tasks.Task>, NavThreads, System.Threading.Tasks.Task>((o, self, task) => exec.Invoke(self, new object[] { task })));
        }
        switch (a[0])
        {
            case "clan": ClanRun.Go(a); break;
            case "throwcal": ThrowCal.Go(a); break;
            case "nav": NavRun.Go(a); break;
            case "rec": Rec.Go(a); break;
            default: Console.WriteLine("命令见 tools/Clan/README.md"); break;
        }
    }
}
