using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(5)]
    internal sealed class Ai005FallingStar : ProjAi
    {
        internal override bool Independent => true;

        internal override void AI(Proj p)
        {
            if (p.Ai[1] == 0f && !p.Host.SolidCollision(p.Position, p.Width, p.Height)) p.Ai[1] = 1f;
            if (p.Ai[1] != 0f) p.TileCollide = true;
            if (p.SoundDelay == 0)
            {
                p.SoundDelay = 20 + Random.Range(0, 40);
                ProjSound.Item(p, 9, p.Position);
            }
            if (p.LocalAi[0] == 0f) p.LocalAi[0] = 1f;
            p.Alpha += (int)(25f * p.LocalAi[0]);
            if (p.Alpha > 200) { p.Alpha = 200; p.LocalAi[0] = -1f; }
            if (p.Alpha < 0) { p.Alpha = 0; p.LocalAi[0] = 1f; }
            p.Rotation += (Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y)) * 0.01f * p.Direction;
            p.Light = 0.9f;
            if (Random.Range(0, 20) == 0) MagicFx.Dust(p, p.Position, p.Width, p.Height, 58, p.Velocity.x * 0.5f, p.Velocity.y * 0.5f, 150, default, 1.2f);
        }

        internal override void OnKill(Proj p)
        {
            for (int i = 0; i < 7; i++) MagicFx.Dust(p, p.Position, p.Width, p.Height, 58, p.Velocity.x * 0.1f, p.Velocity.y * 0.1f, 150, default, 0.8f);
            Color blue = new Color(100f / 255f, 149f / 255f, 237f / 255f);
            for (float k = 0f; k < 1f; k += 0.125f)
                MagicFx.Fx(p).NewDustPerfect(p.Center, 278, Geom.Rotate(Vector2.up, k * Mathf.PI * 2f + Random.value * 0.5f) * (4f + Random.value * 4f), 150, blue).NoGravity = true;
            for (float k = 0f; k < 1f; k += 0.25f)
                MagicFx.Fx(p).NewDustPerfect(p.Center, 278, Geom.Rotate(Vector2.up, k * Mathf.PI * 2f + Random.value * 0.5f) * (2f + Random.value * 3f), 150, new Color(1f, 0.84f, 0f)).NoGravity = true;
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p), p.Type == 12);
    }
}
