using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>Src 为 XNA 坐标（左上原点）；Dx/Dy、Pivot 为帧内泰拉 px（y 向下）；Tint 照 XNA 预乘语义；Live 为逐帧在动的小部件。</summary>
    internal struct TerraLayer
    {
        /// <summary>Skin：皮肤、眼睛、头发，残影里不画；Glow：发光层，不受光照，另合成到叠加画布。</summary>
        internal enum Kinds : byte { Normal, Skin, Glow }

        internal Texture2D Tex;
        internal RectInt Src;
        internal int Dx, Dy;
        internal Color32 Tint;
        internal float Rot, Scale;
        internal Vector2 Pivot;
        internal Kinds Kind;
        internal bool Live;

        internal bool Same(TerraLayer o) =>
            Tex == o.Tex && Kind == o.Kind && Live == o.Live && Src.Equals(o.Src) && Dx == o.Dx && Dy == o.Dy && Rot == o.Rot && Scale == o.Scale && Pivot == o.Pivot &&
            Tint.r == o.Tint.r && Tint.g == o.Tint.g && Tint.b == o.Tint.b && Tint.a == o.Tint.a;

        internal int Hash()
        {
            unchecked
            {
                int h = Tex.GetInstanceID();
                h = ((((h * 31 + Src.x) * 31 + Src.y) * 31 + Src.width) * 31 + Src.height);
                h = h * 31 + Dx;
                h = h * 31 + Dy;
                h = h * 31 + (Tint.r | Tint.g << 8 | Tint.b << 16 | Tint.a << 24);
                h = h * 31 + Rot.GetHashCode();
                h = h * 31 + Scale.GetHashCode();
                h = h * 31 + Pivot.GetHashCode();
                return h * 31 + (int)Kind * 2 + (Live ? 1 : 0);
            }
        }
    }

    /// <summary>在 CPU 上把层合成到贴图，按层列表缓存最近用过的几张结果。</summary>
    internal sealed class TerraCanvas
    {
        /// <summary>Shadow 去掉皮肤层；Glow 只画发光层并输出预乘色；Silhouette 整身输出纯白，由精灵上色。</summary>
        internal enum Mode { Normal, Shadow, Glow, Silhouette }

        /// <summary>Still 跳过 Live 层；Live 只画 Live 层，其后的不动层按自身不透明度擦掉它，叠在 Still 画布上与整体合成一致（不动层像素非全透即全不透时严格一致）。</summary>
        internal enum Part { All, Still, Live }

        private enum Role { Skip, Draw, Erase }

        private sealed class Slot
        {
            internal string Name;
            internal Texture2D Texture;
            internal FAtlasElement Element;
            internal readonly List<TerraLayer> Key = new List<TerraLayer>();
            internal int Hash, Used;
            /// <summary>贴图上可能有内容的矩形。</summary>
            internal int X0, Y0, X1 = W, Y1 = H;
        }

        internal const int FrameW = 40, FrameH = 56;
        internal const int PadX = 56, PadTop = 56, PadBottom = 40;
        internal const int W = FrameW + 2 * PadX, H = PadTop + FrameH + PadBottom;
        private static readonly Dictionary<Texture2D, Color32[]> Pixels = new Dictionary<Texture2D, Color32[]>();
        private static readonly HashSet<Texture2D> ClipWarned = new HashSet<Texture2D>();
        private static int _nextId;

        private readonly Mode _mode;
        private readonly Part _part;
        private readonly int _capacity;
        private readonly List<Slot> _slots = new List<Slot>();
        private readonly List<TerraLayer> _key = new List<TerraLayer>();
        private readonly int[] _acc = new int[W * H * 4];
        private int _x0 = W, _y0 = H, _x1, _y1;
        private Slot _shown;
        private int _clock;

        internal FAtlasElement Element => _shown.Element;
        internal Texture2D Texture => _shown.Texture;

        /// <summary>每个缓存槽一张贴图、一个图集，常驻到 Unload；槽满时覆写最久没用的槽。</summary>
        internal TerraCanvas(Mode mode = Mode.Normal, Part part = Part.All, int capacity = 1)
        {
            _mode = mode;
            _part = part;
            _capacity = capacity;
            _shown = NewSlot();
        }

        private Slot NewSlot()
        {
            var s = new Slot
            {
                Name = "rwterraria_canvas_" + _nextId++,
                Texture = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp },
            };
            s.Element = Futile.atlasManager.LoadAtlasFromTexture(s.Name, s.Texture, false).elements[0];
            _slots.Add(s);
            return s;
        }

        /// <summary>卸图集时 Futile 一并销毁贴图。</summary>
        internal void Unload()
        {
            foreach (Slot s in _slots) Futile.atlasManager.UnloadAtlas(s.Name);
            _slots.Clear();
        }

        /// <summary>第一个要画的层之前的擦除层无事可做，不进缓存键。返回是否有内容可画。</summary>
        internal bool Compose(List<TerraLayer> layers)
        {
            _key.Clear();
            bool any = false;
            int hash = 17;
            foreach (TerraLayer l in layers)
            {
                Role r = RoleOf(l);
                any |= r == Role.Draw;
                if (r == Role.Skip || !any) continue;
                _key.Add(l);
                hash = unchecked(hash * 31 + l.Hash());
            }
            Slot hit = Holds(_shown, hash) ? _shown : null, oldest = _shown;
            foreach (Slot s in _slots)
            {
                if (hit == null && Holds(s, hash)) hit = s;
                if (s.Used < oldest.Used) oldest = s;
            }
            if (hit == null)
            {
                hit = oldest.Used == 0 || _slots.Count >= _capacity ? oldest : NewSlot();
                hit.Key.Clear();
                hit.Key.AddRange(_key);
                hit.Hash = hash;
                Draw(hit);
            }
            hit.Used = ++_clock;
            _shown = hit;
            return any;
        }

        private bool Holds(Slot s, int hash)
        {
            if (s.Used == 0 || s.Hash != hash || s.Key.Count != _key.Count) return false;
            for (int i = 0; i < _key.Count; i++)
                if (!_key[i].Same(s.Key[i])) return false;
            return true;
        }

        private Role RoleOf(TerraLayer l)
        {
            if (l.Tex == null || _part == Part.Still && l.Live) return Role.Skip;
            bool cut = _part == Part.Live && !l.Live;
            bool shows = l.Tint.r != 0 || l.Tint.g != 0 || l.Tint.b != 0 || l.Tint.a != 0;
            if (l.Kind == TerraLayer.Kinds.Glow) return _mode == Mode.Glow && !cut && shows ? Role.Draw : Role.Skip;
            if (_mode == Mode.Glow || cut) return l.Tint.a > 0 ? Role.Erase : Role.Skip;
            return !shows || l.Kind == TerraLayer.Kinds.Skin && _mode == Mode.Shadow ? Role.Skip : Role.Draw;
        }

        private void Draw(Slot s)
        {
            for (int y = _y0; y < _y1; y++) System.Array.Clear(_acc, (y * W + _x0) * 4, (_x1 - _x0) * 4);
            _x0 = W; _y0 = H; _x1 = _y1 = 0;
            foreach (TerraLayer l in _key) Blit(l, RoleOf(l) == Role.Erase);
            int x0 = Mathf.Min(_x0, s.X0), y0 = Mathf.Min(_y0, s.Y0), x1 = Mathf.Max(_x1, s.X1), y1 = Mathf.Max(_y1, s.Y1);
            var px = s.Texture.GetRawTextureData<Color32>();
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = (y * W + x) * 4, a = _acc[i + 3];
                    px[(H - 1 - y) * W + x] = _mode == Mode.Glow ? new Color32((byte)_acc[i], (byte)_acc[i + 1], (byte)_acc[i + 2], 255)
                        : a == 0 ? new Color32(0, 0, 0, 0)
                        : _mode == Mode.Silhouette ? new Color32(255, 255, 255, (byte)a)
                        : new Color32((byte)Mathf.Min(255, _acc[i] * 255 / a), (byte)Mathf.Min(255, _acc[i + 1] * 255 / a), (byte)Mathf.Min(255, _acc[i + 2] * 255 / a), (byte)a);
                }
            s.X0 = _x0; s.Y0 = _y0; s.X1 = _x1; s.Y1 = _y1;
            s.Texture.Apply(false, false);
        }

        private void Blit(TerraLayer l, bool erase)
        {
            if (l.Rot != 0f || (l.Scale != 0f && l.Scale != 1f)) { BlitRotated(l, erase); return; }
            Color32[] src = Source(l.Tex);
            int tw = l.Tex.width, th = l.Tex.height;
            int ox = l.Dx + PadX, oy = l.Dy + PadTop;
            if (ox < 0 || oy < 0 || ox + l.Src.width > W || oy + l.Src.height > H) WarnClip(l);
            int sx0 = Mathf.Max(Mathf.Max(0, -l.Src.x), (erase ? _x0 : 0) - ox), sx1 = Mathf.Min(Mathf.Min(l.Src.width, tw - l.Src.x), (erase ? _x1 : W) - ox);
            int sy0 = Mathf.Max(Mathf.Max(0, -l.Src.y), (erase ? _y0 : 0) - oy), sy1 = Mathf.Min(Mathf.Min(l.Src.height, th - l.Src.y), (erase ? _y1 : H) - oy);
            if (sx0 >= sx1 || sy0 >= sy1) return;
            if (!erase) Grow(ox + sx0, oy + sy0, ox + sx1, oy + sy1);
            for (int sy = sy0; sy < sy1; sy++)
            {
                int row = (th - 1 - l.Src.y - sy) * tw + l.Src.x, i = (oy + sy) * W + ox;
                for (int sx = sx0; sx < sx1; sx++)
                {
                    Color32 c = src[row + sx];
                    if (c.a != 0) Put((i + sx) * 4, c, l.Tint, erase);
                }
            }
        }

        private void BlitRotated(TerraLayer l, bool erase)
        {
            Color32[] src = Source(l.Tex);
            int tw = l.Tex.width, th = l.Tex.height;
            float scale = l.Scale == 0f ? 1f : l.Scale;
            float cos = Mathf.Cos(l.Rot), sin = Mathf.Sin(l.Rot);
            Vector2 pivot = l.Pivot + new Vector2(PadX, PadTop);
            int ox = l.Dx + PadX, oy = l.Dy + PadTop;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                float px = (ox + (k & 1) * l.Src.width - pivot.x) * scale, py = (oy + (k >> 1) * l.Src.height - pivot.y) * scale;
                float rx = px * cos - py * sin + pivot.x, ry = px * sin + py * cos + pivot.y;
                minX = Mathf.Min(minX, rx); maxX = Mathf.Max(maxX, rx);
                minY = Mathf.Min(minY, ry); maxY = Mathf.Max(maxY, ry);
            }
            int x0 = Mathf.Max(erase ? _x0 : 0, Mathf.FloorToInt(minX) - 1), x1 = Mathf.Min(erase ? _x1 : W, Mathf.CeilToInt(maxX) + 2);
            int y0 = Mathf.Max(erase ? _y0 : 0, Mathf.FloorToInt(minY) - 1), y1 = Mathf.Min(erase ? _y1 : H, Mathf.CeilToInt(maxY) + 2);
            if (x0 >= x1 || y0 >= y1) return;
            if (!erase) Grow(x0, y0, x1, y1);
            for (int cy = y0; cy < y1; cy++)
                for (int cx = x0; cx < x1; cx++)
                {
                    float px = cx + 0.5f - pivot.x, py = cy + 0.5f - pivot.y;
                    int sx = Mathf.FloorToInt((px * cos + py * sin) / scale + pivot.x) - ox;
                    int sy = Mathf.FloorToInt((-px * sin + py * cos) / scale + pivot.y) - oy;
                    if (sx < 0 || sy < 0 || sx >= l.Src.width || sy >= l.Src.height) continue;
                    int tx = l.Src.x + sx, ty = l.Src.y + sy;
                    if (tx >= tw || ty >= th) continue;
                    Color32 c = src[(th - 1 - ty) * tw + tx];
                    if (c.a != 0) Put((cy * W + cx) * 4, c, l.Tint, erase);
                }
        }

        private void Grow(int x0, int y0, int x1, int y1)
        {
            _x0 = Mathf.Min(_x0, x0); _y0 = Mathf.Min(_y0, y0);
            _x1 = Mathf.Max(_x1, x1); _y1 = Mathf.Max(_y1, y1);
        }

        private void Put(int i, Color32 c, Color32 tint, bool erase)
        {
            int a = Div255(c.a * tint.a), inv = 255 - a;
            if (erase)
            {
                for (int k = 0; k < 4; k++) _acc[i + k] = Div255(_acc[i + k] * inv);
                return;
            }
            int r = Div255(Div255(c.r * c.a) * tint.r), g = Div255(Div255(c.g * c.a) * tint.g), b = Div255(Div255(c.b * c.a) * tint.b);
            r += Div255(_acc[i] * inv); g += Div255(_acc[i + 1] * inv); b += Div255(_acc[i + 2] * inv);
            _acc[i] = r < 255 ? r : 255;
            _acc[i + 1] = g < 255 ? g : 255;
            _acc[i + 2] = b < 255 ? b : 255;
            _acc[i + 3] = a + Div255(_acc[i + 3] * inv);
        }

        /// <summary>x / 255 取整，0 ≤ x ≤ 255×255 时精确。</summary>
        private static int Div255(int x) => (x + 1 + (x >> 8)) >> 8;

        private static void WarnClip(TerraLayer l)
        {
            if (ClipWarned.Add(l.Tex)) Log.Warn($"TerraCanvas: layer {l.Tex.name} {l.Tex.width}x{l.Tex.height} src {l.Src} at ({l.Dx},{l.Dy}) exceeds canvas");
        }

        private static Color32[] Source(Texture2D t)
        {
            if (!Pixels.TryGetValue(t, out var px)) Pixels[t] = px = t.GetPixels32();
            return px;
        }
    }
}
