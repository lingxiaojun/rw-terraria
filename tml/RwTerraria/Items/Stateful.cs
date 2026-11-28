using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace RwTerraria.Items
{
    public class DataPearl() : RwItem
    {
        public Color Color = Color.White;
        public string Variant = "";
        protected override Color Tint => Color;

        internal void ApplyName()
        {
            if (Variant.Length > 0) Item.SetNameOverride(Language.GetTextValue($"Mods.RwTerraria.item.{Id}.{Variant}"));
        }

        public override bool CanStack(Item source) => source.ModItem is DataPearl p && p.Variant == Variant && p.Color == Color;

        public override void SaveData(TagCompound tag)
        {
            tag["color"] = Color.PackedValue;
            tag["variant"] = Variant;
        }

        public override void LoadData(TagCompound tag)
        {
            Color = tag.ContainsKey("color") ? new Color { PackedValue = tag.Get<uint>("color") } : Color.White;
            Variant = tag.GetString("variant");
            ApplyName();
        }

        public override void NetSend(BinaryWriter writer)
        {
            writer.Write(Color.PackedValue);
            writer.Write(Variant);
        }

        public override void NetReceive(BinaryReader reader)
        {
            Color = new Color { PackedValue = reader.ReadUInt32() };
            Variant = reader.ReadString();
            ApplyName();
        }
    }

    // 节索的节数随物品存档，节数不同的不叠放。
    public class CentiCord() : RwItem
    {
        public int Segments;

        public override bool CanStack(Item source) => source.ModItem is CentiCord c && c.Segments == Segments;

        public override void ModifyTooltips(List<TooltipLine> tooltips) => SegmentsLine(Mod, tooltips, "centiCord", Segments);

        internal static void SegmentsLine(Mod mod, List<TooltipLine> tooltips, string kind, int n)
        {
            if (n > 0) tooltips.Add(new TooltipLine(mod, "Segments", Language.GetTextValue($"Mods.RwTerraria.item.{kind}.segments").Replace("{n}", n.ToString())));
        }

        public override void SaveData(TagCompound tag) => tag["segments"] = Segments;

        public override void LoadData(TagCompound tag) => Segments = tag.GetInt("segments");

        public override void NetSend(BinaryWriter writer) => writer.Write(Segments);

        public override void NetReceive(BinaryReader reader) => Segments = reader.ReadInt32();
    }

    public class OverseerCarcass() : RwItem
    {
        public Color Color = new(38f / 85f, 46f / 51f, 0.76862746f);
        protected override Color Tint => Color;

        protected override Color IconTint => Color.White;

        public override bool CanStack(Item source) => source.ModItem is OverseerCarcass o && o.Color == Color;

        public override void SaveData(TagCompound tag) => tag["color"] = Color.PackedValue;

        public override void LoadData(TagCompound tag)
        {
            if (tag.ContainsKey("color")) Color = new Color { PackedValue = tag.Get<uint>("color") };
        }

        public override void NetSend(BinaryWriter writer) => writer.Write(Color.PackedValue);

        public override void NetReceive(BinaryReader reader) => Color = new Color { PackedValue = reader.ReadUInt32() };
    }
}
