using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Bosses.SsRot
{
    // 腐化 Boss 的身体：Boss 房的腐化读入时，大球里的实心格按棋盘格暂当空格、加一团覆盖全球与外沿一圈的腐化放置，让原版菌球长满整球（长完恢复地形）；
    // cysts.at 处最近的带眼菌球放大成 X 团。预兆时菌球鼓起（只放大画面）。
    internal static class RotSphere
    {
        internal sealed class Body
        {
            internal DaddyCorruption Dc;
            internal Vector2 Center, Axes;
            internal readonly List<DaddyCorruption.Bulb> Cysts = new List<DaddyCorruption.Bulb>();
            /// <summary>鼓起程度 0~1；回到 0 的画一帧原大后移除。</summary>
            internal readonly Dictionary<DaddyCorruption.Bulb, float> Swells = new Dictionary<DaddyCorruption.Bulb, float>();

            /// <summary>p 沿球心射线到球面的距离（px），球内为负。</summary>
            internal float SurfaceDistance(Vector2 p) => (p - Center).magnitude * (1f - 1f / Norm(p));

            internal Vector2 SurfacePoint(Vector2 p) => Center + (p - Center) / Norm(p);

            private float Norm(Vector2 p)
            {
                Vector2 d = p - Center;
                return Mathf.Max(0.001f, Mathf.Sqrt(d.x * d.x / (Axes.x * Axes.x) + d.y * d.y / (Axes.y * Axes.y)));
            }
        }

        private static readonly ConditionalWeakTable<Room, Body> Table = new ConditionalWeakTable<Room, Body>();

        internal static Body Of(Room room) => room != null && Table.TryGetValue(room, out Body b) ? b : null;

        internal static void Enable()
        {
            On.DaddyCorruption.AIMapReady += (orig, self) =>
            {
                BossDef d = self.room?.game?.session is StoryGameSession ? BossDirector.Def(RotBoss.Id) : null;
                if (d == null || d.Disabled || self.room.abstractRoom.name != d.Room) { orig(self); return; }
                Grow(self, d, () => orig(self));
            };
            On.DaddyCorruption.DrawSprites += (orig, self, sLeaser, rCam, timeStacker, camPos) =>
            {
                orig(self, sLeaser, rCam, timeStacker, camPos);
                Body b = Of(self.room);
                if (b == null || b.Swells.Count == 0 || sLeaser.sprites.Length == 0) return;
                var done = new List<DaddyCorruption.Bulb>();
                foreach (KeyValuePair<DaddyCorruption.Bulb, float> kv in b.Swells)
                {
                    sLeaser.sprites[kv.Key.firstSprite].scale = kv.Key.rad / 8f * (1f + kv.Value);
                    if (kv.Value <= 0f) done.Add(kv.Key);
                }
                foreach (DaddyCorruption.Bulb x in done) b.Swells.Remove(x);
            };
        }

        private static void Grow(DaddyCorruption dc, BossDef d, System.Action orig)
        {
            Room room = dc.room;
            Dictionary<string, object> s = ContentDb.Obj(d.Raw, "sphere"), cy = ContentDb.Obj(d.Raw, "cysts");
            float[] c = ContentDb.Floats(s, "center"), ax = ContentDb.Floats(s, "axes");
            var body = new Body { Dc = dc, Center = new Vector2(c[0] * 20f + 10f, c[1] * 20f + 10f), Axes = new Vector2(ax[0], ax[1]) * 20f };
            void Place(Vector2 pos, float rad) =>
                dc.places.Add(new PlacedObject(PlacedObject.Type.Corruption, new PlacedObject.ResizableObjectData(null) { handlePos = new Vector2(rad, 0f) }) { pos = pos });
            Place(body.Center, ContentDb.Float(s, "core", 340f));
            int rims = ContentDb.Int(s, "rimCount", 14);
            for (int i = 0; i < rims; i++)
            {
                float t = i / (float)rims * Mathf.PI * 2f;
                Place(body.Center + new Vector2(Mathf.Cos(t) * (body.Axes.x + 15f), Mathf.Sin(t) * (body.Axes.y + 15f)), ContentDb.Float(s, "rim", 80f));
            }
            var opened = new List<Room.Tile>();
            for (int x = (int)(c[0] - ax[0]); x <= c[0] + ax[0]; x++)
                for (int y = (int)(c[1] - ax[1]); y <= c[1] + ax[1]; y++)
                {
                    Room.Tile t = room.GetTile(x, y);
                    if ((x + y) % 2 == 0 && t.Solid && Mathf.Pow((x - c[0]) / ax[0], 2f) + Mathf.Pow((y - c[1]) / ax[1], 2f) <= 1f)
                    {
                        t.Terrain = Room.Tile.TerrainType.Air;
                        opened.Add(t);
                    }
                }
            orig();
            foreach (Room.Tile t in opened) t.Terrain = Room.Tile.TerrainType.Solid;
            float cystRad = ContentDb.Float(cy, "rad", 40f);
            foreach (object o in ContentDb.List(cy, "at"))
            {
                var at = (List<object>)o;
                Vector2 p = new Vector2(System.Convert.ToSingle(at[0]) * 20f + 10f, System.Convert.ToSingle(at[1]) * 20f + 10f);
                DaddyCorruption.Bulb best = null;
                foreach (DaddyCorruption.Bulb b in dc.allBulbs)
                    if (b.hasEye && !body.Cysts.Contains(b) && (best == null || Vector2.Distance(b.stuckPos, p) < Vector2.Distance(best.stuckPos, p))) best = b;
                if (best == null) continue;
                best.rad = cystRad;
                body.Cysts.Add(best);
            }
            Table.Remove(room);
            Table.Add(room, body);
            Log.Info($"rot sphere in {room.abstractRoom.name}: {dc.allBulbs.Count} bulbs, cysts at {string.Join(" ", body.Cysts.ConvertAll(b => b.tile.ToString()).ToArray())}");
        }
    }
}
