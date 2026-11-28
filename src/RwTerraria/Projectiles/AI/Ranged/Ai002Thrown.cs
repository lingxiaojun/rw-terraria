using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(2)]
    internal sealed class Ai002Thrown : ProjAi
    {
        internal override bool Independent => true;

        private static bool IsSpark(Proj p) => p.Type == 954;

        private static TileFeedback Fx(Proj p) => TileFeedback.For(p.Room);

        internal override void AI(Proj p)
        {
            int t = p.Type;
            p.Rotation += (Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y)) * 0.03f * p.Direction;
            switch (t)
            {
                case 954: Spark(p); break;
                default:
                    p.Ai[0] += 1f;
                    if (p.Ai[0] >= 20f)
                    {
                        p.Velocity.y += 0.4f;
                        p.Velocity.x *= 0.97f;
                    }
                    break;
            }
            if (!p.Active) return;
            if (p.Velocity.y > 32f) p.Velocity.y = 32f;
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
