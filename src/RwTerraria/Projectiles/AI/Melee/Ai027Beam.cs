using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(27)]
    internal sealed class Ai027Beam : ProjAi
    {
        internal override bool Independent => true;

        private static readonly int[] EnchantedDust = { 15, 57, 58 };

        internal override void AI(Proj p)
        {
            var fx = TileFeedback.For(p.Room);
            Vector2 back = p.Position - p.Velocity * 4f + new Vector2(2f, 2f);
            if (p.LocalAi[1] > 7f)
                fx.NewDustDirect(back, 8, 8, EnchantedDust[Random.Range(0, 3)], 0f, 0f, 100, default, 1.25f).Velocity *= 0.1f;
            if (p.LocalAi[1] < 15f) p.LocalAi[1] += 1f;
            else
            {
                if (p.LocalAi[0] == 0f)
                {
                    p.Scale -= 0.02f;
                    p.Alpha += 30;
                    if (p.Alpha >= 250)
                    {
                        p.Alpha = 255;
                        p.LocalAi[0] = 1f;
                    }
                }
                else if (p.LocalAi[0] == 1f)
                {
                    p.Scale += 0.02f;
                    p.Alpha -= 30;
                    if (p.Alpha <= 0)
                    {
                        p.Alpha = 0;
                        p.LocalAi[0] = 0f;
                    }
                }
            }
            if (p.Ai[1] == 0f)
            {
                p.Ai[1] = 1f;
                ProjSound.Item(p, 8, p.Position);
            }
            p.Rotation = Geom.Angle(p.Velocity) + 0.785f;
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
        }

        internal override void OnKill(Proj p)
        {
            var fx = TileFeedback.For(p.Room);
            Vector2 v = p.OldVelocity;
            for (int i = 4; i < 24; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position - v * (30f / i), 8, 8, EnchantedDust[Random.Range(0, 3)], v.x * 0.2f, v.y * 0.2f, 100, default, 1.8f);
                d.Velocity *= 1.5f;
                d.NoGravity = true;
            }
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            float k = p.LocalAi[1] >= 15f ? (255 - p.Alpha) / 255f : p.LocalAi[1] < 5f ? 0f : (p.LocalAi[1] - 5f) / 10f;
            if (k <= 0f) return;
            g.Centered(p, new Color(1f, 1f, 1f, Mathf.Max(k, 0.35f)), true);
        }
    }
}
