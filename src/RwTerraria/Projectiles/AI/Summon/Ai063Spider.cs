using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>小蜘蛛：追击最近的生物。</summary>
    [AiStyle(63)]
    internal sealed class Ai063Spider : ProjAi
    {
        internal override bool AutoDirection => false;

        internal override bool FallThrough(Proj p) => p.LocalAi[0] != 0f;

        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            Vector2 target = p.Position;
            bool found = false;
            float best = 2000f;
            foreach (Creature c in ItemUser.Targets(p.Room))
            {
                if (!host.Chaseable(c)) continue;
                Vector2 cc = Minions.Center(host, c);
                float d = Vector2.Distance(cc, p.Center);
                if (!(d >= best) && host.CanHitLine(p.Center, cc))
                {
                    best = d;
                    target = cc;
                    found = true;
                }
            }
            if (!found)
            {
                p.Velocity.x *= 0.95f;
                p.LocalAi[0] = 0f;
            }
            else
            {
                p.LocalAi[0] = target.y > p.Position.y + p.Height ? 1f : 0f;
                float max = 5f, accel = 0.08f;
                if (p.Velocity.y == 0f)
                {
                    if (p.Center.y - 50f > target.y) p.Velocity.y = -6f;
                }
                else
                {
                    max = 8f;
                    accel = 0.12f;
                }
                p.Velocity.x += Mathf.Sign(target.x - p.Center.x) * accel;
                if (p.Velocity.x < -max) p.Velocity.x = -max;
                if (p.Velocity.x > max) p.Velocity.x = max;
            }
            float stepSpeed = 0f, gfxOffY = 0f;
            TerraCollision.StepUp(new TerraTiles(FineGrid.For(p.Room)), ref p.Position, p.Velocity, p.Width, p.Height, ref stepSpeed, ref gfxOffY, false);
            if (p.Velocity.y != 0f) p.Frame = 3;
            else
            {
                if (Mathf.Abs(p.Velocity.x) > 0.2f) p.FrameCounter++;
                if (p.FrameCounter >= 9) p.FrameCounter = 0;
                p.Frame = p.FrameCounter >= 6 ? 2 : p.FrameCounter >= 3 ? 1 : 0;
            }
            if (p.Velocity.x != 0f) p.Direction = (int)Mathf.Sign(p.Velocity.x);
            p.SpriteDirection = -p.Direction;
            p.Velocity.y += 0.2f;
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (p.Velocity.x != last.x) p.Velocity.x = last.x * -0.6f;
            if (p.Velocity.y != last.y && last.y > 2f) p.Velocity.y = last.y * -0.6f;
            return false;
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 5; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 171, 0f, 0f, 100);
                d.Scale = Random.Range(1, 10) * 0.1f;
                d.NoGravity = true;
                d.FadeIn = 1.5f;
                d.Velocity *= 0.75f;
            }
        }
    }
}
