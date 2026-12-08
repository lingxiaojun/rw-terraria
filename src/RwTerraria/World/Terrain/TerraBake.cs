using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 把泰拉方块/墙贴图烘焙成关卡图编码，颜色交给房间调色板。
    internal static class TerraBake
    {
        private const int Px = 10, WallPx = 20, Overhang = 5, MinRange = 12, WallStride = 36;
        private const float ShadeShare = 0.55f;

        private class Sheet
        {
            internal Color32[] Pixels;
            internal int W, H;
            internal float Lo, Hi;
            internal readonly Dictionary<int, byte[]> Frames = new Dictionary<int, byte[]>();
        }

        private static readonly Dictionary<int, Sheet> Sheets = new Dictionary<int, Sheet>();

        internal sealed class Codes
        {
            internal Texture2D Palette, FadeA, FadeB;
            internal float Rain;
            private readonly Dictionary<int, byte[]> _spans = new Dictionary<int, byte[]>();
            /// <summary>画格时是否用到了调色板。</summary>
            internal bool Asked;

            internal byte[] Span(int d0, int d1, bool lit, bool dim = true)
            {
                Asked = true;
                int key = d0 << 9 | d1 << 2 | (dim ? 2 : 0) | (lit ? 1 : 0);
                if (_spans.TryGetValue(key, out byte[] lut)) return lut;
                Texture2D a = FadeA, b = FadeB;
                float rain = Rain;
                lut = a != null ? Lut2((d, g) => FadeLum(a, d, g, lit, rain), (d, g) => FadeLum(b, d, g, lit, rain), d0, d1, lit)
                    : Palette == null ? null : TerraBake.Lut(Palette, d0, d1, lit);
                if (lut != null && !lit && dim)
                {
                    var dark = new byte[lut.Length];
                    for (int v = 0; v < dark.Length; v++) dark[v] = lut[Mathf.RoundToInt(v * ShadeShare)];
                    lut = dark;
                }
                return _spans[key] = lut;
            }

            /// <summary>已算过的各段换成另一套调色板后是否不变。</summary>
            internal bool Matches(Codes other)
            {
                foreach (KeyValuePair<int, byte[]> k in _spans)
                {
                    byte[] a = k.Value, b = other.Span(k.Key >> 9, k.Key >> 2 & 127, (k.Key & 1) != 0, (k.Key & 2) != 0);
                    if (a == null || b == null ? a != b : !System.Linq.Enumerable.SequenceEqual(a, b)) return false;
                }
                return true;
            }
        }

        internal static Codes CodesFor(RoomCamera cam)
        {
            var c = new Codes { Palette = cam.currentPalette.texture };
            if (c.Palette != null && cam.room?.roomSettings.fadePalette != null && cam.paletteB > -1 && cam.fadeTexA != null && cam.fadeTexB != null)
            {
                c.FadeA = cam.fadeTexA;
                c.FadeB = cam.fadeTexB;
                c.Rain = cam.DarkPalette;
            }
            return c;
        }

        private static readonly Dictionary<int, Texture2D> PaletteFiles = new Dictionary<int, Texture2D>();
        private static Texture2D _predicted;

        /// <summary>推算换房后的调色板（只算画格读的深度色），供预画用。</summary>
        internal static Codes Predict(Room room)
        {
            RoomSettings rs = room.roomSettings;
            float dark = rs.DangerType == RoomRain.DangerType.None ? 0f : room.world.rainCycle.RainDarkPalette * rs.RainIntensity;
            Texture2D a = PaletteFile(rs.Palette);
            if (a == null) return new Codes();
            if (rs.fadePalette != null) return PaletteFile(rs.fadePalette.palette) is Texture2D b ? new Codes { Palette = a, FadeA = a, FadeB = b, Rain = dark } : new Codes();
            // 同时只预画一间房，所以共用一张
            Texture2D p = _predicted ?? (_predicted = new Texture2D(32, 8, TextureFormat.ARGB32, false));
            for (int x = 0; x < 32; x++)
                for (int y = 0; y < 8; y++) p.SetPixel(x, y, Color.Lerp(a.GetPixel(x, y + 8), a.GetPixel(x, y), dark));
            return new Codes { Palette = p };
        }

        private static Texture2D PaletteFile(int pal)
        {
            if (PaletteFiles.TryGetValue(pal, out Texture2D t)) return t;
            string path = AssetManager.ResolveFilePath("palettes" + System.IO.Path.DirectorySeparatorChar + "palette" + pal.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png");
            t = new Texture2D(32, 16, TextureFormat.ARGB32, false);
            try { AssetManager.SafeWWWLoadTexture(ref t, "file:///" + path, false, true); }
            catch (System.Exception) { Object.Destroy(t); t = null; }
            return PaletteFiles[pal] = t;
        }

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

        // 调色板原图 32×16：上 8 行常态、下 8 行下雨
        private static float FadeLum(Texture2D tex, int depth, int group, bool lit, float rain)
        {
            int row = lit ? 3 + group : group;
            return Luma(Color.Lerp(tex.GetPixel(depth, 8 + row), tex.GetPixel(depth, row), rain)) * 255f;
        }

        private static float PaletteLum(Texture2D palette, int depth, int group, bool lit) => Luma(palette.GetPixel(depth, lit ? 3 + group : group)) * 255f;

        internal static bool Tile(FineGrid g, LevelSnapshot s, int tile, int rx, int ry, Color32 orig, out Color32 c)
        {
            c = orig;
            if (tile == Meteorites.Tile) return false;
            if(Items.BuildingItems.BlockItem(tile)>0){c=City.PlacedLook.BuildingBlock(g,s,tile,rx,ry,orig);return true;}
            int sx = Cell(rx), sy = Cell(ry), lx = Mod(rx, Px), ly = Mod(ry, Px);
            bool u = g.Solid(sx, sy + 1), d = g.Solid(sx, sy - 1), l = g.Solid(sx - 1, sy), r = g.Solid(sx + 1, sy);
            byte[] fr = Frame(tile, Px, OreView.Frame(u, d, l, r, LevelPixel.Hash(sx, sy, 9) % 3) * 18);
            if (fr == null) return false;
            bool lit = s.PlacedLit(rx, ry);
            if ((lx == 0 && !l) || (lx == Px - 1 && !r) || (ly == 0 && !d) || (ly == Px - 1 && !u)) c = LevelPixel.Encode(0, 0, lit);
            else c = City.PlacedLook.Block(s, tile, fr[((Px - 1 - ly) * Px + lx) * 2], rx, ry, orig);
            return true;
        }

        internal static Color32 Wall(FineGrid g, LevelSnapshot s, int rx, int ry, Color32 under)
        {
            int sx = Cell(rx), sy = Cell(ry), lx = Mod(rx, Px), ly = Mod(ry, Px);
            Color32 c;
            if(WallAt(g,sx,sy,out int buildingWall) && Items.BuildingItems.WallItem(buildingWall)>0)return City.PlacedLook.BuildingWall(s,buildingWall,rx,ry,under);
            if (WallAt(g, sx, sy, out _)) return WallPixel(g, s, sx, sy, rx, ry, under, out c) ? c : under;
            int nx = lx < Overhang ? sx - 1 : sx + 1, ny = ly < Overhang ? sy - 1 : sy + 1;
            if (WallPixel(g, s, nx, sy, rx, ry, under, out c) || WallPixel(g, s, sx, ny, rx, ry, under, out c) || WallPixel(g, s, nx, ny, rx, ry, under, out c)) return c;
            return under;
        }

        private static bool WallPixel(FineGrid g, LevelSnapshot s, int sx, int sy, int rx, int ry, Color32 under, out Color32 c)
        {
            c = under;
            if (!WallAt(g, sx, sy, out int wall) || g.Solid(sx, sy) && !g.Shapes.ContainsKey(g.SubIndex(sx, sy))) return false;
            int x = rx - sx * Px + Overhang, y = WallPx - 1 - (ry - sy * Px + Overhang);
            if (x < 0 || y < 0 || x >= WallPx || y >= WallPx) return false;
            Vector2Int f = FramePx(HasWall(g, sx, sy + 1), HasWall(g, sx, sy - 1), HasWall(g, sx - 1, sy), HasWall(g, sx + 1, sy), sx, g.Height - 1 - sy);
            byte[] fr = Frame(-wall, WallPx, f);
            int i = (y * WallPx + x) * 2;
            if (fr == null || fr[i + 1] < 128) return false;
            c = City.PlacedLook.Wall(s, wall, rx, ry, under);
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
