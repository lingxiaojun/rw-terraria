using System;
using System.Collections.Generic;
using System.Linq;
using RwTerraria.AutoTest;

// nav 职业 房[,房...] 对数 [种子]：逐房跑游戏内的 navCover、navNav，"玩家"换成一只不更新的猫，不下雨。PAIR=sx,sy,gx,gy 只跑这一对起终点；PAIRDIR=目录 首次存下抽到的起终点，之后按同一批跑。
static class NavRun
{
    internal static void Go(string[] a)
    {
        string cls = a[1]; int pairs = int.Parse(a[3]), seed = a.Length > 4 ? int.Parse(a[4]) : 1;
        Player stand = null;
        P.Stub(typeof(Runner), "get_Player", null, new Func<Func<Player>, Player>(o => stand));
        var steps = (Dictionary<string, Func<StepArgs, Func<bool>>>)typeof(Steps).GetField("Factories", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null);
        NavSteps.Register();
        void Do(string type, Dictionary<string, object> args) { var f = steps[type](new StepArgs(args)); while (!f()) { Sim.Step(); if (Run.world.rainCycle.timer > 1000) Run.world.rainCycle.timer = 500; } }   // 模拟器下雨会空引用
        var body = new Dictionary<string, object> { ["cls"] = cls };
        Run.LoadRegion(a[2].Split('_')[0]);
        Sim.Measure = true;
        foreach (string name in a[2].Split(','))
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); long t0 = Run.game.clock; Run.world.rainCycle.timer = 500;   // 过了避难所开门（430 拍）再建图
            Sim.room = Run.Realize(Run.world.GetAbstractRoom(name)); Run.NoCreatures(); double load = sw.Elapsed.TotalSeconds;
            stand = Sim.NewCat(cls, 1); Sim.room.updateList.Remove(stand);
            for (int i = 0; i < 40; i++) Sim.Step();
            Do("navBody", body);
            Do("navCover", new Dictionary<string, object>());
            Do("navNav", new Dictionary<string, object> { ["pairs"] = pairs, ["seed"] = seed, ["pair"] = Environment.GetEnvironmentVariable("PAIR") ?? "", ["pairDir"] = Environment.GetEnvironmentVariable("PAIRDIR") ?? "" });
            Do("navBody", body);
            Console.WriteLine($"SPEED {name}: {Run.game.clock - t0} 拍 {sw.Elapsed.TotalSeconds:0.0} 秒（载入房间 {load:0.0} 秒）");
            Sim.room.abstractRoom.Abstractize();
        }
        Sim.Report();
    }
}
