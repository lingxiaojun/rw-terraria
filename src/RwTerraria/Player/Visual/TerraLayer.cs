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
                h = h * 31 + Src.GetHashCode();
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

    /// <summary>在 CPU 上把层合成到贴图，点采样不拆散泰拉 2×2 美术像素；按层列表缓存最近用过的几张结果。</summary>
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
        private readonly Color32[] _out = new Color32[W * H];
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
                Draw(hit.Texture);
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

        private void Draw(Texture2D texture)
        {
            System.Array.Clear(_acc, 0, _acc.Length);
            foreach (TerraLayer l in _key) Blit(l, RoleOf(l) == Role.Erase);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = (y * W + x) * 4, a = _acc[i + 3];
                    _out[(H - 1 - y) * W + x] = _mode == Mode.Glow ? new Color32((byte)_acc[i], (byte)_acc[i + 1], (byte)_acc[i + 2], 255)
                        : a == 0 ? new Color32(0, 0, 0, 0)
                        : _mode == Mode.Silhouette ? new Color32(255, 255, 255, (byte)a)
                        : new Color32((byte)Mathf.Min(255, _acc[i] * 255 / a), (byte)Mathf.Min(255, _acc[i + 1] * 255 / a), (byte)Mathf.Min(255, _acc[i + 2] * 255 / a), (byte)a);
                }
            texture.SetPixels32(_out);
            texture.Apply(false, false);
        }

        private void Blit(TerraLayer l, bool erase)
        {
            if (l.Rot != 0f || (l.Scale != 0f && l.Scale != 1f)) { BlitRotated(l, erase); return; }
            Color32[] src = Source(l.Tex);
            int tw = l.Tex.width, th = l.Tex.height;
            int ox = l.Dx + PadX, oy = l.Dy + PadTop;
            if (ox < 0 || oy < 0 || ox + l.Src.width > W || oy + l.Src.height > H) WarnClip(l);
            for (int sy = 0; sy < l.Src.height; sy++)
            {
                int ty = l.Src.y + sy, cy = oy + sy;
                if (ty < 0 || ty >= th || cy < 0 || cy >= H) continue;
                int row = (th - 1 - ty) * tw;
                for (int sx = 0; sx < l.Src.width; sx++)
                {
                    int tx = l.Src.x + sx, cx = ox + sx;
                    if (tx < 0 || tx >= tw || cx < 0 || cx >= W) continue;
                    Put(cx, cy, src[row + tx], l.Tint, erase);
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
            int x0 = Mathf.Max(0, Mathf.FloorToInt(minX) - 1), x1 = Mathf.Min(W - 1, Mathf.CeilToInt(maxX) + 1);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(minY) - 1), y1 = Mathf.Min(H - 1, Mathf.CeilToInt(maxY) + 1);
            for (int cy = y0; cy <= y1; cy++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    float px = cx + 0.5f - pivot.x, py = cy + 0.5f - pivot.y;
                    int sx = Mathf.FloorToInt((px * cos + py * sin) / scale + pivot.x) - ox;
                    int sy = Mathf.FloorToInt((-px * sin + py * cos) / scale + pivot.y) - oy;
                    if (sx < 0 || sy < 0 || sx >= l.Src.width || sy >= l.Src.height) continue;
                    int tx = l.Src.x + sx, ty = l.Src.y + sy;
                    if (tx >= tw || ty >= th) continue;
                    Put(cx, cy, src[(th - 1 - ty) * tw + tx], l.Tint, erase);
                }
        }

        private void Put(int cx, int cy, Color32 c, Color32 tint, bool erase)
        {
            if (c.a == 0) return;
            int a = c.a * tint.a / 255;
            int i = (cy * W + cx) * 4, inv = 255 - a;
            if (erase)
            {
                for (int k = 0; k < 4; k++) _acc[i + k] = _acc[i + k] * inv / 255;
                return;
            }
            int r = c.r * c.a / 255 * tint.r / 255, g = c.g * c.a / 255 * tint.g / 255, b = c.b * c.a / 255 * tint.b / 255;
            _acc[i] = Mathf.Min(255, r + _acc[i] * inv / 255);
            _acc[i + 1] = Mathf.Min(255, g + _acc[i + 1] * inv / 255);
            _acc[i + 2] = Mathf.Min(255, b + _acc[i + 2] * inv / 255);
            _acc[i + 3] = a + _acc[i + 3] * inv / 255;
        }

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
