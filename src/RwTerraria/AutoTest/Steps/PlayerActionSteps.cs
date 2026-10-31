using System.Collections.Generic;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    internal static class PlayerActionSteps
    {
        private static Player P => Runner.Player;

        internal static void Register()
        {
            // hurtPlayer damage [dir]：直接让玩家受一次伤（走完整受击结算），记录掉血
            Steps.Register("hurtPlayer", a =>
            {
                PlayerHealth h = PlayerHealth.For(P);
                int before = h.Life;
                h.Hit("test", a.Int("damage", 50), a.Int("dir", 1));
                Runner.Write($"hurtPlayer {a.Int("damage", 50)}: life {before} -> {h.Life}");
                if (a.Has("maxLoss") && before - h.Life > a.Int("maxLoss", 0)) Runner.Fail($"hurtPlayer: lost {before - h.Life} > {a.Int("maxLoss", 0)}");
                return () => true;
            });

            // setSlot slot item [stack]：直接把背包某格设为该物品（item 0 清空），如把弹药放进弹药栏首格
            Steps.Register("setSlot", a =>
            {
                PlayerInventory inv = PlayerInventory.For(P);
                int slot = a.Int("slot", 0), item = a.Int("item", 0);
                inv.Slots[slot] = item > 0 ? new ItemStack(item, a.Int("stack", 1)) : null;
                Runner.Write($"setSlot {slot} = {item}");
                return () => true;
            });

        }
    }
}
