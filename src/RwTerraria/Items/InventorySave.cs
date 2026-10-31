using System.Collections.Generic;
using System.Text;

namespace RwTerraria.Items
{
    /// <summary>
    /// 背包编码，存进角色文件。
    /// 格式 "S=…|T=…|M=…|A=…|C=…|H=…|E=…"，段内槽用 ';' 分隔，空槽为空串；H 为钩爪，E 为其余杂项装备（宠物;照明宠物;矿车;坐骑）。
    /// 缺的段为空，不认识的段跳过。
    /// </summary>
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
            Section("H", new[] { inv.Hook });
            Section("E", new[] { inv.Misc[0], inv.Misc[1], inv.Misc[2], inv.Misc[3] });
            return b.ToString();
        }

        internal static PlayerInventory Decode(string s)
        {
            PlayerInventory inv = PlayerInventory.Empty();
            foreach (string sec in s.Split('|'))
            {
                if (sec.Length < 2 || sec[1] != '=') continue;
                string[] items = sec.Substring(2).Split(';');
                ItemStack[] dst = sec[0] == 'S' ? inv.Slots : sec[0] == 'A' ? inv.Armor : sec[0] == 'C' ? inv.Accessories : sec[0] == 'E' ? inv.Misc : null;
                int n = dst == inv.Misc ? PlayerInventory.MiscHook : dst?.Length ?? 0;
                if (dst != null)
                    for (int i = 0; i < items.Length && i < n; i++) dst[i] = ItemStack.Decode(items[i]);
                else if (sec[0] == 'T') inv.Trash = ItemStack.Decode(items[0]);
                else if (sec[0] == 'M') inv.Mouse = ItemStack.Decode(items[0]);
                else if (sec[0] == 'H') inv.Hook = ItemStack.Decode(items[0]);
            }
            return inv;
        }
    }
}
