using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>落星：从天上生成的星（星怒、星星斗篷类）越过 ai1 记的高度后才撞地形。</summary>
    [AiStyle(5)]
    internal sealed class Ai005FallingStar : ProjAi
    {
        private static bool Cloak(int t) => t >= 723 && t <= 726;

        internal override void AI(Proj p)
        {
            int t = p.Type;
            if (Cloak(t))
            {
                if (p.Center.y > p.Ai[1]) p.TileCollide = true;
            }
            else if (t == 9 || t == 1037)
                p.TileCollide = p.Position.y + p.Height >= p.Ai[1];
            else
            {
                if (p.Ai[1] == 0f && !p.Host.SolidCollision(p.Position, p.Width, p.Height)) p.Ai[1] = 1f;
                if (p.Ai[1] != 0f) p.TileCollide = true;
            }
            if (t != 1037 && p.SoundDelay == 0)
            {
                p.SoundDelay = 20 + Random.Range(0, 40);
                ProjSound.Item(p, 9, p.Position);
            }
            float spin = (Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y)) * 0.01f * p.Direction;
            if (t == 1037)
            {
                p.Alpha = Mathf.Max(0, p.Alpha - 10);
                p.LocalAi[0] += spin;
            }
            else if (t == 9 || Cloak(t))
            {
                p.Alpha -= 15;
                int min = p.Center.y >= p.Ai[1] ? 0 : Cloak(t) ? 100 : 150;
                if (p.Alpha < min) p.Alpha = min;
                p.LocalAi[0] += spin;
            }
            else
            {
                if (p.LocalAi[0] == 0f) p.LocalAi[0] = 1f;
                p.Alpha += (int)(25f * p.LocalAi[0]);
                if (p.Alpha > 200) { p.Alpha = 200; p.LocalAi[0] = -1f; }
                if (p.Alpha < 0) { p.Alpha = 0; p.LocalAi[0] = 1f; }
            }
            if (t == 1037) p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) - Mathf.PI / 2f;
            else p.Rotation += spin;

            if (t == 12 || t == 955)
            {
                p.Light = 0.9f;
                if (Random.Range(0, 20) == 0) MagicFx.Dust(p, p.Position, p.Width, p.Height, 58, p.Velocity.x * 0.5f, p.Velocity.y * 0.5f, 150, default, 1.2f);
            }
            else if (Cloak(t))
            {
                if (t == 725 || t == 726)
                {
                    if (Random.Range(0, 3) == 0)
                    {
                        var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 86, 0f, 0f, 127);
                        d.Velocity *= 0.5f;
                        d.NoGravity = true;
                    }
                }
                if (t == 723)
                    for (float k = 0f; k < 3f; k += 1f)
                    {
                        Vector2 at = p.Center + Geom.Rotate(new Vector2(0f, 12f * p.Scale), p.Position.y / 200f + k * Mathf.PI * 2f + p.Rotation) - p.Velocity * 0.5f;
                        var d = MagicFx.Fx(p).NewDustPerfect(at, 267, p.Velocity * 0.2f * k, 0, Color.blue);
                        d.NoLight = true;
                        d.NoGravity = true;
                        d = MagicFx.Fx(p).NewDustPerfect(at, 267, p.Velocity * 0.2f * k, 0, Color.white, 0.4f);
                        d.NoLight = true;
                        d.NoGravity = true;
                    }
            }
            else if (t == 9)
            {
                if (Random.Range(0, 4) == 0)
                {
                    var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 86, 0f, 0f, 127);
                    d.Velocity *= 0.7f;
                    d.NoGravity = true;
                    d.Velocity += p.Velocity * 0.3f;
                    if (Random.Range(0, 2) == 0) d.Position -= p.Velocity * 4f;
                }
            }
            else if (p.Ai[1] == 1f)
            {
                p.Light = 0.9f;
                if (Random.Range(0, 10) == 0) MagicFx.Dust(p, p.Position, p.Width, p.Height, 58, p.Velocity.x * 0.5f, p.Velocity.y * 0.5f, 150, default, 1.2f);
            }
        }

        internal override void OnKill(Proj p)
        {
            int t = p.Type;
            if (t == 12 || t == 955)
            {
                for (int i = 0; i < 7; i++) MagicFx.Dust(p, p.Position, p.Width, p.Height, 58, p.Velocity.x * 0.1f, p.Velocity.y * 0.1f, 150, default, 0.8f);
                Color blue = new Color(100f / 255f, 149f / 255f, 237f / 255f);
                for (float k = 0f; k < 1f; k += 0.125f)
                    MagicFx.Fx(p).NewDustPerfect(p.Center, 278, Geom.Rotate(Vector2.up, k * Mathf.PI * 2f + Random.value * 0.5f) * (4f + Random.value * 4f), 150, blue).NoGravity = true;
                for (float k = 0f; k < 1f; k += 0.25f)
                    MagicFx.Fx(p).NewDustPerfect(p.Center, 278, Geom.Rotate(Vector2.up, k * Mathf.PI * 2f + Random.value * 0.5f) * (2f + Random.value * 3f), 150, new Color(1f, 0.84f, 0f)).NoGravity = true;
                return;
            }
            if (Cloak(t))
            {
                for (int i = 0; i < 10; i++)
                {
                    if (t == 723)
                    {
                        var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 88, p.Velocity.x * 0.1f, p.Velocity.y * 0.1f, 150, default, 1.2f);
                        d.NoGravity = true;
                        d.Velocity.x *= 2f;
                    }
                    else MagicFx.Dust(p, p.Position, p.Width, p.Height, 58, p.Velocity.x * 0.1f, p.Velocity.y * 0.1f, 150, default, 1.2f);
                }
                return;
            }
            for (int i = 0; i < 10; i++) MagicFx.Dust(p, p.Position, p.Width, p.Height, 58, p.Velocity.x * 0.1f, p.Velocity.y * 0.1f, 150, default, 1.2f);
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p), p.Type == 9 || p.Type == 12);
    }
}
