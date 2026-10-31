using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// Src 为 XNA 坐标（左上原点）；Dx/Dy、Pivot 为帧内泰拉 px（y 向下，40×56 帧左上为原点，可超出帧）；Rot 顺时针弧度，Scale 绕 Pivot 缩放（0 同 1），ScaleY 为 0 时沿用 Scale。
    /// Tint 照 XNA 预乘语义：rgb 与 alpha 各自乘到贴图上，alpha 小于 rgb 时为部分叠加。
    /// </summary>
    internal struct TerraLayer
    {
        /// <summary>Skin：皮肤、眼睛、头发，残影里不画；Glow：发光层，不受光照，另合成到叠加画布。</summary>
        internal enum Kinds : byte { Normal, Skin, Glow }

        internal Texture2D Tex;
        internal RectInt Src;
        internal int Dx, Dy;
        internal Color32 Tint;
        internal float Rot, Scale, ScaleY;
        internal Vector2 Pivot;
        internal Kinds Kind;

        internal bool Same(TerraLayer o) =>
            Tex == o.Tex && Kind == o.Kind && Src.Equals(o.Src) && Dx == o.Dx && Dy == o.Dy && Rot == o.Rot && Scale == o.Scale && ScaleY == o.ScaleY && Pivot == o.Pivot &&
            Tint.r == o.Tint.r && Tint.g == o.Tint.g && Tint.b == o.Tint.b && Tint.a == o.Tint.a;
    }

    /// <summary>
    /// 在 CPU 上把层合成到一张贴图：共享像素网格，缩放后点采样不拆散泰拉 2×2 美术像素。
    /// 画布在 40×56 帧四周留边，翅膀、气球等超出帧的层不被裁掉；左右边距相等，翻转仍以人物中线为轴。
    /// </summary>
    internal sealed class TerraCanvas
    {
        /// <summary>Normal 不画发光层；Shadow 另去掉皮肤层（泰拉残影）；Glow 只画发光层，其余层把下面的发光遮掉，输出预乘色供叠加着色器。</summary>
        internal enum Mode { Normal, Shadow, Glow }

        internal const int FrameW = 40, FrameH = 56;
        internal const int PadX = 56, PadTop = 56, PadBottom = 40;
        internal const int W = FrameW + 2 * PadX, H = PadTop + FrameH + PadBottom;
        private static readonly Dictionary<Texture2D, Color32[]> Pixels = new Dictionary<Texture2D, Color32[]>();
        private static readonly HashSet<Texture2D> ClipWarned = new HashSet<Texture2D>();
        private static int _nextId;

        internal readonly Texture2D Texture;
        internal readonly string ElementName;
        private readonly Mode _mode;
        private readonly List<TerraLayer> _drawn = new List<TerraLayer>();
        private readonly int[] _acc = new int[W * H * 4];
        private readonly Color32[] _out = new Color32[W * H];

        internal TerraCanvas(Mode mode = Mode.Normal)
        {
            _mode = mode;
            Texture = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            ElementName = "rwterraria_canvas_" + _nextId++;
            Futile.atlasManager.LoadAtlasFromTexture(ElementName, Texture, false);
        }

        internal void Unload()
        {
            Futile.atlasManager.UnloadAtlas(ElementName);
            Object.Destroy(Texture);
        }

        internal void Compose(List<TerraLayer> layers)
        {
            if (layers.Count == _drawn.Count)
            {
                bool same = true;
                for (int i = 0; i < layers.Count && same; i++) same = layers[i].Same(_drawn[i]);
                if (same) return;
            }
            _drawn.Clear();
            _drawn.AddRange(layers);

            System.Array.Clear(_acc, 0, _acc.Length);
            foreach (TerraLayer l in layers)
            {
                if (l.Kind == TerraLayer.Kinds.Glow) { if (_mode == Mode.Glow) Blit(l); }
                else if (_mode == Mode.Glow) Blit(Eraser(l));
                else if (l.Kind != TerraLayer.Kinds.Skin || _mode == Mode.Normal) Blit(l);
            }
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = (y * W + x) * 4, a = _acc[i + 3];
                    _out[(H - 1 - y) * W + x] = _mode == Mode.Glow ? new Color32((byte)_acc[i], (byte)_acc[i + 1], (byte)_acc[i + 2], 255)
                        : a == 0 ? new Color32(0, 0, 0, 0)
                        : new Color32((byte)Mathf.Min(255, _acc[i] * 255 / a), (byte)Mathf.Min(255, _acc[i + 1] * 255 / a), (byte)Mathf.Min(255, _acc[i + 2] * 255 / a), (byte)a);
                }
            Texture.SetPixels32(_out);
            Texture.Apply(false, false);
        }

        private void Blit(TerraLayer l)
        {
            if (l.Tex == null || l.Tint.a == 0 && l.Tint.r == 0 && l.Tint.g == 0 && l.Tint.b == 0) return;
            if (l.Rot != 0f || (l.Scale != 0f && l.Scale != 1f) || (l.ScaleY != 0f && l.ScaleY != 1f)) { BlitRotated(l); return; }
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
                    Put(cx, cy, src[row + tx], l.Tint);
                }
            }
        }

        private void BlitRotated(TerraLayer l)
        {
            Color32[] src = Source(l.Tex);
            int tw = l.Tex.width, th = l.Tex.height;
            float scale = l.Scale == 0f ? 1f : l.Scale;
            float scaleY = l.ScaleY == 0f ? scale : l.ScaleY;
            float cos = Mathf.Cos(l.Rot), sin = Mathf.Sin(l.Rot);
            Vector2 pivot = l.Pivot + new Vector2(PadX, PadTop);
            int ox = l.Dx + PadX, oy = l.Dy + PadTop;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int k = 0; k < 4; k++)
            {
                float px = (ox + (k & 1) * l.Src.width - pivot.x) * scale, py = (oy + (k >> 1) * l.Src.height - pivot.y) * scaleY;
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
                    int sy = Mathf.FloorToInt((-px * sin + py * cos) / scaleY + pivot.y) - oy;
                    if (sx < 0 || sy < 0 || sx >= l.Src.width || sy >= l.Src.height) continue;
                    int tx = l.Src.x + sx, ty = l.Src.y + sy;
                    if (tx >= tw || ty >= th) continue;
                    Put(cx, cy, src[(th - 1 - ty) * tw + tx], l.Tint);
                }
        }

        private static TerraLayer Eraser(TerraLayer l)
        {
            l.Tint = new Color32(0, 0, 0, l.Tint.a);
            return l;
        }

        private void Put(int cx, int cy, Color32 c, Color32 tint)
        {
            if (c.a == 0) return;
            int a = c.a * tint.a / 255;
            int r = c.r * c.a / 255 * tint.r / 255, g = c.g * c.a / 255 * tint.g / 255, b = c.b * c.a / 255 * tint.b / 255;
            int i = (cy * W + cx) * 4, inv = 255 - a;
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
