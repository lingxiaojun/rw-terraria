using RwTerraria.WorldSys;

namespace RwTerraria.Projectiles
{
    /// <summary>弹幕自身发光：light > 0 时按类型给 RGB 系数，每次更新在中心加一个光点。</summary>
    internal static class ProjLight
    {
        internal static void Emit(Proj p)
        {
            if (!(p.Light > 0f)) return;
            float l = p.Light, r = l, g = l, b = l;
            switch (p.Type)
            {
                case 876: r *= 0.1f; g *= 0.7f; break;
                case 2: g *= 0.75f; b *= 0.55f; break;
                case 4: g *= 0.1f; r *= 0.5f; break;
                case 9: g *= 0.1f; b *= 0.6f; break;
                case 93: b *= 0.01f; break;
                case 12: case 955: r *= 0.9f; g *= 0.8f; b *= 0.1f; break;
                case 14: case 242: g *= 0.7f; b *= 0.1f; break;
                case 981: g *= 0.7f; b *= 0.7f; break;
                case 15: g *= 0.4f; b *= 0.1f; r = 1f; break;
                case 16: r *= 0.1f; g *= 0.4f; b = 1f; break;
                case 19: g *= 0.5f; b *= 0.1f; break;
                case 20: r *= 0.1f; b *= 0.3f; break;
                case 22: r = 0f; g = 0f; break;
                case 34: g *= 0.1f; b *= 0.1f; break;
                case 36: r = 0.8f; g *= 0.2f; b *= 0.6f; break;
                case 41: g *= 0.8f; b *= 0.6f; break;
                case 45: b = 1f; r *= 0.6f; g *= 0.1f; break;
                case 50: r *= 0.7f; b *= 0.8f; break;
                case 53: r *= 0.7f; g *= 0.8f; break;
                case 73: r *= 0.4f; g *= 0.6f; break;
                case 74: g *= 0.4f; b *= 0.6f; break;
                case 286: g *= 0.5f; b *= 0.1f; break;
                case 287: r *= 0.9f; b *= 0.4f; break;
                case 80: r *= 0f; g *= 0.8f; break;
                case 88: r *= 0.7f; g *= 0f; break;
                case 116: b *= 0.25f; break;
                case 173: r *= 0.3f; g = 0.4f; break;
                case 221: r *= 0.25f; b *= 0.5f; break;
            }
            TerraLights.Add(p.Room, p.Center, r, g, b);
        }
    }
}
