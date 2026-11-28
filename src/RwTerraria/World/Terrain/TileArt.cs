using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 按细网格重新合成一个格的关卡图编码（而非颜色），以跟随房间调色板。
    internal static class TileArt
    {
        private const int RimWidth = 5, BevelWidth = 2, SourceRadius = 12, MaxDugDepth = 14, FarDepth = 20;

        internal static void Paint(FineGrid g, LevelSnapshot s, int tx, int ty, Color32[] block)
        {
            int src = BackgroundSourceFor(g, s, tx, ty);
            bool chopped = g.RemovedBeams.Contains(g.Index(tx, ty));
            bool floorRemoved = g.RemovedFloors.Contains(g.Index(tx, ty));
            bool wallGone = g.RemovedWalls.Contains(g.Index(tx, ty));
            for (int py = 0; py < 20; py++)
                for (int px = 0; px < 20; px++)
                {
                    int rx = tx * 20 + px, ry = ty * 20 + py;
                    int sx = rx / 10, sy = ry / 10;
                    bool cur = g.PixelSolid(rx, ry), orig = g.OrigSolid(sx, sy);
                    Color32 c = s.At(rx, ry);
                    if (cur && orig && !g.Placed.ContainsKey(g.SubIndex(sx,sy))) c = Bevel(g, rx, ry, c);
                    else if (!cur && orig) c = Rim(g, rx, ry, Background(rx, ry));
                    else if (cur)
                    {
                        c = g.Placed.TryGetValue(g.SubIndex(sx, sy), out int tile) && TerraBake.Tile(g, s, tile, rx, ry, c, out Color32 baked) ? baked : Block(g, s, rx, ry);
                        if (ShapeEdge(g, rx, ry)) c = LevelPixel.Encode(0, 0, LevelPixel.Lit(c));
                    }
                    else if (floorRemoved && !LevelPixel.IsSky(c) && LevelPixel.Depth(c) < Decorations.NearDepth) c = Decorations.Fill(g, s, src, rx, ry);
                    else if (chopped && !floorRemoved && src >= 0) c = s.At(src % g.TilesW * 20 + Mod(rx, 20), src / g.TilesW * 20 + Mod(ry, 20));
                    else if (Decorations.IsDetached(g, s, rx, ry) || wallGone && Decorations.IsDecor(g, s, rx, ry)) c = Decorations.Fill(g, s, src, rx, ry);
                    if (!cur && (wallGone || Decorations.WallGone(g, s, rx, ry))) c = Behind(s, src, g.TilesW, rx, ry, c);
                    if (!cur) c = s.ShadeByPlaced(g, c, rx, ry);
                    if (!cur) c = Rod(g, s, tx, ty, px, py, City.PlacedLook.Furniture(g, s, rx, ry, TerraBake.Wall(g, s, rx, ry, c)));
                    block[py * 20 + px] = City.Structures.Apply(g, s, rx, ry, c);
                }
        }

        private static bool ShapeEdge(FineGrid g, int rx, int ry) =>
            g.Shapes.ContainsKey(g.SubIndex(Cell(rx), Cell(ry))) && (!g.PixelSolid(rx + 1, ry) || !g.PixelSolid(rx - 1, ry) || !g.PixelSolid(rx, ry + 1) || !g.PixelSolid(rx, ry - 1));

        private static Color32 Rod(FineGrid g, LevelSnapshot s, int tx, int ty, int px, int py, Color32 c)
        {
            int index=g.Index(tx,ty);
            g.PlacedBeams.TryGetValue(index,out int rods);
            if(g.RemovedFloors.Contains(index))rods=g.Rods(tx,ty);
            if(rods==0)return c;
            int junction=Items.BeamBuilding.JunctionShape(g,tx*2+px/10,ty*2+py/10);
            if(junction!=0)return City.PlacedLook.BeamConnector(s,junction,px%10,py%10,tx*20+px,ty*20+py,c);
            bool cross = rods == (FineGrid.VBeam | FineGrid.HBeam);
            for (int rod = FineGrid.VBeam; rod <= FineGrid.HBeam; rod++)
                if ((rods & rod) != 0 && City.Structures.RodPixel(s, rod == FineGrid.VBeam, cross, tx, ty, px, py, c, out Color32 r)) return r;
            return c;
        }

        private static int Cell(int v) => v >= 0 ? v / 10 : (v - 9) / 10;
        private static bool SolidPx(FineGrid g, int rx, int ry) => g.PixelSolid(rx, ry);
        private static bool DugPx(FineGrid g, int rx, int ry) => !g.PixelSolid(rx, ry) && g.OrigSolid(Cell(rx), Cell(ry));
        private static int Mod(int v, int m) => ((v % m) + m) % m;

        private static Color32 Background(int rx, int ry) =>
            LevelPixel.Encode(MaxDugDepth - LevelPixel.Hash(rx >> 1, ry >> 1, 5) % 3, 1, false);

        private static Color32 Behind(LevelSnapshot s, int src, int tilesW, int rx, int ry, Color32 c)
        {
            int depth = LevelPixel.Depth(c);
            if (depth < Decorations.NearDepth || depth >= FarDepth) return c;
            if (src >= 0)
            {
                Color32 far = s.At(src % tilesW * 20 + Mod(rx, 20), src / tilesW * 20 + Mod(ry, 20));
                if (LevelPixel.Depth(far) >= FarDepth) return far;
            }
            return LevelPixel.Encode(FarDepth + 2 + LevelPixel.Hash(rx / 3, ry / 3, 6) % 3, 1, false);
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

        private static Color32 Block(FineGrid g, LevelSnapshot s, int rx, int ry)
        {
            int lx = Mod(rx, 10), ly = Mod(ry, 10);
            bool lit = s.PlacedLit(rx, ry);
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
            bool wall = g.NaturalWall(tx * 2, ty * 2);
            int key = g.Index(tx, ty) * 2 + (wall ? 1 : 0);
            if (!s.BackgroundSource.TryGetValue(key, out int src))
                s.BackgroundSource[key] = src = FindSource(g, s, tx, ty, wall);
            return src;
        }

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
