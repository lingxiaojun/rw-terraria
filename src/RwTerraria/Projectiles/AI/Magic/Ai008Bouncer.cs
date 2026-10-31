using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>弹跳法球（火之花）：ai1 计时满 20 后每帧下坠 0.2，速度封顶 16。</summary>
    [AiStyle(8)]
    internal sealed class Ai008Bouncer : ProjAi
    {
        internal override void AI(Proj p)
        {
            for (int i = 0; i < 2; i++)
            {
                var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 6, p.Velocity.x * 0.2f, p.Velocity.y * 0.2f, 100, default, 2f);
                d.NoGravity = true;
                d.Velocity *= 0.3f;
            }
            p.Ai[1] += 1f;
            if (p.Ai[1] >= 20f) p.Velocity.y += 0.2f;
            p.Rotation += 0.3f * p.Direction;
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            p.Ai[0] += 1f;
            ProjSound.Item(p, 10, p.Position);
            if (p.Ai[0] >= 6) return true;
            if (p.Velocity.y > 4f)
            {
                if (p.Velocity.y != last.y) p.Velocity.y = -last.y * 0.8f;
            }
            else if (p.Velocity.y != last.y) p.Velocity.y = -last.y;
            if (p.Velocity.x != last.x) p.Velocity.x = -last.x;
            return false;
        }

        internal override void OnKill(Proj p)
        {
            for (int i = 0; i < 20; i++)
            {
                var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 6, -p.Velocity.x * 0.2f, -p.Velocity.y * 0.2f, 100, default, 2f);
                d.NoGravity = true;
                d.Velocity *= 2f;
                d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 6, -p.Velocity.x * 0.2f, -p.Velocity.y * 0.2f, 100, default, 1f);
                d.Velocity *= 2f;
            }
        }
    }
}
