using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 关卡图像素编码：白 = 天空；R = 1 + 调色组×30 + 深度 + (受光 ? 90 : 0)；G/B 为贴花与特效。
    internal static class LevelPixel
    {

        internal static Color32 Encode(int depth, int group, bool lit) =>
            new Color32((byte)(1 + Mathf.Clamp(group, 0, 2) * 30 + Mathf.Clamp(depth, 0, 29) + (lit ? 90 : 0)), 0, 0, 255);

        internal static bool IsSky(Color32 c) => c.r == 255 && c.g == 255 && c.b == 255;

        internal static bool Lit(Color32 c) => !IsSky(c) && c.r > 90;

        internal static int Depth(Color32 c)
        {
            if (IsSky(c)) return 30;
            int r = c.r > 90 ? c.r - 90 : c.r;
            return (r - 1) % 30;
        }

        internal static int Group(Color32 c)
        {
            int r = c.r > 90 ? c.r - 90 : c.r;
            return (r - 1) / 30;
        }

        internal static Color32 WithDepth(Color32 c, int depth, int group, bool lit)
        {
            Color32 e = Encode(depth, group, lit);
            if (IsSky(c)) return e;
            e.g = c.g;
            e.b = c.b;
            return e;
        }

        internal static int Hash(int x, int y, int salt = 0)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + salt * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177;
                return (int)((h ^ (h >> 16)) & 0xFF);
            }
        }
    }
}
