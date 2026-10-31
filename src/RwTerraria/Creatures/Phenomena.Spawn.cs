using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    internal static partial class Phenomena
    {
        internal static bool Unsafe(Room room)
        {
            AbstractRoom ar = room.abstractRoom;
            if (ar.shelter || ar.gate) return true;
            foreach (Pylon _ in Pylons.InRoom(room)) return true;
            foreach (Bosses.BossDef d in Bosses.BossDirector.Defs)
                if (d.Room == ar.name && Bosses.BossDirector.Unavailable(room.game, d) == null) return true;
            return false;
        }

        internal static bool Raining(Room room)
        {
            RainCycle rc = room.world?.rainCycle;
            return rc != null && rc.TimeUntilRain <= 0 && room.roomSettings.DangerType != RoomRain.DangerType.None;
        }

        private static void TrySpawn(Player p)
        {
            var rooms = new List<Room>();
            // 单屏房间整间都在屏幕里，刷不出
            if (!Raining(p.room) && p.room.cameraPositions.Length > 1 && Count(p.room) < Config.MaxPerRoom) rooms.Add(p.room);
            bool meteor = Meteorites.Zone(p.room);
            foreach (int c in p.room.abstractRoom.connections)
            {
                Room r = c < 0 ? null : p.room.world.GetAbstractRoom(c)?.realizedRoom;
                if (r == null || !r.fullyLoaded || rooms.Contains(r) || Unsafe(r) || Raining(r) || Count(r) >= Config.MaxPerRoom || meteor && !Meteorites.Zone(r)) continue;
                rooms.Add(r);
                // 雨世界预载的“最可能去的下一间”权重加倍，前方更容易有怪
                if (r.abstractRoom == p.room.game.roomRealizer?.probableNextRoom) rooms.Add(r);
            }
            if (rooms.Count == 0) return;
            Room room = rooms[_rng.Next(rooms.Count)];
            string id = Pick(room, Meteorites.Zone(room));
            if (id == null) return;
            MonsterDef def = MonsterDefs.Get(id, room.world.region?.name, Progression.Stages.Tier(room.game));
            TerraSpec t = def?.Body?.Terra;
            int w = t?.Width ?? 32, h = t?.Height ?? 32;
            if (!FindSpot(p, room, w, h, out Vector2 topLeft)) return;
            float roomH = FineGrid.For(room).Height * 10f;
            Vector2 center = TerraScale.ToRoom(topLeft + new Vector2(w * 0.5f, h * 0.5f), roomH);
            AbstractCreature ac = Monsters.Create(id, room.world, room.GetWorldCoordinate(center), room.game.GetNewID());
            if (ac == null) return;
            ac.saveCreature = false;
            // 相邻房间被雨世界卸载时留作抽象体，再进去还在；离远后由 Cleanup 消散
            ac.destroyOnAbstraction = false;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            (ac.realizedCreature as TerraCreature)?.PlaceAt(topLeft);
            Spawned.Add(new Live { Ac = ac });
            AutoTest.Runner.Trace($"phenomena: spawned {id} in {room.abstractRoom.name} at {topLeft} ({Count(room)}/{Config.MaxPerRoom})");
        }

        // 房间里活着的泰拉怪，含联机时别人刷的
        private static int Count(Room room)
        {
            int n = 0;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.creatureTemplate.type == TerraTemplate.Type && ac.state != null && !ac.state.dead) n++;
            return n;
        }

        private static string Pick(Room room, bool meteorZone)
        {
            List<KeyValuePair<string, float>> c = Candidates(room, meteorZone, true);
            float sum = 0f;
            foreach (var kv in c) sum += kv.Value;
            if (sum <= 0f) return null;
            double u = _rng.NextDouble() * sum;
            foreach (var kv in c)
                if ((u -= kv.Value) < 0) return kv.Key;
            return c[c.Count - 1].Key;
        }

        internal static List<KeyValuePair<string, float>> Candidates(Room room, bool meteorZone, bool capped = false)
        {
            string region = room.world.region?.name;
            int tier = Progression.Stages.Tier(room.game);
            var r = new List<KeyValuePair<string, float>>();
            foreach (string id in ContentDb.Layers.MonsterIds())
            {
                MonsterDef d = MonsterDefs.Get(id, region, tier);
                if (d?.Body?.Available != true) continue;
                float wsum = 0f;
                int alive = -1;
                foreach (AppearRule a in d.Appear)
                {
                    if (!a.Matches(room, meteorZone)) continue;
                    if (capped && a.Max > 0)
                    {
                        if (alive < 0) alive = Alive(room.world, id);
                        if (alive >= a.Max) continue;
                    }
                    wsum += a.Weight;
                }
                if (wsum > 0f) r.Add(new KeyValuePair<string, float>(id, wsum));
            }
            return r;
        }

        private static int Alive(World world, string id)
        {
            int n = 0;
            foreach (AbstractRoom ar in world.abstractRooms)
            {
                if (ar?.realizedRoom == null) continue;
                foreach (AbstractCreature ac in ar.creatures)
                    if (!ac.slatedForDeletion && ac.state != null && !ac.state.dead && Monsters.Of(ac) == id) n++;
            }
            return n;
        }

        // 随机取一格往下找地面，碰撞箱站上去不嵌实心、不在水里、不碰受保护格、不在任何镜头的可见范围（含外扩）内；
        // 离玩家（相邻房间里离通往玩家房间的入口）够远、玩家房间里又不超出消散距离，不在住户的家附近
        private static bool FindSpot(Player p, Room room, int w, int h, out Vector2 topLeft)
        {
            topLeft = default;
            FineGrid g = FineGrid.For(room);
            var t = new TerraTiles(g);
            float roomH = g.Height * 10f;
            float margin = Config.Margin * 16f * TerraScale.Px;
            Vector2? from = null;
            if (room == p.room) from = PlayerSys.PlayerBody.For(p).Center;
            else
            {
                int exit = room.abstractRoom.ExitIndex(p.room.abstractRoom.index);
                if (exit >= 0) from = TerraScale.ToTerra(room.MiddleOfTile(room.LocalCoordinateOfNode(exit)), roomH);
            }
            List<Npcs.Housing.Occupant> homes = Npcs.NpcWorld.For(room.game)?.Occupants(room.abstractRoom.name) ?? new List<Npcs.Housing.Occupant>();
            for (int k = 0; k < Config.Attempts; k++)
            {
                int i = _rng.Next(2, Mathf.Max(3, g.Width - 2)), j = _rng.Next(2, Mathf.Max(3, g.Height - 2));
                if (t.Solid(i, j)) continue;
                int ground = -1;
                for (int y = j + 1; y < g.Height && y <= j + 30; y++)
                    if (t.Solid(i, y) || t.Platform(i, y)) { ground = y; break; }
                if (ground < 0) continue;
                var pos = new Vector2(i * 16f + 8f - w * 0.5f, ground * 16f - h);
                if (TerraCollision.SolidCollision(t, pos, w, h) || g.IsProtectedTile(i, g.Height - 1 - ground)) continue;
                Vector2 center = pos + new Vector2(w * 0.5f, h * 0.5f);
                Vector2 rw = TerraScale.ToRoom(center, roomH);
                if (room.water && rw.y - h * 0.5f * TerraScale.Px < room.FloatWaterLevel(rw)) continue;
                float dist = from.HasValue ? (center - from.Value).magnitude : float.MaxValue;
                if (dist < Config.MinDistance * 16f || room == p.room && dist > Config.DespawnDistance * 16f) continue;
                var box = new Rect(rw.x - w * 0.5f * TerraScale.Px, rw.y - h * 0.5f * TerraScale.Px, w * TerraScale.Px, h * TerraScale.Px);
                if (System.Array.Exists(room.game.cameras, c => c.room == room && c.RectCurrentlyVisible(box, margin, true))) continue;
                bool nearHome = false;
                foreach (Npcs.Housing.Occupant o in homes)
                    if ((new Vector2(o.X * 16f + 8f, o.Y * 16f) - center).magnitude < Config.HomeRadius * 16f) { nearHome = true; break; }
                if (nearHome) continue;
                topLeft = pos;
                return true;
            }
            return false;
        }

        // 死了的、被销毁的移出名单；不在玩家所在或相邻房间、或在玩家房间但离得太远，累计超时就消散
        private static void Cleanup(Player p)
        {
            int limit = Mathf.RoundToInt(Config.DespawnSeconds * 40f);
            for (int i = Spawned.Count - 1; i >= 0; i--)
            {
                Live x = Spawned[i];
                Creature c = x.Ac.realizedCreature;
                AbstractRoom r = x.Ac.Room;
                if (x.Ac.slatedForDeletion || x.Ac.state == null || x.Ac.state.dead || r == null || c != null && c.slatedForDeletetion)
                {
                    Spawned.RemoveAt(i);
                    continue;
                }
                bool near = p != null && (r == p.room.abstractRoom
                    ? c != null && (TerraScale.ToTerra(c.mainBodyChunk.pos, 0f) - TerraScale.ToTerra(p.mainBodyChunk.pos, 0f)).magnitude <= Config.DespawnDistance * 16f
                    : System.Array.IndexOf(p.room.abstractRoom.connections, r.index) >= 0);
                x.Away = near ? 0 : x.Away + 1;
                if (x.Away <= limit) continue;
                AutoTest.Runner.Trace($"phenomena: {Monsters.Of(x.Ac)} faded away");
                Remove(x.Ac);
                Spawned.RemoveAt(i);
            }
        }

        private static void Remove(AbstractCreature ac)
        {
            ac.realizedCreature?.Destroy();
            ac.Room?.RemoveEntity(ac);
            ac.Destroy();
        }
    }
}
