using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>弧形斩击：ai0 为总转角（976 每帧转 ai0，其余分 10 帧转完），977 每帧减速 4%。</summary>
    [AiStyle(152)]
    internal sealed class Ai152StarSlash : ProjAi
    {
        internal override void OnSpawn(Proj p)
        {
            if (p.Type == 976 || p.Type == 977 || p.Type == 729) p.Scale = 1f + Random.Range(0, 30) * 0.01f;
        }

        internal override void AI(Proj p)
        {
            float extra = Mathf.PI / 2f;
            if (p.Type != 976)
            {
                p.Alpha = Mathf.Max(100, p.Alpha - 10);
            }
            if (p.SoundDelay == 0)
            {
                if (p.Type == 977)
                {
                    p.SoundDelay = -1;
                    ProjSound.Item(p, 1, p.Position);
                }
                else if (p.Type == 976) p.SoundDelay = -1;
                else
                {
                    p.SoundDelay = 20 + Random.Range(0, 40);
                    ProjSound.Item(p, 9, p.Position);
                }
            }
            if (p.Ai[0] != 0f)
            {
                if (p.Type == 976) p.Velocity = Geom.Rotate(p.Velocity, p.Ai[0]);
                else p.Velocity = Geom.Rotate(p.Velocity, p.Ai[0] / (10 * p.MaxUpdates));
            }
            var fx = TileFeedback.For(p.Room);
            if (p.Type == 977)
            {
                p.Velocity *= 0.96f;
                if (Random.Range(0, 8) == 0)
                {
                    TerraDust d = fx.NewDustDirect(p.Center, 0, 0, 172, p.Velocity.x * 0.1f, p.Velocity.y * 0.1f, 100, default, 0.9f);
                    d.NoGravity = true;
                    d.Position = p.Center;
                    d.Velocity = Geom.RandomCircular(1f, 1f) + p.Velocity * 0.5f;
                }
            }
            if (p.Type == 976)
            {
                if (++p.FrameCounter >= 2)
                {
                    p.FrameCounter = 0;
                    if (++p.Frame >= 7) p.Frame = 0;
                }
                float age = 60 - p.TimeLeft;
                float k = Geom.Remap(age, p.Ai[1], p.Ai[1] + 20f, 0f, 1f) * Geom.Remap(age, p.Ai[1], p.Ai[1] + 60f, 1f, 0f);
                p.Velocity = Proj.SafeNormalize(p.Velocity, Vector2.up) * (4f + 12f * (1f - k));
                float opacity = Geom.Remap(age, 0f, 10f, 0f, 1f) * Geom.Remap(age, 30f, 60f, 1f, 0f);
                p.Alpha = (int)(255f * (1f - opacity));
                extra = 0f;
                if (Random.Range(0, 3) == 0)
                {
                    TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 40, 0f, 0f, 0, default, 1.2f);
                    d.NoGravity = true;
                    d.Velocity = p.Velocity * 0.5f;
                }
                if (p.LocalAi[1] == 0f)
                {
                    p.LocalAi[1] = 1f;
                    for (int i = 0; i < 10; i++)
                        fx.NewDustDirect(p.Position, p.Width, p.Height, 40, 0f, 0f, 0, default, 0.7f).Velocity =
                            Geom.Rotate(Proj.SafeNormalize(p.Velocity, Vector2.up), Random.value * Mathf.PI * 2f * 0.25f) * (Random.value * 3f);
                }
            }
            p.Rotation = Geom.Angle(p.Velocity) + extra;
            p.TileCollide = false;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            bool grass = p.Type == 976;
            string el = grass ? Core.Textures.Element(p.Def.Texture, new RectInt(0, 20 * p.Frame, 32, 18)) : ProjDraw.FrameElement(p.Def.Texture, 0, 1, out _);
            Vector2 size = grass ? new Vector2(32f, 18f) : Core.Textures.Size(p.Def.Texture);
            float opacity = (255 - p.Alpha) / 255f;
            const int trail = 18;
            int n = Mathf.Min(trail, p.OldPos.Length - 1);
            for (int i = n; i >= 0; i -= grass ? 3 : 2)
            {
                if (i > 0 && p.OldPos[i] == Vector2.zero) continue;
                Vector2 at = (i == 0 ? p.Position : p.OldPos[i]) + new Vector2(p.Width, p.Height) * 0.5f;
                float t = (float)i / trail;
                Color c = grass ? new Color(1f, 1f, 1f, opacity * (1f - t)) : new Color(0.5f, 0.75f, 1f, opacity * (1f - t) * 0.7f);
                if (i == 0) c = new Color(1f, 1f, 1f, opacity);
                float rot = i == 0 ? p.Rotation : p.OldRot[i];
                g.Sprite(el, at, size, size * 0.5f, rot, Mathf.Lerp(p.Scale, 1.3f, t), false, c, !grass);
            }
        }
    }
}
