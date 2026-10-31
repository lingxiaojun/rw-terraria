using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 依附装饰随支撑消失：近层（深度 < NearDepth）装饰像素在拍快照时一次性归属于 8 连通测地距离最近的支撑（原实心、杆子、平台），
    // 之后玩家挖掉或砍掉某支撑，归属它的装饰即脱落，用最近背景像素补上。
    internal static class Decorations
    {
        internal const int NearDepth = 10;
        private const int FillReach = 24, Unowned = -1, AlwaysKept = -2, BeamBase = -10;

        // 每个图内像素的归属：Unowned 不是装饰；AlwaysKept 平台或图边；≥0 原实心小格；≤ BeamBase 杆子所在格
        internal sealed class Owners
        {
            internal int[] Of;
            internal readonly Dictionary<int, HashSet<int>> TilesBySupportTile = new Dictionary<int, HashSet<int>>();
        }

        internal static void Enable()
        {
            FineGrid.TileChanged += DropStalks;
        }

        // 吊果的茎挂在 stuckPos 上方那格的下排小格；那里被挖空则果子脱落、茎消失
        private static void DropStalks(FineGrid g, int tx, int ty)
        {
            List<UpdatableAndDeletable> list = g.Room.updateList;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (!(list[i] is DangleFruit.Stalk stalk) || stalk.slatedForDeletetion) continue;
                int sx = Cell(Mathf.FloorToInt(stalk.stuckPos.x)), sy = Cell(Mathf.FloorToInt(stalk.stuckPos.y + 5f));
                if (sx >> 1 != tx || sy >> 1 != ty || g.Solid(sx, sy)) continue;
                if (stalk.fruit != null)
                {
                    stalk.fruit.AbstrConsumable.Consume();
                    stalk.fruit = null;
                }
                stalk.Destroy();
            }
        }

        internal static void Update(FineGrid g, LevelSnapshot s, HashSet<int> dirty)
        {
            if (dirty.Count == 0) return;
            Owners o = For(g, s);
            var add = new List<int>();
            foreach (int k in dirty)
                if (o.TilesBySupportTile.TryGetValue(k, out HashSet<int> tiles)) add.AddRange(tiles);
            foreach (int k in add) dirty.Add(k);
        }

        internal static bool IsDetached(FineGrid g, LevelSnapshot s, int rx, int ry)
        {
            if (!s.InImage(rx, ry)) return false;
            int owner = For(g, s).Of[(ry - s.CamY) * s.W + rx - s.CamX];
            if (owner == Unowned || owner == AlwaysKept) return false;
            if (owner >= 0) return g.OrigSolid(owner % g.Width, owner / g.Width) && !g.Solid(owner % g.Width, owner / g.Width);
            return g.RemovedBeams.Contains(BeamBase - owner);
        }

        // 支撑在主线程读出（原地形会被门的开合改写），逐像素扩散放到后台
        internal static void Prepare(FineGrid g, LevelSnapshot s)
        {
            int w = s.W, h = s.WritableH;
            int cx0 = Cell(s.CamX), cy0 = Cell(s.CamY), cw = Cell(s.CamX + w - 1) - cx0 + 1, ch = Cell(s.CamY + h - 1) - cy0 + 1;
            var cellSup = new int[cw * ch];
            for (int cy = 0; cy < ch; cy++)
                for (int cx = 0; cx < cw; cx++) cellSup[cy * cw + cx] = Support(g, cx0 + cx, cy0 + cy);
            int gridW = g.Width, tilesW = g.TilesW;
            s.DecorOwners = System.Threading.Tasks.Task.Run(() => Build(s, cellSup, cx0, cy0, cw, gridW, tilesW));
        }

        private static Owners For(FineGrid g, LevelSnapshot s)
        {
            if (s.DecorOwners == null) Prepare(g, s);
            return s.DecorOwners.Result;
        }

        private static Owners Build(LevelSnapshot s, int[] cellSup, int cx0, int cy0, int cw, int gridW, int tilesW)
        {
            int w = s.W, h = s.WritableH;
            var col = new int[w];
            var row = new int[h];
            for (int ix = 0; ix < w; ix++) col[ix] = Cell(ix + s.CamX) - cx0;
            for (int iy = 0; iy < h; iy++) row[iy] = (Cell(iy + s.CamY) - cy0) * cw;
            var o = new Owners { Of = new int[w * h] };
            var deco = new bool[w * h];
            for (int iy = 0; iy < h; iy++)
                for (int ix = 0; ix < w; ix++)
                {
                    int p = iy * w + ix;
                    o.Of[p] = Unowned;
                    deco[p] = cellSup[row[iy] + col[ix]] == Unowned && IsNear(s.Pixels[p]);
                }
            var queue = new List<int>();
            for (int iy = 0; iy < h; iy++)
                for (int ix = 0; ix < w; ix++)
                {
                    int p = iy * w + ix;
                    if (!deco[p]) continue;
                    for (int dy = -1; dy <= 1 && o.Of[p] == Unowned; dy++)
                        for (int dx = -1; dx <= 1 && o.Of[p] == Unowned; dx++)
                        {
                            int jx = ix + dx, jy = iy + dy;
                            int sup = jx < 0 || jy < 0 || jx >= w || jy >= h ? AlwaysKept : cellSup[row[jy] + col[jx]];
                            if (sup != Unowned) o.Of[p] = sup;
                        }
                    if (o.Of[p] != Unowned) queue.Add(p);
                }
            for (int q = 0; q < queue.Count; q++)
            {
                int p = queue[q], ix = p % w, iy = p / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int jx = ix + dx, jy = iy + dy;
                        if (jx < 0 || jy < 0 || jx >= w || jy >= h) continue;
                        int j = jy * w + jx;
                        if (!deco[j] || o.Of[j] != Unowned) continue;
                        o.Of[j] = o.Of[p];
                        queue.Add(j);
                    }
            }
            foreach (int p in queue)
            {
                int owner = o.Of[p];
                if (owner == AlwaysKept) continue;
                int supportTile = owner >= 0 ? (owner % gridW >> 1) + (owner / gridW >> 1) * tilesW : BeamBase - owner;
                int rx = p % w + s.CamX, ry = p / w + s.CamY;
                int tx = Cell(rx) >> 1;
                if (tx < 0 || tx >= tilesW || ry < 0) continue;
                int tile = tx + (Cell(ry) >> 1) * tilesW;
                if (!o.TilesBySupportTile.TryGetValue(supportTile, out HashSet<int> tiles)) o.TilesBySupportTile[supportTile] = tiles = new HashSet<int>();
                tiles.Add(tile);
            }
            return o;
        }

        private static int Support(FineGrid g, int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            if (!g.InTiles(tx, ty)) return AlwaysKept;
            if (g.OrigSolid(sx, sy)) return g.SubIndex(sx, sy);
            if (g.OrigBeam(tx, ty)) return BeamBase - g.Index(tx, ty);
            if (g.OrigTerrain(tx, ty) == Room.Tile.TerrainType.Floor) return AlwaysKept;
            return Unowned;
        }

        private static bool IsNear(Color32 c) => !LevelPixel.IsSky(c) && LevelPixel.Depth(c) < NearDepth;

        internal static Color32 Fill(FineGrid g, LevelSnapshot s, int src, int rx, int ry)
        {
            for (int d = 1; d <= FillReach; d++)
            {
                if (Backdrop(g, s, rx - d, ry)) return s.At(rx - d, ry);
                if (Backdrop(g, s, rx + d, ry)) return s.At(rx + d, ry);
                if (Backdrop(g, s, rx, ry + d)) return s.At(rx, ry + d);
                if (Backdrop(g, s, rx, ry - d)) return s.At(rx, ry - d);
            }
            if (src >= 0)
            {
                Color32 c = s.At(src % g.TilesW * 20 + Mod(rx, 20), src / g.TilesW * 20 + Mod(ry, 20));
                if (!IsNear(c)) return c;
            }
            return LevelPixel.Encode(12 + LevelPixel.Hash(rx / 3, ry / 3) % 4, 1, false);
        }

        private static bool Backdrop(FineGrid g, LevelSnapshot s, int rx, int ry) =>
            s.InImage(rx, ry) && !g.OrigSolid(Cell(rx), Cell(ry)) && !IsNear(s.At(rx, ry));

        private static int Cell(int v) => v >= 0 ? v / 10 : (v - 9) / 10;
        private static int Mod(int v, int m) => ((v % m) + m) % m;
    }
}
