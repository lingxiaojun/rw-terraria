using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Common;
using RwTerraria.Projectiles;
using Terraria;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    public abstract class ThrownItem<TProj>() : RwItem where TProj : ModProjectile
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.UseSound = null;
            Item.shoot = ModContent.ProjectileType<TProj>();
        }

        public override bool? UseItem(Player player)
        {
            ThrowSound(player.Center);
            return null;
        }

        protected virtual void ThrowSound(Vector2 at) => RwSound.Play("Slugcat_Throw_Rock", at);
    }

    public class Rock() : ThrownItem<RockThrown>;

    public class WaterNut() : ThrownItem<WaterNutThrown>;

    public class ScavengerBomb() : ThrownItem<ScavengerBombThrown>;

    public class FlareBomb() : ThrownItem<FlareBombThrown>;

    public class PuffBall() : ThrownItem<PuffBallThrown>;

    public class FirecrackerPlant() : ThrownItem<FirecrackerPlantThrown>;

    public class SporePlant() : ThrownItem<SporePlantThrown>;

    public class SingularityBomb() : ThrownItem<SingularityBombThrown>;

    public class InkSac() : ThrownItem<InkSacThrown>
    {
        protected override void ThrowSound(Vector2 at) => RwSound.Play("Slugcat_Throw_Misc_Inanimate", at);
    }

    public abstract class SpearItem<TProj>() : ThrownItem<TProj> where TProj : ModProjectile
    {
        protected override void ThrowSound(Vector2 at) => RwSound.Play("Slugcat_Throw_Spear", at);

        protected override void DrawOnGround(SpriteBatch spriteBatch, Texture2D t, Color light) =>
            spriteBatch.Draw(t, Item.Bottom - Main.screenPosition - new Vector2(0f, t.Width * WorldScale / 2f), null, light, MathHelper.PiOver2, t.Size() / 2f, WorldScale, SpriteEffects.None, 0f);
    }

    public class Spear() : SpearItem<SpearThrown>;

    public class ExplosiveSpear() : SpearItem<ExplosiveSpearThrown>;

    public class ElectricSpear() : SpearItem<ElectricSpearThrown>
    {
        public override void Update(ref float gravity, ref float maxFallSpeed)
        {
            if (Main.dedServ || !Main.rand.NextBool(60)) return;
            Texture2D t = Tex(WorldTexture);
            Sparks(Item.Bottom + new Vector2(t.Height * 0.4f, -t.Width / 2f) * WorldScale);
        }

        internal static void Sparks(Vector2 tip)
        {
            for (int i = 0; i < 10; i++)
            {
                Vector2 v = Main.rand.NextVector2Unit();
                RwFx.Spark(tip + v * (Main.rand.NextFloat() * 20f / 0.625f), v * MathHelper.Lerp(4f, 10f, Main.rand.NextFloat()), Color.White, 4, 18);
            }
        }
    }
}
