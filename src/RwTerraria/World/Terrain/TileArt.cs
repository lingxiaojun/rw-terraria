using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 按细网格重新合成一个格（20×20px）的关卡图编码而非颜色，以跟随房间调色板。
    internal static class TileArt
    {
        private const int RimWidth = 5, BevelWidth = 2, SourceRadius = 12, MaxDugDepth = 14;

        internal static void Paint(FineGrid g, LevelSnapshot s, int tx, int ty, Color32[] block)
        {
            int src = BackgroundSourceFor(g, s, tx, ty);
            bool chopped = g.RemovedBeams.Contains(g.Index(tx, ty));
            for (int py = 0; py < 20; py++)
                for (int px = 0; px < 20; px++)
                {
                    int rx = tx * 20 + px, ry = ty * 20 + py;
                    int sx = rx / 10, sy = ry / 10;
                    bool cur = g.Solid(sx, sy), orig = g.OrigSolid(sx, sy);
                    Color32 c = s.At(rx, ry);
                    if (cur && orig) c = Bevel(g, rx, ry, c);
                    else if (!cur && orig) c = Rim(g, rx, ry, Background(g, s, src, rx, ry));
                    else if (cur) c = g.Placed.TryGetValue(g.SubIndex(sx, sy), out int tile) && TerraBake.Tile(g, s, tile, rx, ry, c, out Color32 baked) ? baked : Block(g, rx, ry, c);
                    else if (chopped && src >= 0) c = s.At(src % g.TilesW * 20 + Mod(rx, 20), src / g.TilesW * 20 + Mod(ry, 20));
                    else if (Decorations.IsDetached(g, s, rx, ry)) c = Decorations.Fill(g, s, src, rx, ry);
                    if (!cur) c = TerraBake.Wall(g, s, rx, ry, c);
                    block[py * 20 + px] = c;
                }
        }

        private static int Cell(int v) => v >= 0 ? v / 10 : (v - 9) / 10;
        private static bool SolidPx(FineGrid g, int rx, int ry) => g.Solid(Cell(rx), Cell(ry));
        private static bool DugPx(FineGrid g, int rx, int ry) => !g.Solid(Cell(rx), Cell(ry)) && g.OrigSolid(Cell(rx), Cell(ry));
        private static int Mod(int v, int m) => ((v % m) + m) % m;

        // 挖开处统一画成阴影，否则复制来的受光背景会亮得像没挖进去
        private static Color32 Background(FineGrid g, LevelSnapshot s, int src, int rx, int ry)
        {
            Color32 c;
            if (src >= 0)
                c = s.At(src % g.TilesW * 20 + Mod(rx, 20), src / g.TilesW * 20 + Mod(ry, 20));
            else
                c = LevelPixel.Encode(12 + LevelPixel.Hash(rx / 3, ry / 3) % 4, 1, false);
            int depth = Mathf.Min(LevelPixel.Depth(c), MaxDugDepth) - LevelPixel.Hash(rx >> 1, ry >> 1, 5) % 3;
            return LevelPixel.WithDepth(c, depth, LevelPixel.IsSky(c) ? 1 : LevelPixel.Group(c), false);
        }

        private static Color32 Rim(FineGrid g, int rx, int ry, Color32 c)
        {
            int d = 0;
            for (int i = 1; i <= RimWidth && d == 0; i++)
                if (SolidPx(g, rx + i, ry) || SolidPx(g, rx - i, ry) || SolidPx(g, rx, ry + i) || SolidPx(g, rx, ry - i)) d = i;
            if (d == 0) return c;
            int t = d - 1 + LevelPixel.Hash(rx, ry, 1) % 3 - 1;
            if (t >= RimWidth) return c;
            int depth = Mathf.Min(LevelPixel.Depth(c), 25);
            return LevelPixel.WithDepth(c, Mathf.Max(0, depth * t / RimWidth), LevelPixel.IsSky(c) ? 1 : LevelPixel.Group(c), false);
        }

        private static Color32 Bevel(FineGrid g, int rx, int ry, Color32 c)
        {
            for (int i = 1; i <= BevelWidth; i++)
                if (DugPx(g, rx + i, ry) || DugPx(g, rx - i, ry) || DugPx(g, rx, ry + i) || DugPx(g, rx, ry - i))
                    return i == 1 || LevelPixel.Hash(rx, ry, 2) < 128 ? LevelPixel.Encode(0, 2, LevelPixel.Lit(c)) : c;
            return c;
        }

        private static Color32 Block(FineGrid g, int rx, int ry, Color32 orig)
        {
            int lx = Mod(rx, 10), ly = Mod(ry, 10);
            bool lit = LevelPixel.Lit(orig);
            if ((lx == 0 && !SolidPx(g, rx - 1, ry)) || (lx == 9 && !SolidPx(g, rx + 1, ry)) ||
                (ly == 0 && !SolidPx(g, rx, ry - 1)) || (ly == 9 && !SolidPx(g, rx, ry + 1)))
                return LevelPixel.Encode(0, 0, lit);
            if (ly == 8 && !SolidPx(g, rx, ry + 2)) return LevelPixel.Encode(1, 2, lit);
            if (lx == 0 || ly == 0) return LevelPixel.Encode(1, 0, lit);
            int n = LevelPixel.Hash(rx, ry, 3);
            return LevelPixel.Encode(n < 40 ? 3 : n < 200 ? 4 : 5, 1, lit);
        }

        private static int BackgroundSourceFor(FineGrid g, LevelSnapshot s, int tx, int ty)
        {
            int key = g.Index(tx, ty);
            if (!s.BackgroundSource.TryGetValue(key, out int src))
                s.BackgroundSource[key] = src = FindSource(g, s, tx, ty, WantsWall(g, tx, ty));
            return src;
        }

        // 实心格不带 wallbehind 标记，挖开一律视为背后有墙
        private static bool WantsWall(FineGrid g, int tx, int ty) =>
            g.OrigTerrain(tx, ty) == Room.Tile.TerrainType.Solid || g.Room.Tiles[tx, ty].wallbehind;

        private static int FindSource(FineGrid g, LevelSnapshot s, int tx, int ty, bool wall)
        {
            int best = -1, bestScore = int.MaxValue;
            for (int dx = -SourceRadius; dx <= SourceRadius; dx++)
                for (int dy = -SourceRadius; dy <= SourceRadius; dy++)
                {
                    int x = tx + dx, y = ty + dy;
                    if (!g.InTiles(x, y) || g.Room.Tiles[x, y].wallbehind != wall || !s.IsCleanAir(g, x, y)) continue;
                    int score = (dx * dx + dy * dy) * 16 + LevelPixel.Hash(tx * 7 + x, ty * 13 + y, 4) % 64;
                    if (score < bestScore) { bestScore = score; best = g.Index(x, y); }
                }
            return best;
        }
    }
}
