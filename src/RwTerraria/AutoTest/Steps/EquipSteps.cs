using System;
using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    internal static class EquipSteps
    {
        private static Player P => Runner.Player;
        private static PlayerInventory Inv => PlayerInventory.For(P);

        internal static void Register()
        {
            // 放进背包；prefix -1 为随机
            Steps.Register("give", a =>
            {
                int type = a.Int("item", 0), prefix = a.Int("prefix", 0);
                var s = new ItemStack(type, a.Int("stack", 1), prefix < 0 ? Prefixes.RollNatural(ItemDef.Get(type)) : prefix);
                int left = Inv.Add(s);
                if (a.Bool("select")) Steps.SelectItem(Inv, type);
                Runner.Write($"give {type} x{s.Stack} prefix {s.Prefix}, left {left}, selected {Inv.Selected}");
                return () => true;
            });

            // hasItem item [min max]：背包数量断言
            Steps.Register("hasItem", a =>
            {
                int item = a.Int("item", 0), n = 0;
                foreach (ItemStack s in Inv.Slots) if (s?.Type == item) n += s.Stack;
                Runner.Write($"hasItem {item} ({ItemDef.Get(item)?.NameKey}): {n}");
                if (n < a.Int("min", 1) || n > a.Int("max", int.MaxValue)) Runner.Fail($"hasItem {item}: {n}");
                return () => true;
            });

        }
    }
}
