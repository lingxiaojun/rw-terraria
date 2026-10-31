using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>空间（y 向下）的几何工具。</summary>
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

        internal static float Remap(float v, float fromMin, float fromMax, float toMin, float toMax, bool clamped = true) =>
            Mathf.LerpUnclamped(toMin, toMax, LerpValue(fromMin, fromMax, v, clamped));

        internal static Vector2 ClosestPointInRect(Rect r, Vector2 p) => new Vector2(Mathf.Clamp(p.x, r.xMin, r.xMax), Mathf.Clamp(p.y, r.yMin, r.yMax));

        internal static Vector2 RandomInRect(Rect r) => new Vector2(r.xMin + Random.value * r.width, r.yMin + Random.value * r.height);

        internal static Vector2 RandomCircular(float rx, float ry)
        {
            float a = Random.value * Mathf.PI * 2f, r = Mathf.Sqrt(Random.value);
            return new Vector2(Mathf.Cos(a) * rx * r, Mathf.Sin(a) * ry * r);
        }

        internal static float RandDir() => Random.value * 2f - 1f;

        internal static bool FitsInCone(Vector2 p, Vector2 center, float length, float rotation, float maxAngle)
        {
            Vector2 d = p - center;
            float a = Angle(Rotate(d, -rotation));
            return a >= -maxAngle && a <= maxAngle && d.magnitude < length;
        }

        internal static bool ConeAccurate(Rect r, Vector2 center, float length, float rotation, float maxAngle) =>
            FitsInCone(ClosestPointInRect(r, center + Dir(rotation) * length), center, length, rotation, maxAngle)
            || FitsInCone(new Vector2(r.xMin, r.yMin), center, length, rotation, maxAngle)
            || FitsInCone(new Vector2(r.xMax, r.yMin), center, length, rotation, maxAngle)
            || FitsInCone(new Vector2(r.xMin, r.yMax), center, length, rotation, maxAngle)
            || FitsInCone(new Vector2(r.xMax, r.yMax), center, length, rotation, maxAngle);

        internal static bool LineHits(Rect r, Vector2 a, Vector2 b, float width)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            float half = width * 0.5f;
            Vector2 c = r.center;
            float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(c - a, ab) / len2);
            for (int i = 0; i < 4; i++)
            {
                Vector2 p = a + ab * t;
                Vector2 q = ClosestPointInRect(r, p);
                t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(q - a, ab) / len2);
            }
            Vector2 near = a + ab * t;
            return (ClosestPointInRect(r, near) - near).sqrMagnitude <= half * half;
        }

        internal static float LineRectDistance(Rect r, Vector2 a, Vector2 b)
        {
            if (r.Contains(a) || r.Contains(b)) return 0f;
            float m = float.MaxValue;
            foreach (Vector2 corner in new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax) })
            {
                Vector2 ab = b - a;
                float t = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(corner - a, ab) / ab.sqrMagnitude);
                m = Mathf.Min(m, Vector2.Distance(corner, a + ab * t));
            }
            return m;
        }

        internal static Rect Centered(Vector2 c, Vector2 size) => new Rect(c - size * 0.5f, size);

        internal static Rect Inflate(Rect r, float x, float y) => new Rect(r.x - x, r.y - y, r.width + 2f * x, r.height + 2f * y);
    }
}
