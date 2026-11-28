using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal static class HeldMath
    {
        internal static float LaserScan(Proj p, Vector2 from, Vector2 dir, float max)
        {
            const float step = 8f;
            for (float d = 0f; d < max; d += step)
                if (p.SolidAt(from + dir * d)) return d;
            return max;
        }
    }
}
