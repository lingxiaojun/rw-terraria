using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 改装环境改造枪：只吃腐化溶液；泰拉里没有菌体可清，喷流不改任何东西。
    public class RotSprayer() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = ModContent.ProjectileType<RotSpray>();
            Item.useAmmo = ModContent.ItemType<RotSolution>();
            Item.consumeAmmoOnLastShotOnly = false;
            Item.consumeAmmoOnFirstShotOnly = true;
        }
    }

    public class RotSolution() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.ammo = Type;
        }
    }

    public class RotSpray : ModProjectile
    {
        public override string Texture => $"Terraria/Images/Projectile_{ProjectileID.PureSpray}";

        public override void SetDefaults()
        {
            Projectile.CloneDefaults(ProjectileID.PureSpray);
            Projectile.aiStyle = 0;
            Projectile.friendly = false;
        }

        public override void AI()
        {
            if (Projectile.timeLeft > 133) Projectile.timeLeft = 133;
            float n = Projectile.ai[0]++;
            if (n > 7f)
            {
                float scale = n < 12f ? (n - 7f) * 0.2f : 1f;
                Dust d = Dust.NewDustDirect(Projectile.position, Projectile.width, Projectile.height, DustID.PureSpray, Projectile.velocity.X * 0.2f, Projectile.velocity.Y * 0.2f, 100);
                d.noGravity = true;
                d.scale *= 1.75f * scale;
                d.velocity *= 2f;
            }
            Projectile.rotation += 0.3f * Projectile.direction;
        }
    }
}
