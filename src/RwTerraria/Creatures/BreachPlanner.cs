using RWCustom;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 破墙规划：从目标格反向在格子图上做 Dijkstra，原生实心不通，放置方块可通但加破坏代价。
    internal static class BreachPlanner
    {
        internal sealed class Plan
        {
            internal IntVector2 Stand, Breach, Goal;
            internal float Cost;
            internal int Version;
        }

        private const int MaxExpand = 6000;

        private static float[] _g = new float[0];
        private static int[] _stamp = new int[0], _accStamp = new int[0], _from = new int[0];
        private static AItile.Accessibility[] _acc = new AItile.Accessibility[0];
        private static int _gen;
        private static float[] _hk = new float[64];
        private static int[] _hv = new int[64];
        private static int _hn;

        internal static Plan Find(Creature c, PathFinder pf, IntVector2 goal, float breakCost, bool strict, int reach)
        {
            Room room = c.room;
            if (!Begin(room, goal)) return null;
            FineGrid g = FineGrid.For(room);
            Vector2 at = IntVector2.ToVector2(c.abstractCreature.pos.Tile);
            int w = room.TileWidth, h = room.TileHeight;
            float best = float.MaxValue;
            int stand = -1, breach = -1, expanded = 0;
            while (_hn > 0)
            {
                Pop(out float k, out int u);
                if (k > _g[u]) continue;
                if (k >= best || ++expanded > MaxExpand) break;
                int ux = u % w, uy = u / w;
                if (g.PlacedTile(ux, uy) && (strict || k <= reach * 2)) Stands(pf, room, ux, uy, strict ? 1 : reach, k, at, ref best, ref stand, ref breach, u);
                for (int d = 0; d < 4; d++)
                {
                    int vx = ux + Custom.fourDirections[d].x, vy = uy + Custom.fourDirections[d].y;
                    if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                    if (!room.GetTile(vx, vy).Solid && Reachable(pf, room, vx, vy)) continue;
                    float step = Step(room, g, c.Template, vx, vy, breakCost, strict);
                    if (step >= 0f) Relax(u, vx + vy * w, k + step);
                }
            }
            return stand < 0 ? null : Make(room, stand, breach, goal, best);
        }

        internal static Plan Shortcut(Creature c, PathFinder pf, IntVector2 goal, float breakCost, float limit)
        {
            Room room = c.room;
            if (!Begin(room, goal)) return null;
            FineGrid g = FineGrid.For(room);
            IntVector2 at = c.abstractCreature.pos.Tile;
            int w = room.TileWidth, h = room.TileHeight, target = at.x + at.y * w, expanded = 0;
            if (at.x < 0 || at.y < 0 || at.x >= w || at.y >= h) return null;
            while (_hn > 0)
            {
                Pop(out float k, out int u);
                if (k > _g[u]) continue;
                if (k >= limit || ++expanded > MaxExpand) return null;
                if (u == target)
                {
                    for (int prev = u, n = _from[u]; n >= 0; prev = n, n = _from[n])
                    {
                        if (!g.PlacedTile(n % w, n / w)) continue;
                        if (room.GetTile(prev % w, prev / w).Solid || !Reachable(pf, room, prev % w, prev / w)) return null;
                        return Make(room, prev, n, goal, k);
                    }
                    return null;
                }
                int ux = u % w, uy = u / w;
                for (int d = 0; d < 4; d++)
                {
                    int vx = ux + Custom.fourDirections[d].x, vy = uy + Custom.fourDirections[d].y;
                    if (vx < 0 || vy < 0 || vx >= w || vy >= h) continue;
                    float step = Step(room, g, c.Template, vx, vy, breakCost, true);
                    if (step >= 0f) Relax(u, vx + vy * w, k + step);
                }
            }
            return null;
        }

        private static float Step(Room room, FineGrid g, CreatureTemplate t, int x, int y, float breakCost, bool strict)
        {
            if (g.PlacedTile(x, y))
            {
                if (!strict) return breakCost + 1f;
                PathCost pc = t.AccessibilityResistance(RestoredAcc(room, x + y * room.TileWidth, x, y));
                return pc.Allowed ? breakCost + pc.resistance : -1f;
            }
            if (room.GetTile(x, y).Solid) return -1f;
            if (!strict) return 1f;
            return room.aimap.TileAccessibleToCreature(x, y, t) ? t.AccessibilityResistance(room.aimap.getAItile(x, y).acc).resistance : -1f;
        }

        private static bool Reachable(PathFinder pf, Room room, int x, int y) =>
            pf.CoordinateReachableAndGetbackable(room.GetWorldCoordinate(new IntVector2(x, y)));

        private static void Stands(PathFinder pf, Room room, int bx, int by, int r, float k, Vector2 at, ref float best, ref int stand, ref int breach, int u)
        {
            int w = room.TileWidth, h = room.TileHeight;
            for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    int x = bx + dx, y = by + dy;
                    float off = r == 1 ? (dx == 0 || dy == 0 ? Mathf.Abs(dx + dy) : 99f) : Mathf.Sqrt(dx * dx + dy * dy);
                    if (off == 0f || off > r || x < 0 || y < 0 || x >= w || y >= h || room.GetTile(x, y).Solid) continue;
                    float total = k + off + Vector2.Distance(at, new Vector2(x, y));
                    if (total >= best || !Reachable(pf, room, x, y)) continue;
                    best = total;
                    stand = x + y * w;
                    breach = u;
                }
        }

        private static bool Begin(Room room, IntVector2 goal)
        {
            int w = room.TileWidth, h = room.TileHeight;
            if (room.aimap == null || FineGrid.For(room) == null || goal.x < 0 || goal.y < 0 || goal.x >= w || goal.y >= h) return false;
            int n = w * h;
            if (_g.Length < n)
            {
                _g = new float[n];
                _stamp = new int[n];
                _accStamp = new int[n];
                _from = new int[n];
                _acc = new AItile.Accessibility[n];
                _gen = 0;
            }
            _gen++;
            _hn = 0;
            int start = goal.x + goal.y * w;
            _g[start] = 0f;
            _from[start] = -1;
            _stamp[start] = _gen;
            Push(0f, start);
            return true;
        }

        private static void Relax(int u, int v, float nk)
        {
            if (_stamp[v] == _gen && nk >= _g[v]) return;
            _stamp[v] = _gen;
            _g[v] = nk;
            _from[v] = u;
            Push(nk, v);
        }

        private static Plan Make(Room room, int stand, int breach, IntVector2 goal, float cost)
        {
            int w = room.TileWidth;
            return new Plan
            {
                Stand = new IntVector2(stand % w, stand / w),
                Breach = new IntVector2(breach % w, breach / w),
                Goal = goal,
                Cost = cost,
                Version = AimapSync.Version(room),
            };
        }

        private static AItile.Accessibility RestoredAcc(Room room, int i, int x, int y)
        {
            if (_accStamp[i] != _gen)
            {
                _accStamp[i] = _gen;
                _acc[i] = AimapSync.AccIfRestored(room, x, y);
            }
            return _acc[i];
        }

        private static void Push(float k, int v)
        {
            if (_hn == _hk.Length)
            {
                System.Array.Resize(ref _hk, _hn * 2);
                System.Array.Resize(ref _hv, _hn * 2);
            }
            int i = _hn++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (_hk[p] <= k) break;
                _hk[i] = _hk[p];
                _hv[i] = _hv[p];
                i = p;
            }
            _hk[i] = k;
            _hv[i] = v;
        }

        private static void Pop(out float k, out int v)
        {
            k = _hk[0];
            v = _hv[0];
            float lk = _hk[--_hn];
            int lv = _hv[_hn], i = 0;
            while (true)
            {
                int a = i * 2 + 1;
                if (a >= _hn) break;
                if (a + 1 < _hn && _hk[a + 1] < _hk[a]) a++;
                if (_hk[a] >= lk) break;
                _hk[i] = _hk[a];
                _hv[i] = _hv[a];
                i = a;
            }
            _hk[i] = lk;
            _hv[i] = lv;
        }
    }
}
