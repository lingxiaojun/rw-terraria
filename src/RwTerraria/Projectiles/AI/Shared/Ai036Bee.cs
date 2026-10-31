using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>蜜蜂：30 帧后追 800 px（曼哈顿）内视线可见的最近生物，没有目标就沿当前方向飞。</summary>
    [AiStyle(36)]
    internal sealed class Ai036Bee : ProjAi
    {
        internal static int BeeType(Player p, out bool strong)
        {
            strong = PlayerStats.Of(p).Flag("strongBees") && Random.Range(0, 2) == 0;
            return strong ? 566 : 181;
        }

        internal static int BeeDamage(int dmg, bool strong) => dmg + (strong ? Random.Range(1, 4) : Random.Range(0, 2));

        internal static float BeeKB(float kb, bool strong) => strong ? 0.5f + kb * 1.1f : kb;

        internal override void AI(Proj p)
        {
            int t = p.Type;
            if (p.Wet) { p.Kill(); return; }
            if (p.Alpha > 0) p.Alpha -= 50;
            else p.ExtraUpdates = 0;
            if (p.Alpha < 0) p.Alpha = 0;
            p.SpriteDirection = p.Velocity.x > 0f ? 1 : p.Velocity.x < 0f ? -1 : p.SpriteDirection;
            p.Rotation = p.Velocity.x * 0.1f;
            if (++p.FrameCounter >= 3)
            {
                p.Frame++;
                p.FrameCounter = 0;
            }
            if (p.Frame >= 3) p.Frame = 0;

            Vector2 goal = Vector2.zero;
            float best = 100000f;
            bool found = false;
            p.Ai[0] += 1f;
            if (p.Ai[0] > 30f)
            {
                p.Ai[0] = 30f;
                foreach (Creature c in ItemUser.Targets(p.Room))
                {
                    if (!p.Host.Chaseable(c) || c.Submersion > 0.5f) continue;
                    Vector2 cc = p.Host.CreatureCenter(c);
                    float d = Mathf.Abs(p.Center.x - cc.x) + Mathf.Abs(p.Center.y - cc.y);
                    if (d < 800f && d < best && p.Host.CanHitLine(p.Center, cc))
                    {
                        best = d;
                        goal = cc;
                        found = true;
                    }
                }
            }
            if (!found) goal = p.Center + p.Velocity * 100f;
            float speed = 6f, accel = 0.1f;
            if (t == 566) { speed = 6.8f; accel = 0.14f; }
            Vector2 want = goal - p.Center;
            float len = want.magnitude;
            want = len > 0f ? want * (speed / len) : Vector2.zero;
            p.Velocity.x = Approach(p.Velocity.x, want.x, accel);
            p.Velocity.y = Approach(p.Velocity.y, want.y, accel);
        }

        private static float Approach(float v, float to, float a)
        {
            if (v < to)
            {
                v += a;
                if (v < 0f && to > 0f) v += a * 2f;
            }
            else if (v > to)
            {
                v -= a;
                if (v > 0f && to < 0f) v -= a * 2f;
            }
            return v;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            int t = p.Type;
            if ((t == 181 || t == 566) && p.Penetrate > 0)
            {
                p.Penetrate--;
                if (p.Velocity.x != last.x) p.Velocity.x = -last.x;
                if (p.Velocity.y != last.y) p.Velocity.y = -last.y;
                return false;
            }
            return true;
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 6; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 150, p.Velocity.x, p.Velocity.y, 50);
                d.NoGravity = true;
                d.Scale = 1f;
            }
        }
    }
}
