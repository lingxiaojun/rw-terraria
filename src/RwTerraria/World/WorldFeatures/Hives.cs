using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 蜂巢：泰拉攻击、雨世界武器或爆炸打中即打破，掉 hive.drops、放蜂并移除，hive.regrow 个周期后再长；记录随冬眠存档、死亡回滚。
    internal static class Hives
    {
        private const string NextFlag = "hive:", VoidFlag = "hiveVoid:";
        private const float Rad = 8f;
        private const int MaxWait = 200;

        private sealed class Waiting { internal int Ticks; }

        private static readonly ConditionalWeakTable<AbstractRoom, object> Seeded = new ConditionalWeakTable<AbstractRoom, object>();
        private static readonly ConditionalWeakTable<AbstractPhysicalObject, string> Added = new ConditionalWeakTable<AbstractPhysicalObject, string>();
        private static readonly ConditionalWeakTable<AbstractPhysicalObject, Waiting> Broken = new ConditionalWeakTable<AbstractPhysicalObject, Waiting>();

        internal static void Enable()
        {
            // 放蜂由本体 Update 里的 releaseBeesDelay / releaseBeesCounter 分几十 tick 放完，蜂还引用着本体，放完才移除
            On.SporePlant.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.room != null && Broken.TryGetValue(self.abstractPhysicalObject, out Waiting w)
                    && ((self.releaseBeesDelay == 0 && self.releaseBeesCounter == 0) || ++w.Ticks > MaxWait)) Remove(self);
            };
            On.SporePlant.HitByWeapon += (orig, self, weapon) =>
            {
                if (!(weapon is PuffBall)) TryBreak(self);
                orig(self, weapon);
            };
            On.SporePlant.HitByExplosion += (orig, self, hitFac, explosion, hitChunk) =>
            {
                if (hitFac > 0f) TryBreak(self);
                orig(self, hitFac, explosion, hitChunk);
            };
            On.Room.ShortCutsReady += (orig, self) =>
            {
                orig(self);
                if (self.game != null) Grow(self);
            };
        }

        internal static bool OnStalk(SporePlant s) => s.stalk != null && s.stalk.sporePlant == s;

        internal static bool IsBroken(SporePlant s) => Broken.TryGetValue(s.abstractPhysicalObject, out _);

        internal static IEnumerable<SporePlant> In(Room room)
        {
            foreach (var layer in room.physicalObjects)
                foreach (PhysicalObject o in layer)
                    if (o is SporePlant s && !s.slatedForDeletetion && OnStalk(s) && !IsBroken(s)) yield return s;
        }

        internal static void Hit(Room room, Rect box, float roomH)
        {
            if (room == null || box.width <= 0f) return;
            List<SporePlant> hit = null;
            foreach (SporePlant s in In(room))
            {
                Vector2 c = TerraScale.ToTerra(s.firstChunk.pos, roomH);
                float r = Rad / TerraScale.Px;
                float nx = Mathf.Clamp(c.x, box.xMin, box.xMax), ny = Mathf.Clamp(c.y, box.yMin, box.yMax);
                if ((c - new Vector2(nx, ny)).sqrMagnitude <= r * r) (hit ?? (hit = new List<SporePlant>())).Add(s);
            }
            if (hit != null) foreach (SporePlant s in hit) Break(s);
        }

        private static void TryBreak(SporePlant s)
        {
            if (s.room != null && !s.slatedForDeletetion && OnStalk(s) && !IsBroken(s)) Break(s);
        }

        internal static HashSet<int> DropItems()
        {
            var r = new HashSet<int>();
            foreach (object o in ContentDb.List(ContentDb.Obj(ContentDb.Game, "hive"), "drops"))
                if (o is Dictionary<string, object> d && ContentDb.Int(d, "item", 0) > 0) r.Add(ContentDb.Int(d, "item", 0));
            return r;
        }

        private static void Break(SporePlant s)
        {
            Room room = s.room;
            bool full = !s.Used;
            Broken.Add(s.abstractPhysicalObject, new Waiting());
            Dictionary<string, object> cfg = ContentDb.Obj(ContentDb.Game, "hive");
            Vector2 at = TerraScale.ToTerra(s.firstChunk.pos, FineGrid.For(room).Height * 10f);
            foreach (object o in ContentDb.List(cfg, "drops"))
            {
                if (!(o is Dictionary<string, object> d)) continue;
                int n = Random.Range(ContentDb.Int(d, "min", 1), ContentDb.Int(d, "max", 1) + 1);
                if (n > 0) WorldItem.Spawn(room, at, ContentDb.Int(d, "item", 0), n);
            }
            int[] r = ContentDb.Ints(cfg, "regrow");
            int wait = r.Length == 2 ? Random.Range(r[0], r[1] + 1) : 2;
            SporePlant.AbstractSporePlant a = s.AbstrSporePlant;
            if (Added.TryGetValue(a, out string name))
                SaveFlags.SetValue(room.game, NextFlag + name, (Stages.Cycle(room.game) + wait).ToString());
            else if (a.placedObjectIndex >= 0 && room.game.session is StoryGameSession ss)
            {
                a.isConsumed = true;
                ss.saveState.ReportConsumedItem(room.world, false, a.originRoom, a.placedObjectIndex, wait);
            }
            if (full) s.BeeTrigger();
            else if (s.releaseBeesCounter == 0 && s.releaseBeesDelay == 0) Remove(s);
            AutoTest.Runner.Trace($"hive broken in {room.abstractRoom.name} ({(full ? "full" : "empty")}), regrows in {wait} cycles");
        }

        private static void Remove(SporePlant s)
        {
            foreach (SporePlant.Bee b in new List<SporePlant.Bee>(s.bees))
                if (b.mode == SporePlant.Bee.Mode.BuzzAroundHive || b.mode == SporePlant.Bee.Mode.GetBackToHive) b.LoseOwner();
            if (s.stalk != null && s.stalk.sporePlant == s) s.stalk.sporePlant = null;
            AbstractPhysicalObject a = s.abstractPhysicalObject;
            s.Destroy();
            a.Room?.RemoveEntity(a);
            a.Destroy();
            AutoTest.Runner.Trace($"hive removed from {a.Room?.name}");
        }

        internal static List<string> Rooms(World world)
        {
            string region = world?.region?.name;
            RainWorldGame game = world?.game;
            if (region == null || game == null) return new List<string>();
            int[] n = ContentDb.Ints(Stages.Region(region), "hives");
            if (n.Length != 2) return new List<string>();
            int count = new System.Random(WorldGen.Hash(WorldGen.Seed(game), region + ":hiveCount")).Next(n[0], n[1] + 1);
            return WorldGen.PickRooms(world, region + ":hive", count, VoidFlag);
        }

        internal static bool Ripe(RainWorldGame game, string room)
        {
            string v = SaveFlags.Value(game, NextFlag + room);
            return v == null || !int.TryParse(v, out int cycle) || Stages.Cycle(game) >= cycle;
        }

        private static void Grow(Room room)
        {
            // 蜂巢是雨世界物体，联机时只由房间控制者长出，再同步给其他人
            if (!(room.game.session is StoryGameSession) || Aftermath.Closed(room.game) || !Online.OnlineModule.OwnsRoom(room) || Seeded.TryGetValue(room.abstractRoom, out _)) return;
            Seeded.Add(room.abstractRoom, null);
            string name = room.abstractRoom.name;
            if (!Ripe(room.game, name) || !Rooms(room.world).Contains(name)) return;
            IntVector2? spot = FindSpot(room, WorldGen.Hash(WorldGen.Seed(room.game), name + ":hive"));
            if (!spot.HasValue)
            {
                SaveFlags.Set(room.game, VoidFlag + name);
                Log.Info($"hive: no spot in {name}, moved to the next room");
                return;
            }
            var a = new SporePlant.AbstractSporePlant(room.world, null, room.GetWorldCoordinate(spot.Value), room.game.GetNewID(), room.abstractRoom.index, -2, null, false, false);
            Added.Add(a, name);
            room.abstractRoom.AddEntity(a);
            a.RealizeInRoom();
            Log.Info($"hive: {name} at tile {spot.Value}");
        }

        // 原始地形：本格与上一格为无杆空气，正下方 2~4 格处是地面（茎扎在上面），与出口连通，离管口与巢穴口远，不在水里
        private static IntVector2? FindSpot(Room room, int seed)
        {
            FineGrid g = FineGrid.For(room);
            bool[] reach = WorldGen.Reachable(room, g);
            var cand = new List<IntVector2>();
            for (int x = 3; x < room.TileWidth - 3; x++)
                for (int y = 5; y < room.TileHeight - 3; y++)
                {
                    if (!reach[x + y * room.TileWidth] || !Air(room, g, x, y) || !Air(room, g, x, y + 1) || g.NearDen(x * 2, y * 2)) continue;
                    int k = 1;
                    while (k <= 4 && Air(room, g, x, y - k)) k++;
                    if (k < 2 || k > 4 || g.OrigTerrain(x, y - k) != Room.Tile.TerrainType.Solid) continue;
                    bool ok = true;
                    for (int dx = -3; dx <= 3 && ok; dx++)
                        for (int dy = -3; dy <= 3 && ok; dy++)
                            ok = room.GetTile(x + dx, y + dy).Terrain != Room.Tile.TerrainType.ShortcutEntrance;
                    if (ok && room.water && room.FloatWaterLevel(room.MiddleOfTile(x, y - k + 1)) > (y - k) * 20f) ok = false;
                    if (ok) cand.Add(new IntVector2(x, y));
                }
            if (cand.Count == 0) return null;
            return cand[new System.Random(seed).Next(cand.Count)];
        }

        private static bool Air(Room room, FineGrid g, int x, int y)
        {
            Room.Tile t = room.GetTile(x, y);
            return g.OrigTerrain(x, y) == Room.Tile.TerrainType.Air && !t.AnyBeam && t.shortCut == 0;
        }
    }
}
