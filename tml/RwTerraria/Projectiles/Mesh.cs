using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace RwTerraria.Projectiles
{
    // 按顶点着色的三角网与圆点贴图，画绳、线和獠牙用；坐标为泰拉世界坐标。
    internal static class Mesh
    {
        private static BasicEffect _effect;
        private static Texture2D _circle;

        /// <summary>每节 4 个顶点（两端各左右一对），pointy 时最后一节只有尖端 1 个顶点。</summary>
        internal static void DrawLong(Vector2[] verts, Color[] colors, int segments, bool pointy)
        {
            var list = new List<VertexPositionColor>();
            void Tri(int a, int b, int c)
            {
                foreach (int i in new[] { a, b, c })
                    list.Add(new VertexPositionColor(new Vector3(verts[i] - Main.screenPosition, 0f), colors[i]));
            }
            for (int i = 0; i < segments; i++)
            {
                int k = i * 4;
                if (pointy && i == segments - 1) { Tri(k, k + 1, k + 2); break; }
                Tri(k, k + 1, k + 2);
                Tri(k + 1, k + 2, k + 3);
                if (i < segments - 1)
                {
                    Tri(k + 2, k + 3, k + 4);
                    Tri(k + 3, k + 4, k + 5);
                }
            }
            GraphicsDevice g = Main.instance.GraphicsDevice;
            _effect ??= new BasicEffect(g) { VertexColorEnabled = true };
            _effect.World = Matrix.Identity;
            _effect.View = Main.GameViewMatrix.TransformationMatrix;
            _effect.Projection = Matrix.CreateOrthographicOffCenter(0, Main.screenWidth, Main.screenHeight, 0, -1, 1);
            g.RasterizerState = RasterizerState.CullNone;
            foreach (EffectPass pass in _effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                g.DrawUserPrimitives(PrimitiveType.TriangleList, list.ToArray(), 0, list.Count / 3);
            }
        }

        internal static int LongVerts(int segments, bool pointy) => segments * 4 - (pointy ? 1 : 0);

        internal static Texture2D Circle
        {
            get
            {
                if (_circle != null) return _circle;
                const int n = 64;
                var data = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n / 2f));
                        data[y * n + x] = Color.White * MathHelper.Clamp(n / 2f - d, 0f, 1f);
                    }
                _circle = new Texture2D(Main.instance.GraphicsDevice, n, n);
                _circle.SetData(data);
                return _circle;
            }
        }
    }
}
