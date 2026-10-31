using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>液流（海蓝权杖）：不可见，只留粉尘。</summary>
    [AiStyle(12)]
    internal sealed class Ai012Stream : ProjAi
    {
        internal override void AI(Proj p)
        {
            p.Scale -= 0.01f;
            if (p.Scale <= 0f) { p.Kill(); return; }
            if (p.Ai[0] > 3f)
            {
                p.Velocity.y += 0.15f;
                for (int i = 0; i < 3; i++) Trail(p, 6, 172, i, 1.2f, 0.3f);
                if (Random.Range(0, 8) == 0) Spray(p, 6, 172, 0.75f, 0.5f);
            }
            else p.Ai[0] += 1f;
        }

        private static void Trail(Proj p, int inset, int type, int i, float scale, float keep)
        {
            var d = MagicFx.Dust(p, p.Position + new Vector2(inset, inset), p.Width - inset * 2, p.Height - inset * 2, type, 0f, 0f, 100, default, scale);
            d.NoGravity = true;
            d.Velocity *= keep;
            d.Velocity += p.Velocity * 0.5f;
            d.Position -= p.Velocity / 3f * i;
        }

        private static void Spray(Proj p, int inset, int type, float scale, float keep)
        {
            var d = MagicFx.Dust(p, p.Position + new Vector2(inset, inset), p.Width - inset * 2, p.Height - inset * 2, type, 0f, 0f, 100, default, scale);
            d.Velocity *= keep;
            d.Velocity += p.Velocity * 0.5f;
        }
    }
}
