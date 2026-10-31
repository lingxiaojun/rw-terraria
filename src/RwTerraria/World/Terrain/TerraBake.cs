using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 把泰拉方块/墙贴图烘焙成关卡图编码：只取明暗与 alpha，颜色交给房间调色板。
    internal static class TerraBake
    {
        private const int Px = 10, WallPx = 20, Overhang = 5, MinRange = 12, MinContrast = 24;
        private const int BlockSpan = 4, WallDepth = 10, WallSpan = 5, WallStride = 36;

        private class Sheet
        {
            internal Color32[] Pixels;
            internal int W, H;
            internal float Lo, Hi;
            internal readonly Dictionary<int, byte[]> Frames = new Dictionary<int, byte[]>();
        }

        private static readonly Dictionary<int, Sheet> Sheets = new Dictionary<int, Sheet>();

        /// <summary>按调色板挑好的编码表：[种类（0 方块、1 墙）× 2 + 受光] → 明暗 0..255 对应的 R；null 为退回固定映射。</summary>
        internal sealed class Codes
        {
            internal readonly byte[][] Lut = new byte[4][];
        }

        /// <summary>房间有渐变调色板时主、渐变两套都参与，编码只从在两边都保持明暗次序的一串里挑。</summary>
        internal static Codes CodesFor(RoomCamera cam)
        {
            var c = new Codes();
            Texture2D palette = cam.currentPalette.texture;
            if (palette == null) return c;
            if (cam.room?.roomSettings.fadePalette != null && cam.paletteB > -1 && cam.fadeTexA != null && cam.fadeTexB != null)
            {
                Texture2D ta = cam.fadeTexA, tb = cam.fadeTexB;
                float rain = cam.DarkPalette;
                int? a = MinBlockDepth((d, g) => FadeLum(ta, d, g, true, rain)), b = MinBlockDepth((d, g) => FadeLum(tb, d, g, true, rain));
                int fmax = a == null && b == null ? 8 : Mathf.Max(a ?? 0, b ?? 0);
                for (int lit = 0; lit < 2; lit++)
                {
                    bool l = lit == 1;
                    c.Lut[lit] = Lut2((d, g) => FadeLum(ta, d, g, l, rain), (d, g) => FadeLum(tb, d, g, l, rain), 0, fmax, l);
                    c.Lut[2 + lit] = Lut2((d, g) => FadeLum(ta, d, g, l, rain), (d, g) => FadeLum(tb, d, g, l, rain), WallDepth, WallDepth + WallSpan, l);
                }
                return c;
            }
            int dmax = MinBlockDepth((d, g) => PaletteLum(palette, d, g, true)) ?? 8;
            for (int lit = 0; lit < 2; lit++)
            {
                c.Lut[lit] = Lut(palette, 0, dmax, lit == 1);
                c.Lut[2 + lit] = Lut(palette, WallDepth, WallDepth + WallSpan, lit == 1);
            }
            return c;
        }

        // 两套调色板：一边拉不开明暗时只看另一边。候选编码中取在两边亮度都递增（每步至少 ChainStep）的一串，
        // 先比两边覆盖范围的较小者，再比串长；明暗 t 映射到两边归一化误差的较大者最小的那个编码，平局偏向固定映射的调色组。
        private const float ChainStep = 0.04f;

        private static byte[] Lut2(System.Func<int, int, float> lumA, System.Func<int, int, float> lumB, int d0, int d1, bool lit)
        {
            int n = (d1 - d0 + 1) * 3;
            var a = new float[n];
            var b = new float[n];
            var code = new byte[n];
            var grp = new int[n];
            for (int d = d0, k = 0; d <= d1; d++)
                for (int g = 0; g < 3; g++, k++)
                {
                    a[k] = lumA(d, g);
                    b[k] = lumB(d, g);
                    code[k] = LevelPixel.Encode(d, g, lit).r;
                    grp[k] = g;
                }
            bool okA = Normalize(a), okB = Normalize(b);
            if (!okA && !okB) return null;
            if (!okA) a = b;
            if (!okB) b = a;

            var order = new int[n];
            for (int k = 0; k < n; k++) order[k] = k;
            System.Array.Sort(order, (x, y) => (a[x] + b[x]).CompareTo(a[y] + b[y]));
            int[] bestPrev = null;
            int bestEnd = -1, bestLen = 0;
            float bestCover = -1f;
            for (int si = 0; si < n; si++)
            {
                var len = new int[n];
                var prev = new int[n];
                for (int k = 0; k < n; k++) prev[k] = -1;
                int st = order[si];
                len[st] = 1;
                for (int ji = si + 1; ji < n; ji++)
                {
                    int j = order[ji];
                    for (int ii = si; ii < ji; ii++)
                    {
                        int i = order[ii];
                        if (len[i] == 0 || a[j] < a[i] + ChainStep || b[j] < b[i] + ChainStep || len[i] + 1 <= len[j]) continue;
                        len[j] = len[i] + 1;
                        prev[j] = i;
                    }
                    if (len[j] == 0) continue;
                    float cover = Mathf.Min(a[j] - a[st], b[j] - b[st]);
                    if (cover > bestCover + 1e-4f || (Mathf.Abs(cover - bestCover) <= 1e-4f && len[j] > bestLen))
                    {
                        bestCover = cover; bestLen = len[j]; bestEnd = j; bestPrev = (int[])prev.Clone();
                    }
                }
            }
            if (bestEnd < 0) return null;
            var chain = new List<int>();
            for (int k = bestEnd; k >= 0; k = bestPrev[k]) chain.Add(k);
            int lo = chain[chain.Count - 1], hi = chain[0];

            var lut = new byte[256];
            for (int v = 0; v < 256; v++)
            {
                float t = v / 255f, ta = Mathf.Lerp(a[lo], a[hi], t), tb = Mathf.Lerp(b[lo], b[hi], t), best = float.MaxValue;
                int want = Group(t);
                foreach (int k in chain)
                {
                    float cost = Mathf.Max(Mathf.Abs(a[k] - ta), Mathf.Abs(b[k] - tb)) + (grp[k] == want ? 0f : 0.002f);
                    if (cost < best) { best = cost; lut[v] = code[k]; }
                }
            }
            return lut;
        }

        private static bool Normalize(float[] v)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float x in v) { lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); }
            if (hi - lo < MinRange) return false;
            for (int k = 0; k < v.Length; k++) v[k] = (v[k] - lo) / (hi - lo);
            return true;
        }

        private static byte[] Lut(Texture2D palette, int d0, int d1, bool lit)
        {
            int n = (d1 - d0 + 1) * 3;
            var lum = new float[n];
            var code = new byte[n];
            var grp = new int[n];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int d = d0, k = 0; d <= d1; d++)
                for (int g = 0; g < 3; g++, k++)
                {
                    lum[k] = PaletteLum(palette, d, g, lit);
                    code[k] = LevelPixel.Encode(d, g, lit).r;
                    grp[k] = g;
                    lo = Mathf.Min(lo, lum[k]);
                    hi = Mathf.Max(hi, lum[k]);
                }
            if (hi - lo < MinRange) return null;
            var lut = new byte[256];
            for (int v = 0; v < 256; v++)
            {
                float target = lo + (hi - lo) * v / 255f, best = float.MaxValue;
                int want = Group(v / 255f);
                for (int k = 0; k < n; k++)
                {
                    float cost = Mathf.Abs(lum[k] - target) + (grp[k] == want ? 0f : 0.5f);
                    if (cost < best) { best = cost; lut[v] = code[k]; }
                }
            }
            return lut;
        }

        private static int? MinBlockDepth(System.Func<int, int, float> litLum)
        {
            float floor = litLum(0, 0);
            for (int d = 4; d < 8; d++)
                for (int g = 0; g < 3; g++)
                    if (litLum(d, g) - floor >= MinContrast) return d;
            return null;
        }

        // 调色板原图 32×16：上 8 行为常态、下 8 行为下雨，按雨暗程度混合
        private static float FadeLum(Texture2D tex, int depth, int group, bool lit, float rain)
        {
            int row = lit ? 3 + group : group;
            return Luma(Color.Lerp(tex.GetPixel(depth, 8 + row), tex.GetPixel(depth, row), rain)) * 255f;
        }

        private static float PaletteLum(Texture2D palette, int depth, int group, bool lit) => Luma(palette.GetPixel(depth, lit ? 3 + group : group)) * 255f;

        /// <summary>放置的实心小格；邻格任意实心都算相连。贴图缺失返回 false；陨石保留泰拉原色（由 OreView 画），也返回 false。</summary>
        internal static bool Tile(FineGrid g, LevelSnapshot s, int tile, int rx, int ry, Color32 orig, out Color32 c)
        {
            c = orig;
            if (tile == Meteorites.Tile) return false;
            int sx = Cell(rx), sy = Cell(ry), lx = Mod(rx, Px), ly = Mod(ry, Px);
            bool u = g.Solid(sx, sy + 1), d = g.Solid(sx, sy - 1), l = g.Solid(sx - 1, sy), r = g.Solid(sx + 1, sy);
            byte[] fr = Frame(tile, Px, OreView.Frame(u, d, l, r, LevelPixel.Hash(sx, sy, 9) % 3) * 18);
            if (fr == null) return false;
            bool lit = LevelPixel.Lit(orig);
            if ((lx == 0 && !l) || (lx == Px - 1 && !r) || (ly == 0 && !d) || (ly == Px - 1 && !u)) c = LevelPixel.Encode(0, 0, lit);
            else c = Encode(s, 0, fr[((Px - 1 - ly) * Px + lx) * 2], lit);
            return true;
        }

        internal static Color32 Wall(FineGrid g, LevelSnapshot s, int rx, int ry, Color32 under)
        {
            int sx = Cell(rx), sy = Cell(ry), lx = Mod(rx, Px), ly = Mod(ry, Px);
            Color32 c;
            if (WallAt(g, sx, sy, out _)) return WallPixel(g, s, sx, sy, rx, ry, under, out c) ? c : under;
            int nx = lx < Overhang ? sx - 1 : sx + 1, ny = ly < Overhang ? sy - 1 : sy + 1;
            if (WallPixel(g, s, nx, sy, rx, ry, under, out c) || WallPixel(g, s, sx, ny, rx, ry, under, out c) || WallPixel(g, s, nx, ny, rx, ry, under, out c)) return c;
            return under;
        }

        private static bool WallPixel(FineGrid g, LevelSnapshot s, int sx, int sy, int rx, int ry, Color32 under, out Color32 c)
        {
            c = under;
            if (!WallAt(g, sx, sy, out int wall) || g.Solid(sx, sy)) return false;
            int x = rx - sx * Px + Overhang, y = WallPx - 1 - (ry - sy * Px + Overhang);
            if (x < 0 || y < 0 || x >= WallPx || y >= WallPx) return false;
            Vector2Int f = FramePx(HasWall(g, sx, sy + 1), HasWall(g, sx, sy - 1), HasWall(g, sx - 1, sy), HasWall(g, sx + 1, sy), sx, g.Height - 1 - sy);
            byte[] fr = Frame(-wall, WallPx, f);
            int i = (y * WallPx + x) * 2;
            if (fr == null || fr[i + 1] < 128) return false;
            c = Encode(s, 1, fr[i], LevelPixel.Lit(under));
            return true;
        }

        private static bool WallAt(FineGrid g, int sx, int sy, out int wall)
        {
            wall = 0;
            return sx >= 0 && sy >= 0 && sx < g.Width && sy < g.Height && g.Walls.TryGetValue(g.SubIndex(sx, sy), out wall);
        }

        private static readonly int[][] FrameTable =
        {
            new[] { 9, 3, 10, 3, 11, 3 }, new[] { 6, 3, 7, 3, 8, 3 }, new[] { 12, 0, 12, 1, 12, 2 }, new[] { 1, 4, 3, 4, 5, 4 },
            new[] { 9, 0, 9, 1, 9, 2 }, new[] { 0, 4, 2, 4, 4, 4 }, new[] { 6, 4, 7, 4, 8, 4 }, new[] { 1, 2, 2, 2, 3, 2 },
            new[] { 6, 0, 7, 0, 8, 0 }, new[] { 5, 0, 5, 1, 5, 2 }, new[] { 1, 3, 3, 3, 5, 3 }, new[] { 4, 0, 4, 1, 4, 2 },
            new[] { 0, 3, 2, 3, 4, 3 }, new[] { 0, 0, 0, 1, 0, 2 }, new[] { 1, 0, 2, 0, 3, 0 }, new[] { 1, 1, 2, 1, 3, 1 },
            new[] { 6, 1, 7, 1, 8, 1 }, new[] { 6, 2, 7, 2, 8, 2 }, new[] { 10, 0, 10, 1, 10, 2 }, new[] { 11, 0, 11, 1, 11, 2 },
        };
        private static readonly int[,] CenterFrames = { { 2, 0, 0 }, { 0, 1, 4 }, { 0, 3, 0 } };

        private static Vector2Int FramePx(bool up, bool down, bool left, bool right, int i, int j)
        {
            int index = (up ? 1 : 0) | (left ? 2 : 0) | (right ? 4 : 0) | (down ? 8 : 0);
            if (index == 15) index += CenterFrames[i % 3, j % 3];
            int v = LevelPixel.Hash(i, j, 11) % 3;
            int[] f = FrameTable[index];
            return new Vector2Int(f[v * 2] * WallStride, f[v * 2 + 1] * WallStride);
        }

        private static bool HasWall(FineGrid g, int sx, int sy) => sx >= 0 && sy >= 0 && sx < g.Width && sy < g.Height && g.Walls.ContainsKey(g.SubIndex(sx, sy));

        private static int Group(float t) => t < 0.25f ? 0 : t < 0.7f ? 1 : 2;

        private static Color32 Encode(LevelSnapshot s, int kind, byte t255, bool lit)
        {
            byte[] lut = s.Codes?.Lut[kind * 2 + (lit ? 1 : 0)];
            if (lut != null) return new Color32(lut[t255], 0, 0, 255);
            float t = t255 / 255f;
            return LevelPixel.Encode((kind == 0 ? 0 : WallDepth) + Mathf.RoundToInt((1f - t) * (kind == 0 ? BlockSpan : WallSpan)), Group(t), lit);
        }

        private static int Cell(int v) => v >= 0 ? v / Px : (v - Px + 1) / Px;
        private static int Mod(int v, int m) => ((v % m) + m) % m;

        private static byte[] Frame(int kind, int size, Vector2Int at)
        {
            if (!Sheets.TryGetValue(kind, out Sheet s)) Sheets[kind] = s = Load(kind > 0 ? "Images/Tiles_" + kind : "Images/Wall_" + -kind);
            if (s == null) return null;
            int key = at.y * 4096 + at.x;
            if (!s.Frames.TryGetValue(key, out byte[] fr)) s.Frames[key] = fr = Shrink(s, at.x, at.y, size);
            return fr;
        }

        private static Sheet Load(string asset)
        {
            Texture2D tex = Core.Textures.Load(asset);
            if (tex == null) return null;
            var s = new Sheet { Pixels = tex.GetPixels32(), W = tex.width, H = tex.height };
            var lum = new List<float>();
            foreach (Color32 c in s.Pixels) if (c.a >= 128) lum.Add(Luma(c));
            if (lum.Count == 0) return null;
            lum.Sort();
            s.Lo = lum[lum.Count * 5 / 100];
            s.Hi = Mathf.Max(s.Lo + 1f, lum[lum.Count * 95 / 100]);
            return s;
        }

        private static float Luma(Color c) => c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;

        private static byte[] Shrink(Sheet s, int fx, int fy, int n)
        {
            const float k = 1.6f;
            var o = new byte[n * n * 2];
            for (int oy = 0; oy < n; oy++)
                for (int ox = 0; ox < n; ox++)
                {
                    float l = 0f, a = 0f, wsum = 0f;
                    float y0 = oy * k, y1 = (oy + 1) * k, x0 = ox * k, x1 = (ox + 1) * k;
                    for (int y = (int)y0; y < Mathf.CeilToInt(y1); y++)
                        for (int x = (int)x0; x < Mathf.CeilToInt(x1); x++)
                        {
                            float wt = (Mathf.Min(x + 1, x1) - Mathf.Max(x, x0)) * (Mathf.Min(y + 1, y1) - Mathf.Max(y, y0));
                            int px = fx + x, py = fy + y;
                            if (wt <= 0f || px >= s.W || py >= s.H) continue;
                            Color32 c = s.Pixels[(s.H - 1 - py) * s.W + px];
                            float ca = c.a / 255f * wt;
                            l += Luma(c) * ca; a += ca; wsum += wt;
                        }
                    int i = (oy * n + ox) * 2;
                    if (a > 0f) o[i] = (byte)Mathf.Clamp((l / a - s.Lo) / (s.Hi - s.Lo) * 255f, 0f, 255f);
                    o[i + 1] = wsum > 0f ? (byte)Mathf.Clamp(a / wsum * 255f, 0f, 255f) : (byte)0;
                }
            return o;
        }
    }
}
