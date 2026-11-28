using Microsoft.Xna.Framework;
using RwTerraria.Players;
using RwTerraria.Projectiles;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    public class MirosShears() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = ModContent.ProjectileType<MirosBeak>();
        }

        // 上一口收尾时就能接下一口，免得空一帧
        public override bool CanUseItem(Player player)
        {
            foreach (Projectile p in Main.ActiveProjectiles)
                if (p.owner == player.whoAmI && p.type == Item.shoot && p.ai[0] < p.ai[1]) return false;
            return true;
        }
    }

    public class MirosEye() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = ModContent.ProjectileType<MirosEyeShot>();
        }

        public override bool CanUseItem(Player player) => player.ownedProjectileCounts[Item.shoot] == 0;
    }

    public class LeviathanMaw() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = ModContent.ProjectileType<LeviathanMawBite>();
        }

        public override bool CanUseItem(Player player) => LeviathanMawBite.Spot(Main.MouseWorld, out _, out _);

        public override bool Shoot(Player player, Terraria.DataStructures.EntitySource_ItemUse_WithAmmo source, Vector2 position, Vector2 velocity, int type, int damage, float knockback)
        {
            player.statMana = 0;
            LeviathanMawBite.Summon(player, Main.MouseWorld, damage);
            return false;
        }
    }

    public class QuakeHammer() : RwItem
    {
        public override bool AltFunctionUse(Player player) => true;

        public override bool CanUseItem(Player player)
        {
            WeaponMoves m = player.GetModPlayer<WeaponMoves>();
            if (m.Slamming) return false;
            bool alt = player.altFunctionUse == 2;
            int dir = Main.MouseWorld.X < player.Center.X ? -1 : 1;
            bool slam = m.Slam(player.GetWeaponDamage(Item), player.GetWeaponKnockback(Item), player.GetWeaponCrit(Item), dir, alt);
            return !alt && !slam;
        }
    }

    public class SpiderFangDagger() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = ModContent.ProjectileType<SpiderFangStab>();
        }

        public override bool AltFunctionUse(Player player) => true;

        public override bool CanUseItem(Player player)
        {
            if (player.altFunctionUse != 2) return true;
            int damage = (int)System.Math.Round(Item.damage * 3 * player.GetTotalDamage(DamageClass.Melee).ApplyTo(1f));
            player.GetModPlayer<WeaponMoves>().Lunge(Main.MouseWorld - player.Center, damage, Item.knockBack, player.GetWeaponCrit(Item));
            return false;
        }
    }
}
