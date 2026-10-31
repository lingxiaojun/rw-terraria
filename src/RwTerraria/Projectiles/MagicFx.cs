using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>法术类弹幕共用：HSL 取色、粉尘。</summary>
    internal static class MagicFx
    {
        internal static TileFeedback Fx(Proj p) => TileFeedback.For(p.Room);

        internal static TerraDust Dust(Proj p, Vector2 pos, int w, int h, int type, float sx = 0f, float sy = 0f, int alpha = 0, Color color = default, float scale = 1f) =>
            Fx(p).NewDustDirect(pos, w, h, type, sx, sy, alpha, color, scale);

        internal static Color Hsl(float h, float s, float l)
        {
            h = Mathf.Repeat(h, 1f);
            if (s == 0f) return new Color(l, l, l);
            float q = l < 0.5f ? l * (1f + s) : l + s - l * s, pp = 2f * l - q;
            return new Color(Hue(pp, q, h + 1f / 3f), Hue(pp, q, h), Hue(pp, q, h - 1f / 3f));
        }

        private static float Hue(float p, float q, float t)
        {
            if (t < 0f) t += 1f;
            if (t > 1f) t -= 1f;
            if (t < 1f / 6f) return p + (q - p) * 6f * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
            return p;
        }

        internal static float Lerp01(float from, float to, float t) => Mathf.Clamp01((t - from) / (to - from));

        internal static Vector2 Circular(float rx, float ry)
        {
            float a = Random.value * Mathf.PI * 2f, r = Mathf.Sqrt(Random.value);
            return new Vector2(Mathf.Cos(a) * rx * r, Mathf.Sin(a) * ry * r);
        }
    }
}
