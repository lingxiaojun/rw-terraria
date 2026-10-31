using System.Collections.Generic;
using System.Globalization;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 选弹药（钱币先找钱币栏，再找弹药栏 54-57、背包）、定弹幕与弹药伤害、判断本发是否消耗弹药。
    /// </summary>
    internal static class Ammo
    {
        internal const int Arrow = 40, Coin = 71, Solution = 780;

        internal static bool IsArrow(int kind) => kind == Arrow;

        private static Dictionary<int, Dictionary<int, int>> _launcher;

        private static bool LauncherMatch(int launcher, int ammo, out int proj)
        {
            proj = 0;
            if (_launcher == null)
            {
                _launcher = new Dictionary<int, Dictionary<int, int>>();
                Dictionary<string, object> d = VanillaData.Dict("launcherAmmo");
                if (d != null)
                    foreach (KeyValuePair<string, object> kv in d)
                    {
                        if (!(kv.Value is Dictionary<string, object> row)) continue;
                        var m = new Dictionary<int, int>();
                        foreach (KeyValuePair<string, object> a in row) m[int.Parse(a.Key, CultureInfo.InvariantCulture)] = System.Convert.ToInt32(a.Value, CultureInfo.InvariantCulture);
                        _launcher[int.Parse(kv.Key, CultureInfo.InvariantCulture)] = m;
                    }
            }
            return _launcher.TryGetValue(launcher, out Dictionary<int, int> t) && t.TryGetValue(ammo, out proj);
        }

        internal static ItemStack Find(PlayerInventory inv, int ammoKind)
        {
            if (ammoKind == Coin)
                for (int i = PlayerInventory.MainSlots; i < PlayerInventory.MainSlots + 4; i++)
                    if (Matches(inv.Slots[i], ammoKind)) return inv.Slots[i];
            for (int i = PlayerInventory.MainSlots + 4; i < PlayerInventory.TotalSlots; i++)
                if (Matches(inv.Slots[i], ammoKind)) return inv.Slots[i];
            for (int i = 0; i < PlayerInventory.MainSlots + 4; i++)
                if (Matches(inv.Slots[i], ammoKind)) return inv.Slots[i];
            return null;
        }

        private static bool Matches(ItemStack s, int kind) => s?.Def != null && s.Stack > 0 && s.Def.Ammo == kind;

        internal static void Pick(ItemDef weapon, ItemDef ammo, PlayerStats st, ref int proj, ref float speed, ref int damage, ref float knockBack)
        {
            if (LauncherMatch(weapon.Type, ammo.Type, out int matched)) proj = matched;
            else if (weapon.UseAmmo == Solution) proj += ammo.Shoot;
            else if (ammo.Shoot > 0) proj = ammo.Shoot;
            if (weapon.Type == 3019 && proj == 1) proj = 485;
            if (weapon.Type == 2888 && proj == 1) proj = 469;
            if (st.Flag("hasMoltenQuiver") && proj == 1)
            {
                proj = 2;
                damage += 2;
            }
            speed += ammo.ShootSpeed;
            bool arrowLauncher = weapon.UseAmmo == Arrow;
            if (st.Flag("magicQuiver") && arrowLauncher)
            {
                knockBack *= 1.1f;
                speed *= 1.1f;
            }
            if (ammo.Damage > 0) damage += (int)(ammo.Damage * st.DamageMultiplier(ammo));
            knockBack += ammo.KnockBack;
        }

        /// <summary>本发是否消耗弹药；itemAnimation 为此刻的值（已减过本帧）。</summary>
        internal static bool Consumes(ItemDef weapon, ItemDef ammo, PlayerStats st, int itemAnimation, int itemAnimationMax)
        {
            int w = weapon.Type;
            bool save = false;
            if (st.Flag("magicQuiver") && weapon.UseAmmo == Arrow && Random.Range(0, 5) == 0) save = true;
            if (st.Flag("ammoBox") && Random.Range(0, 5) == 0) save = true;
            if (w == 98 && Random.Range(0, 3) == 0) save = true;
            if (w == 2270 && Random.Range(0, 2) == 0) save = true;
            if (w == 533 && Random.Range(0, 2) == 0) save = true;
            if (w == 434 && itemAnimation != itemAnimationMax - 1) save = true;
            if (st.Flag("ammoCost80") && Random.Range(0, 5) == 0) save = true;
            if (st.Flag("ammoCost75") && Random.Range(0, 4) == 0) save = true;
            if ((w == 779 || w == RwItems.RotSprayer) && itemAnimation < itemAnimationMax - weapon.UseTime) save = true;
            return !save && ammo.Consumable;
        }

        internal static void ConsumeOne(PlayerInventory inv, ItemStack s)
        {
            if (--s.Stack > 0) return;
            int i = System.Array.IndexOf(inv.Slots, s);
            if (i >= 0) inv.Slots[i] = null;
        }

        internal static int Count(PlayerInventory inv, int ammoKind)
        {
            int n = 0;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
                if (Matches(inv.Slots[i], ammoKind)) n += inv.Slots[i].Stack;
            return n;
        }
    }
}
