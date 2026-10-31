using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>雨云杖：飞到发射时的光标处（ai0、ai1）或撞墙后变成云。</summary>
    [AiStyle(45)]
    internal sealed class Ai045Nimbus : ProjAi
    {
        private const float Expire = 18000f;

        internal override void AI(Proj p)
        {
            switch (p.Type)
            {
                case 237: Fly(p); break;
                case 238: Cloud(p); break;
                case 239: p.Alpha = 50; break;
            }
        }

        private static void Fly(Proj p)
        {
            float tx = p.Ai[0], ty = p.Ai[1];
            if (tx != 0f && ty != 0f)
            {
                bool doneX = false, doneY = false;
                Vector2 c = p.Center;
                if (p.Velocity.x == 0f || (p.Velocity.x < 0f && c.x < tx) || (p.Velocity.x > 0f && c.x > tx)) { p.Velocity.x = 0f; doneX = true; }
                if (p.Velocity.y == 0f || (p.Velocity.y < 0f && c.y < ty) || (p.Velocity.y > 0f && c.y > ty)) { p.Velocity.y = 0f; doneY = true; }
                if (doneX && doneY) { p.Kill(); return; }
            }
            p.Rotation += p.Velocity.x * 0.02f;
            if (++p.FrameCounter > 4)
            {
                p.FrameCounter = 0;
                if (++p.Frame > 3) p.Frame = 0;
            }
        }

        private static void Cloud(Proj p)
        {
            int x = (int)p.Center.x, y = (int)(p.Position.y + p.Height);
            bool open = !p.Host.SolidCollision(new Vector2(x, y), 2, 20);
            if (++p.FrameCounter > 8)
            {
                p.FrameCounter = 0;
                p.Frame++;
                if ((!open && p.Frame > 2) || p.Frame > 5) p.Frame = 0;
            }
            p.Ai[1] += 1f;
            if (p.Ai[1] >= Expire)
            {
                p.Alpha += 5;
                if (p.Alpha > 255) { p.Alpha = 255; p.Kill(); return; }
            }
            else if (open)
            {
                p.Ai[0] += 1f;
                if (p.Ai[0] > 8f)
                {
                    p.Ai[0] = 0f;
                    p.NewChild(239, new Vector2(x + Random.Range(-14, 15), y), new Vector2(0f, 5f), p.Damage, 0f);
                }
            }
            if (++p.LocalAi[0] < 10f) return;
            p.LocalAi[0] = 0f;
            int n = 0;
            Proj oldest = null;
            foreach (Proj o in p.Host.All)
            {
                if (!o.Active || o.Type != p.Type || o.Ai[1] >= Expire) continue;
                n++;
                if (oldest == null || o.Ai[1] > oldest.Ai[1]) oldest = o;
            }
            if (n > 2) oldest.Ai[1] = Expire;
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            switch (p.Type)
            {
                case 237: p.NewChild(238, p.Center, Vector2.zero, p.Damage, p.KnockBack); break;
                case 239:
                {
                    if (p.Velocity.y <= 0f) break;
                    TerraDust d = fx.NewDustDirect(new Vector2(p.Position.x, p.Position.y + p.Height - 2f), 2, 2, 154);
                    d.Position.x -= 2f;
                    d.Alpha = 38;
                    d.Velocity = d.Velocity * 0.1f - p.OldVelocity * 0.25f;
                    d.Scale = 0.95f;
                    break;
                }
            }
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p));
    }
}
