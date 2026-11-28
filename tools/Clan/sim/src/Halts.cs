using System;
using System.Linq;
using RwTerraria.Tribes;

// halts 房 职业：图文件里存的停法和穿房拍数，逐项和现场模拟、现场计算的比，要逐位相同
static class Halts
{
    static int Bits(float f) => BitConverter.ToInt32(BitConverter.GetBytes(f), 0);
    internal static void Go(string[] a)
    {
        Sim.Open(a[1].ToUpperInvariant(), a[2]); NavGraph g = Sim.Graph(); NavWorms.Bind(g);
        var room = Sim.room; int n = 0, bad = 0, none = 0;
        foreach (string k in g.Halts)
        {
            n++;
            NavEdge kept = g.Stop(k);
            NavEdge made = g.Out.TryGetValue(k, out var l) && l.Count > 0 && NavGen.Wait(k, l[0].Start, NavWalker.Pause) is NavEdge w && w.To == k ? w : null;
            if (made != null) NavWorms.Bind(made, g.Cat);
            if (kept == null && made == null) { none++; continue; }
            string why = kept == null || made == null ? "一边没有"
                : kept.To != made.To ? "终点" : kept.Ticks != made.Ticks ? "拍数" : kept.Len != made.Len ? "长度"
                : Bits(kept.Danger) != Bits(made.Danger) ? $"危险{kept.Danger}/{made.Danger}"
                : !kept.Runs.SequenceEqual(made.Runs) ? "经过格" : kept.Feet.Length > 0 && !kept.Feet.SequenceEqual(made.Feet) ? "落脚格" : null;
            if (why != null && bad++ < 5) Console.WriteLine($"HALTDIFF {k} {why}");
        }
        var exits = CatRoute.Exits(room).Select(e => e.door).ToList();
        float? now = CatRoute.CrossOf(g, room, exits);
        bool same = g.CrossKnown && (now == null ? g.Cross == null : g.Cross != null && Bits(now.Value) == Bits(g.Cross.Value));
        Console.WriteLine($"HALTS {room.abstractRoom.name} {a[2]} 停法{n}处（无{none}）不同{bad} | 穿房 存{(g.CrossKnown ? g.Cross?.ToString() ?? "无" : "未用")} 现算{now?.ToString() ?? "无"} {(same ? "相同" : "不同")}");
    }
}
