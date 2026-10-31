using System;
using System.Collections.Generic;
using RWCustom;
using RwTerraria.Progression;

namespace RwTerraria.WorldSys
{
    // 世界物件共用的随机落点工具：每个存档一个世界种子，按 salt 稳定地挑房间、在原始地形里找落点。
    internal static class WorldGen
    {
        private const string SeedKey = "seed", PickPrefix = "pick:";

        internal static void Enable()
        {
            On.DeathPersistentSaveData.ctor += (orig, self, slugcat) =>
            {
                orig(self, slugcat);
                SaveFlags.SetValue(self, SeedKey, UnityEngine.Random.Range(1, int.MaxValue).ToString());
            };
        }

        internal static int Seed(RainWorldGame game)
        {
            string v = SaveFlags.Value(game, SeedKey);
            if (v != null && int.TryParse(v, out int s)) return s;
            s = UnityEngine.Random.Range(1, int.MaxValue);
            SaveFlags.SetValue(game, SeedKey, s.ToString());
            return s;
        }

        internal static int Hash(int seed, string s)
        {
            unchecked
            {
                uint h = 2166136261 ^ (uint)seed;
                foreach (char c in s) h = (h ^ c) * 16777619;
                return (int)(h & 0x7FFFFFFF);
            }
        }

        /// <summary>按存档种子与 salt 洗牌候选房间，跳过已作废的，取前 n 个；洗出的顺序记进存档 pick:salt，改房间表时已有落点不会整体重洗。</summary>
        internal static List<string> PickRooms(World world, string salt, int n, string voidFlag)
        {
            var r = new List<string>();
            RainWorldGame game = world?.game;
            if (game == null || n <= 0) return r;
            var bossRooms = new HashSet<string>();
            foreach (Bosses.BossDef b in Bosses.BossDirector.Defs) if (b.Room != null) bossRooms.Add(b.Room);
            var cand = new List<string>();
            foreach (AbstractRoom a in world.abstractRooms)
                if (a != null && !a.shelter && !a.gate && !a.offScreenDen && !bossRooms.Contains(a.name)) cand.Add(a.name);
            cand.Sort(StringComparer.Ordinal);
            var rng = new System.Random(Hash(Seed(game), salt));
            for (int i = cand.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (cand[i], cand[j]) = (cand[j], cand[i]);
            }
            string key = PickPrefix + salt;
            var order = new List<string>();
            string saved = SaveFlags.Value(game, key);
            if (saved != null)
                foreach (string c in saved.Split(','))
                    if (cand.Contains(c) && !order.Contains(c)) order.Add(c);
            foreach (string c in cand) if (!order.Contains(c)) order.Add(c);
            string keep = string.Join(",", order.GetRange(0, Math.Min(order.Count, n * 2 + 8)).ToArray());
            if (keep != saved) SaveFlags.SetValue(game, key, keep);
            foreach (string c in order)
            {
                if (r.Count >= n) break;
                if (!SaveFlags.Has(game, voidFlag + c)) r.Add(c);
            }
            return r;
        }

        // 原始地形：脚下实心，本格及上两格为无杆空气，离管口 3 格以上，不在水里，与出口连通
        internal static IntVector2? FindSpot(Room room, int seed)
        {
            FineGrid g = FineGrid.For(room);
            bool[] reach = Reachable(room, g);
            var cand = new List<IntVector2>();
            for (int x = 2; x < room.TileWidth - 2; x++)
                for (int y = 2; y < room.TileHeight - 4; y++)
                {
                    if (g.OrigTerrain(x, y - 1) != Room.Tile.TerrainType.Solid || g.IsProtectedTile(x * 2, y * 2 - 1)) continue;
                    bool ok = reach[x + y * room.TileWidth];
                    for (int dy = 0; dy <= 2 && ok; dy++)
                    {
                        Room.Tile t = room.GetTile(x, y + dy);
                        ok = g.OrigTerrain(x, y + dy) == Room.Tile.TerrainType.Air && !t.AnyBeam && t.shortCut == 0;
                    }
                    for (int dx = -3; dx <= 3 && ok; dx++)
                        for (int dy = -3; dy <= 3 && ok; dy++)
                            ok = room.GetTile(x + dx, y + dy).Terrain != Room.Tile.TerrainType.ShortcutEntrance;
                    if (ok && room.water && room.FloatWaterLevel(room.MiddleOfTile(x, y)) > y * 20f - 20f) ok = false;
                    if (ok) cand.Add(new IntVector2(x, y));
                }
            if (cand.Count == 0) return null;
            return cand[new System.Random(seed).Next(cand.Count)];
        }

        internal static bool[] Reachable(Room room, FineGrid g)
        {
            int w = room.TileWidth, h = room.TileHeight;
            var seen = new bool[w * h];
            var q = new Queue<int>();
            if (room.shortcuts != null)
                foreach (ShortcutData s in room.shortcuts)
                {
                    if (s.shortCutType != ShortcutData.Type.RoomExit) continue;
                    int i = s.StartTile.x + s.StartTile.y * w;
                    if (s.StartTile.x < 0 || s.StartTile.y < 0 || s.StartTile.x >= w || s.StartTile.y >= h || seen[i]) continue;
                    seen[i] = true;
                    q.Enqueue(i);
                }
            while (q.Count > 0)
            {
                int i = q.Dequeue(), x = i % w, y = i / w;
                for (int k = 0; k < 4; k++)
                {
                    int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    int n = nx + ny * w;
                    if (seen[n] || g.OrigTerrain(nx, ny) == Room.Tile.TerrainType.Solid) continue;
                    seen[n] = true;
                    q.Enqueue(n);
                }
            }
            return seen;
        }
    }
}
