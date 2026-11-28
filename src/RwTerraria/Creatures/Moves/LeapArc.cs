using System.Collections.Generic;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Creatures.Moves
{
    // 跳跃弹道规划与地形查询（雨世界 px，y 向上；身体三节刚性平移）。
    internal static class LeapArc
    {
        internal static IEnumerable<bool> Solve(Lizard l, Vector2 from, Vector2 to, Vector2[] offs, float maxVx, float height, float maxRise, Arc a)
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
                float top = tops[i], time = Flight(from.y, to.y, top, g), vy = Mathf.Sqrt(2f * g * (top - from.y)), vx = Mathf.Clamp((to.x - from.x) / Mathf.Max(1f, time), -maxVx, maxVx);
                if (Mathf.Abs(vx) >= maxVx - 0.01f) continue;
                bool clear = Clear(l, from, offs, vx, vy, g, time);
                yield return false;
                if (clear) { a.Set(vx, vy, tops[i], time, true); yield break; }
            }
            float t0 = Flight(from.y, to.y, tops[0], g);
            a.Set(Mathf.Clamp((to.x - from.x) / Mathf.Max(1f, t0), -maxVx, maxVx), Mathf.Sqrt(2f * g * (tops[0] - from.y)), tops[0], t0, false);
        }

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

        internal static IEnumerable<bool> SolvePass(Lizard l, Vector2 from, Vector2 to, Vector2[] offs, float maxVx, float maxRise, float maxT, float reach, Arc a)
        {
            float g = Mathf.Max(0.1f, l.gravity), dx = to.x - from.x, dy = to.y - from.y, hi = Mathf.Max(from.y, to.y);
            for (float t = Mathf.Max(4f, Mathf.Ceil(Mathf.Abs(dx) / maxVx) + 1f); t <= maxT; t += 2f)
            {
                float vx = dx / t, vy = (dy + 0.5f * g * t * t) / t, top = vy > 0f ? from.y + vy * vy / (2f * g) : from.y;
                if (vy <= 0f || top > hi + maxRise) continue;
                bool clear = ClearPass(l, from, offs, vx, vy, g, t, to, reach);
                yield return false;
                if (clear) { a.Set(vx, vy, top, t, true); yield break; }
            }
            a.Set(0f, 0f, from.y, 0f, false);
        }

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

    internal sealed class Arc
    {
        internal float Vx, Vy, Top, Time;
        internal bool Ok, Pass;
        internal Vector2 Target;

        internal void Set(float vx, float vy, float top, float time, bool ok)
        {
            Vx = vx; Vy = vy; Top = top; Time = time; Ok = ok;
        }
    }
}
