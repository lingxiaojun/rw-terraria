using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>投掷物：自转、下坠与各类型的拖尾和命中后行为。</summary>
    [AiStyle(2)]
    internal sealed class Ai002Thrown : ProjAi
    {
        private static bool IsSpark(Proj p) => p.Type == 954;

        private static TileFeedback Fx(Proj p) => TileFeedback.For(p.Room);

        internal override void AI(Proj p)
        {
            int t = p.Type;
            if (t == 93 && Random.Range(0, 5) == 0)
            {
                TerraDust d = Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 57, p.Velocity.x * 0.2f + p.Direction * 3, p.Velocity.y * 0.2f, 100);
                d.NoGravity = true;
                d.FadeIn = 1f;
                d.Velocity *= 0.3f;
            }
            if (t == 968) Launch968(p);
            p.Rotation += (Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y)) * 0.03f * p.Direction;
            switch (t)
            {
                case 954: Spark(p); break;
                default:
                {
                    float after = t == 93 ? 28 + Random.Range(0, 6) : 20f;
                    p.Ai[0] += 1f;
                    if (p.Ai[0] >= after)
                    {
                        if (t == 93) p.Ai[0] = 40f;
                        p.Velocity.y += 0.4f;
                        p.Velocity.x *= 0.97f;
                    }
                    else if (t == 93) p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + 1.57f;
                    break;
                }
            }
            if (!p.Active) return;
            if (p.Velocity.y > 32f) p.Velocity.y = 32f;
        }

        // 968：首帧在前方 25 处喷一团烟，之后渐显，帧取 ai[1]
        private static void Launch968(Proj p)
        {
            if (p.LocalAi[0] == 0f)
            {
                p.LocalAi[0] = 1f;
                Vector2 ov = p.OwnerBody.Velocity;
                float k = Geom.Remap(ov.magnitude, 0f, 3f, 0f, 0.5f);
                Vector2 at = p.Center + new Vector2(-8f, -8f) + Proj.SafeNormalize(p.Velocity, Vector2.zero) * 25f;
                for (int i = 0; i < 8; i++)
                {
                    TerraDust d = Fx(p).NewDustDirect(at, 16, 16, 31, p.Velocity.x, p.Velocity.y, 50, default, 0.75f + Random.value * 0.3f);
                    d.Velocity = Geom.Rotate(p.Velocity * (0.2f + k), Random.value * 0.7f - Random.value * 0.7f) + ov * 0.25f;
                    d.Velocity *= Random.value;
                    d.FadeIn = 0.1f;
                    d.Position -= d.Velocity;
                    d.NoGravity = true;
                }
            }
            p.Alpha = Mathf.Max(0, p.Alpha - 50);
            p.Frame = (int)p.Ai[1];
        }

        private static void Spark(Proj p)
        {
            p.Alpha = 255;
            p.Ai[0] += 1f;
            if (p.Ai[0] > 3f)
            {
                int chance = 100;
                if (p.Ai[0] > 20f)
                {
                    float t = p.Ai[0] - 20f;
                    chance = (int)(100f * (1f - t / 40f));
                    if (t >= 40f) p.Kill();
                }
                if (p.Ai[0] <= 10f) chance = (int)p.Ai[0] * 10;
                if (Random.Range(0, 100) < chance)
                {
                    TerraDust d = Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 150);
                    d.Position = (d.Position + p.Center) / 2f;
                    d.NoGravity = true;
                    d.Velocity = d.Velocity * 2f + p.Velocity;
                    d.Scale *= 1.6f;
                }
            }
            if (p.Ai[0] >= 20f)
            {
                p.Velocity.x *= 0.99f;
                p.Velocity.y += 0.1f;
            }
        }

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            if (!IsSpark(p)) return;
            p.Ai[0] += (60f - p.Ai[0]) / 2f;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            if (p.Alpha < 255) g.Generic(p);
        }
    }
}
