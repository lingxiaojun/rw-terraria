using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>后期法术、近战弹幕共用：按 alpha 读写不透明度。</summary>
    internal static class LateFx
    {
        internal static float Opacity(Proj p) => 1f - Mathf.Clamp(p.Alpha, 0, 255) / 255f;

        internal static void SetOpacity(Proj p, float o) => p.Alpha = (int)(255f * (1f - Mathf.Clamp01(o)));
    }
}
