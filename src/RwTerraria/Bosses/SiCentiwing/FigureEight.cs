using RWCustom;
using UnityEngine;

namespace RwTerraria.Bosses.SiCentiwing
{
    // 8 字放电的路径：伯努利双纽线（中心 c、半宽 a 房间 px），交叉点在中心，参数 u ≡ π/2 (mod π) 处；
    // 头沿路径追前方 60px 的点。另有选位（8 字放得下且能打到玩家）、离场点和电弧被地形挡住的位置。
    internal static class FigureEight
    {
        private const float Step = 2f * Mathf.PI / 2000f;

        internal static Vector2 Point(Vector2 c, float a, float u)
        {
            float d = 1f + Mathf.Sin(u) * Mathf.Sin(u);
            return c + new Vector2(a * Mathf.Cos(u) / d, a * Mathf.Sin(u) * Mathf.Cos(u) / d);
        }

        /// <summary>只往前在一小段里找离 pos 最近的参数，免得在交叉点跳到另一支。</summary>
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

        /// <summary>中心离玩家 min~max px、看得见玩家且电弧打得到，路径离地形都 ≥ 3 格、离玩家 ≥ 5 格；取路径离地形最远的，没有为 null。</summary>
        internal static Vector2? FindCenter(Room room, Vector2 me, float a, float min, float max)
        {
            Vector2? best = null;
            int bestClear = 0;
            for (float x = me.x - max; x <= me.x + max; x += 20f)
                for (float y = me.y - max; y <= me.y + max; y += 20f)
                {
                    var c = new Vector2(x, y);
                    float d = Vector2.Distance(c, me);
                    if (d < min || d > max || !room.VisualContact(c, me) || Vector2.Distance(Blocked(room, c, me), c) < d) continue;
                    int clear = int.MaxValue;
                    for (int i = 0; i < 48 && clear >= 3; i++)
                    {
                        Vector2 q = Point(c, a, i * Mathf.PI / 24f);
                        clear = Vector2.Distance(q, me) < 100f ? 0 : Mathf.Min(clear, Clearance(room, q));
                    }
                    if (clear >= 3 && clear > bestClear) { bestClear = clear; best = c; }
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
