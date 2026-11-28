using RWCustom;
using UnityEngine;

namespace RwTerraria.Bosses.SiCentiwing
{
    // 8 字放电的路径与选位：伯努利双纽线（中心 c、半宽 a 房间 px），交叉点在 u ≡ π/2 (mod π)。
    internal static class FigureEight
    {
        private const float Step = 2f * Mathf.PI / 2000f;

        internal static Vector2 Point(Vector2 c, float a, float u)
        {
            float d = 1f + Mathf.Sin(u) * Mathf.Sin(u);
            return c + new Vector2(a * Mathf.Cos(u) / d, a * Mathf.Sin(u) * Mathf.Cos(u) / d);
        }

        internal static float Nearest(Vector2 c, float a, Vector2 pos, float u0)
        {
            float best = u0, bd = float.MaxValue;
            for (int j = 0; j <= 120; j++)
            {
                float u = u0 + j * Step, d = (Point(c, a, u) - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = u; }
            }
            return best;
        }

        internal static Vector2 Ahead(Vector2 c, float a, float u, float dist)
        {
            Vector2 prev = Point(c, a, u);
            for (float acc = 0f; acc < dist;)
            {
                u += Step;
                Vector2 q = Point(c, a, u);
                acc += Vector2.Distance(prev, q);
                prev = q;
            }
            return prev;
        }

        internal static Vector2? FindCenter(Room room, Vector2 me, float a, float min, float max)
        {
            Vector2? best = null;
            int bestClear = 0;
            for (float x = me.x - max; x <= me.x + max; x += 20f)
                for (float y = me.y - max; y <= me.y + max; y += 20f)
                {
                    var c = new Vector2(x, y);
                    float d = Vector2.Distance(c, me);
                    if (d < min || d > max) continue;
                    int clear = int.MaxValue, beat = Mathf.Max(bestClear, 2);
                    for (int i = 0; i < 48 && clear > beat; i++)
                    {
                        Vector2 q = Point(c, a, i * Mathf.PI / 24f);
                        clear = Vector2.Distance(q, me) < 100f ? 0 : Mathf.Min(clear, Clearance(room, q));
                    }
                    if (clear > beat && room.VisualContact(c, me) && Vector2.Distance(Blocked(room, c, me), c) >= d) { bestClear = clear; best = c; }
                }
            return best;
        }

        internal static Vector2 Away(Room room, Vector2 c, Vector2 me, float dist)
        {
            Vector2 best = c;
            int bestClear = -1;
            for (int i = 0; i < 16; i++)
            {
                Vector2 d = Custom.DegToVec(i * 22.5f);
                if (Vector2.Dot(d, c - me) < 0f) continue;
                int clear = int.MaxValue;
                for (float s = 0f; s <= dist && clear > 0; s += 20f) clear = Mathf.Min(clear, Clearance(room, c + d * s));
                if (clear > bestClear) { bestClear = clear; best = c + d * dist; }
            }
            return best;
        }

        internal static Vector2 Blocked(Room room, Vector2 from, Vector2 to)
        {
            Vector2 dir = (to - from).normalized;
            float len = Vector2.Distance(from, to) + 40f, solid = 0f;
            for (float s = 0f; s < len; s += 5f)
                if (room.GetTile(from + dir * s).Solid && (solid += 5f) > 20f) return from + dir * s;
            return from + dir * len;
        }

        internal static int Clearance(Room room, Vector2 pos)
        {
            IntVector2 t = room.GetTilePosition(pos);
            return t.x < 1 || t.y < 1 || t.x >= room.TileWidth - 1 || t.y >= room.TileHeight - 1 ? 0 : room.aimap.getTerrainProximity(t.x, t.y);
        }
    }
}
