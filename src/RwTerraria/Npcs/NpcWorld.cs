using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Npcs
{
    /// <summary>家与位置为泰拉格/泰拉 px（房间左上原点，y 向下）。</summary>
    internal sealed class Resident
    {
        internal string Id, Name, Room;
        internal int HomeX = -1, HomeY = -1;
        /// <summary>脚底中点；X &lt; 0 表示还没摆放。</summary>
        internal float X = -1f, Y = -1f;
        internal int Life = -1, DiedCycle = -1;

        internal bool Alive => DiedCycle < 0;
        internal bool Homeless => HomeX < 0;
        internal NpcDef Def => NpcDefs.Get(Id);

        internal string GivenOrTypeName => string.IsNullOrEmpty(Name) ? Def?.TypeName ?? Id : Name;

        internal string FullName => TerraLang.Get("Game.NPCTitle").Replace("{0}", Name ?? "").Replace("{1}", Def?.TypeName ?? Id);

        internal string Encode() => string.Join(";", new[]
        {
            Id, (Name ?? "").Replace(";", ""), Room ?? "", HomeX.ToString(), HomeY.ToString(),
            X.ToString("0.#", CultureInfo.InvariantCulture), Y.ToString("0.#", CultureInfo.InvariantCulture), Life.ToString(), DiedCycle.ToString(),
        });

        internal static Resident Decode(string s)
        {
            string[] p = s.Split(';');
            if (p.Length < 9 || p[0].Length == 0) return null;
            return new Resident
            {
                Id = p[0], Name = p[1], Room = p[2].Length > 0 ? p[2] : null, HomeX = Int(p[3]), HomeY = Int(p[4]),
                X = Float(p[5]), Y = Float(p[6]), Life = Int(p[7]), DiedCycle = Int(p[8]),
            };
        }

        private static int Int(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : -1;
        private static float Float(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : -1f;
    }

    /// <summary>
    /// 开局从存档串读，冬眠成功时写回（与房间记录同步回滚）；所在房间实体化时生成 TownNpc，卸载时记回位置、血量。
    /// </summary>
    internal sealed class NpcWorld
    {
        internal const string Key = "RWTNPC";
        internal const string GuideId = "guide", GuideRoom = "SU_A22", GuideShelter = "SU_S01";

        private static readonly ConditionalWeakTable<RainWorldGame, NpcWorld> Worlds = new ConditionalWeakTable<RainWorldGame, NpcWorld>();

        internal readonly List<Resident> Residents = new List<Resident>();
        internal readonly Dictionary<Resident, TownNpc> Live = new Dictionary<Resident, TownNpc>();
        internal readonly RainWorldGame Game;

        private NpcWorld(RainWorldGame game) => Game = game;

        /// <summary>故事模式以外为 null。</summary>
        internal static NpcWorld For(RainWorldGame game)
        {
            if (!(game?.session is StoryGameSession s)) return null;
            return Worlds.GetValue(game, g => Load(g, s.saveState));
        }

        /// <summary>丢掉内存中的住户（实体一并移除），下次访问从存档串重读。</summary>
        internal static void Forget(RainWorldGame game)
        {
            if (Worlds.TryGetValue(game, out NpcWorld w))
                foreach (Resident r in new List<Resident>(w.Live.Keys)) w.Unrealize(r);
            Worlds.Remove(game);
        }

        internal Resident Get(string id) => Residents.Find(r => r.Id == id);

        /// <summary>解不出或重名的住户串原样写回，不丢。</summary>
        private readonly List<string> _raw = new List<string>();

        private static NpcWorld Load(RainWorldGame game, SaveState save)
        {
            var w = new NpcWorld(game);
            if (Aftermath.Closed(game)) return w;
            foreach (string e in save.unrecognizedSaveStrings)
                if (e.StartsWith(Key + "<svB>"))
                {
                    Resident r = Resident.Decode(e.Substring(Key.Length + 5));
                    if (r != null && w.Get(r.Id) == null) w.Residents.Add(r);
                    else w._raw.Add(e);
                }
            if (w.Get(GuideId) == null && NpcDefs.Get(GuideId) != null)
                w.Residents.Add(new Resident { Id = GuideId, Room = GuideRoom, Name = NpcDefs.Get(GuideId).RandomName(new System.Random(save.seed)) });
            return w;
        }

        internal void WriteTo(SaveState save)
        {
            foreach (KeyValuePair<Resident, TownNpc> kv in Live) kv.Value.Store();
            save.unrecognizedSaveStrings.RemoveAll(e => e.StartsWith(Key + "<svB>"));
            save.unrecognizedSaveStrings.AddRange(_raw);
            foreach (Resident r in Residents) save.unrecognizedSaveStrings.Add(Key + "<svB>" + r.Encode());
        }

        /// <summary>某房间里有家的活着的住户（ignore 除外）。</summary>
        internal List<Housing.Occupant> Occupants(string room, string ignore = null)
        {
            var l = new List<Housing.Occupant>();
            foreach (Resident r in Residents)
                if (r.Alive && !r.Homeless && r.Room == room && r.Id != ignore) l.Add(new Housing.Occupant { Who = r.Id, X = r.HomeX, Y = r.HomeY });
            return l;
        }


        internal void OnRoomLoaded(Room room)
        {
            string name = room.abstractRoom.name;
            FineGrid g = FineGrid.For(room);
            foreach (Resident r in Residents)
            {
                if (!r.Alive || r.Room != name || Live.ContainsKey(r) || r.Def == null || r.Def.Disabled) continue;
                if (!r.Homeless)
                {
                    if (Housing.StillHome(g, r.HomeX, r.HomeY, r.Id, Occupants(name, r.Id))) { r.HomeX = Housing.BestX; r.HomeY = Housing.BestY; }
                    else
                    {
                        Log.Info($"npc {r.Id}: house in {name} at ({r.HomeX},{r.HomeY}) no longer valid, homeless");
                        r.HomeX = r.HomeY = -1;
                    }
                }
                Realize(room, r);
            }
        }

        internal void OnRoomUnloaded(Room room)
        {
            foreach (KeyValuePair<Resident, TownNpc> kv in new List<KeyValuePair<Resident, TownNpc>>(Live))
                if (kv.Value.room == room || kv.Value.room == null)
                {
                    kv.Value.Store();
                    kv.Value.Destroy();
                    Live.Remove(kv.Key);
                }
            RecordHouses(room);
        }

        internal TownNpc Realize(Room room, Resident r)
        {
            if (Live.TryGetValue(r, out TownNpc have) && !have.slatedForDeletetion) return have;
            NpcDef def = r.Def;
            if (def == null) return null;
            var npc = new TownNpc(this, r, def, room);
            room.AddObject(npc);
            Live[r] = npc;
            return npc;
        }

        internal void Unrealize(Resident r)
        {
            if (!Live.TryGetValue(r, out TownNpc n)) return;
            n.Store();
            n.Destroy();
            Live.Remove(r);
        }

        internal static void RecordHouses(Room room)
        {
            RoomRecord rec = WorldRefresh.Record(room);
            if (rec == null) return;
            rec.Houses.Clear();
            rec.Houses.AddRange(Housing.Scan(FineGrid.For(room)));
        }


        /// <summary>周期切换：先重查已加载房间的房屋，再逐个入住，直到没有空房屋或没有要来的 NPC。</summary>
        internal List<Resident> CycleArrivals()
        {
            WorldMapData.For(Game).Complete();
            foreach (AbstractRoom a in Game.world.abstractRooms)
                if (a?.realizedRoom != null) RecordHouses(a.realizedRoom);
            var came = new List<Resident>();
            if (Aftermath.Closed(Game)) return came;
            for (int n = 0; n <= NpcDefs.All.Count; n++)
            {
                Resident r = ArriveOne();
                if (r == null || came.Contains(r)) break;
                came.Add(r);
            }
            return came;
        }

        /// <summary>
        /// 阶段够的 NPC 里，先是在场无家的、再是未来过或死后满重生周期的，各按泰拉 NPC 类型号顺序，第一个住进任一空房屋。
        /// 向导开局在 SU_A22 无家，同样入住；死后满周期而无空房屋时回到 SU_A22 无家。第一次入住记剧情时间戳 npc.&lt;id&gt;。
        /// </summary>
        private Resident ArriveOne()
        {
            int tier = Stages.Tier(Game), cycle = Stages.Cycle(Game);
            RoomStore store = RoomStore.For(Game);
            // 已在场的无家 NPC 先入住，之后才来新的或重生的
            foreach (bool homelessPass in new[] { true, false })
            foreach (NpcDef def in NpcDefs.All)
            {
                if (def.Stage > tier || def.Disabled || !Progression.Conditions.Check(def.MoveInWhen, Game)) continue;
                Resident r = Get(def.Id);
                if (r?.Room != null && WorldMapData.LocationError(Game, r.Room.Split('_')[0], r.Room) != null) continue;
                bool homeless = r != null && r.Alive && r.Homeless;
                if (homeless != homelessPass) continue;
                bool due = homeless || r == null || (!r.Alive && cycle >= r.DiedCycle + def.RespawnCycles);
                if (!due) continue;
                bool housed = FreeHouse(store, def.Id, out string room, out Vector2Int home);
                if (!housed && def.Id == GuideId && r != null && !r.Alive)
                {
                    Revive(r, GuideRoom, -1, -1);
                    Announce(r);
                    return r;
                }
                if (!housed) continue;
                if (r == null)
                {
                    r = new Resident { Id = def.Id, Name = def.RandomName(new System.Random(WorldGen.Hash(WorldGen.Seed(Game), def.Id + ":name:" + cycle))) };
                    Residents.Add(r);
                    Story.Stamp("npc." + def.Id, Game);
                }
                else if (r.Alive) Unrealize(r);
                Revive(r, room, home.x, home.y);
                Announce(r);
                return r;
            }
            return null;
        }

        private void Announce(Resident r)
        {
            string text = TerraLang.Get("Announcement.HasArrived").Replace("{0}", r.FullName);
            UI.TerraChat.Add(text, new Color32(50, 125, 255, 255));
            Log.Info($"npc {r.Id} moved in: room {r.Room} home ({r.HomeX},{r.HomeY})");
        }

        /// <summary>复活或入住到 room 的家（-1 = 无家），所在房间已实体化则立即生成。</summary>
        internal void Revive(Resident r, string room, int homeX, int homeY)
        {
            Unrealize(r);
            r.Room = room;
            r.HomeX = homeX;
            r.HomeY = homeY;
            r.X = homeX >= 0 ? homeX * 16f + 8f : -1f;
            r.Y = homeX >= 0 ? homeY * 16f : -1f;
            r.Life = -1;
            r.DiedCycle = -1;
            Room loaded = RoomByName(room);
            if (loaded != null) Realize(loaded, r);
        }

        internal Room RoomByName(string name)
        {
            if (name == null || Game.world == null) return null;
            AbstractRoom a = Game.world.GetAbstractRoom(name);
            return a?.realizedRoom != null && a.realizedRoom.fullyLoaded ? a.realizedRoom : a?.realizedRoom;
        }

        /// <summary>记录里第一个空着的房屋（房间按名字排序）。</summary>
        private bool FreeHouse(RoomStore store, string who, out string room, out Vector2Int home)
        {
            room = null;
            home = default;
            if (store == null) return false;
            var recs = new List<RoomRecord>(store.Records);
            if (!recs.Exists(r => r.Houses.Count > 0)) return false;
            recs.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (RoomRecord rec in recs)
            {
                if (WorldMapData.LocationError(Game, rec.Name.Split('_')[0], rec.Name) != null) continue;
                foreach (Vector2Int h in rec.Houses)
                {
                    bool taken = Residents.Exists(o => o.Alive && o.Id != who && o.Room == rec.Name && o.HomeX == h.x && o.HomeY == h.y);
                    if (taken) continue;
                    room = rec.Name;
                    home = h;
                    return true;
                }
            }
            return false;
        }

        /// <summary>过 respawnCycles 个周期后在周期切换时重新入住。</summary>
        internal void Died(Resident r)
        {
            r.DiedCycle = Stages.Cycle(Game);
            Live.Remove(r);
            UI.TerraChat.Add(TerraLang.Get("LegacyMisc.19").Replace("{0}", r.FullName), new Color32(255, 25, 25, 255));
            Log.Info($"npc {r.Id} died in {r.Room} at cycle {r.DiedCycle}");
        }
    }
}
