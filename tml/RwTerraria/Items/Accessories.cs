using Microsoft.Xna.Framework;
using RwTerraria.Common;
using RwTerraria.Players;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 雨世界饰品。
    public abstract class RwAccessory() : RwItem
    {
        public override void UpdateAccessory(Player player, bool hideVisual) => Apply(player.GetModPlayer<RwPlayer>());

        protected virtual void Apply(RwPlayer p) { }

        protected int Equip(EquipType type, string sheet) => EquipLoader.AddEquipTexture(Mod, $"RwTerraria/Assets/{sheet}", type, this);
    }

    // 泰拉里没有好感，只是个能带过来的物品
    public class AffinityReader() : RwItem;

    public class MimicMembrane() : RwAccessory
    {
        protected override void Apply(RwPlayer p) => p.Membrane = true;
    }

    public class CompressedAirSac() : RwAccessory
    {
        public override void Load() => Equip(EquipType.Shoes, "jet_ring_boots_worn");

        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoeSlot = EquipLoader.GetEquipSlot(Mod, Name, EquipType.Shoes);
        }

        public override void UpdateAccessory(Player player, bool hideVisual)
        {
            base.UpdateAccessory(player, hideVisual);
            player.GetJumpState<GasJump>().Enable();
        }

        protected override void Apply(RwPlayer p) => p.AirSac = true;
    }

    public class LizardAntennae() : RwAccessory
    {
        protected override void Apply(RwPlayer p) => p.Antennae = true;
    }

    public class LizardWhiskers() : RwAccessory
    {
        protected override void Apply(RwPlayer p) => p.Whiskers = true;
    }

    public class LizardGills() : RwAccessory
    {
        protected override void Apply(RwPlayer p) => p.Gills = true;
    }

    // 颅盾：手持没有右键用法的物品时按住右键举盾。
    public class LizardSkullShield() : RwAccessory
    {
        // 自带右键用法的物品，加上本来就能举盾的两件
        private static readonly int[] RightClickItems = { ItemID.DD2SquireDemonSword, ItemID.BouncingShield, 3384, 3858, 4673, 3852 };

        public override void Load()
        {
            Equip(EquipType.Shield, "lizard_skull_shield_worn");
            On_Player.ItemCheck_ManageRightClickFeatures_ShieldRaise += (orig, self, general) =>
            {
                if (self.GetModPlayer<RwPlayer>().SkullShield && !HasRightClick(self, self.HeldItem)) ShieldRaise(self, general);
                else orig(self, general);
            };
        }

        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shieldSlot = EquipLoader.GetEquipSlot(Mod, Name, EquipType.Shield);
        }

        protected override void Apply(RwPlayer p) => p.SkullShield = true;

        private static bool HasRightClick(Player p, Item item) =>
            System.Array.IndexOf(RightClickItems, item.type) >= 0 || ItemLoader.AltFunctionUse(item, p)
            || item.shoot > ProjectileID.None && (ProjectileID.Sets.TurretFeature[item.shoot] || ProjectileID.Sets.MinionTargettingFeature[item.shoot]);

        private static void ShieldRaise(Player p, bool general)
        {
            bool pressed = Terraria.GameInput.PlayerInput.Triggers.JustPressed.MouseRight;
            if (p.whoAmI != Main.myPlayer) pressed = general = p.shieldRaised;
            bool guard = general && p.hasRaisableShield && !p.mount.Active && (p.itemAnimation == 0 || pressed);
            if (p.shield_parry_cooldown > 0 && --p.shield_parry_cooldown == 0)
            {
                Terraria.Audio.SoundEngine.PlaySound(SoundID.MaxMana, p.Center);
                for (int i = 0; i < 10; i++)
                {
                    Dust d = Main.dust[Dust.NewDust(p.Center + new Vector2(p.direction * 6 + (p.direction == -1 ? -10 : 0), -14f), 10, 16, DustID.ManaRegeneration, 0f, 0f, 255,
                        new Color(255, 100, 0, 127), Main.rand.Next(10, 16) * 0.1f)];
                    d.noLight = d.noGravity = true;
                    d.velocity *= 0.5f;
                }
            }
            if (p.shieldParryTimeLeft > 0 && ++p.shieldParryTimeLeft > (p.GetModPlayer<RwPlayer>().LizardSet ? 30 : 20)) p.shieldParryTimeLeft = 0;
            p.TryTogglingShield(guard);
        }
    }

    public class VultureFeatherCape() : RwAccessory
    {
        public static int BackSlot { get; private set; }

        public override void Load()
        {
            BackSlot = Equip(EquipType.Back, "vulture_feather_cape_worn");
            EquipLoader.AddEquipTexture(Mod, "RwTerraria/Assets/vulture_feather_cape_front", EquipType.Front, this);
        }

        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.backSlot = BackSlot;
            Item.frontSlot = EquipLoader.GetEquipSlot(Mod, Name, EquipType.Front);
        }

        protected override void Apply(RwPlayer p)
        {
            p.Cape = true;
            p.Player.noFallDmg = true;
        }
    }

    public class SpiderGland() : RwAccessory
    {
        public override void UpdateAccessory(Player player, bool hideVisual) => player.GetModPlayer<RwPlayer>().Gland = Item;
    }

    public abstract class RwWings() : RwAccessory
    {

        protected int WingSlot => EquipLoader.GetEquipSlot(Mod, Name, EquipType.Wings);

        public override void Load() => Equip(EquipType.Wings, Sprite + "_worn");

        public override void SetStaticDefaults() => ArmorIDs.Wing.Sets.Stats[WingSlot] = ItemData.Wing(Mod, Name);

        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.wingSlot = WingSlot;
        }

        protected static bool Gliding(Player p, bool inUse) => !inUse && p.controlJump && p.velocity.Y * p.gravDir > 0f;
    }

    public class CentiwingWings() : RwWings
    {
        public static int Slot => ModContent.GetInstance<CentiwingWings>().WingSlot;


        public override bool WingUpdate(Player player, bool inUse)
        {
            if (inUse || player.jump > 0)
            {
                if (++player.wingFrameCounter > 1)
                {
                    player.wingFrameCounter = 0;
                    if (++player.wingFrame >= 6) player.wingFrame = 2;
                }
            }
            else player.wingFrame = player.velocity.Y != 0f ? 1 : 0;
            RwSound.Loop("Centiwing_Fly_LOOP", $"centiwing{player.whoAmI}", player.Center, inUse ? 0.75f : 0f,
                MathHelper.Lerp(1f, 1.4f, Utils.GetLerpValue(0f, -6f, player.velocity.Y * player.gravDir, true)));
            return true;
        }
    }

    public class MirosWings() : RwWings
    {
        public static int Slot => ModContent.GetInstance<MirosWings>().WingSlot;


        public override void UpdateAccessory(Player player, bool hideVisual) => player.wingsLogic = ArmorIDs.Wing.VortexBooster;

        public override bool WingUpdate(Player player, bool inUse)
        {
            float woosh = 0f, pitch = 1f;
            bool glide = Gliding(player, inUse);
            if (inUse || player.jump > 0 || glide)
            {
                LookPlayer l = player.GetModPlayer<LookPlayer>();
                float step = (l.MirosFlap < 0.5f ? 1f / 30f : 0.02f) - (glide ? 1f / 70f : 0f);
                l.MirosFlap = (l.MirosFlap + step * 40f / 60f) % 1f;
                player.wingFrame = 2 + System.Math.Min(5, (int)(l.MirosFlap * 6f));
                float s = (float)System.Math.Sin(MathHelper.TwoPi * l.MirosFlap);
                woosh = System.Math.Abs(s) * (glide ? 0.3f : 0.8f);
                pitch = MathHelper.Lerp(0.8f, 1.4f, (s + 1f) / 2f);
            }
            else player.wingFrame = player.velocity.Y != 0f ? 1 : 0;
            RwSound.Loop("Vulture_Wing_Woosh_LOOP", $"miros{player.whoAmI}", player.Center, woosh, pitch);
            return true;
        }
    }
}
