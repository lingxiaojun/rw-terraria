using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>镰刀：恶魔镰刀前 30 帧匀速，之后每帧加速 ×1.06 直到第 100 帧。</summary>
    [AiStyle(18)]
    internal sealed class Ai018Scythe : ProjAi
    {
        internal override void AI(Proj p)
        {
            p.Rotation += p.Direction * 0.8f;
            p.Ai[0] += 1f;
            if (p.Ai[0] >= 30f)
            {
                if (p.Ai[0] < 100f) p.Velocity *= 1.06f;
                else p.Ai[0] = 200f;
            }
            for (int i = 0; i < 2; i++) MagicFx.Dust(p, p.Position, p.Width, p.Height, 27, 0f, 0f, 100).NoGravity = true;
        }

        internal override void OnKill(Proj p)
        {
            if (p.Type != 45) return;
            for (int i = 0; i < 30; i++)
            {
                MagicFx.Dust(p, p.Position, p.Width, p.Height, 27, p.Velocity.x, p.Velocity.y, 100, default, 1.7f).NoGravity = true;
                MagicFx.Dust(p, p.Position, p.Width, p.Height, 27, p.Velocity.x, p.Velocity.y, 100);
            }
        }
    }
}
