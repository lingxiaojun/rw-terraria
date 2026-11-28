using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 雨的遮挡跟随玩家改的地形（雨世界只在房间创建时算一次）；露天的放置方块随周期被雨打坏。
    internal static class RainTerrain
    {
        private const int MaxCycles = 20;

        private static readonly Dictionary<Room, HashSet<int>> Dirty = new Dictionary<Room, HashSet<int>>();

        internal static void Enable()
        {
            FineGrid.TileChanged += (g, tx, ty) =>
            {
                if (g.Room.roomRain == null) return;
                if (!Dirty.TryGetValue(g.Room, out HashSet<int> columns)) Dirty[g.Room] = columns = new HashSet<int>();
                columns.Add(tx);
            };
            On.Room.Update += (orig, self) =>
            {
                orig(self);
                if (Dirty.Count == 0 || !Dirty.TryGetValue(self, out HashSet<int> columns)) return;
                Dirty.Remove(self);
                RoomRain rain = self.roomRain;
                if (rain == null) return;
                foreach (int x in columns) Cover(rain, self, x);
                rain.shelterTex?.Apply();
            };
            On.Room.Unloaded += (orig, self) =>
            {
                Dirty.Remove(self);
                orig(self);
            };
        }

        // 遮罩红色通道为露天，蓝色通道（水面）不动。
        private static void Cover(RoomRain rain, Room room, int x)
        {
            int top = -1;
            for (int y = room.TileHeight - 1; y >= 0; y--)
            {
                if (top < 0 && room.HasAnySolid(x, y)) top = y;
                if (rain.shelterTex != null) rain.shelterTex.SetPixel(x, y, new Color(top < 0 ? 1f : 0f, 0f, rain.shelterTex.GetPixel(x, y).b));
            }
            rain.rainReach[x] = Mathf.Max(top, 0);
            rain.splashTiles.RemoveAll(t => t.x == x);
            if (top >= 0 && top < room.TileHeight - 1) rain.splashTiles.Add(new IntVector2(x, top));
        }

        private static bool Rained(Room room)
        {
            RoomRain.DangerType d = room.roomSettings.DangerType;
            return room.roomRain != null && room.roomSettings.RainIntensity > 0f && (d == RoomRain.DangerType.Rain || d == RoomRain.DangerType.FloodAndRain);
        }

        internal static void Wear(Room room, RoomRecord rec)
        {
            int cycle = Stages.Cycle(room.game), from = rec.WornAt;
            rec.WornAt = cycle;
            if (from < 0 || cycle <= from || rec.Placed.Count == 0 || !Rained(room)) return;
            Dictionary<string, object> chance = ContentDb.Obj(ContentDb.Game, "rainWear");
            FineGrid g = FineGrid.For(room);
            string name = room.abstractRoom.name;
            int worn = 0;
            for (int c = Mathf.Max(from + 1, cycle - MaxCycles + 1); c <= cycle; c++)
            {
                var rng = new System.Random(WorldGen.Hash(WorldGen.Seed(room.game), name + ":wear:" + c));
                for (int sx = 0; sx < g.Width; sx++)
                    for (int sy = g.Height - 1; sy >= 0; sy--)
                    {
                        if (!g.Solid(sx, sy)) continue;
                        if (g.Placed.TryGetValue(g.SubIndex(sx, sy), out int kind) && !g.IsProtectedTile(sx, sy) && !Stations.Supports(room, sx, g.Height - 1 - sy)
                            && rng.NextDouble() < ContentDb.Float(chance, kind.ToString(), 0f) && g.Force(sx, sy, false) == EditResult.Changed) worn++;
                        break;
                    }
            }
            if (worn == 0) return;
            Log.Info($"rain wear {name}: {worn} block(s), cycles {from} -> {cycle}");
        }
    }
}
