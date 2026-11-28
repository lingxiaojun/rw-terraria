using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.City
{
    // 材质小样：按材质名和变体取可平铺灰度 PNG 的亮度，没有文件时退回哈希噪声。
    internal static class Swatches
    {
        private sealed class Swatch { internal int W, H; internal byte[] Lum; }

        private static readonly Dictionary<string, Swatch[]> Cache = new Dictionary<string, Swatch[]>();

        internal static int Lum(string material, int variant, int x, int y)
        {
            Swatch[] set = Load(material);
            if (set.Length == 0) return 110 + WorldSys.LevelPixel.Hash(x, y, 50) % 50;
            Swatch s = set[(variant % set.Length + set.Length) % set.Length];
            return s.Lum[((y % s.H + s.H) % s.H) * s.W + (x % s.W + s.W) % s.W];
        }

        private static Swatch[] Load(string material)
        {
            if (Cache.TryGetValue(material, out Swatch[] set)) return set;
            var list = new List<Swatch>();
            string dir = ContentDb.PathOf("city/kit");
            if (Directory.Exists(dir))
                foreach (string f in Directory.GetFiles(dir, material + "_*.png"))
                {
                    var tex = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                    if (!tex.LoadImage(File.ReadAllBytes(f))) continue;
                    Color32[] px = tex.GetPixels32();
                    var s = new Swatch { W = tex.width, H = tex.height, Lum = new byte[px.Length] };
                    for (int i = 0; i < px.Length; i++) s.Lum[i] = (byte)((px[i].r * 299 + px[i].g * 587 + px[i].b * 114) / 1000);
                    Object.Destroy(tex);
                    list.Add(s);
                }
            return Cache[material] = list.ToArray();
        }
    }
}
