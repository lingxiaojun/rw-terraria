using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // 雨世界网格、图集精灵与柔光在泰拉里的画法。
    public static class RwMesh
    {
        private static BasicEffect _fx;
        private static Texture2D _light, _pixel;

        public static Texture2D Pixel
        {
            get
            {
                if (_pixel != null) return _pixel;
                _pixel = new Texture2D(Main.graphics.GraphicsDevice, 1, 1);
                _pixel.SetData(new[] { Color.White });
                return _pixel;
            }
        }

        public static Texture2D Sprite(string name) => ModContent.Request<Texture2D>($"RwTerraria/RwSprites/{name}", AssetRequestMode.ImmediateLoad).Value;

        public static Texture2D Light
        {
            get
            {
                if (_light != null) return _light;
                const int n = 64;
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = Math.Min(1f, Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f)) / (n / 2f));
                        px[y * n + x] = Color.White * (float)Math.Pow(1f - d * d, 3.5);
                    }
                _light = new Texture2D(Main.graphics.GraphicsDevice, n, n);
                _light.SetData(px);
                return _light;
            }
        }

        /// <summary>在 SpriteBatch 已开着时调用，画完按原样重开。</summary>
        public static void Draw(VertexPositionColorTexture[] v, int count, Texture2D tex = null, bool inBatch = true)
        {
            if (count < 3) return;
            SpriteBatch sb = Main.spriteBatch;
            if (inBatch) sb.End();
            GraphicsDevice g = Main.graphics.GraphicsDevice;
            _fx ??= new BasicEffect(g) { VertexColorEnabled = true, TextureEnabled = true };
            _fx.World = Matrix.CreateTranslation(-Main.screenPosition.X, -Main.screenPosition.Y, 0f);
            _fx.View = Main.GameViewMatrix.TransformationMatrix;
            _fx.Projection = Matrix.CreateOrthographicOffCenter(0f, Main.screenWidth, Main.screenHeight, 0f, -1f, 1f);
            _fx.Texture = tex ?? TextureAssets.MagicPixel.Value;
            g.BlendState = BlendState.NonPremultiplied;
            g.RasterizerState = RasterizerState.CullNone;
            g.SamplerStates[0] = SamplerState.PointWrap;
            foreach (EffectPass pass in _fx.CurrentTechnique.Passes)
            {
                pass.Apply();
                g.DrawUserPrimitives(PrimitiveType.TriangleList, v, 0, count / 3);
            }
            if (inBatch) sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
        }

        /// <summary>不预乘。</summary>
        public static Color A(Color c, float alpha) => new(c.R, c.G, c.B, (byte)(MathHelper.Clamp(alpha, 0f, 1f) * 255f));

        public static VertexPositionColorTexture V(Vector2 at, Color c, float u = 0f, float v = 0f) => new(new Vector3(at, 0f), c, new Vector2(u, v));

        public static void Beam(Vector2 a, Vector2 b, float width, Color ca, Color cb)
        {
            if (width <= 0f || a == b) return;
            Vector2 n = Vector2.Normalize(b - a).RotatedBy(MathHelper.PiOver2) * (width * 0.5f);
            Draw(new[] { V(a - n, ca), V(a + n, ca), V(b + n, cb), V(a - n, ca), V(b + n, cb), V(b - n, cb) }, 6);
        }
    }
}
