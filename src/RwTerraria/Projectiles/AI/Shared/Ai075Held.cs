using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal static class HeldMath
    {
        internal static float ToRotation(Vector2 v) => Mathf.Atan2(v.y, v.x);

        internal static bool LineHits(Proj p, Creature c, Vector2 a, Vector2 b, float width)
        {
            Vector2 ab = b - a;
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 t = p.Host.ToTerra(ch.pos);
                float u = Mathf.Clamp01(Vector2.Dot(t - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                float r = Creatures.MonsterBody.HitRadius(ch) / TerraScale.Px + width * 0.5f;
                if ((a + ab * u - t).sqrMagnitude <= r * r) return true;
            }
            return false;
        }

        internal static float LaserScan(Proj p, Vector2 from, Vector2 dir, float max)
        {
            const float step = 8f;
            for (float d = 0f; d < max; d += step)
                if (p.SolidAt(from + dir * d)) return d;
            return max;
        }
    }
}
