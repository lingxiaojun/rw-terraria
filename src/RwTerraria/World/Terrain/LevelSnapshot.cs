using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 相机当前的原始关卡图，所有改动都从它重新合成。
    internal class LevelSnapshot
    {
        internal const int ScreenW = 1400, ScreenH = 800;

        internal readonly Room Room;
        internal readonly int CamX, CamY;
        internal readonly int W, H;
        /// <summary>各机位的最上一行是贴花调色板，不能写。</summary>
        internal readonly List<Vector3Int> PaletteRows;
        internal int WritableH => PaletteRows == null ? H - 1 : H;
        internal readonly Color32[] Pixels;
        internal readonly Dictionary<int, int> BackgroundSource = new Dictionary<int, int>();
        private readonly Dictionary<int, bool> _cleanAir = new Dictionary<int, bool>();
        private readonly Dictionary<int, bool> _nearLit = new Dictionary<int, bool>();
        private static readonly int[] NearX = { 0, -1, 1, 0 }, NearY = { -1, 0, 0, 1 };
        internal TerraBake.Codes Codes;
        internal System.Threading.Tasks.Task<Decorations.Owners> DecorOwners;
        internal bool SupportLost;
        internal readonly HashSet<int> DetachSeen = new HashSet<int>();
        internal bool Restoring;

        internal LevelSnapshot(Room room, Vector2Int origin, int w, int h, Color32[] pixels, List<Vector2Int> screens)
        {
            Room = room;
            CamX = origin.x;
            CamY = origin.y;
            W = w;
            H = h;
            Pixels = pixels;
            if (screens == null) return;
            PaletteRows = new List<Vector3Int>();
            for (int i = 0; i < screens.Count; i++)
            {
                int row = screens[i].y + ScreenH - 1;
                if (row < 0 || row >= H) continue;
                var spans = new List<Vector2Int> { new Vector2Int(Mathf.Max(0, screens[i].x), Mathf.Min(W, screens[i].x + ScreenW)) };
                for (int j = i + 1; j < screens.Count; j++)
                {
                    Vector2Int o = screens[j];
                    if (row < o.y || row >= o.y + ScreenH) continue;
                    var rest = new List<Vector2Int>();
                    foreach (Vector2Int s in spans)
                    {
                        if (o.x > s.x) rest.Add(new Vector2Int(s.x, Mathf.Min(s.y, o.x)));
                        if (o.x + ScreenW < s.y) rest.Add(new Vector2Int(Mathf.Max(s.x, o.x + ScreenW), s.y));
                    }
                    spans = rest;
                }
                foreach (Vector2Int s in spans)
                    if (s.x < s.y) PaletteRows.Add(new Vector3Int(s.x, s.y, row));
            }
        }

        internal bool InImage(int rx, int ry) => rx - CamX >= 0 && rx - CamX < W && ry - CamY >= 0 && ry - CamY < WritableH;

        internal Color32 At(int rx, int ry)
        {
            int ix = Mathf.Clamp(rx - CamX, 0, W - 1), iy = Mathf.Clamp(ry - CamY, 0, WritableH - 1);
            return Pixels[iy * W + ix];
        }

        internal bool NearLit(int rx, int ry)
        {
            int key = rx / 20 + ry / 20 * 4096;
            if (_nearLit.TryGetValue(key, out bool lit)) return lit;
            int cx = rx / 20 * 20 + 10, cy = ry / 20 * 20 + 10;
            for (int r = 10; r <= 600; r += 10)
                for (int i = 0; i < 4; i++)
                {
                    int x = cx + NearX[i] * r, y = cy + NearY[i] * r;
                    if (!InImage(x, y) || LevelPixel.Depth(At(x, y)) >= 20) continue;
                    return _nearLit[key] = LevelPixel.Lit(At(x, y));
                }
            return _nearLit[key] = true;
        }

        private System.Threading.Tasks.Task<bool[]> _light;
        private const int SmallShadow = 20, CoverStep = 3;

        internal System.Threading.Tasks.Task<bool[]> Light => _light ?? (_light = System.Threading.Tasks.Task.Run(() =>
        {
            var lit = new bool[W * WritableH];
            for (int i = 0; i < lit.Length; i++) lit[i] = LevelPixel.IsSky(Pixels[i]) || LevelPixel.Lit(Pixels[i]);
            return Box(Box(lit, true), false);
        }));

        internal bool LightReady => _light == null || _light.IsCompleted;

        internal bool PlacedLit(int rx, int ry)
        {
            FineGrid g = FineGrid.For(Room);
            return !Indoor(g, rx, ry) && AreaLit(rx, ry) && !Covered(g, rx, ry, false);
        }

        private static bool Indoor(FineGrid g, int rx, int ry) =>
            rx >= 0 && ry >= 0 && rx < g.Width * 10 && ry < g.Height * 10 && !g.PixelSolid(rx, ry)
            && g.Walls.TryGetValue(g.SubIndex(rx / 10, ry / 10), out int wall) && wall != Items.BuildingItems.RailWallType;

        internal Color32 ShadeByPlaced(FineGrid g, Color32 c, int rx, int ry)
        {
            if (g.Placed.Count == 0 || !LevelPixel.Lit(c) || LevelPixel.Depth(c) < Decorations.NearDepth || !Covered(g, rx, ry, true)) return c;
            c.r -= 90;
            return c;
        }

        // 闭运算抹掉窄影子：那是背景物件投在更深处的影子，不该印到放在前面的东西上。
        private bool AreaLit(int rx, int ry)
        {
            int x = rx - CamX, y = ry - CamY;
            if (x < 0 || y < 0 || x >= W || y >= WritableH) return NearLit(rx, ry);
            return Light.Result[y * W + x];
        }

        private bool[] Box(bool[] src, bool any)
        {
            int h = WritableH, w = W + 1, r = SmallShadow;
            var sum = new int[w * (h + 1)];
            for (int y = 0; y < h; y++)
                for (int x = 0, row = 0; x < W; x++)
                {
                    if (src[y * W + x]) row++;
                    sum[(y + 1) * w + x + 1] = sum[y * w + x + 1] + row;
                }
            var dst = new bool[src.Length];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < W; x++)
                {
                    int x0 = Mathf.Max(x - r, 0), x1 = Mathf.Min(x + r + 1, W), y0 = Mathf.Max(y - r, 0), y1 = Mathf.Min(y + r + 1, h);
                    int on = sum[y1 * w + x1] - sum[y0 * w + x1] - sum[y1 * w + x0] + sum[y0 * w + x0];
                    dst[y * W + x] = any ? on > 0 : on == (x1 - x0) * (y1 - y0);
                }
            return dst;
        }

        /// <summary>雨世界的影子每深一层沿 lightAngle 偏一步、最深 30 层。</summary>
        internal static int ShadowReach(Room room) => Mathf.Clamp(Mathf.RoundToInt(room.lightAngle.magnitude * 30f), 60, 240);

        internal static Vector2 ToLight(Room room)
        {
            Vector2 v = new Vector2(-room.lightAngle.x, room.lightAngle.y).normalized;
            return v == Vector2.zero ? Vector2.up : v;
        }

        private bool Covered(FineGrid g, int rx, int ry, bool placedOnly)
        {
            Vector2 toLight = ToLight(Room);
            int reach = ShadowReach(Room), d = CoverStep;
            while (d < reach && g.PixelSolid(rx + Mathf.RoundToInt(toLight.x * d), ry + Mathf.RoundToInt(toLight.y * d))) d += CoverStep;
            for (; d <= reach; d += CoverStep)
            {
                int x = rx + Mathf.RoundToInt(toLight.x * d), y = ry + Mathf.RoundToInt(toLight.y * d);
                if (g.PixelSolid(x, y) && (!placedOnly || x >= 0 && y >= 0 && g.Placed.ContainsKey(g.SubIndex(x / 10, y / 10)))) return true;
            }
            return false;
        }

        internal bool IsCleanAir(FineGrid g, int x, int y)
        {
            int key = g.Index(x, y);
            if (_cleanAir.TryGetValue(key, out bool clean)) return clean;
            return _cleanAir[key] = CheckCleanAir(g, x, y);
        }

        private bool CheckCleanAir(FineGrid g, int x, int y)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (!g.InTiles(x + dx, y + dy) || g.OrigTerrain(x + dx, y + dy) != Room.Tile.TerrainType.Air) return false;
            Room.Tile t = g.Room.Tiles[x, y];
            if (t.verticalBeam || t.horizontalBeam) return false;
            if (!InImage(x * 20, y * 20) || !InImage(x * 20 + 19, y * 20 + 19)) return false;
            for (int py = 0; py < 20; py += 2)
                for (int px = 0; px < 20; px += 2)
                {
                    Color32 c = At(x * 20 + px, y * 20 + py);
                    if (LevelPixel.Depth(c) < 8 || c.g != 0) return false;
                }
            return true;
        }
    }
}
