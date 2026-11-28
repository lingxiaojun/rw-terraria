using System;
using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 陨石：冬眠成功时选落点，房间加载时堆成陨石块，醒来播报。
    internal static class Meteorites
    {
        internal const int Tile = 37, ZoneTiles = 75, BurnBuff = 67;
        private const int SpanTiles = 10, Hellstone = 58;
        private const string SpotKey = "meteor:spot", LandedFlag = "meteor:landed", NewsFlag = "meteor:news";

        private sealed class Counter { internal int N; internal bool Dirty = true; }
        private static readonly GameTable<Room, Counter> Counts = new GameTable<Room, Counter>();

        private static Dictionary<string, object> Cfg => ContentDb.Obj(ContentDb.Game, "meteorite");

        internal static void Enable()
        {
            FineGrid.TileChanged += (g, tx, ty) => { if (Counts.TryGetValue(g.Room, out Counter c)) c.Dirty = true; };
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                if (survived && !Aftermath.Closed(game) && Online.OnlineModule.IsHost)
                {
                    try { CycleCheck(game); }
                    catch (Exception e) { Log.Error($"meteorite: {e}"); }
                }
                orig(self, game, survived, malnourished);
            };
        }

        internal static int Blocks(Room room)
        {
            if (room == null) return 0;
            Counter c = Counts.GetValue(room, r => new Counter());
            if (!c.Dirty) return c.N;
            FineGrid g = FineGrid.For(room);
            c.N = 0;
            foreach (var kv in g.Placed)
                if (kv.Value == Tile && g.Solid(kv.Key % g.Width, kv.Key / g.Width)) c.N++;
            c.Dirty = false;
            return c.N;
        }

        internal static bool Zone(Room room) => room != null && Blocks(room) >= ZoneTiles;

        private struct Spot
        {
            internal string Room;
            internal int X, Y, N;
            internal string Region => Room.Split('_')[0];
        }

        private static Spot? Current(RainWorldGame game)
        {
            string[] v = SaveFlags.Value(game, SpotKey)?.Split(',');
            if (v == null || v.Length != 4 || !int.TryParse(v[1], out int x) || !int.TryParse(v[2], out int y) || !int.TryParse(v[3], out int n)) return null;
            return new Spot { Room = v[0], X = x, Y = y, N = n };
        }

        internal static bool Remaining(RainWorldGame game)
        {
            Spot? s = Current(game);
            if (s == null) return false;
            if (!SaveFlags.Has(game, LandedFlag)) return true;
            Room live = game.world?.GetAbstractRoom(s.Value.Room)?.realizedRoom;
            if (live != null) return Blocks(live) > 0;
            RoomRecord rec = RoomStore.For(game)?.Get(s.Value.Room);
            if (rec != null)
                foreach (int k in rec.Placed.Values) if (k == Tile) return true;
            return false;
        }

        internal static bool Mark(RainWorldGame game, out string room, out Vector2 pos)
        {
            Spot? s = Current(game);
            room = s?.Room;
            pos = s == null ? default : new Vector2((s.Value.X + 0.5f) * 20f, (s.Value.Y + 1) * 20f + 30f);
            return s != null && Remaining(game);
        }

        internal static string CycleCheck(RainWorldGame game, string[] regions = null)
        {
            Dictionary<string, object> c = Cfg;
            if (c == null || RoomStore.For(game) == null || Stages.Cycle(game) < ContentDb.Int(c, "fromCycle", 0) || Remaining(game)) return null;
            bool first = Current(game) == null;
            if (!first && UnityEngine.Random.value >= ContentDb.Float(c, "chance", 1f / 3f)) return null;
            return Drop(game, regions, new System.Random(UnityEngine.Random.Range(1, int.MaxValue)));
        }

        internal static string Drop(RainWorldGame game, string[] regions, System.Random rng)
        {
            Dictionary<string, object> c = Cfg;
            if (regions == null || regions.Length == 0) regions = ContentDb.Strs(c, "regions");
            int[] n = ContentDb.Ints(c, "blocks");
            if (n.Length != 2) n = new[] { 120, 180 };
            RoomStore store = RoomStore.For(game);
            if (store == null) return null;
            foreach (AbstractRoom a in game.world?.abstractRooms ?? new AbstractRoom[0])
                if (a?.realizedRoom != null) WorldRefresh.Capture(a.realizedRoom);

            var exclude = new HashSet<string>();
            foreach (Bosses.BossDef b in Bosses.BossDirector.Defs) if (b.Room != null) exclude.Add(b.Room);
            foreach (Npcs.Resident r in Npcs.NpcWorld.For(game)?.Residents ?? new List<Npcs.Resident>()) if (r.Room != null) exclude.Add(r.Room);
            foreach (AbstractCreature ac in game.Players)
                if (ac.Room?.name != null) exclude.Add(ac.Room.name);

            var cand = new List<Spot>();
            foreach (string region in regions)
            {
                foreach (Pylon p in Pylons.Of(region)) exclude.Add(p.Room);
                foreach (string name in WorldRooms(region))
                {
                    if (exclude.Contains(name) || Built(store.Get(name))) continue;
                    RoomGeo geo = RoomGeo.Load(name);
                    // 单屏房间整间都在屏幕里，陨石区的怪刷不出
                    List<Vector2Int> spots = geo == null || geo.Cameras < 2 ? null : FindSpots(geo);
                    if (spots == null || spots.Count == 0) continue;
                    Vector2Int at = spots[rng.Next(spots.Count)];
                    cand.Add(new Spot { Room = name, X = at.x, Y = at.y });
                }
            }
            if (cand.Count == 0) { Log.Warn("meteorite: no landing room"); return null; }
            Spot s = cand[rng.Next(cand.Count)];
            s.N = rng.Next(n[0], n[1] + 1);
            SaveFlags.SetValue(game, SpotKey, $"{s.Room},{s.X},{s.Y},{s.N}");
            SaveFlags.Clear(game, LandedFlag);
            SaveFlags.Set(game, NewsFlag);
            Log.Info($"meteorite: dropped in {s.Room} at tile ({s.X},{s.Y}), {s.N} blocks, {cand.Count} candidate rooms");
            return s.Room;
        }

        private static bool Built(RoomRecord r) =>
            r != null && (r.Placed.Count > 0 || r.Walls.Count > 0 || r.Ropes.Count > 0 || r.Furnitures.Count > 0 || r.Houses.Count > 0);

        private static List<string> WorldRooms(string region)
        {
            var r = new List<string>();
            string lower = region.ToLowerInvariant();
            string path = AssetManager.ResolveFilePath(Path.Combine("world", Path.Combine(lower, "world_" + lower + ".txt")));
            if (!File.Exists(path)) return r;
            bool rooms = false;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line == "ROOMS") { rooms = true; continue; }
                if (line == "END ROOMS") break;
                if (!rooms || line.Length == 0 || line.StartsWith("(") || line.StartsWith("//")) continue;
                string[] p = line.Split(':');
                string name = p[0].Trim(), tag = p.Length > 2 ? p[2].Trim() : "";
                if (name.StartsWith("GATE_") || name.Contains("OFFSCREEN") || tag.Contains("SHELTER") || tag == "GATE" || tag.StartsWith("SCAV")) continue;
                r.Add(name);
            }
            return r;
        }

        private static List<Vector2Int> FindSpots(RoomGeo g)
        {
            var r = new List<Vector2Int>();
            var ground = new int[g.W];
            for (int x = 0; x < g.W; x++)
            {
                ground[x] = -1;
                for (int y = g.H - 1; y >= 0; y--)
                {
                    int t = g.Terrain(x, y);
                    if (t == 0 && !g.Shortcut(x, y)) continue;
                    if (t == 1 || t == 2) ground[x] = y;
                    break;
                }
            }
            for (int x0 = 2; x0 + SpanTiles <= g.W - 2; x0++)
            {
                int lo = int.MaxValue, hi = -1;
                bool ok = true;
                for (int x = x0; x < x0 + SpanTiles && ok; x++)
                {
                    int y = ground[x];
                    ok = y >= 2 && y <= g.H - 10 && y > g.Water && (x == x0 || Mathf.Abs(y - ground[x - 1]) <= 1);
                    lo = Math.Min(lo, y);
                    hi = Math.Max(hi, y);
                }
                if (!ok || hi - lo > 3) continue;
                for (int x = x0 - 2; x < x0 + SpanTiles + 2 && ok; x++)
                    for (int y = lo - 2; y <= hi + 8 && ok; y++)
                        ok = !g.Shortcut(x, y);
                if (ok) r.Add(new Vector2Int(x0 + SpanTiles / 2, ground[x0 + SpanTiles / 2]));
            }
            return r;
        }

        internal static void OnRoomLoaded(Room room)
        {
            RainWorldGame game = room.game;
            Spot? cur = Current(game);
            if (cur == null || cur.Value.Room != room.abstractRoom.name || SaveFlags.Has(game, LandedFlag)) return;
            Spot s = cur.Value;
            int placed = Pile(FineGrid.For(room), s, new System.Random(WorldGen.Hash(s.X * 977 + s.Y, s.Room)));
            SaveFlags.Set(game, LandedFlag);
            Log.Info($"meteorite: landed in {s.Room}, {placed} blocks");
        }

        private static int Pile(FineGrid g, Spot s, System.Random rng)
        {
            int r = rng.Next(9, 12), cx = s.X * 2;
            var w = new float[2 * r + 1];
            var h = new int[w.Length];
            float sum = 0f;
            for (int d = -r; d <= r; d++) sum += w[d + r] = 1f - (float)(d * d) / ((r + 1) * (r + 1));
            int total = 0;
            for (int i = 0; i < w.Length; i++)
            {
                h[i] = Mathf.Max(1, Mathf.RoundToInt(w[i] * s.N / sum) + (i > 1 && i < w.Length - 2 ? rng.Next(-1, 2) : 0));
                total += h[i];
            }
            for (int k = 0; total != s.N && k < 1000; k++)
            {
                int i = r + rng.Next(-r / 2, r / 2 + 1);
                if (total < s.N) { h[i]++; total++; }
                else if (h[i] > 1) { h[i]--; total--; }
            }
            int placed = 0;
            for (int i = 0; i < w.Length; i++)
            {
                int sx = cx + i - r, sy = g.Height - 1;
                while (sy >= 0 && !g.Solid(sx, sy)) sy--;
                for (int k = 1; k <= h[i]; k++)
                {
                    var rods = Items.BeamBuilding.Drops(g, sx >> 1, (sy + k) >> 1);
                    if (g.Place(sx, sy + k) == EditResult.Changed)
                    {
                        foreach (var d in rods) Items.WorldItem.Spawn(g.Room, new Vector2(sx * TerraTiles.Tile + 8f, (g.Height - 1 - sy - k) * TerraTiles.Tile + 8f), d.Key, d.Value);
                        g.Placed[g.SubIndex(sx, sy + k)] = Tile;
                        placed++;
                    }
                }
            }
            return placed;
        }

        internal static void Tick(Player p)
        {
            RainWorldGame game = p.room.game;
            if (SaveFlags.Has(game, NewsFlag))
            {
                SaveFlags.Clear(game, NewsFlag);
                Announce(game);
            }
            if (PlayerStats.Of(p).FireWalk) return;
            bool meteor = Blocks(p.room) > 0;
            OreMap ores = OreMap.For(p.room);
            if (!meteor && (ores == null || ores.Count == 0)) return;
            FineGrid g = FineGrid.For(p.room);
            Rect b = PlayerSys.PlayerBody.For(p).Hitbox;
            for (int i = Mathf.FloorToInt(b.xMin / TerraTiles.Tile) - 1; i <= Mathf.FloorToInt(b.xMax / TerraTiles.Tile) + 1; i++)
                for (int j = Mathf.FloorToInt(b.yMin / TerraTiles.Tile) - 1; j <= Mathf.FloorToInt(b.yMax / TerraTiles.Tile) + 1; j++)
                {
                    int sy = g.Height - 1 - j;
                    if (!g.Solid(i, sy)) continue;
                    bool hot = meteor && g.Placed.TryGetValue(g.SubIndex(i, sy), out int k) && k == Tile || ores != null && ores.TileAt(i, sy) == Hellstone;
                    if (!hot) continue;
                    if (b.xMax < i * TerraTiles.Tile || b.xMin > i * TerraTiles.Tile + TerraTiles.Tile || b.yMax < j * TerraTiles.Tile - 0.5f || b.yMin > j * TerraTiles.Tile + 16.5f) continue;
                    PlayerBuffs.For(p).Add(BurnBuff, 20);
                    return;
                }
        }

        internal static string Announce(RainWorldGame game)
        {
            Spot? s = Current(game);
            if (s == null) return null;
            string region = Region.GetRegionFullName(s.Value.Region, game.StoryCharacter);
            if (game.rainWorld.inGameTranslator != null) region = game.rainWorld.inGameTranslator.Translate(region);
            string text = Lang.Get("msg.meteor.landed", "text", VanillaDataSys.TerraLang.Get("LegacyWorldGen.59"), "region", region);
            UI.TerraChat.Add(text, new Color32(50, 255, 130, 255));
            return text;
        }

        private sealed class RoomGeo
        {
            internal int W, H, Water = -1, Cameras;
            private byte[] _terrain;
            private bool[] _shortcut;

            internal int Terrain(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? 1 : _terrain[x + y * W];
            internal bool Shortcut(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && _shortcut[x + y * W];

            // 第 2 行 宽*高|水位，第 4 行机位，第 12 行逐格（列优先、自顶向下）“地形,标记…”：地形 4 为管口，标记 3/4/5/9/12 为各类管道
            internal static RoomGeo Load(string room)
            {
                string path = WorldLoader.FindRoomFile(room, false, ".txt", false);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                string[] lines = File.ReadAllLines(path);
                if (lines.Length < 12) return null;
                try
                {
                    string[] head = lines[1].Split('|');
                    string[] size = head[0].Split('*');
                    var g = new RoomGeo { W = int.Parse(size[0]), H = int.Parse(size[1]), Cameras = lines[3].Split('|').Length };
                    if (head.Length > 1 && head[1] != "-1") g.Water = int.Parse(head[1]);
                    g._terrain = new byte[g.W * g.H];
                    g._shortcut = new bool[g.W * g.H];
                    string[] cells = lines[11].Split('|');
                    int x = 0, y = g.H - 1;
                    for (int c = 0; c < cells.Length - 1 && x < g.W; c++)
                    {
                        string[] f = cells[c].Split(',');
                        int i = x + y * g.W;
                        g._terrain[i] = byte.Parse(f[0]);
                        bool sc = g._terrain[i] == 4;
                        for (int k = 1; k < f.Length; k++)
                            if (f[k] == "3" || f[k] == "4" || f[k] == "5" || f[k] == "9" || f[k] == "12") sc = true;
                        g._shortcut[i] = sc;
                        if (--y < 0) { y = g.H - 1; x++; }
                    }
                    return g;
                }
                catch (FormatException) { return null; }
            }
        }
    }
}
