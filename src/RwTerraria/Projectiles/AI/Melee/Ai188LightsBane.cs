using RwTerraria.Audio;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>魔光剑的斩痕：ai0 为缩放（暴击时 2），12 帧动画每 3 帧换帧，判定为沿朝向的 92×scale 线段。</summary>
    [AiStyle(188)]
    internal sealed class Ai188LightsBane : ProjAi
    {
        internal override void AI(Proj p)
        {
            if (p.SoundDelay == 0)
            {
                p.SoundDelay = -1;
                ProjSound.Play(p, TerraSoundID.ItemN(60), p.Center, 0f, 0.15f * p.Ai[0]);
            }
            p.Scale = p.Ai[0];
            p.LocalAi[0] += 1f;
            if (++p.FrameCounter >= 3)
            {
                p.FrameCounter = 0;
                if (++p.Frame >= 12)
                {
                    p.Kill();
                    return;
                }
            }
            p.Rotation = Geom.Angle(p.Velocity);
            float half = 46f * p.Scale;
            Vector2 dir = Geom.Dir(p.Rotation);
            float k = p.LocalAi[0] / 36f * 4f;
            if (k < 0f || k > 1f) return;
            Vector2 at = Vector2.Lerp(p.Center - dir * half, p.Center + dir * half, p.LocalAi[0] / 36f);
            TerraDust d = TileFeedback.For(p.Room).NewDustPerfect(at, 278, Geom.Rotate(dir, Mathf.PI * 2f * Geom.RandDir() * 0.02f) * 8f * Random.value, 0, new Color32(60, 0, 150, 255), 0.7f * k);
            d.NoGravity = true;
            d.NoLight = d.NoLightEmittance = true;
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            Rect r = p.Host.CreatureRect(c);
            float half = 46f * p.Scale;
            if (!Geom.Inflate(p.Box, half, half).Overlaps(r)) return false;
            Vector2 dir = Geom.Dir(p.Rotation);
            return Geom.LineHits(r, p.Center - dir * half, p.Center + dir * half, 8f * p.Scale);
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, p.Frame, 13, out Vector2 size);
            string glow = ProjDraw.FrameElement(p.Def.Texture, 12, 13, out _);
            Vector2 s = new Vector2(0.7f, 0.7f) * p.Scale;
            float k = Geom.Remap(p.Frame, 0f, 3f, 0f, 1f) * Geom.Remap(p.Frame, 4f, 12f, 1f, 0f);
            g.Sprite(glow, p.Center, size, size * 0.5f, p.Rotation, Vector2.Scale(new Vector2(1f, 6f), s), false, new Color(1f, 0.5f, 1f, 0.3f * k), true);
            g.Sprite(glow, p.Center, size, size * 0.5f, p.Rotation, s * 2f, false, new Color(1f, 0.5f, 1f, 0.3f * k), true);
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation, s, false, new Color(0.25f, 0f, 0.35f, 1f), true);
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation, s, false, new Color(1f, 0f, 1f, 0.8f), true);
        }
    }
}
