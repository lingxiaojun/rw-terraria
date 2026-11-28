using System.Collections.Generic;
using System.IO;
using System.Linq;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Tribes
{
    // 部族选房间：猫能进哪些房间、出场放哪、哪里能过夜、睡得下几只。
    internal static class ClanRooms
    {
        private static readonly Dictionary<string, bool> DeepRooms = new Dictionary<string, bool>();
        private static readonly Dictionary<string, int> SleepFloors = new Dictionary<string, int>();
        private static readonly HashSet<string> Counting = new HashSet<string>();

        private static bool Banned(AbstractRoom r, Clan clan = null) =>
            r == null || r.offScreenDen || Barred(r) || r.gate && !(clan != null && ClanGate.With(clan, r.world.game))
            || r.roomAttractions[CreatureTemplate.Type.Slugcat.Index] == AbstractRoom.CreatureRoomAttraction.Forbidden
            || r.shelter && r.world.brokenShelters[r.shelterIndex];

        // 临时：部族不过区域门，只留在外层空间
        internal static bool Barred(AbstractRoom r) => PlayerSys.Followers.Barred(r) || r.gate;

        internal static bool Passable(AbstractRoom r, Clan clan = null) => !Banned(r, clan) && !Deep(r);

        internal static bool Roamable(AbstractRoom r) => Passable(r) && !r.shelter;

        private static readonly HashSet<string> Pending = new HashSet<string>();
        internal static int Version;
        private static Dictionary<string, (long size, long time, float share, bool deep)> disk;

        private static bool Deep(AbstractRoom r)
        {
            lock (DeepRooms)
            {
                if (DeepRooms.TryGetValue(r.name, out bool deep)) return deep;
                if (Pending.Contains(r.name)) return false;
            }
            Preload(r.world);
            return false;
        }

        private static string DiskFile => Path.Combine(NavStore.CacheDir, "deeprooms.tsv");

        internal static void Preload(World world)
        {
            RainWorldGame game = world.game;
            List<(string name, string fileName)> rooms;
            lock (DeepRooms)
            {
                rooms = world.abstractRooms.Where(r => !DeepRooms.ContainsKey(r.name) && Pending.Add(r.name)).Select(r => (r.name, r.FileName)).ToList();
                if (rooms.Count == 0) return;
            }
            string store = DiskFile;
            float share = ContentDb.Float(Roster.Cfg, "deepShare", 0.5f);
            NavThreads.Run(() =>
            {
                try
                {
                    lock (Pending) if (disk == null) disk = Load(store);
                    bool wrote = false;
                    foreach (var (name, fileName) in rooms)
                    {
                        bool d = false;
                        try
                        {
                            string file = WorldLoader.FindRoomFile(WorldLoader.RoomNameManipulator(fileName, game), false, ".txt", false);
                            var info = file != null && File.Exists(file) ? new FileInfo(file) : null;
                            bool hit = false;
                            lock (Pending) if (info != null && disk.TryGetValue(file, out var c) && c.size == info.Length && c.time == info.LastWriteTimeUtc.Ticks && c.share == share) { d = c.deep; hit = true; }
                            if (!hit)
                            {
                                d = DeepOf(info == null ? null : File.ReadAllLines(file));
                                if (info != null) lock (Pending) { disk[file] = (info.Length, info.LastWriteTimeUtc.Ticks, share, d); wrote = true; }
                            }
                        }
                        catch (System.Exception e) { d = false; Log.Warn($"ClanRooms: deep check of {name} failed: {e.Message}"); }
                        lock (DeepRooms) { DeepRooms[name] = d; Pending.Remove(name); }
                    }
                    if (wrote) lock (Pending) Save(store, disk);
                }
                finally
                {
                    lock (DeepRooms) foreach (var (name, _) in rooms) Pending.Remove(name);
                    System.Threading.Interlocked.Increment(ref Version);
                }
                return 0;
            });
        }

        private static Dictionary<string, (long, long, float, bool)> Load(string store)
        {
            var d = new Dictionary<string, (long, long, float, bool)>();
            try
            {
                if (File.Exists(store))
                    foreach (string line in File.ReadAllLines(store))
                    {
                        string[] f = line.Split('	');
                        if (f.Length == 5 && long.TryParse(f[1], out long size) && long.TryParse(f[2], out long time) && float.TryParse(f[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sh))
                            d[f[0]] = (size, time, sh, f[4] == "1");
                    }
            }
            catch (System.Exception) { }
            return d;
        }

        private static void Save(string store, Dictionary<string, (long size, long time, float share, bool deep)> d)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(store));
                File.WriteAllLines(store, d.Select(kv => string.Join("	", kv.Key, kv.Value.size, kv.Value.time, kv.Value.share.ToString(System.Globalization.CultureInfo.InvariantCulture), kv.Value.deep ? "1" : "0")).ToArray());
            }
            catch (System.Exception e) { Log.Warn($"ClanRooms: deep cache not saved: {e.Message}"); }
        }

        private static bool DeepOf(string[] lines)
        {
            int water = lines == null ? 0 : int.Parse(lines[1].Split('|')[1]);
            List<RWCustom.IntVector2> floors = lines == null || water <= 0 ? null : Floors(lines);
            return floors != null && floors.Count > 0 && (float)floors.Count(t => t.y <= water) / floors.Count >= ContentDb.Float(Roster.Cfg, "deepShare", 0.5f);
        }

        private static string[] RoomLines(string fileName, RainWorldGame game)
        {
            string file = WorldLoader.FindRoomFile(WorldLoader.RoomNameManipulator(fileName, game), false, ".txt", false);
            return file != null && File.Exists(file) ? File.ReadAllLines(file) : null;
        }

        // 一格高的隧道里原版是爬行，睡不了
        private static bool Bunk(System.Func<int, int, bool> solid, int x, int y) => !solid(x, y) && solid(x, y - 1) && !solid(x, y + 1);

        // 原版关门判定的"进了避难所"：离入口的曼哈顿距离超过 6 格，且在避难所范围内
        internal static bool Chamber(AbstractRoom r, IEnumerable<RWCustom.IntVector2> entries, RWCustom.IntVector2 t) =>
            entries.All(e => RWCustom.Custom.ManhattanDistance(t, e) > 6) && ShelterDoor.IsTileInsideShelterRange(r, t);

        internal static List<RWCustom.IntVector2> Entries(Room room) =>
            room.shortcuts.Where(s => s.shortCutType == ShortcutData.Type.RoomExit).Select(s => s.StartTile).ToList();

        // 容量按房间文件（载入后的地形会被关着的避难所门挡住）：腔室里站得下（脚下实地、头顶有空）且和入口连通的格子，一格一只
        private static int Count(AbstractRoom r, int w, int h, System.Func<int, int, bool> solid, System.Func<int, int, bool> entrance)
        {
            bool Solid(int x, int y) => x < 0 || y < 0 || x >= w || y >= h || solid(x, y);
            var entries = new List<RWCustom.IntVector2>();
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) if (entrance(x, y)) entries.Add(new RWCustom.IntVector2(x, y));
            var seen = new HashSet<RWCustom.IntVector2>(entries); var open = new Queue<RWCustom.IntVector2>(entries);
            while (open.Count > 0)
            {
                var t = open.Dequeue();
                foreach (var d in new[] { new RWCustom.IntVector2(1, 0), new RWCustom.IntVector2(-1, 0), new RWCustom.IntVector2(0, 1), new RWCustom.IntVector2(0, -1) })
                {
                    var n = t + d;
                    if (!Solid(n.x, n.y) && seen.Add(n)) open.Enqueue(n);
                }
            }
            return seen.Count(t => t.y >= 1 && Bunk(Solid, t.x, t.y) && Chamber(r, entries, t));
        }

        private static int FileCapacity(string[] lines, AbstractRoom r)
        {
            string[] dims = lines[1].Split('|')[0].Split('*'), cells = lines[11].Split('|');
            int w = int.Parse(dims[0]), h = int.Parse(dims[1]);
            return Count(r, w, h, (x, y) => cells[x * h + h - 1 - y].StartsWith("1"), (x, y) => cells[x * h + h - 1 - y].StartsWith("4"));
        }

        private static List<RWCustom.IntVector2> Floors(string[] lines)
        {
            string[] dims = lines[1].Split('|')[0].Split('*'), cells = lines[11].Split('|');
            int w = int.Parse(dims[0]), h = int.Parse(dims[1]);
            var floors = new List<RWCustom.IntVector2>();
            for (int x = 0; x < w; x++)
                for (int y = 1; y < h; y++)
                    if (!cells[x * h + h - 1 - y].StartsWith("1") && cells[x * h + h - y].StartsWith("1")) floors.Add(new RWCustom.IntVector2(x, y));
            return floors;
        }

        internal static List<AbstractRoom> Neighbors(AbstractRoom r)
        {
            var rooms = new List<AbstractRoom>();
            for (int i = 0; i < r.connections.Length; i++)
                if (r.connections[i] >= 0 && r.world.GetAbstractRoom(r.connections[i]) is AbstractRoom next) rooms.Add(next);
            return rooms;
        }

        private static IEnumerable<AbstractRoom> Bfs(AbstractRoom from)
        {
            var seen = new HashSet<AbstractRoom> { from };
            var open = new Queue<AbstractRoom>();
            open.Enqueue(from);
            while (open.Count > 0)
            {
                AbstractRoom r = open.Dequeue();
                yield return r;
                if (!Through(r, from)) continue;
                foreach (AbstractRoom next in Neighbors(r))
                    if (Passable(next) && seen.Add(next)) open.Enqueue(next);
            }
        }

        internal static bool Through(AbstractRoom r, AbstractRoom from) => r == from || !r.shelter;

        // 出场房：都是避难所，同玩家一样从避难所开始一个周期
        private static bool Bed(AbstractRoom r, AbstractRoom player, ICollection<AbstractRoom> taken) => r.shelter && Passable(r) && r != player && !taken.Contains(r);

        internal static AbstractRoom Far(AbstractRoom player, ICollection<AbstractRoom> taken)
        {
            bool Free(AbstractRoom r) => Bed(r, player, taken);
            List<AbstractRoom> rooms = Bfs(player).Where(Free).ToList();
            if (rooms.Count == 0) rooms = new List<AbstractRoom>(player.world.abstractRooms).FindAll(Free);
            if (rooms.Count == 0) return null;
            int near = (int)(rooms.Count * (1f - ContentDb.Float(Roster.Cfg, "farShare", 0.5f)));
            return rooms[UnityEngine.Random.Range(near, rooms.Count)];
        }

        internal static AbstractRoom Near(AbstractRoom from, AbstractRoom player, ICollection<AbstractRoom> taken) =>
            Bfs(from).FirstOrDefault(r => Bed(r, player, taken));

        internal static List<(AbstractRoom room, int cap)> Camps(IEnumerable<AbstractRoom> bestFirst, Clan clan)
        {
            var camps = new List<(AbstractRoom, int)>();
            int room = 0, cats = clan.Cats.Count(c => c.Living);
            foreach (AbstractRoom r in bestFirst)
            {
                if (room >= cats) break;
                int cap = Passable(r) ? Capacity(r) - r.creatures.Count(a => a.state.alive && (Clans.CatOf(a) is Cat k ? k.Clan != clan : a.realizedCreature is Player q && !q.isNPC)) : 0;
                if (cap <= 0) continue;
                camps.Add((r, cap));
                room += cap;
            }
            return camps;
        }

        internal static int Capacity(AbstractRoom r)
        {
            if (r.shelter)
            {
                lock (SleepFloors) { if (SleepFloors.TryGetValue(r.name, out int floors)) return floors; if (!Counting.Add(r.name)) return 0; }
                string file = r.FileName, name = r.name; RainWorldGame game = r.world.game;
                NavThreads.Run(() =>
                {
                    int n = 0;
                    try { string[] lines = RoomLines(file, game); n = lines == null ? 0 : FileCapacity(lines, r); }
                    catch (System.Exception e) { Log.Warn($"ClanRooms: capacity of {name} failed: {e}"); }
                    finally { lock (SleepFloors) { SleepFloors[name] = n; Counting.Remove(name); } System.Threading.Interlocked.Increment(ref Version); }
                    return 0;
                });
                return 0;
            }
            WorldSys.RoomRecord rec = WorldSys.RoomStore.For(r.world.game)?.Records.FirstOrDefault(x => x.Name == r.name);
            return rec == null || rec.Houses.Count == 0 ? 0 : rec.Furnitures.Count(f => ItemDef.Get(f.Item)?.CreateTile == PlayerSys.BedSleep.BedTile);
        }
    }
}
