using System.Collections.Generic;
using System.IO;
using System.Linq;
using RwTerraria.Players;
using Terraria;
using Terraria.DataStructures;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace RwTerraria.Items
{
    // 蜈蚣节甲：任一头盔、胸铠、护腿凑成一套通电；赤甲各件按还在的甲片换穿戴图。
    public abstract class CentiArmor(EquipType type, bool red) : RwArmor(type)
    {
        private sealed class Sheets
        {
            internal int Full, Bits;
            internal readonly Dictionary<int, int> Bare = new();
        }

        private static readonly Dictionary<(EquipType, int), Sheets> BySlot = new();

        protected bool Red => red;

        internal virtual int PlateBits => 0;

        protected virtual IEnumerable<(int left, string sheet)> BareSheets => Enumerable.Empty<(int, string)>();

        public override void Load()
        {
            base.Load();
            var s = new Sheets { Full = EquipLoader.GetEquipSlot(Mod, Name, Kind), Bits = PlateBits };
            BySlot[(Kind, s.Full)] = s;
            foreach (var (left, sheet) in BareSheets)
                BySlot[(Kind, s.Bare[left] = EquipLoader.AddEquipTexture(Mod, $"RwTerraria/Assets/{sheet}", Kind, null, $"{Name}_{left}"))] = s;
        }

        public override void SetStaticDefaults()
        {
            base.SetStaticDefaults();
            foreach (int slot in BySlot[(Kind, EquipLoader.GetEquipSlot(Mod, Name, Kind))].Bare.Values) LikeShadow(Kind, slot);
        }

        internal static int Shown(EquipType type, int slot, int plates)
        {
            if (slot <= 0 || !BySlot.TryGetValue((type, slot), out Sheets s) || s.Bits == 0) return slot;
            int left = plates & s.Bits;
            return left == s.Bits ? s.Full : s.Bare.GetValueOrDefault(left, slot);
        }
    }

    public abstract class CentiHelm(int form, bool red) : CentiArmor(EquipType.Head, red)
    {

        internal override int PlateBits => Red ? CentiPlayer.HeadPlate : 0;

        protected override IEnumerable<(int, string)> BareSheets => Red ? new[] { (0, Worn + "_bare") } : base.BareSheets;

        public override bool IsArmorSet(Item head, Item body, Item legs) => body.ModItem is CentiMailBase && legs.ModItem is CentiLegs;

        public override void UpdateArmorSet(Player player)
        {
            player.setBonus = Language.GetTextValue("Mods.RwTerraria.item.centiSet");
            player.GetModPlayer<CentiPlayer>().Wear(form, ((CentiLegs)player.armor[2].ModItem).Form, ((CentiMailBase)player.armor[1].ModItem).Segments);
        }
    }

    public abstract class CentiLegs(int form, bool red) : CentiArmor(EquipType.Legs, red)
    {
        public int Form => form;

        protected override string Worn => (Red ? "red_" : "") + "centi_legs_worn";

        internal override int PlateBits => Red ? CentiPlayer.LegPlate : 0;

        protected override IEnumerable<(int, string)> BareSheets => Red ? new[] { (0, Worn + "_bare") } : base.BareSheets;
    }

    // 胸铠的节数随物品存档，合成时累计用掉的节索节数。
    public abstract class CentiMailBase(bool red) : CentiArmor(EquipType.Body, red)
    {
        public int Segments;

        protected override string Worn => Red ? "red_centi_mail_worn_fb" : "centi_mail_worn";

        internal override int PlateBits => Red ? CentiPlayer.FrontPlate | CentiPlayer.BackPlate : 0;

        protected override IEnumerable<(int, string)> BareSheets => Red
            ? new[] { (0, "red_centi_mail_worn_"), (CentiPlayer.FrontPlate, "red_centi_mail_worn_f"), (CentiPlayer.BackPlate, "red_centi_mail_worn_b") }
            : base.BareSheets;

        private static int _takenSegments;

        public override void OnCreated(ItemCreationContext context)
        {
            if (context is RecipeItemCreationContext r) Segments = _takenSegments + r.ConsumedItems.Sum(i => i.ModItem is CentiCord c ? c.Segments * i.stack : 0);
            _takenSegments = 0;
        }

        internal static void TakeCords(Recipe recipe, int type, ref int amount, bool decrafting)
        {
            if (decrafting || type != ModContent.ItemType<CentiCord>()) return;
            Player p = Main.LocalPlayer;
            Item[] chest = p.chest switch { >= 0 => Main.chest[p.chest].item, -2 => p.bank.item, -3 => p.bank2.item, -4 => p.bank3.item, -5 => p.bank4.item, _ => null };
            var slots = p.inventory.Take(58).Select(item => (item, chestSlot: -1))
                .Concat((chest ?? []).Select((item, i) => (item, chestSlot: i)))
                .Where(s => s.item.type == type && s.item.stack > 0)
                .OrderByDescending(s => ((CentiCord)s.item.ModItem).Segments).ToList();
            foreach (var (item, chestSlot) in slots)
            {
                if (amount <= 0) break;
                int n = System.Math.Min(amount, item.stack);
                _takenSegments += ((CentiCord)item.ModItem).Segments * n;
                amount -= n;
                item.stack -= n;
                if (item.stack <= 0) item.TurnToAir();
                if (chestSlot >= 0 && p.chest >= 0 && Main.netMode == Terraria.ID.NetmodeID.MultiplayerClient) NetMessage.SendData(Terraria.ID.MessageID.SyncChestItem, -1, -1, null, p.chest, chestSlot);
            }
        }

        public override void ModifyTooltips(List<TooltipLine> tooltips)
        {
            CentiCord.SegmentsLine(Mod, tooltips, "centiMail", Segments);
            Player p = Main.LocalPlayer;
            if (p.armor[1] == Item && p.GetModPlayer<CentiPlayer>().ChargeLine() is string charge) tooltips.Add(new TooltipLine(Mod, "Charge", charge));
        }

        public override void SaveData(TagCompound tag) => tag["segments"] = Segments;

        public override void LoadData(TagCompound tag) => Segments = tag.GetInt("segments");

        public override void NetSend(BinaryWriter writer) => writer.Write(Segments);

        public override void NetReceive(BinaryReader reader) => Segments = reader.ReadInt32();
    }

    public class CentiMail() : CentiMailBase(false);
    public class RedCentiMail() : CentiMailBase(true);
    public class CentiConductHelm() : CentiHelm(0, false);
    public class CentiCoronaHelm() : CentiHelm(1, false);
    public class CentiStartleHelm() : CentiHelm(2, false);
    public class CentiRepelHelm() : CentiHelm(3, false);
    public class RedCentiConductHelm() : CentiHelm(0, true);
    public class RedCentiCoronaHelm() : CentiHelm(1, true);
    public class RedCentiStartleHelm() : CentiHelm(2, true);
    public class RedCentiRepelHelm() : CentiHelm(3, true);
    public class CentiFrictionLegs() : CentiLegs(0, false);
    public class CentiPiezoLegs() : CentiLegs(1, false);
    public class CentiRestLegs() : CentiLegs(2, false);
    public class CentiMuscleLegs() : CentiLegs(3, false);
    public class RedCentiFrictionLegs() : CentiLegs(0, true);
    public class RedCentiPiezoLegs() : CentiLegs(1, true);
    public class RedCentiRestLegs() : CentiLegs(2, true);
    public class RedCentiMuscleLegs() : CentiLegs(3, true);
}
