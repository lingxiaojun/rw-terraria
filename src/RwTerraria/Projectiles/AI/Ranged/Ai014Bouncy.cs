using UnityEngine;

namespace RwTerraria.Projectiles
{
    // 落地后滚动停下、留在原地伤敌的投掷物（如尖刺球）。
    [AiStyle(14)]
    internal sealed class Ai014Bouncy : ProjAi
    {
        internal override bool Independent => true;

        internal override void AI(Proj p)
        {
            p.Ai[0] += 1f;
            if (p.Ai[0] > 5f)
            {
                p.Ai[0] = 5f;
                if (p.Velocity.y == 0f && p.Velocity.x != 0f)
                {
                    p.Velocity.x *= 0.97f;
                    if (Mathf.Abs(p.Velocity.x) < 0.01f) p.Velocity.x = 0f;
                }
                p.Velocity.y += 0.2f;
            }
            p.Rotation += p.Velocity.x * 0.1f;
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (p.Velocity.x != last.x) p.Velocity.x = last.x * -0.5f;
            if (p.Velocity.y != last.y && last.y > 1f) p.Velocity.y = last.y * -0.5f;
            return false;
        }
    }
}
