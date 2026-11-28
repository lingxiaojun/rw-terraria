using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;
using Terraria;
using Terraria.GameInput;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.UI;

namespace RwTerraria.Items
{
    // 物品名字与说明照雨世界模组。
    public class ItemText : GlobalItem
    {
        private static readonly HashSet<int> Renamed = new() { 36, 33, 35, 332, 345, 348, 336, 358, 1859 };
        private static readonly Regex Trigger = new(@"\{InputTrigger_(\w+)\}");

        public override void SetDefaults(Item item)
        {
            if (Renamed.Contains(item.type)) item.SetNameOverride(Language.GetTextValue($"Mods.RwTerraria.item.{item.type}"));
        }

        public override void ModifyTooltips(Item item, List<TooltipLine> tooltips)
        {
            if (item.ModItem is RwItem rw && Base(rw) is int b)
            {
                ItemTooltip tip = Lang.GetTooltip(b);
                int at = tooltips.FindLastIndex(l => l.Mod == "Terraria" && (l.Name.StartsWith("Tooltip") || l.Name is "ItemName" or "Placeable" or "Consumable" or "Material")) + 1;
                for (int i = 0; i < tip.Lines; i++)
                    if (tip.GetLine(i).Length > 0) tooltips.Insert(at++, new TooltipLine(Mod, "Vanilla" + i, tip.GetLine(i)));
            }
            foreach (TooltipLine l in tooltips) l.Text = Trigger.Replace(l.Text, m => Key(m.Groups[1].Value));
        }

        private int? Base(RwItem rw)
        {
            JsonElement e = ItemData.Get(Mod, rw.Name);
            bool shows = e.TryGetProperty("building", out _) || e.TryGetProperty("reskin", out JsonElement r) && r.GetBoolean();
            return shows && e.TryGetProperty("base", out JsonElement b) ? b.GetInt32() : null;
        }

        private static string Key(string trigger)
        {
            string name = trigger switch
            {
                "UseOrAttack" => "MouseLeft",
                "InteractWithTile" or "InteractWithTileUI" or "ToggleOrOpen" => "MouseRight",
                _ => trigger,
            };
            return PlayerInput.CurrentProfile.InputModes[InputMode.Keyboard].KeyStatus.ContainsKey(name) ? PlayerInput.GenerateInputTag_ForCurrentGamemode(true, name) : trigger;
        }
    }
}
