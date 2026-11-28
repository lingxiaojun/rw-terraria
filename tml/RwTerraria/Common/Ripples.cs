using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // 黑蜥细须的水波纹。
    public class Ripples : ModSystem
    {
        private const int Life = 48;
        private const float From = 6f / 0.625f;
        private static readonly List<(Vector2 at, float to, float alpha, int age)> All = new();

        public static void Add(Vector2 at, float spread, float alpha) => All.Add((at, From + spread, alpha, 0));

        public override void PostUpdateEverything()
        {
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var r = All[i];
                if (++r.age >= Life) All.RemoveAt(i);
                else All[i] = r;
            }
        }

        public override void PostDrawTiles()
        {
            if (All.Count == 0) return;
            Main.spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.GameViewMatrix.TransformationMatrix);
            foreach (var (at, to, alpha, age) in All)
            {
                float t = age / (float)Life, rad = MathHelper.Lerp(From, to, (float)System.Math.Sqrt(t));
                Color c = Color.White * (alpha * (1f - t));
                int n = (int)(MathHelper.TwoPi * rad / 2f);
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = at + (MathHelper.TwoPi * i / n).ToRotationVector2() * rad - Main.screenPosition;
                    Main.spriteBatch.Draw(TextureAssets.MagicPixel.Value, p, new Rectangle(0, 0, 1, 1), c, 0f, Vector2.Zero, 2f, SpriteEffects.None, 0f);
                }
            }
            Main.spriteBatch.End();
        }
    }
}
