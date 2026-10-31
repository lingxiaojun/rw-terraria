using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Core
{
    // 共用图片与切帧缓存，让项目 PNG、泰拉贴图和雨世界图集在各处绘制时使用同一实际图源。
    internal static class Textures
    {
        private static readonly Dictionary<string, Texture2D> Pixels = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<Texture2D, RectInt> Bounds = new Dictionary<Texture2D, RectInt>();
        private static readonly Dictionary<string, FAtlasElement> Elements = new Dictionary<string, FAtlasElement>();
        private static readonly Dictionary<string, bool> Files = new Dictionary<string, bool>();
        private static readonly HashSet<string> Errors = new HashSet<string>();
        private static readonly ConditionalWeakTable<Dictionary<string, object>, Replacements> Locals = new ConditionalWeakTable<Dictionary<string, object>, Replacements>();
        private static Replacements _global, _local;
        private static int _serial;
        private static Replacements Global => _global ?? (_global = new Replacements(ContentDb.Read("base/textures.json")));

        private sealed class Replacements
        {
            internal readonly Dictionary<string, object> Values;
            internal readonly Dictionary<string, string> Resolved = new Dictionary<string, string>();
            internal readonly Dictionary<string, string> Atlas = new Dictionary<string, string>();
            internal Replacements(Dictionary<string, object> values)
            {
                Values = values;
                if (values == null) return;
                foreach (var pair in values)
                    if (pair.Key.StartsWith("atlas:", StringComparison.Ordinal) && pair.Value is string asset) Atlas[pair.Key.Substring(6)] = asset;
            }
        }

        internal readonly struct Scope : IDisposable
        {
            private readonly Replacements _previous;
            internal Scope(Dictionary<string, object> values)
            {
                _previous = _local;
                _local = values == null ? null : Locals.GetValue(values, d => new Replacements(d));
            }
            public void Dispose() { _local = _previous; }
        }

        internal static Scope Use(Dictionary<string, object> values) => new Scope(values);
        internal static bool HasAtlasReplacements => (_local?.Atlas.Count ?? 0) > 0 || Global.Atlas.Count > 0;
        internal static FAtlasElement Replacement(FAtlasElement original)
        {
            if (original?.name == null) return null;
            string asset = null;
            if (_local == null || !_local.Atlas.TryGetValue(original.name, out asset)) Global.Atlas.TryGetValue(original.name, out asset);
            return asset == null ? null : Find(asset, null);
        }

        internal static string Resolve(string source)
        {
            if (string.IsNullOrEmpty(source)) return null;
            Replacements map = _local ?? Global;
            if (map.Resolved.TryGetValue(source, out string cached)) return cached;
            string asset = source;
            var seen = new HashSet<string>();
            while (seen.Add(asset))
            {
                string next = ContentDb.Str(_local?.Values, asset) ?? ContentDb.Str(Global.Values, asset);
                if (next == null && ItemId(asset) is int item)
                {
                    int copy = VanillaData.Int(VanillaData.Dict("itemTextureCopies"), item.ToString(), -1);
                    if (copy > 0 && copy != item) next = "Images/Item_" + copy;
                }
                if (next == null) return map.Resolved[source] = asset;
                asset = next;
            }
            Error(source, "图片引用形成循环");
            return map.Resolved[source] = null;
        }

        internal static bool Exists(string source)
        {
            string asset = Resolve(source);
            if (asset == null) return false;
            if (asset.StartsWith("atlas:", StringComparison.Ordinal)) return Futile.atlasManager.DoesContainElementWithName(asset.Substring(6));
            if (!asset.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return false;
            if (!Files.TryGetValue(asset, out bool exists)) Files[asset] = exists = File.Exists(ContentDb.PathOf(asset));
            if (!exists && asset != source) Error(source + " -> " + asset, "指定的 PNG 不存在");
            return exists;
        }

        internal static Texture2D Load(string source)
        {
            string asset = Resolve(source);
            if (asset == null) return null;
            if (Pixels.TryGetValue(asset, out Texture2D cached)) return cached;
            Texture2D tex = null;
            if (asset.StartsWith(Items.RwItems.AssetPrefix, StringComparison.Ordinal))
            {
                try { tex = Items.RwItems.Icon(asset); }
                catch (Exception e) { Error(asset, e.Message); }
                if (tex != null) Pixels[asset] = tex;
                return tex;
            }
            try
            {
                if (asset.StartsWith("atlas:", StringComparison.Ordinal))
                {
                    FAtlasElement element = Find(asset, null);
                    if (element == null) return null;
                    tex = CopyAtlas(element);
                }
                else if (asset.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    string root = Path.GetFullPath(ContentDb.Dir) + Path.DirectorySeparatorChar;
                    string path = Path.GetFullPath(ContentDb.PathOf(asset));
                    if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("PNG 路径须位于 content 内");
                    tex = ReadPng(path);
                }
                else
                {
                    if (TerrariaInstall.ContentDir == null) throw new FileNotFoundException("找不到本机泰拉资源目录");
                    tex = Build(XnbReader.ReadTexture(Path.Combine(TerrariaInstall.ContentDir, asset.Replace('/', Path.DirectorySeparatorChar) + ".xnb")));
                }
                tex.name = asset;
            }
            catch (Exception e) { Error(source + " -> " + asset, e.Message); }
            return Pixels[asset] = tex;
        }

        internal static RectInt VisibleBounds(Texture2D texture)
        {
            if (Bounds.TryGetValue(texture, out RectInt bounds)) return bounds;
            Color32[] pixels = texture.GetPixels32();
            int left = texture.width, right = -1, bottom = texture.height, top = -1;
            for (int y = 0; y < texture.height; y++)
                for (int x = 0; x < texture.width; x++)
                    if (pixels[y * texture.width + x].a > 127)
                    {
                        left = Mathf.Min(left, x); right = Mathf.Max(right, x);
                        bottom = Mathf.Min(bottom, y); top = Mathf.Max(top, y);
                    }
            return Bounds[texture] = right < left ? new RectInt(0, 0, texture.width, texture.height)
                : new RectInt(left, bottom, right - left + 1, top - bottom + 1);
        }

        internal static FAtlasElement Get(string source) => Find(source, null) ?? Futile.atlasManager.GetElementWithName("pixel");
        internal static FAtlasElement Part(string source, int x, int y, int w, int h) => Find(source, new RectInt(x, y, w, h)) ?? Futile.atlasManager.GetElementWithName("pixel");
        internal static string Element(string source, RectInt? rect = null) => Find(source, rect)?.name;
        internal static Vector2 Size(string source) => Find(source, null)?.sourcePixelSize ?? new Vector2(16f, 16f);

        private static int? ItemId(string asset) =>
            asset.StartsWith("Images/Item_", StringComparison.Ordinal) && int.TryParse(asset.Substring(12), out int id) ? id : (int?)null;

        private static FAtlasElement Find(string source, RectInt? rect)
        {
            string asset = Resolve(source);
            if (asset == null) return null;
            string key = rect.HasValue ? asset + "#" + rect.Value : asset;
            if (Elements.TryGetValue(key, out FAtlasElement cached)) return cached;
            FAtlasElement whole;
            if (asset.StartsWith("atlas:", StringComparison.Ordinal))
            {
                string name = asset.Substring(6);
                if (!Futile.atlasManager.DoesContainElementWithName(name))
                {
                    string path = AssetManager.ResolveFilePath("Illustrations/" + name + ".png");
                    if (!File.Exists(path)) { Error(asset, "图集元素不存在"); return null; }
                    try { Futile.atlasManager.LoadAtlasFromTexture(name, ReadPng(path), false); }
                    catch (Exception e) { Error(asset, e.Message); return null; }
                }
                whole = Futile.atlasManager.GetElementWithName(name);
            }
            else if (!Elements.TryGetValue(asset + "#sheet", out whole))
            {
                Texture2D image = Load(asset);
                if (image == null) return null;
                whole = Futile.atlasManager.LoadAtlasFromTexture("rwterraria_texture_" + ++_serial, image, false).elements[0];
                Elements[asset + "#sheet"] = whole;
            }
            if (!rect.HasValue)
            {
                // 多帧竖排的物品图（坠落之星、魂、食物等）只取第一帧
                int frames = ItemId(asset) is int item ? VanillaData.Int(VanillaData.Dict("itemFrames"), item.ToString(), 1) : 1;
                if (frames <= 1) return Elements[key] = whole;
                rect = new RectInt(0, 0, (int)whole.sourcePixelSize.x, (int)whole.sourcePixelSize.y / frames);
            }
            RectInt r = rect.Value;
            if (r.x < 0 || r.y < 0 || r.width <= 0 || r.height <= 0 || r.xMax > whole.sourcePixelSize.x || r.yMax > whole.sourcePixelSize.y)
            { Error(key, "切帧超出图片范围；检查图片尺寸和帧布局"); return null; }
            Vector2 texSize = whole.atlas.textureSize;
            float left = whole.uvRect.x * texSize.x, top = whole.uvRect.yMax * texSize.y;
            if (!Mathf.Approximately(whole.uvRect.width * texSize.x, whole.sourcePixelSize.x) || !Mathf.Approximately(whole.uvRect.height * texSize.y, whole.sourcePixelSize.y))
            { Error(key, "裁过边的图集元素不能切帧"); return null; }
            var part = new FAtlasElement { name = "rwterraria_texture_part_" + ++_serial };
            whole.atlas.UpdateElement(part, left + r.x, top - r.yMax, r.width, r.height);
            Futile.atlasManager.AddElement(part);
            return Elements[key] = part;
        }

        private static void Error(string asset, string message)
        {
            if (Errors.Add(asset)) Log.Error("texture " + asset + ": " + message);
        }

        private static Texture2D ReadPng(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(path))) throw new InvalidDataException("不能解码 PNG");
                tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp;
                return tex;
            }
            catch { UnityEngine.Object.Destroy(tex); throw; }
        }

        private static Texture2D CopyAtlas(FAtlasElement element)
        {
            Texture source = element.atlas.texture;
            int w = Mathf.RoundToInt(element.uvRect.width * source.width), h = Mathf.RoundToInt(element.uvRect.height * source.height);
            RenderTexture target = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            var cut = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            try
            {
                Graphics.Blit(source, target, element.uvRect.size, element.uvRect.position);
                RenderTexture.active = target;
                cut.ReadPixels(new Rect(0, 0, w, h), 0, 0); cut.Apply(false, false);
                int fullW = Mathf.RoundToInt(element.sourcePixelSize.x), fullH = Mathf.RoundToInt(element.sourcePixelSize.y);
                if (w == fullW && h == fullH) return cut;
                var canvas = new Texture2D(fullW, fullH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                canvas.SetPixels32(new Color32[fullW * fullH]);
                int x = Mathf.RoundToInt(element.sourceRect.x * fullW / element.sourceSize.x);
                int y = fullH - Mathf.RoundToInt(element.sourceRect.y * fullH / element.sourceSize.y) - h;
                canvas.SetPixels(x, y, w, h, cut.GetPixels()); canvas.Apply(false, false);
                UnityEngine.Object.Destroy(cut);
                return canvas;
            }
            catch { UnityEngine.Object.Destroy(cut); throw; }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); }
        }

        internal static Texture2D Build(XnbTexture x)
        {
            byte[] src = x.ToStraightAlpha(), flipped = new byte[src.Length];
            int stride = x.Width * 4;
            for (int y = 0; y < x.Height; y++) Buffer.BlockCopy(src, y * stride, flipped, (x.Height - 1 - y) * stride, stride);
            var tex = new Texture2D(x.Width, x.Height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            tex.LoadRawTextureData(flipped); tex.Apply(false, false);
            return tex;
        }
    }
}
