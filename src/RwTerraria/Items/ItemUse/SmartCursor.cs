using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 智能光标：按手上物品依次试各步，第一个找到的格接管光标。
    internal static class SmartCursor
    {
        internal static bool On;

        internal struct Context
        {
            internal FineGrid Grid;
            internal TerraTiles Tiles;
            internal Vector2 Pos, Mouse;
            internal int W, H;
            internal int Lx, Hx, Ly, Hy;
            internal bool Use;
            internal List<Vector2Int> Hooks;
            internal System.Func<int, int, bool> Occupied;
        }

        private static readonly HashSet<int> DisableTiles = new HashSet<int> { 79, 21, 97, 55, 88, 10, 11 };
        internal static readonly HashSet<int> PlatformTiles = new HashSet<int> { 19 };

        private static readonly List<Vector2Int> Points = new List<Vector2Int>(), Ends = new List<Vector2Int>(), Targets = new List<Vector2Int>(), Dirs = new List<Vector2Int>();

        private static Vector2Int? _lockDir, _lockAt;

        internal static Vector2Int? LockDir => _lockDir;

        internal static void Unlock() => _lockDir = _lockAt = null;

        internal static bool TargetDesired(bool showing) => !_lockAt.HasValue || showing;

        internal static Vector2Int? Find(ItemDef d, Context c)
        {
            if (!c.Use) Unlock();
            if (d == null) return null;
            int mi = Mathf.FloorToInt(c.Mouse.x / TerraTiles.Tile), mj = Mathf.FloorToInt(c.Mouse.y / TerraTiles.Tile);
            PlacedObject hover = Furn(c, mi, mj);
            if (hover != null && DisableTiles.Contains(hover.Tile) && InReach(c, mi, mj)) return null;
            Vector2Int? t = null;
            if (d.Axe > 0) t = Axe(c);
            if (d.Pick > 0) t = t ?? Minable(c, mi, mj) ?? Shinies(c) ?? Pick(c);
            if (d.Hammer > 0) t = t ?? Hammer(c);
            if (d.CreateTile >= 0 && PlatformTiles.Contains(d.CreateTile)) t = t ?? Platforms(c, mi, mj);
            if (d.CreateWall > 0) t = t ?? Walls(c);
            if (ItemUser.IsBlock(d)) t = t ?? BlocksLines(c, mi, mj);
            return t;
        }

        private static bool InReach(Context c, int i, int j) => i >= c.Lx && i <= c.Hx && j >= c.Ly && j <= c.Hy;
        private static int Sy(Context c, int j) => c.Grid.Height - 1 - j;
        private static bool Solid(Context c, int i, int j) => c.Grid.Solid(i, Sy(c, j));
        private static bool PickHit(Context c, int i, int j) => Solid(c,i,j) || NativeMining.FloorCell(c.Grid,i,Sy(c,j));
        private static PlacedObject Furn(Context c, int i, int j) => Stations.At(c.Grid.Room, i, j);
        private static bool Active(Context c, int i, int j) => ItemUser.Active(c.Grid, i, Sy(c, j));
        private static bool IsPlatform(Context c, int i, int j) => Furn(c, i, j) is PlacedObject o && PlatformTiles.Contains(o.Tile);
        private static bool CanKill(Context c, int i, int j) => !c.Grid.IsProtected(i, Sy(c, j)) && !City.Structures.Holds(c.Grid, i >> 1, Sy(c, j) >> 1) && !Stations.BlocksKill(c.Grid.Room, i, j);
        private static bool Placeable(Context c, int i, int j) => !c.Grid.IsProtected(i, Sy(c, j)) && !c.Grid.NearDen(i, Sy(c, j));
        private static Vector2 CellCenter(int i, int j) => new Vector2(i * TerraTiles.Tile + 8f, j * TerraTiles.Tile + 8f);
        private static Vector2 Center(Context c) => c.Pos + new Vector2(c.W * 0.5f, c.H * 0.5f);

        private static Vector2Int? Nearest(Context c, List<Vector2Int> list, Vector2 to)
        {
            if (list.Count == 0) return null;
            Vector2Int best = list[0];
            float bd = -1f;
            foreach (Vector2Int t in list)
            {
                float dist = Vector2.Distance(CellCenter(t.x, t.y), to);
                if (bd < 0f || dist < bd) { bd = dist; best = t; }
            }
            list.Clear();
            return InReach(c, best.x, best.y) ? best : (Vector2Int?)null;
        }

        private static Vector2Int? Axe(Context c)
        {
            float best = -1f;
            Vector2Int? hit = null;
            for (int i = c.Lx; i <= c.Hx; i++)
                for (int j = c.Ly; j <= c.Hy; j++)
                {
                    if (!c.Grid.Choppable(i, Sy(c, j))) continue;
                    int k = j;
                    while (c.Grid.Choppable(i, Sy(c, k + 1)) && InReach(c, i, k + 1)) k++;
                    float dist = Vector2.Distance(CellCenter(i, k), c.Mouse);
                    if (best < 0f || dist < best) { best = dist; hit = new Vector2Int(i, k); }
                }
            return hit;
        }

        private static Vector2Int? Minable(Context c, int i, int j)
        {
            if (!InReach(c, i, j) || Solid(c, i, j)) return null;
            int sy = Sy(c, j);
            Room room = c.Grid.Room;
            bool any = NativeMining.FloorCell(c.Grid,i,sy) && CanKill(c,i,j) || BeamBuilding.CanRemove(c.Grid,i>>1,sy>>1) || Furn(c, i, j) != null || c.Grid.Rope(i, sy) || Cobwebs.At(room, i, sy) || LifeCrystals.At(room, i, sy) != null;
            return any ? new Vector2Int(i, j) : (Vector2Int?)null;
        }

        private static Vector2Int? Shinies(Context c)
        {
            LifeCrystal lc = LifeCrystals.In(c.Grid.Room);
            if (lc == null) return null;
            for (int a = 0; a < 2; a++)
                for (int b = 0; b < 2; b++)
                {
                    int i = lc.Sx + a, j = Sy(c, lc.Sy + b);
                    if (InReach(c, i, j)) Targets.Add(new Vector2Int(i, j));
                }
            return Nearest(c, Targets, c.Mouse);
        }

        private static void LinePoints(Context c, bool pick, out int dx, out int dy)
        {
            Vector2 center = Center(c), m = c.Mouse, v = m - center;
            dx = System.Math.Sign(v.x);
            dy = System.Math.Sign(v.y);
            if (Mathf.Abs(v.x) > Mathf.Abs(v.y) * 3f) { dy = 0; m.y = center.y; }
            if (Mathf.Abs(v.y) > Mathf.Abs(v.x) * 3f) { dx = 0; m.x = center.x; }
            int step = dy == -1 && dx != 0 ? -1 : 1;
            int cols = (c.W + TerraTiles.Tile - 1) / TerraTiles.Tile, rows = (c.H + TerraTiles.Tile - 1) / TerraTiles.Tile;
            Points.Clear();
            Ends.Clear();
            int px = (int)((c.Pos.x + c.W / 2 + (c.W / 2 - 1) * dx) / TerraTiles.Tile);
            int py = step == -1 ? (int)((c.Pos.y + c.H - 1f) / TerraTiles.Tile) : (int)((c.Pos.y + 0.1f) / TerraTiles.Tile);
            if (dx != 0) for (int k = 0; k < rows; k++) Points.Add(new Vector2Int(px, py + k * step));
            if (dy != 0) for (int k = 0; k < cols; k++) Points.Add(new Vector2Int((int)(c.Pos.x / TerraTiles.Tile) + k, py));
            int ex = (int)((m.x + (c.W / 2 - 1) * dx) / TerraTiles.Tile);
            int ey = step == -1 ? (int)((m.y + c.H / 2 - 1f) / TerraTiles.Tile) : (int)((m.y + 0.1f - (c.H / 2 + 1)) / TerraTiles.Tile);
            if (pick && dx == 0) ey++;
            if (dx != 0) for (int k = 0; k < rows; k++) Ends.Add(new Vector2Int(ex, ey + k * step));
            if (dy != 0) for (int k = 0; k < cols; k++) Ends.Add(new Vector2Int((int)((m.x - c.W / 2) / TerraTiles.Tile) + k, ey));
        }

        private static Vector2Int? Pick(Context c)
        {
            LinePoints(c, true, out int dx, out int dy);
            Targets.Clear();
            for (int n = 0; n < Points.Count && n < Ends.Count; n++)
            {
                Vector2Int a = Points[n], b = Ends[n];
                Vector2Int col = Walk(c, a.x, a.y, b.x, b.y, dx, -dy, false);
                if (col != b) Targets.Add(col);
                if (PickHit(c, col.x, col.y) && !c.Hooks.Contains(col)) Targets.Add(col);
            }
            Targets.RemoveAll(t => !CanKill(c, t.x, t.y));
            return Nearest(c, Targets, Center(c));
        }

        private static bool WallHit(Context c, int i, int j) =>
            !Solid(c, i, j) && c.Grid.Walls.ContainsKey(c.Grid.SubIndex(i, Sy(c, j))) && !c.Grid.IsProtected(i, Sy(c, j)) || NativeMining.WallCell(c.Grid, i, Sy(c, j));

        private static Vector2Int? Hammer(Context c)
        {
            LinePoints(c, false, out _, out _);
            Targets.Clear();
            for (int n = 0; n < Points.Count && n < Ends.Count; n++)
            {
                Vector2Int a = Points[n], b = Ends[n];
                Vector2Int col = Walk(c, a.x, a.y, b.x, b.y, 0, 0, true);
                if (col != b) Targets.Add(col);
                if (WallHit(c, col.x, col.y)) Targets.Add(col);
            }
            Vector2Int? hit = Nearest(c, Targets, Center(c));
            if (hit.HasValue) return hit;
            for (int i = c.Lx; i <= c.Hx; i++)
                for (int j = c.Ly; j <= c.Hy; j++)
                    if (WallHit(c, i, j)) Targets.Add(new Vector2Int(i, j));
            return Nearest(c, Targets, c.Mouse);
        }

        /// <summary>没碰到返回终点。</summary>
        private static Vector2Int Walk(Context c, int x1, int y1, int x2, int y2, int ignoreX, int ignoreY, bool wall)
        {
            int x = x1, y = y1;
            float ax = System.Math.Abs(x1 - x2), ay = System.Math.Abs(y1 - y2);
            if (ax == 0f && ay == 0f) return new Vector2Int(x, y);
            float stepX = 1f, stepY = 1f;
            if (ax == 0f || ay == 0f)
            {
                if (ax == 0f) stepX = 0f;
                if (ay == 0f) stepY = 0f;
            }
            else if (ax > ay) stepX = ax / ay;
            else stepY = ay / ax;
            float accX = 0f, accY = 0f;
            bool horizontal = y1 < y2;
            int leftX = (int)ax, leftY = (int)ay, sx = System.Math.Sign(x2 - x1), sy = System.Math.Sign(y2 - y1);
            bool done = false, last = false;
            bool Hit(int i, int j) => wall ? WallHit(c, i, j) : PickHit(c, i, j) && !c.Hooks.Contains(new Vector2Int(i, j));
            do
            {
                if (horizontal)
                {
                    accX += stepX;
                    int n = (int)accX;
                    accX -= n;
                    for (int k = 0; k < n; k++)
                    {
                        if (wall ? Hit(x, y) : !c.Hooks.Contains(new Vector2Int(x, y)) && !c.Hooks.Contains(new Vector2Int(x, y - 1)) && !c.Hooks.Contains(new Vector2Int(x, y + 1)))
                        {
                            if (wall) return new Vector2Int(x, y);
                            if (ignoreY != -1 && sy < 0 && Solid(c, x, y - 1)) return new Vector2Int(x, y - 1);
                            if (ignoreY != 1 && sy > 0 && Solid(c, x, y + 1)) return new Vector2Int(x, y + 1);
                            if (PickHit(c, x, y)) return new Vector2Int(x, y);
                        }
                        if (leftX == 0 && leftY == 0) { done = true; break; }
                        x += sx;
                        leftX--;
                        if (leftX == 0 && leftY == 0 && n == 1) last = true;
                    }
                    if (leftY != 0) horizontal = false;
                }
                else
                {
                    accY += stepY;
                    int n = (int)accY;
                    accY -= n;
                    for (int k = 0; k < n; k++)
                    {
                        if (wall ? Hit(x, y) : !c.Hooks.Contains(new Vector2Int(x, y)) && !c.Hooks.Contains(new Vector2Int(x - 1, y)) && !c.Hooks.Contains(new Vector2Int(x + 1, y)))
                        {
                            if (wall) return new Vector2Int(x, y);
                            if (ignoreX != -1 && sx < 0 && Solid(c, x - 1, y)) return new Vector2Int(x - 1, y);
                            if (ignoreX != 1 && sx > 0 && Solid(c, x + 1, y)) return new Vector2Int(x + 1, y);
                            if (PickHit(c, x, y)) return new Vector2Int(x, y);
                        }
                        if (leftX == 0 && leftY == 0) { done = true; break; }
                        y += sy;
                        leftY--;
                        if (leftX == 0 && leftY == 0 && n == 1) last = true;
                    }
                    if (leftX != 0) horizontal = true;
                }
                if (Hit(x, y)) return new Vector2Int(x, y);
            }
            while (!done && !last);
            return new Vector2Int(x, y);
        }

        private static Vector2Int? Platforms(Context c, int mi, int mj)
        {
            if (IsPlatform(c, mi, mj)) return null;
            Targets.Clear();
            Dirs.Clear();
            for (int i = c.Lx; i <= c.Hx; i++)
                for (int j = c.Ly; j <= c.Hy; j++)
                {
                    Vector2Int d = DesiredDir(c.Mouse - CellCenter(i, j));
                    bool platform = IsPlatform(c, i, j) || (d.y == 0 && Active(c, i, j) && !Solid(c, i, j) && (IsPlatform(c, i - 1, j) || IsPlatform(c, i + 1, j)));
                    if (!platform || (d.x == 0 && (IsPlatform(c, i - 1, j + d.y) || IsPlatform(c, i + 1, j + d.y)))) continue;
                    int ti = i + d.x, tj = j + d.y;
                    if (Active(c, ti, tj) || !AllowedForContinuity(ti, tj)) continue;
                    Targets.Add(new Vector2Int(ti, tj));
                    Dirs.Add(d);
                }
            if (Targets.Count == 0) return null;
            int best = 0;
            float bd = -1f, bdot = -1f;
            for (int k = 0; k < Targets.Count; k++)
            {
                Vector2 v = c.Mouse - CellCenter(Targets[k].x, Targets[k].y);
                float dist = v.magnitude, dot = Vector2.Dot(v, Dirs[k]);
                if (bd < 0f || dist < bd || (dist == bd && dot > bdot)) { bd = dist; bdot = dot; best = k; }
            }
            Vector2Int t = Targets[best], dir = Dirs[best];
            Targets.Clear();
            Dirs.Clear();
            if (!InReach(c, t.x, t.y)) return null;
            _lockDir = dir;
            _lockAt = t;
            return t;
        }

        private static bool AllowedForContinuity(int x, int y)
        {
            if (!_lockAt.HasValue) return true;
            Vector2Int v = _lockAt.Value;
            if (x == v.x && y == v.y) return true;
            if (!_lockDir.HasValue) return false;
            for (int k = 0; k < 2; k++)
            {
                v += _lockDir.Value;
                if (x == v.x && y == v.y) return true;
            }
            return false;
        }

        private static Vector2Int DesiredDir(Vector2 offset)
        {
            if (_lockDir.HasValue) return _lockDir.Value;
            float rot = Mathf.Atan2(offset.y, offset.x);
            if (rot < 0f) rot += Mathf.PI * 2f;
            const float step = Mathf.PI / 4f;
            float a = (int)((rot + step / 2f) % (Mathf.PI * 2f) / step) * step;
            return new Vector2Int((int)(Mathf.Cos(a) * 1.5f), (int)(Mathf.Sin(a) * 1.5f));
        }

        private static Vector2Int? Walls(Context c)
        {
            Vector2 center = Center(c);
            for (int i = c.Lx; i <= c.Hx; i++)
                for (int j = c.Ly; j <= c.Hy; j++)
                {
                    int sy = Sy(c, j);
                    if (c.Grid.Walls.ContainsKey(c.Grid.SubIndex(i, sy)) || Solid(c, i, j) || !Placeable(c, i, j) || !ItemUser.WallAnchored(c.Grid, i, sy)) continue;
                    if (TerraCollision.CanHit(c.Tiles, center, CellCenter(i, j))) Targets.Add(new Vector2Int(i, j));
                }
            return Nearest(c, Targets, c.Mouse);
        }

        private static Vector2Int? BlocksLines(Context c, int mi, int mj)
        {
            if (Active(c, mi, mj) || !InReach(c, mi, mj)) return null;
            for (int i = c.Lx; i <= c.Hx; i++)
                for (int j = c.Ly; j <= c.Hy; j++)
                {
                    if (Active(c, i, j) || !Placeable(c, i, j) || c.Occupied(i, j)) continue;
                    if (Solid(c, i - 1, j) || Solid(c, i + 1, j) || Solid(c, i, j - 1) || Solid(c, i, j + 1)) Targets.Add(new Vector2Int(i, j));
                }
            return Nearest(c, Targets, c.Mouse);
        }
    }
}
