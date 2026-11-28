using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Players;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace RwTerraria.Items
{
    // 雨世界盔甲：穿戴图头、腿竖排 20 帧，身体为 1.4 合成图。
    public abstract class RwArmor(EquipType type) : RwItem
    {
        private const int ShadowSlot = 5;
        protected EquipType Kind => type;

        public override void Load() => EquipLoader.AddEquipTexture(Mod, $"RwTerraria/Assets/{Worn}", type, this);

        protected virtual string Worn => Sprite + "_worn";

        public override void SetStaticDefaults() => LikeShadow(type, EquipLoader.GetEquipSlot(Mod, Name, type));

        public override void SetDefaults()
        {
            base.SetDefaults();
            int slot = EquipLoader.GetEquipSlot(Mod, Name, type);
            if (type == EquipType.Head) Item.headSlot = slot;
            else if (type == EquipType.Body) Item.bodySlot = slot;
            else Item.legSlot = slot;
        }

        internal static void LikeShadow(EquipType type, int slot)
        {
            System.Type sets = type == EquipType.Head ? typeof(ArmorIDs.Head.Sets) : type == EquipType.Body ? typeof(ArmorIDs.Body.Sets) : typeof(ArmorIDs.Legs.Sets);
            foreach (FieldInfo f in sets.GetFields(BindingFlags.Public | BindingFlags.Static))
                if (f.GetValue(null) is bool[] a && slot < a.Length) a[slot] = a[ShadowSlot];
        }
    }

    // 蜥鳞套穿齐不加数值，只强化蜥蜴饰品
    public class LizardHelmet() : RwArmor(EquipType.Head)
    {
        public override bool IsArmorSet(Item head, Item body, Item legs) => body.ModItem is LizardMail && legs.ModItem is LizardGreaves;

        public override void UpdateArmorSet(Player player)
        {
            player.setBonus = Language.GetTextValue("Mods.RwTerraria.item.lizardSet");
            player.GetModPlayer<RwPlayer>().LizardSet = true;
        }
    }

    public class LizardMail() : RwArmor(EquipType.Body);

    public class LizardGreaves() : RwArmor(EquipType.Legs);

    // 秃鹫面具的款式与配色随物品存档，由雨世界模组导出时写入。
    public class VultureMask() : RwArmor(EquipType.Head)
    {
        public const int Normal = 0, King = 1, Chief = 2;
        private static readonly string[] Sheets = { "vulture_mask_worn", "vulture_mask_king_worn", "vulture_mask_chief_worn" };
        private static readonly int[] Slots = new int[3];

        public int Variant;
        public Color Shell = Color.White, Mark = Color.White;

        public int WornSlot => Slots[Variant];

        private string VariantName => Variant == Normal ? Name : $"{Name}_{Variant}";

        protected override string InventoryTexture => $"RwTerraria/Icons/{VariantName}";

        public override string WorldTexture => ModContent.HasAsset($"RwTerraria/Icons/World/{VariantName}") ? $"RwTerraria/Icons/World/{VariantName}" : InventoryTexture;

        protected override Color Tint => Variant == Chief ? Color.White : Shell;

        protected override Color IconTint => Color.White;

        internal override IEnumerable<(Texture2D tex, Color tint)> WorldLayers()
        {
            foreach (var layer in base.WorldLayers()) yield return layer;
            if (Variant == King && ModContent.HasAsset(WorldTexture + "_mark")) yield return (Tex(WorldTexture + "_mark"), Mark);
        }

        public override void Load()
        {
            for (int i = 0; i < 3; i++) Slots[i] = EquipLoader.AddEquipTexture(Mod, $"RwTerraria/Assets/{Sheets[i]}", EquipType.Head, i == 0 ? this : null, i == 0 ? null : Name + i);
        }

        public override void SetStaticDefaults()
        {
            foreach (int s in Slots) LikeShadow(EquipType.Head, s);
        }

        public override void SetDefaults()
        {
            base.SetDefaults();
            ApplyName();
        }

        internal void ApplyName()
        {
            if (Variant != Normal) Item.SetNameOverride(Language.GetTextValue($"Mods.RwTerraria.item.100047.{(Variant == King ? "king" : "scav")}"));
        }

        public override bool CanStack(Item source) => false;

        public override void SaveData(TagCompound tag)
        {
            tag["variant"] = Variant;
            tag["shell"] = Shell.PackedValue;
            tag["mark"] = Mark.PackedValue;
        }

        public override void LoadData(TagCompound tag)
        {
            Variant = System.Math.Clamp(tag.GetInt("variant"), 0, 2);
            if (tag.ContainsKey("shell")) Shell = new Color { PackedValue = tag.Get<uint>("shell") };
            if (tag.ContainsKey("mark")) Mark = new Color { PackedValue = tag.Get<uint>("mark") };
            ApplyName();
        }

        public override void NetSend(BinaryWriter writer)
        {
            writer.Write((byte)Variant);
            writer.Write(Shell.PackedValue);
            writer.Write(Mark.PackedValue);
        }

        public override void NetReceive(BinaryReader reader)
        {
            Variant = reader.ReadByte();
            Shell = new Color { PackedValue = reader.ReadUInt32() };
            Mark = new Color { PackedValue = reader.ReadUInt32() };
            ApplyName();
        }
    }
}
