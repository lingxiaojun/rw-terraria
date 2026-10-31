using System.Collections.Generic;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Creatures.Moves
{
    // 跳跃弹道规划与地形查询（雨世界 px，y 向上；身体三节刚性平移）。
    internal static class LeapArc
    {
        // 顶点候选：两端较高者 + height 起（横速不够先抬高），向上每 20 px 到天花板（至多较高者 + maxRise），再向下到较高者 + 20；
        // 取第一条横速 < maxVx 且沿途不碰实心的。都不行返回 false（仍给出首个候选）。
        internal static bool Solve(Lizard l, Vector2 from, Vector2 to, Vector2[] offs, float maxVx, float height, float maxRise, out float vx, out float vy, out float top, out float time)
        {
            float g = Mathf.Max(0.1f, l.gravity);
            float hi = Mathf.Max(from.y, to.y);
            float cap = Mathf.Max(hi + 20f, Mathf.Min(Mathf.Min(Ceiling(l.room, from), Ceiling(l.room, to)) - l.mainBodyChunk.rad - 10f, hi + maxRise));
            float start = Mathf.Max(hi + 20f, Mathf.Min(hi + height, cap));
            float need = Mathf.Abs(to.x - from.x) / maxVx;
            while (Flight(from.y, to.y, start, g) < need && start + 20f <= cap) start += 20f;
            var tops = new List<float>();
            for (float y = start; y <= cap; y += 20f) tops.Add(y);
            for (float y = start - 20f; y >= hi + 20f; y -= 20f) tops.Add(y);
            if (tops.Count == 0) tops.Add(start);
            for (int i = 0; i < tops.Count; i++)
            {
                top = tops[i];
                time = Flight(from.y, to.y, top, g);
                vy = Mathf.Sqrt(2f * g * (top - from.y));
                vx = Mathf.Clamp((to.x - from.x) / Mathf.Max(1f, time), -maxVx, maxVx);
                if (Mathf.Abs(vx) < maxVx - 0.01f && Clear(l, from, offs, vx, vy, g, time)) return true;
            }
            top = tops[0];
            time = Flight(from.y, to.y, top, g);
            vy = Mathf.Sqrt(2f * g * (top - from.y));
            vx = Mathf.Clamp((to.x - from.x) / Mathf.Max(1f, time), -maxVx, maxVx);
            return false;
        }

        // 每 tick 分 4 步防穿格；三节同速平移，每节查中心、四向（半径 + 3）与四个斜向（各轴 0.75 倍）；
        // 起跳后 3 tick 只查中心与上半（还贴着地面），最后 3 tick 落地不查
        internal static bool Clear(Lizard l, Vector2 from, Vector2[] offs, float vx, float vy, float g, float time)
        {
            Vector2 pos = from;
            for (int t = 1; t < time - 3f; t++)
            {
                for (int k = 0; k < 4; k++)
                {
                    pos += new Vector2(vx, vy - g * (k + 1) / 4f) / 4f;
                    if (Blocked(l, pos, offs, t > 3)) return false;
                }
                vy -= g;
            }
            return true;
        }

        private static bool Blocked(Lizard l, Vector2 pos, Vector2[] offs, bool full)
        {
            for (int i = 0; i < offs.Length; i++)
            {
                Vector2 c = pos + offs[i];
                float r = l.bodyChunks[i].rad + 3f;
                if (l.room.GetTile(c).Solid || l.room.GetTile(c + new Vector2(0f, r)).Solid) return true;
                float q = r * 0.75f;
                if (l.room.GetTile(c + new Vector2(q, q)).Solid || l.room.GetTile(c + new Vector2(-q, q)).Solid) return true;
                if (full && (l.room.GetTile(c - new Vector2(0f, r)).Solid || l.room.GetTile(c + new Vector2(r, 0f)).Solid || l.room.GetTile(c - new Vector2(r, 0f)).Solid
                    || l.room.GetTile(c + new Vector2(q, -q)).Solid || l.room.GetTile(c + new Vector2(-q, -q)).Solid)) return true;
            }
            return false;
        }

        // Solve 的补充：只要求弹道经过 to（上升或下降途中都行，之后撞到什么不管）。经过时刻 T 从横速上限允许的最小值起每 2 tick 试到 maxT，
        // vx = dx/T、vy = (dy + ½gT²)/T，顶点不超过较高者 + maxRise；取第一条 ClearPass 通的
        internal static bool SolvePass(Lizard l, Vector2 from, Vector2 to, Vector2[] offs, float maxVx, float maxRise, float maxT, float reach, out float vx, out float vy, out float top, out float time)
        {
            float g = Mathf.Max(0.1f, l.gravity), dx = to.x - from.x, dy = to.y - from.y, hi = Mathf.Max(from.y, to.y);
            for (float t = Mathf.Max(4f, Mathf.Ceil(Mathf.Abs(dx) / maxVx) + 1f); t <= maxT; t += 2f)
            {
                vx = dx / t;
                vy = (dy + 0.5f * g * t * t) / t;
                top = vy > 0f ? from.y + vy * vy / (2f * g) : from.y;
                time = t;
                if (vy > 0f && top <= hi + maxRise && ClearPass(l, from, offs, vx, vy, g, t, to, reach)) return true;
            }
            vx = vy = time = 0f;
            top = from.y;
            return false;
        }

        // 沿弹道直到主节离 to 不超过 reach（够得着玩家）都不碰实心，查法同 Clear；到 time + 4 tick 还够不着返回 false
        private static bool ClearPass(Lizard l, Vector2 from, Vector2[] offs, float vx, float vy, float g, float time, Vector2 to, float reach)
        {
            Vector2 pos = from;
            for (int t = 1; t <= time + 4f; t++)
            {
                for (int k = 0; k < 4; k++)
                {
                    pos += new Vector2(vx, vy - g * (k + 1) / 4f) / 4f;
                    if ((pos - to).sqrMagnitude <= reach * reach) return true;
                    if (Blocked(l, pos, offs, t > 3)) return false;
                }
                vy -= g;
            }
            return false;
        }

        internal static Vector2[] Pose(Lizard l, Vector2 from, float dir)
        {
            var offs = new Vector2[l.bodyChunks.Length];
            float d = l.bodyChunkConnections[0].distance;
            for (int i = 0; i < offs.Length; i++)
            {
                offs[i] = new Vector2(-dir * d * (l.bodyChunks[i].index - l.mainBodyChunk.index), 0f);
                if (l.room.GetTile(from + offs[i]).Solid) return null;
            }
            return offs;
        }

        internal static Vector2[] Current(Lizard l)
        {
            var offs = new Vector2[l.bodyChunks.Length];
            for (int i = 0; i < offs.Length; i++) offs[i] = l.bodyChunks[i].pos - l.mainBodyChunk.pos;
            return offs;
        }

        internal static float Flight(float y0, float y1, float top, float g) =>
            Mathf.Sqrt(2f * Mathf.Max(0f, top - y0) / g) + Mathf.Sqrt(2f * Mathf.Max(0f, top - y1) / g);

        internal static bool Floor(Room room, int x, out float y)
        {
            for (int ty = 1; ty < room.TileHeight - 2; ty++)
            {
                if (room.GetTile(x, ty).Terrain != Room.Tile.TerrainType.Air || room.GetTile(x, ty + 1).Terrain != Room.Tile.TerrainType.Air) continue;
                Room.Tile below = room.GetTile(x, ty - 1);
                if (!below.Solid && below.Terrain != Room.Tile.TerrainType.Floor) continue;
                y = ty * 20f;
                return true;
            }
            y = 0f;
            return false;
        }

        internal static float Ceiling(Room room, Vector2 from)
        {
            IntVector2 t = room.GetTilePosition(from);
            for (int y = t.y; y < room.TileHeight; y++)
                if (room.GetTile(t.x, y).Solid) return y * 20f;
            return room.TileHeight * 20f;
        }
    }
}
