using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal static class UiStrings
    {
        internal static string Life => TerraLang.Interface(0);
        internal static string Inventory => TerraLang.Interface(4);
        internal static string Coins => TerraLang.Interface(26);
        internal static string Ammo => TerraLang.Interface(27);
        internal static string ItemNone => TerraLang.Interface(37);

        internal static string Defense => TerraLang.Interface(10);

        internal static string Name(ItemStack s)
        {
            ItemDef d = s?.Base;
            if (d == null) return s == null ? "" : "Item " + s.Type;
            string name = d.DisplayName != null ? Core.Lang.Get(d.DisplayName) : TerraLang.ItemName(d.NameKey);
            if (s.Type == RwItems.VultureMask && RwItems.IconData(s.Data) == 1) name = Core.Lang.Get("item.100047.king");
            if (s.Data == CritterItems.Dead) name = Core.Lang.Get("item.deadCritter", "name", name);
            return s.Prefix > 0 && s.Def?.Prefix == s.Prefix ? Prefixes.NameWith(name, s.Prefix) : name;
        }

        internal static Color RareColor(int rare)
        {
            switch (rare)
            {
                case 1: return new Color32(150, 150, 255, 255);
                case 2: return new Color32(150, 255, 150, 255);
                case 3: return new Color32(255, 200, 150, 255);
                case 4: return new Color32(255, 150, 150, 255);
                case 5: return new Color32(255, 150, 255, 255);
                case 6: return new Color32(210, 160, 255, 255);
                case 7: return new Color32(150, 255, 10, 255);
                case 8: return new Color32(255, 255, 10, 255);
                case 9: return new Color32(5, 200, 255, 255);
                case 10: return new Color32(255, 40, 100, 255);
                case -11: return new Color32(255, 175, 0, 255);
                case -1: return new Color32(130, 130, 130, 255);
                default: return rare >= 11 ? (Color)new Color32(180, 40, 255, 255) : Color.white;
            }
        }
    }
}
