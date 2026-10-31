using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>刀气：ai0 为挥动方向，ai1 为淡入帧数，ai2 为物品缩放。</summary>
    [AiStyle(191)]
    internal sealed class Ai191Wave : ProjAi
    {
        internal override bool AutoDirection => false;

        private static void Timing(Proj p, out float fadeStart, out float end, out float reach)
        {
            fadeStart = p.Ai[1] + 50f;
            end = fadeStart + 15f;
            reach = 77f;
        }

        private static float Opacity(Proj p) => (255 - p.Alpha) / 255f;

        internal override void AI(Proj p)
        {
            Timing(p, out float fadeStart, out float end, out float reach);
            if (p.LocalAi[0] == 0f && p.Type == 973) ProjSound.Item(p, 8, p.Position);
            p.LocalAi[0] += 1f;
            if (p.Type == 973 && p.Damage == 0 && p.LocalAi[0] < Mathf.Lerp(fadeStart, end, 0.5f)) p.LocalAi[0] += 6f;
            LateFx.SetOpacity(p, Geom.Remap(p.LocalAi[0], 0f, p.Ai[1], 0f, 1f) * Geom.Remap(p.LocalAi[0], fadeStart, end, 1f, 0f));
            if (p.LocalAi[0] >= end)
            {
                p.LocalAi[1] = 1f;
                p.Kill();
                return;
            }
            ItemUser owner = p.Host.Owner;
            p.Direction = p.SpriteDirection = (int)p.Ai[0];
            var fx = TileFeedback.For(p.Room);
            if (p.Type == 973)
            {
                if (p.Damage != 0 && p.LocalAi[0] >= reach + 3) p.Damage = 0;
                if (p.Damage != 0 && !ClearAhead(p, Geom.Angle(p.Velocity), 80f)) p.Damage = 0;
                p.LocalAi[1] += 1f;
                float push = Geom.Remap(p.LocalAi[1], p.Ai[1] * 0.4f, end, 0f, 1f);
                p.Center = owner.Center - p.Velocity + p.Velocity * push * push * reach;
                p.Rotation += p.Ai[0] * Mathf.PI * 2f * (4f + Opacity(p) * 4f) / 90f;
                p.Scale = Geom.Remap(p.LocalAi[0], p.Ai[1] + 2f, end, 1.12f, 1f) * p.Ai[2];
                Vector2 at = p.Center + Geom.Dir(p.Rotation + Geom.RandDir() * Mathf.PI / 2f * 0.7f) * 84f * p.Scale;
                if (Random.Range(0, 5) == 0)
                {
                    TerraDust d = fx.NewDustPerfect(at, 14, null, 150, default, 1.4f);
                    d.NoLight = d.NoLightEmittance = true;
                }
                for (int i = 0; i < 3f * Opacity(p); i++)
                {
                    Vector2 n = Proj.SafeNormalize(p.Velocity, Vector2.right);
                    fx.NewDustPerfect(at, Random.value < Opacity(p) ? 75 : 27, p.Velocity * 0.2f + n * 3f, 100, default, 1.4f).NoGravity = true;
                }
            }
        }

        private static bool ClearAhead(Proj p, float rot, float len)
        {
            if (p.SolidAt(p.Center)) return false;
            for (float k = -1f; k <= 1f; k += 0.5f)
            {
                Vector2 d = Geom.Dir(rot + k * Mathf.PI / 4f * 0.25f);
                if (p.Host.CanHitLine(p.Center + d * len * 0.5f * p.Scale, p.Center + d * len * p.Scale)) return true;
            }
            return false;
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            Rect r = p.Host.CreatureRect(c);
            Vector2 cc = r.center;
            if (p.Type == 973) return (Geom.ClosestPointInRect(r, p.Center) - p.Center).magnitude < 100f * p.Scale && p.Host.CanHitLine(p.Center, cc);
            return null;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, 0, 4, out Vector2 size);
            string hl = ProjDraw.FrameElement(p.Def.Texture, 3, 4, out _);
            float o = Opacity(p), s = p.Scale * 1.1f;
            Vector2 sc = new Vector2(s, p.Ai[0] >= 0f ? s : -s);
            Color back = Color.Lerp(new Color32(40, 20, 60, 255), new Color32(80, 160, 50, 255), o * o);
            Color main = Color.Lerp(new Color32(80, 40, 180, 255), new Color32(155, 255, 100, 255), o * o);
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation - p.Ai[0] * Mathf.PI / 4f, sc * 0.975f, false, new Color(back.r, back.g, back.b, o * 0.85f), true);
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation, sc * 0.975f, false, new Color(main.r, main.g, main.b, o * 0.6f), true);
            g.Sprite(hl, p.Center, size, size * 0.5f, p.Rotation, sc, false, new Color(1f, 1f, 1f, o * 0.4f), true);
        }
    }
}
