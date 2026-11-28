using System;
using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Progression
{
    // 用泰拉站立轮廓生成一帧扫描投影，肚子里嵌原色墓碑。
    internal static class FpScan
    {
        private const int Scale = 4, Pad = 20, Belly = Pad + 34 * Scale, W = 40 * Scale + 2 * Pad, H = 56 * Scale + 2 * Pad, Gap = Scale + 1;
        private static List<string> _frames;
        private static string _shape;

        internal static List<string> Frames(int tombstone)
        {
            TerraAppearance appearance = Saves.CharacterStore.Current.Look;
            string shape = appearance.HairStyle + "/" + appearance.SkinVariant + "/" + tombstone;
            if (_frames != null && shape == _shape) return _frames;
            if (_frames != null) foreach (string f in _frames) Futile.atlasManager.UnloadAtlas(f);
            _frames = null;
            _shape = shape;
            Texture2D stone = Tombstones.Sprite(tombstone);
            if (!appearance.Available || stone == null) return null;
            var back = new List<TerraLayer>();
            var front = new List<TerraLayer>();
            TerraBodyLayers.Build(appearance, new TerraFrames(), default, AccessoryLook.None, false, back, front);
            back.AddRange(front);
            var canvas = new TerraCanvas();
            Color32[] body;
            try { canvas.Compose(back); body = canvas.Texture.GetPixels32(); }
            finally { canvas.Unload(); }
            var mask = new bool[W * H];
            for (int y = 0; y < 56 * Scale; y++)
                for (int x = 0; x < 40 * Scale; x++)
                    mask[(y + Pad) * W + x + Pad] = body[(TerraCanvas.H - 1 - TerraCanvas.PadTop - y / Scale) * TerraCanvas.W + TerraCanvas.PadX + x / Scale].a > 127;

            Texture2D a = Reference("AIimg3a");
            try
            {
                const string name = "rwterraria_fp_scan";
                var texture = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                texture.SetPixels32(Draw(mask, a.GetPixels32(), a.width, a.height, stone.GetPixels32(), stone.width, stone.height));
                texture.Apply(false, false);
                Futile.atlasManager.LoadAtlasFromTexture(name, texture, false);
                return _frames = new List<string> { name };
            }
            finally { UnityEngine.Object.Destroy(a); }
        }

        private static Texture2D Reference(string name)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.LoadImage(File.ReadAllBytes(AssetManager.ResolveFilePath("Illustrations/" + name + ".png")));
            return texture;
        }

        internal static Color32[] Draw(bool[] mask, Color32[] reference, int rw, int rh, Color32[] stone, int sw, int sh)
        {
            var originalMask = new bool[reference.Length];
            for (int i = 0; i < reference.Length; i++) originalMask[i] = reference[i].a > 0;
            int[] originalDepth = Depth(originalMask, rw, rh);
            var colors = new Dictionary<Color32, int>[Math.Max(rw, rh)];
            for (int i = 0; i < reference.Length; i++)
            {
                int d = originalDepth[i];
                if (d == 0) continue;
                var counts = colors[d] ?? (colors[d] = new Dictionary<Color32, int>());
                counts.TryGetValue(reference[i], out int n);
                counts[reference[i]] = n + 1;
            }
            var palette = new List<Color32> { default };
            for (int d = 1; d < colors.Length && colors[d] != null; d++)
            {
                Color32 color = default;
                int count = 0;
                foreach (var pair in colors[d])
                    if (pair.Value > count) { color = pair.Key; count = pair.Value; }
                palette.Add(color);
            }
            if (palette.Count < 2) throw new InvalidDataException("FP 扫描原图缺少轮廓");
            int[] depth = Depth(mask, W, H);
            var a = new Color32[mask.Length];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int d = depth[y * W + x];
                    Color32 color = palette[Math.Min(d, palette.Count - 1)];
                    if (d > 2) color = new Color32((byte)(88 + color.r / 2), (byte)(116 + color.g / 2), (byte)(132 + color.b / 2), 200);
                    a[(H - 1 - y) * W + x] = color;
                }
            RectInt bounds = StoneBounds(stone, sw, sh);
            for (int scale = Scale; scale >= 1; scale--)
            {
                int width = bounds.width * scale, height = bounds.height * scale;
                int best = int.MaxValue, bx = -1, by = -1;
                for (int y = Pad + 20 * Scale; y + height <= Pad + 44 * Scale; y++)
                    for (int x = Pad + 8 * Scale; x + width <= Pad + 33 * Scale; x++)
                    {
                        int score = (x * 2 + width - W) * (x * 2 + width - W) + (y * 2 + height - 2 * Belly) * (y * 2 + height - 2 * Belly);
                        if (score >= best || !Fits(x, y, scale)) continue;
                        best = score; bx = x; by = y;
                    }
                if (bx < 0) continue;
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        Color32 pixel = Pixel(x, y, scale);
                        if (pixel.a <= 127) continue;
                        a[(H - 1 - by - y) * W + bx + x] = pixel;
                    }
                return a;
            }
            throw new InvalidDataException("FP 墓碑无法完整放入身体轮廓");

            Color32 Pixel(int x, int y, int scale) => stone[(sh - 1 - bounds.y - y / scale) * sw + bounds.x + x / scale];
            bool Fits(int ox, int oy, int scale)
            {
                for (int y = 0; y < bounds.height * scale; y++)
                    for (int x = 0; x < bounds.width * scale; x++)
                        if (Pixel(x, y, scale).a > 127 && depth[(oy + y) * W + ox + x] <= Gap) return false;
                return true;
            }
        }

        private static RectInt StoneBounds(Color32[] pixels, int w, int h)
        {
            int left = w, right = -1, top = h, bottom = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (pixels[(h - 1 - y) * w + x].a > 127)
                    {
                        left = Math.Min(left, x); right = Math.Max(right, x);
                        top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                    }
            if (right < left) throw new InvalidDataException("FP 墓碑贴图为空");
            return new RectInt(left, top, right - left + 1, bottom - top + 1);
        }

        private static int[] Depth(bool[] mask, int w, int h)
        {
            var depth = new int[mask.Length];
            var queue = new Queue<int>();
            for (int i = 0; i < mask.Length; i++)
                if (!mask[i]) queue.Enqueue(i);
                else depth[i] = int.MaxValue;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue(), x = i % w, y = i / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                        int next = ny * w + nx;
                        if (depth[next] <= depth[i] + 1) continue;
                        depth[next] = depth[i] + 1;
                        queue.Enqueue(next);
                    }
            }
            return depth;
        }
    }
}
