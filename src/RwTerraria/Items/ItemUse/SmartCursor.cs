using System.Collections.Generic;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 智能光标：斧取离光标最近的杆子（够得着的最低一格）；镐取朝光标视线上第一个可挖实心小格；方块填至少两侧贴实心的空小格。
    /// 泰拉格 (i, j)，j 向下；null 为不接管光标。
    /// </summary>
    internal static class SmartCursor
    {
        internal static bool On;

        internal struct Context
        {
            internal FineGrid Grid;
            internal Vector2 Pos, Mouse;
            internal int W, H;
            internal int Lx, Hx, Ly, Hy;
            internal Rect PlayerBox;
        }

        private static readonly List<Vector2Int> Points = new List<Vector2Int>(), Ends = new List<Vector2Int>(), Targets = new List<Vector2Int>();

        internal static Vector2Int? Find(ItemDef d, Context c)
        {
            if (d == null) return null;
            if (d.Axe > 0) return Axe(c);
            if (d.Pick > 0) return Pick(c);
            if (d.CreateTile >= 0 && !TileProps.RopeTiles.Contains(d.CreateTile)) return BlocksFilling(c);
            return null;
        }

        private static bool InReach(Context c, int i, int j) => i >= c.Lx && i <= c.Hx && j >= c.Ly && j <= c.Hy;
        private static int Sy(Context c, int j) => c.Grid.Height - 1 - j;
        private static bool Solid(Context c, int i, int j) => c.Grid.Solid(i, Sy(c, j));
        private static Vector2 CellCenter(int i, int j) => new Vector2(i * 16f + 8f, j * 16f + 8f);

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

        private static Vector2Int? Pick(Context c)
        {
            Vector2 center = c.Pos + new Vector2(c.W * 0.5f, c.H * 0.5f), m = c.Mouse, v = m - center;
            int dx = System.Math.Sign(v.x), dy = System.Math.Sign(v.y);
            if (Mathf.Abs(v.x) > Mathf.Abs(v.y) * 3f) { dy = 0; m.y = center.y; }
            if (Mathf.Abs(v.y) > Mathf.Abs(v.x) * 3f) { dx = 0; m.x = center.x; }
            int step = dy == -1 && dx != 0 ? -1 : 1;
            int cols = (c.W + 15) / 16, rows = (c.H + 15) / 16;

            Points.Clear();
            Ends.Clear();
            int px = (int)((c.Pos.x + c.W / 2 + (c.W / 2 - 1) * dx) / 16f);
            int py = step == -1 ? (int)((c.Pos.y + c.H - 1f) / 16f) : (int)((c.Pos.y + 0.1f) / 16f);
            if (dx != 0) for (int k = 0; k < rows; k++) Points.Add(new Vector2Int(px, py + k * step));
            if (dy != 0) for (int k = 0; k < cols; k++) Points.Add(new Vector2Int((int)(c.Pos.x / 16f) + k, py));
            int ex = (int)((m.x + (c.W / 2 - 1) * dx) / 16f);
            int ey = step == -1 ? (int)((m.y + c.H / 2 - 1f) / 16f) : (int)((m.y + 0.1f - (c.H / 2 + 1)) / 16f);
            if (dx == 0) ey++;
            if (dx != 0) for (int k = 0; k < rows; k++) Ends.Add(new Vector2Int(ex, ey + k * step));
            if (dy != 0) for (int k = 0; k < cols; k++) Ends.Add(new Vector2Int((int)((m.x - c.W / 2) / 16f) + k, ey));

            Targets.Clear();
            for (int n = 0; n < Points.Count && n < Ends.Count; n++)
                if (FirstSolid(c, Points[n], Ends[n], out Vector2Int hit) && !c.Grid.IsProtected(hit.x, Sy(c, hit.y))) Targets.Add(hit);
            if (Targets.Count == 0) return null;
            Vector2Int nearest = Targets[0];
            float best = float.MaxValue;
            foreach (Vector2Int t in Targets)
            {
                float dist = Vector2.Distance(CellCenter(t.x, t.y), center);
                if (dist < best) { best = dist; nearest = t; }
            }
            return InReach(c, nearest.x, nearest.y) ? nearest : (Vector2Int?)null;
        }

        private static bool FirstSolid(Context c, Vector2Int a, Vector2Int b, out Vector2Int hit)
        {
            int x = a.x, y = a.y, sx = System.Math.Sign(b.x - a.x), sy = System.Math.Sign(b.y - a.y);
            int ax = System.Math.Abs(b.x - a.x), ay = System.Math.Abs(b.y - a.y), err = ax - ay;
            for (int guard = 0; guard < 256; guard++)
            {
                if (Solid(c, x, y)) { hit = new Vector2Int(x, y); return true; }
                if (x == b.x && y == b.y) break;
                int e2 = 2 * err;
                if (e2 > -ay) { err -= ay; x += sx; }
                if (e2 < ax) { err += ax; y += sy; }
            }
            hit = default;
            return false;
        }

        private static Vector2Int? BlocksFilling(Context c)
        {
            int mi = Mathf.FloorToInt(c.Mouse.x / 16f), mj = Mathf.FloorToInt(c.Mouse.y / 16f);
            if (Solid(c, mi, mj) || !InReach(c, mi, mj)) return null;
            Vector2Int? hit = null;
            float bestX = float.PositiveInfinity, bestD = -1f;
            for (int i = c.Lx; i <= c.Hx; i++)
                for (int j = c.Ly; j <= c.Hy; j++)
                {
                    if (Solid(c, i, j) || c.Grid.IsProtected(i, Sy(c, j))) continue;
                    int around = (Solid(c, i - 1, j) ? 1 : 0) + (Solid(c, i + 1, j) ? 1 : 0) + (Solid(c, i, j - 1) ? 1 : 0) + (Solid(c, i, j + 1) ? 1 : 0);
                    if (around < 2 || new Rect(i * 16f, j * 16f, 16f, 16f).Overlaps(c.PlayerBox)) continue;
                    Vector2 v = CellCenter(i, j) - c.Mouse;
                    float ax = Mathf.Abs(v.x), d = v.magnitude;
                    if (ax < bestX || (ax == bestX && (bestD < 0f || d < bestD))) { bestX = ax; bestD = d; hit = new Vector2Int(i, j); }
                }
            return hit;
        }
    }
}
