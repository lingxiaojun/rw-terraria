using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 细网格的泰拉视图：1 小格 = 1 泰拉格，y 向下、原点在房间左上角，格 (i,j) = 小格 (i, 高-1-j)。
    internal readonly struct TerraTiles
    {
        internal const int Tile = 16;

        internal readonly FineGrid Grid;
        private readonly int _w, _h;
        /// <summary>重力反转时上下颠倒；平台不接住。</summary>
        internal readonly bool Flip;

        internal TerraTiles(FineGrid grid, bool flip = false)
        {
            Grid = grid;
            _w = grid.Width;
            _h = grid.Height;
            Flip = flip;
        }

        internal TerraTiles Mirrored => new TerraTiles(Grid, !Flip);

        internal float HeightPx => _h * Tile;

        internal bool Solid(int i, int j)
        {
            if (Flip) j = _h - 1 - j;
            if (i < 0 || i >= _w || j < 0) return true;
            if (j >= _h) return Grid.Solid(i, 0);
            int sy = _h - 1 - j;
            return Grid.Solid(i, sy) || (Grid.ExtraSolid != null && Grid.ExtraSolid(i, sy));
        }

        internal bool Platform(int i, int j) => !Flip && j >= 0 && j < _h && Grid.Platform(i, _h - 1 - j);

        /// <summary>泰拉 slope 1–4 或 FineGrid.Half。</summary>
        internal int Shape(int i, int j)
        {
            if (Flip) j = _h - 1 - j;
            if (i < 0 || i >= _w || j < 0 || j >= _h) return 0;
            int s = Grid.ShapeAt(i, _h - 1 - j);
            return !Flip || s == 0 ? s : s == FineGrid.Half ? 0 : s <= 2 ? s + 2 : s - 2;
        }

        internal bool Half(int i, int j) => Shape(i, j) == FineGrid.Half;

        /// <summary>横杆当的平台（踩面在 RW 格半高）。</summary>
        internal bool BeamFloor(int i, int j)
        {
            if (Flip || j < 0 || j >= _h || i < 0 || i >= _w) return false;
            int sy = _h - 1 - j;
            return (sy & 1) == 0 && !Grid.Solid(i, sy) && Grid.Room.Tiles[i >> 1, sy >> 1].horizontalBeam && !(Grid.ExtraPlatform?.Invoke(i, sy) ?? false);
        }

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

    // 泰拉碰撞：带斜坡、半砖与台阶。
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
                {
                    if (!t.Solid(i, j)) continue;
                    float tx = i * TerraTiles.Tile, ty = j * TerraTiles.Tile;
                    if (!(pos.x + w > tx && pos.x < tx + TerraTiles.Tile && pos.y + h > ty && pos.y < ty + TerraTiles.Tile)) continue;
                    // 箱子在本格内最靠近各斜面的角：left/right 为到格左/右边的距离，top/bottom 为到格顶的距离
                    float left = Mathf.Max(pos.x - tx, 0f), right = Mathf.Max(tx + TerraTiles.Tile - (pos.x + w), 0f);
                    float top = Mathf.Max(pos.y - ty, 0f), bottom = Mathf.Min(pos.y + h - ty, TerraTiles.Tile);
                    const float eps = 0.01f;
                    switch (t.Shape(i, j))
                    {
                        case 1: if (bottom > left + eps) return true; break;
                        case 2: if (bottom > right + eps) return true; break;
                        case 3: if (top < TerraTiles.Tile - left - eps) return true; break;
                        case 4: if (top < TerraTiles.Tile - right - eps) return true; break;
                        case FineGrid.Half: if (bottom > 8f) return true; break;
                        default: return true;
                    }
                }
            return false;
        }

        /// <summary>返回本帧可走的位移；floorY/wallX 供调用方对齐位置，使站立时速度恰为 0。</summary>
        internal static Vector2 TileCollision(in TerraTiles t, Vector2 pos, Vector2 vel, int w, int h, bool fallThrough, bool fall2,
            out bool up, out float? floorY, out float? wallX)
        {
            up = false;
            floorY = wallX = null;
            Vector2 result = vel, next = pos + vel;
            int x0 = Cell(pos.x) - 1, x1 = Cell(pos.x + w) + 2;
            int y0 = Cell(pos.y) - 1, y1 = Cell(pos.y + h) + 2;
            int sideI = -1, sideJ = -1, vertI = -1, vertJ = -1;
            float lowest = (y1 + 3) * TerraTiles.Tile;
            for (int i = x0; i < x1; i++)
                for (int j = y0; j < y1; j++)
                {
                    bool solid = t.Solid(i, j);
                    bool plat = !solid && t.Platform(i, j);
                    if (!solid && !plat) continue;
                    int shape = t.Shape(i, j), slope = shape == FineGrid.Half ? 0 : shape;
                    float tx = i * TerraTiles.Tile, ty = j * TerraTiles.Tile, th = TerraTiles.Tile;
                    if (shape == FineGrid.Half) { ty += 8f; th = 8f; }
                    if (!(next.x + w > tx && next.x < tx + TerraTiles.Tile && next.y + h > ty && next.y < ty + th)) continue;
                    bool floorSlope = false, skip = false;
                    if (slope > 2)
                        skip = pos.y + Mathf.Abs(vel.x) >= ty && (slope == 3 ? pos.x >= tx : pos.x + w <= tx + TerraTiles.Tile);
                    else if (slope > 0)
                    {
                        floorSlope = true;
                        skip = pos.y + h - Mathf.Abs(vel.x) <= ty + th && (slope == 1 ? pos.x >= tx : pos.x + w <= tx + TerraTiles.Tile);
                    }
                    if (skip) continue;
                    if (pos.y + h <= ty)
                    {
                        if ((!(plat && fallThrough) || !(vel.y <= 1f || fall2)) && lowest > ty)
                        {
                            vertI = i;
                            vertJ = th < TerraTiles.Tile ? j + 1 : j;
                            if (vertI != sideI && !floorSlope)
                            {
                                result.y = ty - (pos.y + h);
                                lowest = ty;
                                floorY = ty;
                            }
                        }
                    }
                    else if (pos.x + w <= tx && !plat)
                    {
                        int left = t.Shape(i - 1, j);
                        if (left == 2 || left == 4) continue;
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
                    else if (pos.x >= tx + TerraTiles.Tile && !plat)
                    {
                        int right = t.Shape(i + 1, j);
                        if (right == 1 || right == 3) continue;
                        sideI = i;
                        sideJ = j;
                        if (sideJ != vertJ)
                        {
                            result.x = tx + TerraTiles.Tile - pos.x;
                            wallX = tx + TerraTiles.Tile;
                        }
                        if (vertI == sideI)
                        {
                            result.y = vel.y;
                            floorY = null;
                        }
                    }
                    else if (pos.y >= ty + th && !plat)
                    {
                        up = true;
                        vertI = i;
                        vertJ = j;
                        result.y = ty + th - pos.y + 0.01f;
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

        /// <summary>stair 为踩在台阶上，stairFall 为穿过了台阶。</summary>
        internal static Vector4 SlopeCollision(in TerraTiles t, Vector2 pos, Vector2 vel, int w, int h, bool fall, out bool stair, out bool stairFall)
        {
            stair = stairFall = false;
            bool[] pushed = new bool[5];
            float floorY = pos.y, ceilY = pos.y;
            Vector2 at = pos, v = vel;
            for (int i = Cell(pos.x) - 1; i < Cell(pos.x + w) + 2; i++)
                for (int j = Cell(pos.y) - 1; j < Cell(pos.y + h) + 2; j++)
                {
                    bool solid = t.Solid(i, j);
                    bool plat = !solid && t.Platform(i, j);
                    if (!solid && !plat) continue;
                    int shape = t.Shape(i, j);
                    float tx = i * TerraTiles.Tile, ty = j * TerraTiles.Tile, th = TerraTiles.Tile;
                    if (shape == FineGrid.Half) { ty += 8f; th = 8f; shape = 0; }
                    if (!(pos.x + w > tx && pos.x < tx + TerraTiles.Tile && pos.y + h > ty && pos.y < ty + th)) continue;
                    if (plat)
                    {
                        if (vel.y < 0f) continue;
                        if (pos.y + h < j * TerraTiles.Tile || pos.y + h - (1f + Mathf.Abs(vel.x)) > j * TerraTiles.Tile + TerraTiles.Tile) continue;
                        if ((shape == 1 && vel.x >= 0f || shape == 2 && vel.x <= 0f) && (pos.y + h) / TerraTiles.Tile - 1f == j) continue;
                    }
                    bool through = fall && plat;
                    ty = j * TerraTiles.Tile;
                    if (!(pos.x + w > tx && pos.x < tx + TerraTiles.Tile && pos.y + h > ty && pos.y < ty + TerraTiles.Tile)) continue;
                    float d;
                    if (shape == 3 || shape == 4)
                    {
                        d = shape == 3 ? pos.x - tx : tx + TerraTiles.Tile - (pos.x + w);
                        if (d >= 0f)
                        {
                            if (pos.y <= ty + TerraTiles.Tile - d)
                            {
                                float push = ty + TerraTiles.Tile - pos.y - d;
                                if (pos.y + push > ceilY)
                                {
                                    at.y = pos.y + push;
                                    ceilY = at.y;
                                    if (v.y < 0.0101f) v.y = 0.0101f;
                                    pushed[shape] = true;
                                }
                            }
                        }
                        else if (pos.y > ty && at.y < ty + TerraTiles.Tile)
                        {
                            at.y = ty + TerraTiles.Tile;
                            if (v.y < 0.0101f) v.y = 0.0101f;
                        }
                    }
                    if (shape != 1 && shape != 2) continue;
                    d = shape == 1 ? pos.x - tx : tx + TerraTiles.Tile - (pos.x + w);
                    if (d >= 0f)
                    {
                        if (!(pos.y + h >= ty + d)) continue;
                        float lift = ty - (pos.y + h) + d;
                        if (!(pos.y + lift < floorY)) continue;
                        if (through) { stairFall = true; continue; }
                        stair = plat;
                        at.y = pos.y + lift;
                        floorY = at.y;
                        if (v.y > 0f) v.y = 0f;
                        pushed[shape] = true;
                        continue;
                    }
                    if (plat && !(pos.y + h - 4f - Mathf.Abs(vel.x) <= ty))
                    {
                        if (through) stairFall = true;
                        continue;
                    }
                    float top = ty - h;
                    if (!(at.y > top)) continue;
                    if (through) { stairFall = true; continue; }
                    stair = plat;
                    at.y = top;
                    if (v.y > 0f) v.y = 0f;
                }
            Vector2 move = at - pos;
            Vector2 r = TileCollision(t, pos, move, w, h, false, false, out _, out _, out _);
            if (r.y > move.y)
            {
                float k = move.y - r.y;
                at.y = pos.y + r.y;
                if (pushed[1]) at.x = pos.x - k;
                if (pushed[2]) at.x = pos.x + k;
                v = Vector2.zero;
            }
            else if (r.y < move.y)
            {
                float k = r.y - move.y;
                at.y = pos.y + r.y;
                if (pushed[3]) at.x = pos.x - k;
                if (pushed[4]) at.x = pos.x + k;
                v = Vector2.zero;
            }
            return new Vector4(at.x, at.y, v.x, v.y);
        }

        internal static Vector2 WalkDownSlope(in TerraTiles t, Vector2 pos, Vector2 vel, int w, int h, float gravity)
        {
            if (vel.y != gravity) return vel;
            int j0 = Cell(pos.y + h + 4f);
            float best = (j0 + 3) * TerraTiles.Tile;
            int bi = -1, bj = -1, downhill = vel.x < 0f ? 2 : 1;
            for (int i = Cell(pos.x); i <= Cell(pos.x + w); i++)
                for (int j = j0; j <= j0 + 1; j++)
                {
                    if (!t.Solid(i, j) && !t.Platform(i, j)) continue;
                    int shape = t.Shape(i, j);
                    float top = j * TerraTiles.Tile + (shape == FineGrid.Half ? 8f : 0f);
                    if (!FloatIntersect(i * TerraTiles.Tile, j * TerraTiles.Tile - 17f, TerraTiles.Tile, TerraTiles.Tile, pos.x, pos.y, w, h) || top > best) continue;
                    if (top == best)
                    {
                        if (shape == 0 || shape == FineGrid.Half) continue;
                        int prev = bi == -1 ? 0 : t.Shape(bi, bj);
                        if (prev != 0 && prev != FineGrid.Half && shape != downhill) continue;
                    }
                    best = top;
                    bi = i;
                    bj = j;
                }
            int s = bi == -1 ? 0 : t.Shape(bi, bj);
            if (s == 1 && pos.y + h >= bj * TerraTiles.Tile + (pos.x - bi * TerraTiles.Tile) && vel.x > 0f) vel.y += Mathf.Abs(vel.x);
            if (s == 2 && pos.y + h >= bj * TerraTiles.Tile + (bi * TerraTiles.Tile + TerraTiles.Tile - (pos.x + w)) && vel.x < 0f) vel.y += Mathf.Abs(vel.x);
            return vel;
        }

        internal static void StepUp(in TerraTiles t, ref Vector2 pos, Vector2 vel, int w, int h, ref float stepSpeed, ref float gfxOffY, bool holdsMatching)
        {
            int dir = vel.x < 0f ? -1 : vel.x > 0f ? 1 : 0;
            Vector2 v = pos;
            v.x += vel.x;
            int i = Cell(v.x + w / 2 + (w / 2 + 1) * dir);
            int j = Cell(v.y + h - 1f);
            int n = h / TerraTiles.Tile + (h % TerraTiles.Tile != 0 ? 1 : 0);
            float center = pos.x + w / 2;
            bool headClear = true;
            for (int k = 2; k < n + 1; k++) headClear &= !t.Solid(i, j - k);
            bool backClear = !t.Solid(i - dir, j - n);
            int above = t.Shape(i, j - 1);
            bool aboveClear = !t.Solid(i, j - 1) || above == 1 && center > i * TerraTiles.Tile || above == 2 && center < i * TerraTiles.Tile + TerraTiles.Tile
                || above == FineGrid.Half && !t.Solid(i, j - n - 1);
            int here = t.Shape(i, j);
            bool topSlope = here == 1 || here == 2;
            bool slopeOk = (!topSlope || here == 1 && center < i * TerraTiles.Tile || here == 2 && center > i * TerraTiles.Tile + TerraTiles.Tile) && (!topSlope || pos.y + h > j * TerraTiles.Tile);
            bool onto = t.Solid(i, j) || (holdsMatching || BeamJunction(t, i, j, dir)) && t.Platform(i, j) && !t.Solid(i, j - 1);
            bool step = (t.Solid(i, j) || t.Platform(i, j)) && slopeOk && onto || above == FineGrid.Half;
            step &= !(t.Platform(i, j) && t.Platform(i, j - 1));
            if (!(i * TerraTiles.Tile < v.x + w && i * TerraTiles.Tile + TerraTiles.Tile > v.x)) return;
            if (!(step && aboveClear && headClear && backClear)) return;
            float top = j * TerraTiles.Tile;
            if (above == FineGrid.Half) top -= 8f;
            else if (here == FineGrid.Half) top += 8f;
            if (!(top < v.y + h)) return;
            float d = v.y + h - top;
            if (d > 16.1f) return;
            gfxOffY += pos.y + h - top;
            pos.y = top - h;
            stepSpeed = d < 9f ? 1f : 2f;
        }

        private static bool BeamJunction(in TerraTiles t, int i, int j, int dir) =>
            dir != 0 && (t.BeamFloor(i, j) && t.Platform(i - dir, j + 1) && !t.BeamFloor(i - dir, j + 1)
                || !t.BeamFloor(i, j) && t.BeamFloor(i - dir, j + 1));

        internal static void StepDown(in TerraTiles t, ref Vector2 pos, Vector2 vel, int w, int h, ref float stepSpeed, ref float gfxOffY)
        {
            Vector2 v = pos;
            v.x += vel.x;
            v.y = Mathf.Floor((v.y + h) / TerraTiles.Tile) * TerraTiles.Tile - h;
            int i0 = Cell(v.x), i1 = Cell(v.x + w);
            int j0 = Cell(v.y + h + 4f);
            int n = h / TerraTiles.Tile + (h % TerraTiles.Tile != 0 ? 1 : 0);
            float best = (j0 + n) * TerraTiles.Tile;
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j0 + 1; j++)
                {
                    if (!t.Solid(i, j) && !t.Platform(i, j)) continue;
                    float top = j * TerraTiles.Tile + (t.Half(i, j) ? 8f : 0f);
                    if (FloatIntersect(i * TerraTiles.Tile, j * TerraTiles.Tile - 17f, TerraTiles.Tile, TerraTiles.Tile, pos.x, pos.y, w, h) && top < best) best = top;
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
