using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 每小格一字节矿物图（0 = 无，否则为 TileIds 序号），种子 = 房间名 + 重生纪元。
    // 当前不实心、玩家放置、腔室保留的小格不长矿，但脉心候选不看这些，矿脉布局只随纪元变。
    internal sealed class OreMap
    {
        private const int CenterMaxDepth = 10;
        private const float RockyBusy = 0.35f;

        private static readonly ConditionalWeakTable<Room, OreMap> Maps = new ConditionalWeakTable<Room, OreMap>();
        private static readonly Dictionary<string, bool[]> RockyCache = new Dictionary<string, bool[]>();
        private static readonly List<int> TileIds = new List<int> { 0 };

        internal readonly FineGrid Grid;
        private readonly byte[] _ore;
        private readonly HashSet<int> _mined;
        private readonly HashSet<int> _keep;

        internal int Epoch { get; private set; }
        internal int Count { get; private set; }

        internal static OreMap For(Room room) => room == null ? null : Maps.GetValue(room, r => new OreMap(r));

        internal static OreMap Rebuild(Room room)
        {
            Maps.Remove(room);
            return For(room);
        }

        internal static void Forget(Room room) => Maps.Remove(room);

        internal static void Enable()
        {
            FineGrid.TileChanged += (g, tx, ty) =>
            {
                if (!Maps.TryGetValue(g.Room, out OreMap m)) return;
                for (int k = 0; k < 4; k++)
                {
                    int sx = tx * 2 + (k & 1), sy = ty * 2 + (k >> 1);
                    if (m.TileAt(sx, sy) > 0 && !g.Solid(sx, sy)) m.Mine(sx, sy);
                }
            };
        }

        private OreMap(Room room)
        {
            Grid = FineGrid.For(room);
            _ore = new byte[Grid.Width * Grid.Height];
            RainWorldGame game = room.game;
            RoomRecord rec = WorldRefresh.Record(room);
            Epoch = rec?.Epoch ?? 0;
            _mined = rec?.Mined ?? new HashSet<int>();
            _keep = rec?.Keep ?? new HashSet<int>();
            try { if (!Aftermath.Closed(game)) Generate(room, Stages.Tier(game)); }
            catch (Exception e) { Log.Error($"ores: {room.abstractRoom.name}: {e}"); }
            foreach (int i in _mined)
                if (i >= 0 && i < _ore.Length && _ore[i] != 0) { _ore[i] = 0; Count--; }
            if (Count > 0) Log.Info($"ores: {room.abstractRoom.name} epoch {Epoch}: {Count} cells, {_mined.Count} mined");
        }

        internal int TileAt(int sx, int sy)
        {
            if (sx < 0 || sy < 0 || sx >= Grid.Width || sy >= Grid.Height) return 0;
            return TileIds[_ore[sx + sy * Grid.Width]];
        }

        private void Mine(int sx, int sy)
        {
            int i = sx + sy * Grid.Width;
            if (_ore[i] == 0) return;
            _ore[i] = 0;
            Count--;
            _mined.Add(i);
        }

        private sealed class Entry
        {
            internal byte Index;
            internal float Weight;
            internal int StrengthMin, StrengthMax, StepsMin, StepsMax;
            internal float Bottom;
        }

        internal static int ItemFor(int tile)
        {
            switch (tile)
            {
                case 63: return 177;
                case 64: return 178;
                case 65: return 179;
                case 66: return 180;
                case 67: return 181;
                case 68: return 182;
                default: return VanillaDataSys.ItemDef.ItemForTile(tile);
            }
        }

        private static byte IndexOf(int tile)
        {
            int i = TileIds.IndexOf(tile);
            if (i < 0) { TileIds.Add(tile); i = TileIds.Count - 1; }
            return (byte)i;
        }

        private void Generate(Room room, int tier)
        {
            string region = room.world?.region?.name;
            if (region == null) return;
            Dictionary<string, object> cfg = Stages.Region(region, tier);
            var table = new List<Entry>();
            float total = 0f;
            foreach (object o in ContentDb.List(cfg, "ores"))
            {
                if (!(o is Dictionary<string, object> d)) continue;
                int tile = WorldOptions.OreTile(ContentDb.Str(d, "tile", "7"), room.game);
                if (tile < 0) { Log.Warn($"ores: {region}: unknown ore '{ContentDb.Str(d, "tile")}'"); continue; }
                int[] st = ContentDb.Ints(d, "strength"), sp = ContentDb.Ints(d, "steps");
                var e = new Entry
                {
                    Index = IndexOf(tile),
                    Weight = ContentDb.Float(d, "weight", 1f),
                    StrengthMin = st.Length == 2 ? st[0] : 3, StrengthMax = st.Length == 2 ? st[1] : 7,
                    StepsMin = sp.Length == 2 ? sp[0] : 2, StepsMax = sp.Length == 2 ? sp[1] : 7,
                    Bottom = ContentDb.Float(d, "bottom", 1f),
                };
                if (e.Weight <= 0f) continue;
                table.Add(e);
                total += e.Weight;
            }
            if (table.Count == 0) return;

            int w = Grid.Width, h = Grid.Height;
            var dist = new byte[w * h];
            AirDistance(Grid, true, dist, CenterMaxDepth + 1, 0, 0, w, h);
            bool[] rocky = Rocky(room);
            var ok = new bool[w * h];
            var centers = new List<int>();
            var low = new List<int>();
            for (int sy = 0; sy < h; sy++)
                for (int sx = 0; sx < w; sx++)
                {
                    int i = sx + sy * w;
                    bool can = rocky[i] && Grid.OrigSolid(sx, sy) && !Grid.IsProtectedTile(sx, sy);
                    if (can && dist[i] >= 1 && dist[i] <= CenterMaxDepth) centers.Add(i);
                    ok[i] = can && Grid.Solid(sx, sy) && !Grid.Placed.ContainsKey(i) && !_keep.Contains(i);
                }
            if (centers.Count == 0) return;

            var rng = new System.Random(WorldGen.Hash(WorldGen.Seed(room.game), room.abstractRoom.name + ":ore:" + Epoch));
            int veins = Math.Max(1, centers.Count / Math.Max(1, ContentDb.Int(cfg, "oreVeinSpacing", 220)));
            float chance = ContentDb.Float(cfg, "oreVeinChance", 1f);
            for (int v = 0; v < veins; v++)
            {
                if (chance < 1f && rng.NextDouble() >= chance) continue;
                int c = centers[rng.Next(centers.Count)];
                double r = rng.NextDouble() * total;
                Entry e = table[table.Count - 1];
                foreach (Entry t in table)
                    if ((r -= t.Weight) <= 0) { e = t; break; }
                if (e.Bottom < 1f && c / w >= e.Bottom * h)
                {
                    low.Clear();
                    foreach (int k in centers) if (k / w < e.Bottom * h) low.Add(k);
                    if (low.Count == 0) continue;
                    c = low[rng.Next(low.Count)];
                }
                TileRunner(rng, ok, c % w, c / w, rng.Next(e.StrengthMin, e.StrengthMax + 1), rng.Next(e.StepsMin, e.StepsMax + 1), e.Index);
            }
            Count = 0;
            foreach (byte b in _ore) if (b != 0) Count++;
        }

        private void TileRunner(System.Random rng, bool[] ok, int i, int j, int strength, int steps, byte type)
        {
            int w = Grid.Width, h = Grid.Height;
            float px = i, py = j;
            float vx = rng.Next(-10, 11) * 0.1f, vy = rng.Next(-10, 11) * 0.1f;
            float s = strength, left = steps;
            while (s > 0f && left > 0f)
            {
                s = strength * (left / steps);
                left -= 1f;
                for (int k = (int)(px - s * 0.5f); k <= (int)(px + s * 0.5f); k++)
                    for (int l = (int)(py - s * 0.5f); l <= (int)(py + s * 0.5f); l++)
                    {
                        if (k < 0 || l < 0 || k >= w || l >= h) continue;
                        if (Mathf.Abs(k - px) + Mathf.Abs(l - py) >= s * 0.5f * (1f + rng.Next(-10, 11) * 0.015f)) continue;
                        if (ok[k + l * w]) _ore[k + l * w] = type;
                    }
                px += vx;
                py += vy;
                vx = Mathf.Clamp(vx + rng.Next(-10, 11) * 0.05f, -1f, 1f);
                vy = Mathf.Clamp(vy + rng.Next(-10, 11) * 0.05f, -1f, 1f);
            }
        }

        private bool[] Rocky(Room room)
        {
            string name = room.abstractRoom.name;
            int w = Grid.Width, h = Grid.Height;
            if (RockyCache.TryGetValue(name, out bool[] cached) && cached.Length == w * h) return cached;
            var busy = new float[w * h];
            for (int i = 0; i < busy.Length; i++) busy[i] = 1f;
            for (int cam = 0; cam < room.cameraPositions.Length; cam++)
            {
                string path = WorldLoader.FindRoomFile(name, false, "_" + (cam + 1) + ".png", false);
                if (path == null || !File.Exists(path)) continue;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                Color32[] px;
                int iw, ih;
                try
                {
                    if (!tex.LoadImage(File.ReadAllBytes(path))) continue;
                    px = tex.GetPixels32();
                    iw = tex.width;
                    ih = tex.height;
                }
                finally { UnityEngine.Object.Destroy(tex); }
                int camX = Mathf.RoundToInt(room.cameraPositions[cam].x), camY = Mathf.RoundToInt(room.cameraPositions[cam].y);
                for (int sy = 0; sy < h; sy++)
                {
                    int iy0 = sy * 10 - camY;
                    if (iy0 < 0 || iy0 + 10 > ih - 1) continue;
                    for (int sx = 0; sx < w; sx++)
                    {
                        int ix0 = sx * 10 - camX;
                        if (ix0 < 0 || ix0 + 10 > iw) continue;
                        int n = 0;
                        for (int y = iy0; y < iy0 + 10; y++)
                            for (int x = ix0; x < ix0 + 10; x++)
                            {
                                Color32 c = px[y * iw + x];
                                if (c.g != 0 || LevelPixel.Depth(c) > 1) n++;
                            }
                        int i = sx + sy * w;
                        busy[i] = Mathf.Min(busy[i], n / 100f);
                    }
                }
            }
            var rocky = new bool[w * h];
            for (int i = 0; i < rocky.Length; i++) rocky[i] = busy[i] < RockyBusy;
            RockyCache[name] = rocky;
            return rocky;
        }

        private static readonly List<int>[] Buckets = new List<int>[16];

        /// <summary>
        /// [x0,x1)×[y0,y1) 内重算到最近空气小格的 4 邻步数，封顶 cap。
        /// 框外的值视为正确并作边界源，故只需在改动处外扩 cap 的框内重算。
        /// </summary>
        internal static void AirDistance(FineGrid g, bool orig, byte[] d, int cap, int x0, int y0, int x1, int y1)
        {
            int w = g.Width, h = g.Height;
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(w, x1); y1 = Math.Min(h, y1);
            for (int k = 0; k <= cap; k++) (Buckets[k] ?? (Buckets[k] = new List<int>())).Clear();
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int i = x + y * w;
                    bool solid = orig ? g.OrigSolid(x, y) : g.Solid(x, y);
                    d[i] = (byte)(solid ? cap : 0);
                    if (!solid) Buckets[0].Add(i);
                }
            for (int x = x0 - 1; x <= x1; x++)
                for (int y = y0 - 1; y <= y1; y++)
                {
                    if (x >= x0 && x < x1 && y >= y0 && y < y1) continue;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    int i = x + y * w;
                    if (d[i] < cap) Buckets[d[i]].Add(i);
                }
            for (int k = 0; k < cap; k++)
                foreach (int i in Buckets[k])
                {
                    if (d[i] != k) continue;
                    int x = i % w, y = i / w;
                    Relax(d, x + 1, y, k + 1, w, x0, y0, x1, y1);
                    Relax(d, x - 1, y, k + 1, w, x0, y0, x1, y1);
                    Relax(d, x, y + 1, k + 1, w, x0, y0, x1, y1);
                    Relax(d, x, y - 1, k + 1, w, x0, y0, x1, y1);
                }
        }

        private static void Relax(byte[] d, int x, int y, int v, int w, int x0, int y0, int x1, int y1)
        {
            if (x < x0 || y < y0 || x >= x1 || y >= y1) return;
            int i = x + y * w;
            if (d[i] <= v) return;
            d[i] = (byte)v;
            Buckets[v].Add(i);
        }
    }
}
