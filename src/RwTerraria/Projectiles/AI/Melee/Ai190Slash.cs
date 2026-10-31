using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>1.4 宽刀挥砍：跟随玩家中心，ai0 为挥动方向（±1，|ai0| &lt; 0.2 为向前刺出的变体），ai1 为持续帧数，ai2 为物品缩放。</summary>
    [AiStyle(190)]
    internal sealed class Ai190Slash : ProjAi
    {
        internal override bool AutoDirection => false;

        internal override void AI(Proj p)
        {
            p.LocalAi[0] += 1f;
            ItemUser owner = p.Host.Owner;
            float t = p.LocalAi[0] / p.Ai[1];
            float dir = p.Ai[0];
            p.Rotation = Mathf.PI * dir * t + Geom.Angle(p.Velocity) + dir * Mathf.PI;
            float grow = 0.2f;
            switch (p.Type)
            {
                case 982: grow = 0.6f; break;
            }
            p.Center = owner.Center - p.Velocity;
            p.Scale = 1f + t * grow;
            var fx = TileFeedback.For(p.Room);
            if (p.Type == 972)
            {
                if (Mathf.Abs(dir) < 0.2f)
                {
                    p.Rotation += Mathf.PI * 4f * dir * 10f * t;
                    float k = Geom.Remap(p.LocalAi[0], 10f, p.Ai[1] - 5f, 0f, 1f);
                    p.Position += Proj.SafeNormalize(p.Velocity, Vector2.zero) * (45f * k);
                    p.Scale += k * 0.4f;
                }
                if (Random.Range(0, 2) == 0)
                {
                    float a = p.Rotation + Geom.RandDir() * Mathf.PI / 2f * 0.7f;
                    Vector2 at = p.Center + Geom.Dir(a) * 84f * p.Scale;
                    if (Random.Range(0, 5) == 0)
                    {
                        TerraDust d = fx.NewDustPerfect(at, 14, null, 150, default, 1.4f);
                        d.NoLight = d.NoLightEmittance = true;
                    }
                    if (Random.Range(0, 2) == 0)
                        fx.NewDustPerfect(at, 27, new Vector2(owner.Velocity.x * 0.2f + owner.Direction * 3, owner.Velocity.y * 0.2f), 100, default, 1.4f).NoGravity = true;
                }
            }
            if (p.Type == 982)
            {
                float a = p.Rotation + Geom.RandDir() * Mathf.PI / 2f * 0.7f;
                Vector2 tip = p.Center + Geom.Dir(a) * 84f * p.Scale;
                Vector2 side = Geom.Dir(a + dir * Mathf.PI / 2f);
                Color tint = Color.Lerp(new Color32(255, 215, 0, 255), Color.white, Random.value * 0.3f);
                if (Random.value * 2f < 1f)
                {
                    TerraDust d = fx.NewDustPerfect(p.Center + Geom.Dir(a) * (Random.value * 80f * p.Scale + 20f * p.Scale), 278, side, 100, tint, 0.4f);
                    d.FadeIn = 0.4f + Random.value * 0.15f;
                    d.NoGravity = true;
                }
                if (Random.value * 1.5f < 1f) fx.NewDustPerfect(tip, 43, side, 100, Color.white, 1.2f);
            }
            p.Scale *= p.Ai[2];
            if (p.LocalAi[0] >= p.Ai[1]) p.Kill();
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            Rect r = p.Host.CreatureRect(c);
            float len = 94f * p.Scale, ahead = Mathf.PI * 2f / 25f * p.Ai[0], rot = p.Rotation + ahead;
            const float half = Mathf.PI / 4f;
            if (Geom.ConeAccurate(r, p.Center, len, rot, half)) return true;
            float lag = Geom.Remap(p.LocalAi[0], p.Ai[1] * 0.3f, p.Ai[1] * 0.5f, 1f, 0f);
            return lag > 0f && Geom.ConeAccurate(r, p.Center, len, rot - Mathf.PI / 4f * p.Ai[0] * lag, half);
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, 0, 4, out Vector2 size);
            string hl = ProjDraw.FrameElement(p.Def.Texture, 3, 4, out _);
            float s = p.Scale * 1.1f, t = p.LocalAi[0] / p.Ai[1];
            float k = Geom.Remap(t, 0f, 0.6f, 0f, 1f) * Geom.Remap(t, 0.6f, 1f, 1f, 0f);
            Vector2 sc = new Vector2(s, p.Ai[0] >= 0f ? s : -s);
            Colors(p.Type, k, out Color back, out Color main, out Color edge);
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation + p.Ai[0] * Mathf.PI / 4f * -1f * (1f - t), sc * 0.975f, false, back, true);
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation, sc * 0.8f, false, edge, true);
            g.Sprite(el, p.Center, size, size * 0.5f, p.Rotation, sc * 0.975f, false, main, true);
            g.Sprite(hl, p.Center, size, size * 0.5f, p.Rotation + p.Ai[0] * 0.01f, sc, false, new Color(1f, 1f, 1f, 0.4f * k), true);
        }

        private static void Colors(int type, float k, out Color back, out Color main, out Color edge)
        {
            Color b, m, e;
            switch (type)
            {
                case 982: b = new Color32(180, 160, 60, 255); m = new Color32(255, 240, 150, 255); e = new Color32(255, 255, 80, 255); break;
                default: b = new Color32(40, 20, 60, 255); m = new Color32(80, 40, 180, 255); e = new Color32(80, 30, 160, 255); break;
            }
            back = new Color(b.r, b.g, b.b, k);
            main = new Color(m.r, m.g, m.b, k * 0.7f);
            edge = new Color(e.r, e.g, e.b, k * 0.3f);
        }
    }
}
