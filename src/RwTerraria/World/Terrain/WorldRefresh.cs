using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 房间卸载与冬眠时记下改动、加载时恢复，到刷新周期长回原生地形、矿换新纪元。
    internal static class WorldRefresh
    {
        internal static void Enable()
        {
            On.Room.Unloaded += (orig, self) =>
            {
                Capture(self);
                Online.OnlineModule.RoomUnloaded(self);
                WorldItem.Live.RemoveAll(w => w.room == self);
                orig(self);
            };
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                if (survived) SaveAll(game, self);
                orig(self, game, survived, malnourished);
            };
        }

        internal static void OnLoaded(Room room)
        {
            RoomStore store = RoomStore.For(room.game);
            if (store == null) return;
            string name = room.abstractRoom.name;
            RoomRecord rec = store.Get(name);
            if (rec == null)
            {
                store.Add(new RoomRecord(name) { Next = NextCycle(room.game, name, Stages.Cycle(room.game)), WornAt = Stages.Cycle(room.game) });
                return;
            }
            string shape = FineGrid.For(room).Shape;
            if (rec.Shape != "" && rec.Shape != shape) ResetChanged(room, rec, shape);
            Apply(room, rec);
            RainTerrain.Wear(room, rec);
            if (Stages.Cycle(room.game) >= rec.Next) Refresh(room, rec);
        }

        internal static void SaveAll(RainWorldGame game, SaveState save)
        {
            RoomStore store = RoomStore.For(game);
            if (store == null || game.world == null) return;
            foreach (AbstractRoom a in game.world.abstractRooms)
                if (a?.realizedRoom != null) Capture(a.realizedRoom);
            store.WriteTo(save);
        }

        private static void ResetChanged(Room room, RoomRecord rec, string shape)
        {
            string name = room.abstractRoom.name;
            RoomStore store = RoomStore.For(room.game);
            RoomRecord old = rec.Terrain();
            store.Shelve(old);
            int n = rec.Reset();
            RoomRecord back = store.Unshelve(name, shape);
            if (back != null) rec.TakeTerrain(back);
            SaveFlags.SetValue(room.game, "cobweb:" + name, null);
            if (SaveFlags.Value(room.game, "meteor:spot")?.StartsWith(name + ",") == true) SaveFlags.SetValue(room.game, "meteor:spot", null);
            Log.Info($"room {name}: terrain {old.Shape} -> {shape}, edits shelved: {old.HasTerrain}, restored: {back != null}, {n} item stack(s) moved to the entrance");
            if (old.HasTerrain || n > 0) UI.TerraChat.Add(Lang.Get("msg.terrain.reset", "count", n), new Color(1f, 0.85f, 0.4f));
            if (back != null) UI.TerraChat.Add(Lang.Get("msg.terrain.restored"), new Color(1f, 0.85f, 0.4f));
        }

        private static Vector2 Entrance(Room room, FineGrid g)
        {
            var t = new RWCustom.IntVector2(room.TileWidth / 2, room.TileHeight / 2);
            if (room.shortcuts != null && room.shortcuts.Length > 0)
            {
                t = room.shortcuts[0].StartTile;
                t -= room.ShorcutEntranceHoleDirection(t);
            }
            return new Vector2((t.x * 2 + 1) * TerraTiles.Tile, (g.Height - 1 - t.y * 2) * TerraTiles.Tile) - new Vector2(8f, 8f);
        }

        internal static RoomRecord Record(Room room) => RoomStore.For(room?.game)?.Get(room.abstractRoom.name);

        internal static void Capture(Room room)
        {
            RoomRecord rec = Record(room);
            if (rec == null) return;
            FineGrid g = FineGrid.For(room);
            rec.Shape = g.Shape;
            rec.Dug.Clear();
            rec.RemovedFloors.Clear();
            rec.RemovedFloors.UnionWith(g.RemovedFloors);
            rec.RemovedWalls.Clear();
            rec.RemovedWalls.UnionWith(g.RemovedWalls);
            rec.Placed.Clear();
            for (int sy = 0; sy < g.Height; sy++)
                for (int sx = 0; sx < g.Width; sx++)
                {
                    int i = g.SubIndex(sx, sy);
                    bool solid = g.Solid(sx, sy), orig = g.OrigSolid(sx, sy);
                    if (orig && !solid) rec.Dug.Add(i);
                    else if (solid && g.Placed.TryGetValue(i, out int kind)) rec.Placed[i] = kind;
                    else if (solid && !orig) rec.Placed[i] = 1;
                }
            rec.Walls.Clear();
            foreach (var kv in g.Walls) rec.Walls[kv.Key] = kv.Value;
            rec.Ropes.Clear();
            foreach (var kv in g.Ropes) rec.Ropes[kv.Key] = kv.Value;
            rec.Shapes.Clear();
            foreach (var kv in g.Shapes) rec.Shapes[kv.Key] = kv.Value;
            rec.Beams.Clear();
            foreach (var kv in g.PlacedBeams) rec.Beams[kv.Key] = kv.Value;
            // 没能摆出来的家具留在记录里，不随重建丢掉
            rec.Furnitures.RemoveAll(x => VanillaDataSys.ItemDef.Get(x.Item)?.Place != null);
            if (FurnitureGrid.TryGet(g, out FurnitureGrid f))
                foreach (Items.PlacedObject o in f.Objects)
                {
                    if (o.Tile == 11)
                        rec.Furnitures.Add(new RoomRecord.Furniture { Item = o.Item, X = o.DoorOpen > 0 ? o.X : o.X + 1, Y = o.Y, FrameX = 0, FrameY = VanillaDataSys.ItemDef.Get(o.Item)?.Place?.FrameY ?? 0, Door = o.DoorOpen });
                    else
                        rec.Furnitures.Add(new RoomRecord.Furniture { Item = o.Item, X = o.X, Y = o.Y, FrameX = o.FrameX, FrameY = o.FrameY, Chest = Items.Chests.Encode(o), Text=o.Tile==55?o.Name:null });
                    if (o.Shape != 0) rec.Shapes[g.SubIndex(o.X, g.Height - 1 - o.Y)] = o.Shape;
                }
            rec.Drops.Clear();
            foreach (WorldItem w in WorldItem.Live)
                if (w.room == room && !w.slatedForDeletetion && w.Stack.Stack > 0)
                    rec.Drops.Add(new RoomRecord.Drop { Type = w.Stack.Type, Stack = w.Stack.Stack, X = Mathf.RoundToInt(w.TPos.x), Y = Mathf.RoundToInt(w.TPos.y), Prefix = w.Stack.Prefix, Data = w.Stack.Data });
        }

        internal static void Apply(Room room, RoomRecord rec)
        {
            FineGrid g = FineGrid.For(room);
            int cells = g.Width * g.Height;
            bool In(int i) => i >= 0 && i < cells;
            foreach (int i in rec.RemovedFloors) if (i >= 0 && i < g.TilesW * g.TilesH) g.SetFloorRemoved(i % g.TilesW, i / g.TilesW, true);
            foreach (int i in rec.RemovedWalls) if (i >= 0 && i < g.TilesW * g.TilesH) g.SetWallRemoved(i % g.TilesW, i / g.TilesW, true);
            foreach (int i in rec.Dug) if (In(i)) g.Force(i % g.Width, i / g.Width, false);
            foreach (var kv in rec.Placed)
            {
                if (!In(kv.Key) || g.IsProtectedTile(kv.Key % g.Width, kv.Key / g.Width)) continue;
                g.Force(kv.Key % g.Width, kv.Key / g.Width, true);
                g.Placed[kv.Key] = kv.Value;
            }
            foreach (var kv in rec.Walls) if (In(kv.Key)) g.SetWall(kv.Key % g.Width, kv.Key / g.Width, kv.Value);
            foreach (var kv in rec.Ropes) if (In(kv.Key)) g.SetRope(kv.Key % g.Width, kv.Key / g.Width, kv.Value);
            foreach (RoomRecord.Furniture f in rec.Furnitures) Stations.Restore(room, f.Item, f.X, f.Y, f.FrameX, f.FrameY, f.Door, f.Chest, f.Text);
            foreach (var kv in rec.Beams) if (g.InTiles(kv.Key % g.TilesW, kv.Key / g.TilesW)) g.SetBeams(kv.Key % g.TilesW, kv.Key / g.TilesW, kv.Value, g.RemovedBeams.Contains(kv.Key));
            foreach (var kv in rec.Shapes) if (In(kv.Key)) SetShape(g, kv.Key % g.Width, kv.Key / g.Width, kv.Value);
            if (Online.OnlineModule.OwnsRoom(room))
                foreach (RoomRecord.Drop d in rec.Drops)
                    if (!CritterItems.Spoiled(new ItemStack(d.Type, d.Stack, d.Prefix) { Data = d.Data }))
                        WorldItem.Restore(room, d.X == RoomRecord.Unplaced ? Entrance(room, g) : new Vector2(d.X, d.Y), d.Type, d.Stack, d.Prefix, d.Data);
        }

        internal static void SetShape(FineGrid g, int sx, int sy, int shape)
        {
            if (g.Solid(sx, sy)) { g.SetShape(sx, sy, shape); return; }
            Items.PlacedObject o = FurnitureGrid.TryGet(g, out FurnitureGrid f) ? f.At(sx, g.Height - 1 - sy) : null;
            if (o == null || o.Shape == shape) return;
            o.Shape = shape;
            g.Touch(sx >> 1, sy >> 1);
        }

        /// <summary>联机换成房间控制者的状态时 items 为 false：地上物品另行同步。</summary>
        internal static void Wipe(Room room, bool items = true)
        {
            FineGrid g = FineGrid.For(room);
            foreach (int i in new List<int>(g.RemovedFloors)) g.SetFloorRemoved(i % g.TilesW, i / g.TilesW, false);
            foreach (int i in new List<int>(g.RemovedWalls)) g.SetWallRemoved(i % g.TilesW, i / g.TilesW, false);
            for (int sy = 0; sy < g.Height; sy++)
                for (int sx = 0; sx < g.Width; sx++)
                    if (g.Solid(sx, sy) != g.OrigSolid(sx, sy)) g.Force(sx, sy, g.OrigSolid(sx, sy));
            foreach (int i in new List<int>(g.Shapes.Keys)) g.SetShape(i % g.Width, i / g.Width, 0);
            g.Placed.Clear();
            foreach (int i in new List<int>(g.PlacedBeams.Keys)) g.SetBeams(i % g.TilesW, i / g.TilesW, 0, false);
            foreach (int i in new List<int>(g.RemovedBeams)) g.SetBeams(i % g.TilesW, i / g.TilesW, 0, false);
            foreach (int i in new List<int>(g.Walls.Keys)) g.SetWall(i % g.Width, i / g.Width, 0);
            foreach (int i in new List<int>(g.Ropes.Keys)) g.SetRope(i % g.Width, i / g.Width, 0);
            if (FurnitureGrid.TryGet(g, out FurnitureGrid f))
                foreach (Items.PlacedObject o in new List<Items.PlacedObject>(f.Objects)) f.Remove(o);
            if (!items) return;
            foreach (WorldItem w in new List<WorldItem>(WorldItem.Live))
                if (w.room == room) w.Destroy();
        }

        internal static void Refresh(Room room, RoomRecord rec)
        {
            FineGrid g = FineGrid.For(room);
            FurnitureGrid.TryGet(g, out FurnitureGrid f);
            bool[] chamber = Chambers(g, f, rec.Keep);
            int reverted = 0, kept = 0;
            for (int sy = 0; sy < g.Height; sy++)
                for (int sx = 0; sx < g.Width; sx++)
                {
                    if (!g.OrigSolid(sx, sy) || g.Solid(sx, sy)) continue;
                    if (chamber[g.SubIndex(sx, sy)]) { kept++; continue; }
                    if (f?.At(sx, g.Height - 1 - sy) != null || g.Rope(sx, sy) || g.Walls.ContainsKey(g.SubIndex(sx, sy)) || g.PlacedBeams.ContainsKey(g.Index(sx >> 1, sy >> 1))) continue;
                    g.Force(sx, sy, true);
                    reverted++;
                }
            foreach (int i in new List<int>(g.RemovedFloors))
            {
                int tx=i%g.TilesW,ty=i/g.TilesW;bool occupied=g.PlacedBeams.ContainsKey(i);
                for(int k=0;k<4&&!occupied;k++)
                {
                    int sx=tx*2+(k&1),sy=ty*2+(k>>1);
                    occupied=g.Solid(sx,sy)||g.Rope(sx,sy)||g.Walls.ContainsKey(g.SubIndex(sx,sy))||f?.At(sx,g.Height-1-sy)!=null;
                }
                if(occupied)continue;
                g.SetFloorRemoved(tx,ty,false);reverted++;
            }
            foreach (int i in new List<int>(g.RemovedWalls))
            {
                int tx=i%g.TilesW,ty=i/g.TilesW;bool keep=false;
                for(int k=0;k<4&&!keep;k++)
                {
                    int sub=g.SubIndex(tx*2+(k&1),ty*2+(k>>1));
                    keep=chamber[sub]||g.Walls.ContainsKey(sub)||g.Placed.ContainsKey(sub);
                }
                if(keep)continue;
                g.SetWallRemoved(tx,ty,false);reverted++;
            }
            int removed = 0;
            foreach (WorldItem w in new List<WorldItem>(WorldItem.Live))
            {
                if (w.room != room || w.slatedForDeletetion) continue;
                Vector2 c = w.CenterT;
                int sx = Mathf.FloorToInt(c.x / TerraTiles.Tile), sy = g.Height - 1 - Mathf.FloorToInt(c.y / TerraTiles.Tile);
                bool inside = sx >= 0 && sy >= 0 && sx < g.Width && sy < g.Height && chamber[g.SubIndex(sx, sy)];
                if (!inside) { w.Destroy(); removed++; }
            }
            rec.Epoch++;
            rec.Mined.Clear();
            int cycle = Stages.Cycle(room.game);
            rec.Next = NextCycle(room.game, rec.Name, cycle);
            OreMap.Forget(room);
            Log.Info($"refresh {rec.Name} cycle {cycle}: reverted {reverted}, kept {kept} chamber cells, removed {removed} drops, ore epoch {rec.Epoch}, next {rec.Next}");
        }

        internal static bool[] Chambers(FineGrid g, FurnitureGrid f, HashSet<int> keepWalls)
        {
            int w = g.Width, h = g.Height;
            var chamber = new bool[w * h];
            var seen = new bool[w * h];
            var region = new List<int>();
            var queue = new Queue<int>();
            keepWalls.Clear();
            bool Air(int sx, int sy)
            {
                if (g.Solid(sx, sy)) return false;
                if (f == null) return true;
                int t = f.TileAt(sx, h - 1 - sy);
                return t != 10 && t != 11 && t != 19 && !f.SolidForPlayer(sx, h - 1 - sy);
            }

            for (int start = 0; start < w * h; start++)
            {
                int x0 = start % w, y0 = start / w;
                if (seen[start] || !g.OrigSolid(x0, y0) || !Air(x0, y0)) continue;
                region.Clear();
                bool open = false;
                seen[start] = true;
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue();
                    region.Add(i);
                    int x = i % w, y = i / w;
                    if (!g.OrigSolid(x, y) || x == 0 || y == 0 || x == w - 1 || y == h - 1) open = true;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int n = nx + ny * w;
                        if (seen[n] || !Air(nx, ny)) continue;
                        seen[n] = true;
                        queue.Enqueue(n);
                    }
                }
                if (open) continue;
                foreach (int i in region)
                {
                    chamber[i] = true;
                    int x = i % w, y = i / w;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx >= 0 && ny >= 0 && nx < w && ny < h && g.OrigSolid(nx, ny) && !Air(nx, ny)) keepWalls.Add(nx + ny * w);
                        }
                }
            }
            return chamber;
        }

        private static int NextCycle(RainWorldGame game, string room, int cycle)
        {
            int[] r = Stages.RefreshCycles;
            return cycle + new System.Random(WorldGen.Hash(WorldGen.Seed(game), room + ":refresh:" + cycle)).Next(r[0], r[1] + 1);
        }
    }
}
