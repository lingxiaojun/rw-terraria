using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 蛛牙匕首的刺击弹幕，画的是匕首本身。
    public class SpiderFangStab : ModProjectile
    {
        public override string Texture => ModContent.GetInstance<Items.SpiderFangDagger>().Texture;

        public override void SetDefaults()
        {
            Projectile.CloneDefaults(ProjectileID.GoldShortswordStab);
            AIType = ProjectileID.GoldShortswordStab;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            Texture2D t = TextureAssets.Projectile[Type].Value;
            int dir = Projectile.spriteDirection;
            Main.EntitySpriteDraw(t, Projectile.Center - Main.screenPosition, null, lightColor * Projectile.Opacity,
                Projectile.rotation - MathHelper.PiOver4 * dir, t.Size() / 2f, 1f, dir > 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally);
            return false;
        }
    }
}
