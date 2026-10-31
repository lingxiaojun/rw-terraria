using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>剑气：localAI1 前 15 帧淡入，之后透明度在 0~255 间来回脉动、缩放随之 ±0.02。</summary>
    [AiStyle(27)]
    internal sealed class Ai027Beam : ProjAi
    {
        private static readonly int[] EnchantedDust = { 15, 57, 58 };

        internal override void CollisionSize(Proj p, out int w, out int h)
        {
            w = p.Width - 12;
            h = p.Height - 12;
        }

        internal override void AI(Proj p)
        {
            var fx = TileFeedback.For(p.Room);
            Vector2 back = p.Position - p.Velocity * 4f + new Vector2(2f, 2f);
            if (p.LocalAi[1] > 7f && p.Type == 173)
                fx.NewDustDirect(back, 8, 8, EnchantedDust[Random.Range(0, 3)], 0f, 0f, 100, default, 1.25f).Velocity *= 0.1f;
            if (p.LocalAi[1] < 15f) p.LocalAi[1] += 1f;
            else
            {
                if (p.Type == 116)
                {
                    TerraDust d = fx.NewDustDirect(p.Position - p.Velocity * 5f + new Vector2(2f, 2f), 8, 8, 64, p.OldVelocity.x, p.OldVelocity.y, 100, default, 1.5f);
                    d.Velocity *= -0.25f;
                    d.NoGravity = true;
                }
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

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (p.Type != 116) return true;
            p.Ai[2] += 1f;
            if (p.Ai[2] >= 4f) return true;
            ProjSound.Item(p, 10, p.Position);
            var fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 30; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 64, 0f, 0f, 100, Color.white, 1.8f);
                d.NoGravity = true;
                d.Velocity *= Random.Range(1, 7);
            }
            if (p.Velocity.x != last.x) p.Velocity.x = -last.x;
            if (p.Velocity.y != last.y) p.Velocity.y = -last.y;
            return false;
        }

        internal override void OnKill(Proj p)
        {
            var fx = TileFeedback.For(p.Room);
            Vector2 v = p.OldVelocity;
            switch (p.Type)
            {
                case 116:
                    for (int i = 4; i < 31; i++)
                    {
                        Vector2 at = p.Position - v * (30f / i);
                        fx.NewDustDirect(at, 8, 8, 64, v.x, v.y, 100, default, 1.8f).NoGravity = true;
                        fx.NewDustDirect(at, 8, 8, 64, v.x, v.y, 100, default, 1.4f).NoGravity = true;
                    }
                    break;
                case 173:
                    for (int i = 4; i < 24; i++)
                    {
                        TerraDust d = fx.NewDustDirect(p.Position - v * (30f / i), 8, 8, EnchantedDust[Random.Range(0, 3)], v.x * 0.2f, v.y * 0.2f, 100, default, 1.8f);
                        d.Velocity *= 1.5f;
                        d.NoGravity = true;
                    }
                    break;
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
