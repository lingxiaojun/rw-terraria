using RwTerraria.WorldSys;

namespace RwTerraria.Projectiles
{
    internal static class ProjLight
    {
        internal static void Emit(Proj p)
        {
            if (!(p.Light > 0f)) return;
            float l = p.Light, r = l, g = l, b = l;
            switch (p.Type)
            {
                case 876: r *= 0.1f; g *= 0.7f; break;
                case 12: case 955: r *= 0.9f; g *= 0.8f; b *= 0.1f; break;
                case 14: g *= 0.7f; b *= 0.1f; break;
                case 981: g *= 0.7f; b *= 0.7f; break;
                case 20: r *= 0.1f; b *= 0.3f; break;
                case 36: r = 0.8f; g *= 0.2f; b *= 0.6f; break;
                case 173: r *= 0.3f; g = 0.4f; break;
            }
            TerraLights.Add(p.Room, p.Center, r, g, b);
        }
    }
}
