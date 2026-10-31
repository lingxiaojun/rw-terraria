using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 相机当前的原始关卡图，所有改动都从它重新合成。单屏 1400×800；整间房拼成一张图时（SBCameraScroll）为全房尺寸。
    internal class LevelSnapshot
    {
        internal const int ScreenW = 1400, ScreenH = 800;

        internal readonly Room Room;
        internal readonly int CamX, CamY;
        internal readonly int W, H;
        /// <summary>各机位的最上一行是贴花调色板，不能写：单屏时即第 H-1 行，拼图时为每屏一段（x0, x1, 行）。</summary>
        internal readonly List<Vector3Int> PaletteRows;
        internal int WritableH => PaletteRows == null ? H - 1 : H;
        internal readonly Color32[] Pixels;
        internal readonly Dictionary<int, int> BackgroundSource = new Dictionary<int, int>();
        private readonly Dictionary<int, bool> _cleanAir = new Dictionary<int, bool>();
        internal TerraBake.Codes Codes;
        internal System.Threading.Tasks.Task<Decorations.Owners> DecorOwners;

        /// <summary>screens：拼图里各屏左下角在图中的位置；单屏为 null。</summary>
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
            // 拼图按机位顺序叠放，被后面的屏盖住的那段不再是调色板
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
