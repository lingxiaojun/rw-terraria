using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>泰拉坐标（y 向下）的几何工具。</summary>
    internal static class Geom
    {
        internal static Vector2 Dir(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        internal static float Angle(Vector2 v) => Mathf.Atan2(v.y, v.x);

        internal static Vector2 Perp(Vector2 v) => new Vector2(-v.normalized.y, v.normalized.x);

        internal static Vector2 Rotate(Vector2 v, float angle)
        {
            float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        internal static float LerpValue(float from, float to, float t, bool clamped = true)
        {
            if (clamped)
            {
                if (from < to)
                {
                    if (t < from) return 0f;
                    if (t > to) return 1f;
                }
                else
                {
                    if (t < to) return 1f;
                    if (t > from) return 0f;
                }
            }
            return (t - from) / (to - from);
        }

        internal static Vector2 ClosestPointInRect(Rect r, Vector2 p) => new Vector2(Mathf.Clamp(p.x, r.xMin, r.xMax), Mathf.Clamp(p.y, r.yMin, r.yMax));

        // 线段不穿过矩形时，最近点对必落在线段端点或矩形角上
        internal static bool LineHits(Rect r, Vector2 a, Vector2 b, float width)
        {
            if (Crosses(r, a, b)) return true;
            float half = width * 0.5f;
            float d = Mathf.Min(Mathf.Min((ClosestPointInRect(r, a) - a).sqrMagnitude, (ClosestPointInRect(r, b) - b).sqrMagnitude),
                Mathf.Min(Mathf.Min(SegmentDist2(a, b, r.min), SegmentDist2(a, b, r.max)),
                    Mathf.Min(SegmentDist2(a, b, new Vector2(r.xMin, r.yMax)), SegmentDist2(a, b, new Vector2(r.xMax, r.yMin)))));
            return d <= half * half;
        }

        private static bool Crosses(Rect r, Vector2 a, Vector2 b)
        {
            float t0 = 0f, t1 = 1f;
            for (int i = 0; i < 2; i++)
            {
                float d = b[i] - a[i], lo = r.min[i], hi = r.max[i];
                if (Mathf.Abs(d) < 1e-6f)
                {
                    if (a[i] < lo || a[i] > hi) return false;
                    continue;
                }
                float u = (lo - a[i]) / d, v = (hi - a[i]) / d;
                t0 = Mathf.Max(t0, Mathf.Min(u, v));
                t1 = Mathf.Min(t1, Mathf.Max(u, v));
                if (t0 > t1) return false;
            }
            return true;
        }

        private static float SegmentDist2(Vector2 a, Vector2 b, Vector2 p)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            return ((len2 < 1e-6f ? a : a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2)) - p).sqrMagnitude;
        }

        internal static Rect Centered(Vector2 c, Vector2 size) => new Rect(c - size * 0.5f, size);

        internal static Rect Inflate(Rect r, float x, float y) => new Rect(r.x - x, r.y - y, r.width + 2f * x, r.height + 2f * y);
    }
}
