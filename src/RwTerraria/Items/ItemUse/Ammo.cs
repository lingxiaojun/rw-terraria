using System.Collections.Generic;
using System.Globalization;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 选弹药、定弹幕与弹药伤害、判断本发是否消耗弹药。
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
            if (weapon.Type == 2888 && proj == 1) proj = 469;
            if (st.Flag("hasMoltenQuiver") && proj == 1) { proj = 2; damage += 2; }
            speed += ammo.ShootSpeed;
            bool arrows = weapon.UseAmmo == Arrow || weapon.UseAmmo == 1836;
            if (st.Flag("magicQuiver") && arrows) { knockBack *= 1.1f; speed *= 1.1f; }
            if (ammo.Damage > 0) damage += (int)(ammo.Damage * st.DamageMultiplier(ammo));
            if ((ammo.Ammo == Arrow || ammo.Ammo == 1836) && st.Flag("archery") && speed < 20f) speed = Mathf.Min(20f, speed * 1.2f);
            knockBack += ammo.KnockBack;
        }

        private static readonly Dictionary<int, (int n, bool oneIn)> WeaponSave = new Dictionary<int, (int, bool)>
        {
            [3475] = (3, false), [3930] = (2, true), [3540] = (3, false), [5134] = (3, true), [1782] = (3, true), [98] = (3, true),
            [2270] = (2, true), [533] = (2, true), [1929] = (3, false), [1553] = (3, false),
        };

        private static readonly (string flag, int n)[] AmmoSave = { ("ammoBox", 5), ("ammoPotion", 5) };
        private static readonly (string flag, int n)[] CostSave = { ("huntressAmmoCost90", 10), ("chloroAmmoCost80", 5), ("ammoCost80", 5), ("ammoCost75", 4) };

        private static bool Rolls(PlayerStats st, (string flag, int n)[] table)
        {
            bool save = false;
            foreach (var (flag, n) in table)
                if (st.Flag(flag) && Random.Range(0, n) == 0) save = true;
            return save;
        }

        internal static bool CostSaved(PlayerStats st) => Rolls(st, CostSave);

        /// <summary>itemAnimation 为已减过本帧的值。</summary>
        internal static bool Consumes(ItemDef weapon, ItemDef ammo, PlayerStats st, int proj, int itemAnimation, int itemAnimationMax)
        {
            int w = weapon.Type;
            bool save = WeaponSave.TryGetValue(w, out var ws) && (ws.oneIn ? Random.Range(0, ws.n) == 0 : Random.Range(0, ws.n) != 0);
            if (st.Flag("magicQuiver") && (weapon.UseAmmo == Arrow || weapon.UseAmmo == 1836) && Random.Range(0, 5) == 0) save = true;
            if (Rolls(st, AmmoSave) | CostSaved(st)) save = true;
            if (w == 434 && itemAnimation != itemAnimationMax - 1) save = true;
            if (w == 4953 && itemAnimation > weapon.UseAnimation - 8) save = true;
            if (w == 3821 && Random.Range(0, 100) < 69) save = true;
            if ((proj == 85 || w == 779 || w == 5134 || w == RwItems.RotSprayer) && itemAnimation < itemAnimationMax - weapon.UseTime) save = true;
            if (w == 5629) save = false;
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
