using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 细网格的泰拉视图：1 小格 = 1 泰拉格（16 泰拉 px），坐标 y 向下、原点在房间左上角，格 (i,j) = 小格 (i, 高-1-j)。
    // 房间左右上三边之外为实心；房间之下只有底排为空气的列（深坑）可以掉出去。
    internal readonly struct TerraTiles
    {
        internal const int Tile = 16;

        internal readonly FineGrid Grid;
        private readonly int _w, _h;
        /// <summary>上下颠倒的视图（重力反转时移动在镜像里算）；平台不接住。</summary>
        internal readonly bool Flip;

        internal TerraTiles(FineGrid grid, bool flip = false)
        {
            Grid = grid;
            _w = grid.Width;
            _h = grid.Height;
            Flip = flip;
        }

        internal TerraTiles Mirrored => new TerraTiles(Grid, !Flip);

        internal float HeightPx => _h * 16f;

        internal bool Solid(int i, int j)
        {
            if (Flip) j = _h - 1 - j;
            if (i < 0 || i >= _w || j < 0) return true;
            if (j >= _h) return Grid.Solid(i, 0);
            int sy = _h - 1 - j;
            return Grid.Solid(i, sy) || (Grid.ExtraSolid != null && Grid.ExtraSolid(i, sy));
        }

        internal bool Platform(int i, int j) => !Flip && j >= 0 && j < _h && Grid.Platform(i, _h - 1 - j);
        internal bool Rope(int i, int j)
        {
            if (Flip) j = _h - 1 - j;
            return j >= 0 && j < _h && Grid.Pole(i, _h - 1 - j);
        }

        internal static float RopeCenterX(int i) => ((i >> 1) * 20f + 10f) / TerraScale.Px;

        /// <summary>碰撞箱左上角（泰拉 px）与脚底中点（房间 px，y 向上）互换。</summary>
        internal Vector2 ToTerra(Vector2 feet, int w, int h) => new Vector2(feet.x / TerraScale.Px - w / 2, (_h * 10f - feet.y) / TerraScale.Px - h);
        internal Vector2 ToFeet(Vector2 pos, int w, int h) => new Vector2((pos.x + w / 2) * TerraScale.Px, _h * 10f - (pos.y + h) * TerraScale.Px);
        internal float ToTerraY(float roomY) => (_h * 10f - roomY) / TerraScale.Px;
    }

    // 泰拉碰撞的子集：细网格只有整小格，无斜坡与半砖。
    internal static class TerraCollision
    {
        internal static int Cell(float v) => Mathf.FloorToInt(v / TerraTiles.Tile);

        internal static bool CanHit(in TerraTiles t, Vector2 a, Vector2 b)
        {
            int x = Cell(a.x), y = Cell(a.y), tx = Cell(b.x), ty = Cell(b.y);
            while (x != tx || y != ty)
            {
                if (Mathf.Abs(x - tx) > Mathf.Abs(y - ty))
                {
                    x += x < tx ? 1 : -1;
                    if (t.Solid(x, y - 1) && t.Solid(x, y + 1)) return false;
                }
                else
                {
                    y += y < ty ? 1 : -1;
                    if (t.Solid(x - 1, y) && t.Solid(x + 1, y)) return false;
                }
                if (t.Solid(x, y)) return false;
            }
            return true;
        }

        internal static bool SolidCollision(in TerraTiles t, Vector2 pos, int w, int h)
        {
            for (int i = Cell(pos.x); i <= Cell(pos.x + w); i++)
                for (int j = Cell(pos.y); j <= Cell(pos.y + h); j++)
                    if (t.Solid(i, j) && pos.x + w > i * 16f && pos.x < i * 16f + 16f && pos.y + h > j * 16f && pos.y < j * 16f + 16f)
                        return true;
            return false;
        }

        /// <summary>
        /// 返回本帧可走的位移。平台只挡从上方落下的（fallThrough 且下落速度 ≤1 时穿过，fall2 时总是穿过）。
        /// floorY/wallX 供调用方对齐位置，保证站立时速度恰为 0。
        /// </summary>
        internal static Vector2 TileCollision(in TerraTiles t, Vector2 pos, Vector2 vel, int w, int h, bool fallThrough, bool fall2,
            out bool up, out float? floorY, out float? wallX)
        {
            up = false;
            floorY = wallX = null;
            Vector2 result = vel, next = pos + vel;
            int x0 = Cell(pos.x) - 1, x1 = Cell(pos.x + w) + 2;
            int y0 = Cell(pos.y) - 1, y1 = Cell(pos.y + h) + 2;
            int sideI = -1, sideJ = -1, vertI = -1, vertJ = -1;
            float lowest = (y1 + 3) * 16f;
            for (int i = x0; i < x1; i++)
                for (int j = y0; j < y1; j++)
                {
                    bool solid = t.Solid(i, j);
                    bool plat = !solid && t.Platform(i, j);
                    if (!solid && !plat) continue;
                    float tx = i * 16f, ty = j * 16f;
                    if (!(next.x + w > tx && next.x < tx + 16f && next.y + h > ty && next.y < ty + 16f)) continue;
                    if (pos.y + h <= ty)
                    {
                        if ((!(plat && fallThrough) || !(vel.y <= 1f || fall2)) && lowest > ty)
                        {
                            vertI = i;
                            vertJ = j;
                            if (vertI != sideI)
                            {
                                result.y = ty - (pos.y + h);
                                lowest = ty;
                                floorY = ty;
                            }
                        }
                    }
                    else if (pos.x + w <= tx && !plat)
                    {
                        sideI = i;
                        sideJ = j;
                        if (sideJ != vertJ)
                        {
                            result.x = tx - (pos.x + w);
                            wallX = tx - w;
                        }
                        if (vertI == sideI)
                        {
                            result.y = vel.y;
                            floorY = null;
                        }
                    }
                    else if (pos.x >= tx + 16f && !plat)
                    {
                        sideI = i;
                        sideJ = j;
                        if (sideJ != vertJ)
                        {
                            result.x = tx + 16f - pos.x;
                            wallX = tx + 16f;
                        }
                        if (vertI == sideI)
                        {
                            result.y = vel.y;
                            floorY = null;
                        }
                    }
                    else if (pos.y >= ty + 16f && !plat)
                    {
                        up = true;
                        vertI = i;
                        vertJ = j;
                        result.y = ty + 16f - pos.y + 0.01f;
                        floorY = null;
                        if (vertJ == sideJ)
                        {
                            result.x = vel.x;
                            wallX = null;
                        }
                    }
                }
            return result;
        }

        internal static void StepUp(in TerraTiles t, ref Vector2 pos, Vector2 vel, int w, int h, ref float stepSpeed, ref float gfxOffY, bool holdsMatching)
        {
            int dir = vel.x < 0f ? -1 : vel.x > 0f ? 1 : 0;
            Vector2 v = pos;
            v.x += vel.x;
            int i = Cell(v.x + w / 2 + (w / 2 + 1) * dir);
            int j = Cell(v.y + h - 1f);
            int n = h / 16 + (h % 16 != 0 ? 1 : 0);
            bool headClear = true;
            for (int k = 2; k < n + 1; k++) headClear &= !t.Solid(i, j - k);
            bool backClear = !t.Solid(i - dir, j - n);
            bool aboveClear = !t.Solid(i, j - 1);
            bool step = t.Solid(i, j) || (holdsMatching && t.Platform(i, j) && !t.Solid(i, j - 1) && !t.Platform(i, j - 1));
            step &= !(t.Platform(i, j) && t.Platform(i, j - 1));
            if (!(i * 16f < v.x + w && i * 16f + 16f > v.x)) return;
            if (!(step && aboveClear && headClear && backClear)) return;
            float top = j * 16f;
            if (!(top < v.y + h)) return;
            float d = v.y + h - top;
            if (d > 16.1f) return;
            gfxOffY += pos.y + h - top;
            pos.y = top - h;
            stepSpeed = d < 9f ? 1f : 2f;
        }

        internal static void StepDown(in TerraTiles t, ref Vector2 pos, Vector2 vel, int w, int h, ref float stepSpeed, ref float gfxOffY)
        {
            Vector2 v = pos;
            v.x += vel.x;
            v.y = Mathf.Floor((v.y + h) / 16f) * 16f - h;
            int i0 = Cell(v.x), i1 = Cell(v.x + w);
            int j0 = Cell(v.y + h + 4f);
            int n = h / 16 + (h % 16 != 0 ? 1 : 0);
            float best = (j0 + n) * 16f;
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j0 + 1; j++)
                {
                    if (!t.Solid(i, j) && !t.Platform(i, j)) continue;
                    float top = j * 16f;
                    if (FloatIntersect(i * 16f, j * 16f - 17f, 16f, 16f, pos.x, pos.y, w, h) && top < best) best = top;
                }
            float d = best - (pos.y + h);
            if (!(d > 7f && d < 17f)) return;
            stepSpeed = d > 9f ? 2.5f : 1.5f;
            gfxOffY += pos.y + h - best;
            pos.y = best - h;
        }

        private static bool FloatIntersect(float ax, float ay, float aw, float ah, float bx, float by, float bw, float bh) =>
            !(ax > bx + bw || ay > by + bh || ax + aw < bx || ay + ah < by);
    }
}
