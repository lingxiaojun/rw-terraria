using RwTerraria.Audio;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>火山爆炸：5 帧动画，每 2 帧换帧，第一帧喷一圈火与烟。</summary>
    [AiStyle(189)]
    internal sealed class Ai189Volcano : ProjAi
    {
        private static readonly int[] Embers = { 6, 259, 158 };

        internal override void AI(Proj p)
        {
            if (p.SoundDelay == 0)
            {
                p.SoundDelay = -1;
                ProjSound.Play(p, TerraSoundID.DD2_ExplosiveTrapExplode, p.Center);
            }
            p.Alpha = (int)(255f * (1f - Geom.Remap(p.Ai[0], 0f, 2f, 0f, 1f) * Geom.Remap(p.Ai[0], 6f, 10f, 1f, 0f)));
            const float r = 8f;
            p.Scale = 1f + p.Ai[0] / 15f;
            if (++p.FrameCounter >= 2)
            {
                p.FrameCounter = 0;
                if (++p.Frame >= 5)
                {
                    p.Kill();
                    return;
                }
            }
            p.Ai[0] += 1f;
            var fx = TileFeedback.For(p.Room);
            Vector2 c = p.Center;
            if (p.Ai[0] == 1f)
            {
                for (int i = 0; i < 20; i++)
                    fx.NewDustPerfect(c + Geom.RandomCircular(r, r), Embers[Random.Range(0, 3)], Geom.Rotate(p.Velocity, Geom.RandDir() * Mathf.PI / 4f * 0.6f) * (2f + 5f * Random.value), 200, default, 1f + Random.value);
                int n = Random.Range(3, 7);
                for (int i = 0; i < n * 5; i++)
                {
                    TerraDust d = fx.NewDustPerfect(c + Geom.RandomCircular(r, r), 31, Geom.Rotate(p.Velocity, Geom.RandDir() * Mathf.PI / 4f * 0.6f) * (2f + 5f * Random.value), 50, default, 1f + Random.value);
                    d.NoGravity = true;
                    d.Velocity *= 3f;
                }
            }
            for (int i = 0; i < 2; i++)
            {
                if (Random.Range(0, 3) >= 2) continue;
                TerraDust d = fx.NewDustPerfect(c + Geom.RandomCircular(r, r), 6, Geom.Rotate(p.Velocity, Geom.RandDir() * Mathf.PI / 4f) * (1.5f + 2f * Random.value), 90, default, 2.5f);
                d.NoGravity = true;
                d.FadeIn = 1f;
                if (Random.Range(0, 6) < 3)
                {
                    d.NoGravity = false;
                    d.NoLight = true;
                    d.FadeIn = 0.4f;
                    d.Scale *= 0.3f;
                }
                else d.Velocity = Proj.SafeNormalize(c - d.Position, Vector2.zero) * d.Velocity.magnitude * 0.25f;
            }
            for (int i = 0; i < 2; i++)
            {
                if (Random.value < 0.5f) continue;
                TerraDust d = fx.NewDustPerfect(c + Geom.RandomCircular(r, r), Embers[Random.Range(0, 3)], Geom.Rotate(p.Velocity, Geom.RandDir() * Mathf.PI / 4f * 0.5f) * (1f + 2f * Random.value), 200, default, 1f + Random.value);
                d.Velocity = new Vector2(d.Velocity.x * 0.6f, d.Velocity.y * 1.5f);
            }
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p), true);
    }
}
