using System;
using System.Collections.Generic;
using System.Linq;
using RwTerraria.Tribes;
using RWCustom;
using UnityEngine;

static class Doors
{
    // doors 房 职业 起点：每扇门通哪间房、门口节点，从起点能不能走到
    internal static void Go(string[] a)
    {
        Sim.Open(a[1].ToUpperInvariant(), a[2]);
        NavGraph g = Sim.Graph(); Room room = Sim.room;
        var seen = new HashSet<string> { a[3] }; var q = new Queue<string>(); q.Enqueue(a[3]);
        while (q.Count > 0) { string n = q.Dequeue(); if (!g.Out.TryGetValue(n, out var outs)) continue; foreach (NavEdge e in outs) if (!g.Deep(e.To) && e.Broke <= g.Version && seen.Add(e.To)) q.Enqueue(e.To); }
        Console.WriteLine($"DOORS 起点{a[3]} 在图里{g.Out.ContainsKey(a[3])} 可达节点{seen.Count}/{g.Out.Count}");
        foreach (var (door, to) in CatRoute.Exits(room))
        {
            var mouth = CatRoute.Mouth(g, room, door);
            string dest = room.world.GetAbstractRoom(to)?.name ?? $"#{to}";
            var near = seen.OrderBy(n => (NavPose.Tile(n) - door).ToVector2().magnitude).Take(3);
            Console.WriteLine($"DOOR {door.x},{door.y} 去{dest} 门口节点[{string.Join(" ", mouth)}] 能到{mouth.Any(seen.Contains)} 可达里离门最近[{string.Join(" ", near)}]");
        }
    }
}
