using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 泰拉身体、杀怪计数与现象层的测试步骤；creature 可写雨世界类型名或怪 id。
    internal static class TerraMonsterSteps
    {
        private static TerraCreature Find(string name)
        {
            foreach (AbstractCreature ac in Runner.Room.abstractRoom.creatures)
                if (ac.realizedCreature is TerraCreature t && !t.dead && Monsters.Is(ac, name)) return t;
            return null;
        }

        internal static void Register()
        {
            // itemTotal item [min max]：背包加当前房间地上的该物品总数（拾取前后都算）
            Steps.Register("itemTotal", a =>
            {
                int item = a.Int("item", 0), n = 0;
                foreach (ItemStack s in PlayerInventory.For(Runner.Player).Slots) if (s?.Type == item) n += s.Stack;
                foreach (WorldItem w in WorldItem.Live)
                    if (w.room == Runner.Room && !w.slatedForDeletetion && w.Stack.Type == item) n += w.Stack.Stack;
                Runner.Write($"itemTotal {item}: {n}");
                if (n < a.Int("min", 1) || n > a.Int("max", int.MaxValue)) Runner.Fail($"itemTotal {item}: {n}");
                return () => true;
            });

        }
    }
}
