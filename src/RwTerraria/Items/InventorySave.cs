using System.Collections.Generic;
using System.Text;

namespace RwTerraria.Items
{
    // 背包存进角色文件，格式 "S=…|T=…|…"，缺的段为空、不认识的段跳过。
    internal static class InventorySave
    {
        internal static string Encode(PlayerInventory inv)
        {
            var b = new StringBuilder();
            void Section(string name, IList<ItemStack> slots)
            {
                if (b.Length > 0) b.Append('|');
                b.Append(name).Append('=');
                for (int i = 0; i < slots.Count; i++)
                {
                    if (i > 0) b.Append(';');
                    if (slots[i] != null && slots[i].Stack > 0) b.Append(slots[i].Encode());
                }
            }
            Section("S", inv.Slots);
            Section("T", new[] { inv.Trash });
            Section("M", new[] { inv.Mouse });
            Section("A", inv.Armor);
            Section("C", inv.Accessories);
            Section("B", inv.VanityArmor);
            Section("D", inv.VanityAccessories);
            Section("H", new[] { inv.Hook });
            Section("E", new[] { inv.Misc[0], inv.Misc[1], inv.Misc[2], inv.Misc[3] });
            Section("P", inv.Bank);
            Section("Q", inv.Safe);
            if (inv.HotbarLocked) b.Append("|L=1");
            if (inv.BlockReplaceOff) b.Append("|R=1");
            if (inv.RulerOn) b.Append("|U=1");
            int hide = (inv.HideMisc[0] ? 1 : 0) | (inv.HideMisc[1] ? 2 : 0);
            for (int i = 0; i < PlayerInventory.AccessorySlots; i++) if (inv.HideAccessory[i]) hide |= 4 << i;
            if (hide != 0) b.Append("|V=").Append(hide);
            if (inv.Loadout != 0) b.Append("|O=").Append(inv.Loadout);
            for (int k = 0; k < PlayerInventory.Loadouts; k++)
            {
                PlayerInventory.Outfit o = inv.Outfits[k];
                if (o.Empty) continue;
                b.Append('|').Append((char)('0' + k)).Append('=');
                foreach (ItemStack s in o.All) b.Append(s != null && s.Stack > 0 ? s.Encode() : "").Append(';');
                int bits = 0;
                for (int i = 0; i < PlayerInventory.AccessorySlots; i++) if (o.HideAccessory[i]) bits |= 1 << i;
                b.Append(bits);
            }
            return b.ToString();
        }

        // 不在用的配装：盔甲、饰品、外观盔甲、外观饰品依次排开，末尾是饰品隐藏位
        private static void ReadOutfit(PlayerInventory.Outfit o, string[] items)
        {
            int i = 0;
            foreach (ItemStack[] dst in new[] { o.Armor, o.Accessories, o.VanityArmor, o.VanityAccessories })
                for (int k = 0; k < dst.Length; k++, i++) dst[k] = i < items.Length ? ItemStack.Decode(items[i]) : null;
            if (i < items.Length && int.TryParse(items[i], out int bits))
                for (int k = 0; k < PlayerInventory.AccessorySlots; k++) o.HideAccessory[k] = (bits & 1 << k) != 0;
        }

        internal static PlayerInventory Decode(string s)
        {
            PlayerInventory inv = PlayerInventory.Empty();
            var overflow = new List<ItemStack>();
            foreach (string sec in s.Split('|'))
            {
                if (sec.Length < 2 || sec[1] != '=') continue;
                string[] items = sec.Substring(2).Split(';');
                ItemStack[] dst = sec[0] == 'S' ? inv.Slots : sec[0] == 'A' ? inv.Armor : sec[0] == 'C' ? inv.Accessories
                    : sec[0] == 'B' ? inv.VanityArmor : sec[0] == 'D' ? inv.VanityAccessories : sec[0] == 'E' ? inv.Misc
                    : sec[0] == 'P' ? inv.Bank : sec[0] == 'Q' ? inv.Safe : null;
                int n = dst == inv.Misc ? PlayerInventory.MiscHook : dst?.Length ?? 0;
                if (dst != null)
                    for (int i = 0; i < items.Length; i++)
                    {
                        ItemStack it = ItemStack.Decode(items[i]);
                        if (i < n) dst[i] = it;
                        // 旧存档多出的饰品格放回背包
                        else if (it != null && (dst == inv.Accessories || dst == inv.VanityAccessories)) overflow.Add(it);
                    }
                else if (sec[0] == 'T') inv.Trash = ItemStack.Decode(items[0]);
                else if (sec[0] == 'M') inv.Mouse = ItemStack.Decode(items[0]);
                else if (sec[0] == 'H') inv.Hook = ItemStack.Decode(items[0]);
                else if (sec[0] == 'L') inv.HotbarLocked = true;
                else if (sec[0] == 'R') inv.BlockReplaceOff = true;
                else if (sec[0] == 'U') inv.RulerOn = true;
                else if (sec[0] == 'O' && int.TryParse(items[0], out int loadout) && loadout > 0 && loadout < PlayerInventory.Loadouts) inv.Loadout = loadout;
                else if (sec[0] >= '0' && sec[0] < '0' + PlayerInventory.Loadouts) ReadOutfit(inv.Outfits[sec[0] - '0'], items);
                else if (sec[0] == 'V' && int.TryParse(items[0], out int hide))
                {
                    inv.HideMisc[0] = (hide & 1) != 0;
                    inv.HideMisc[1] = (hide & 2) != 0;
                    for (int i = 0; i < PlayerInventory.AccessorySlots; i++) inv.HideAccessory[i] = (hide & 4 << i) != 0;
                }
            }
            foreach (ItemStack it in overflow) inv.Add(it);
            return inv;
        }
    }
}
