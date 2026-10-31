using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using System.Threading;
using RWCustom;

namespace RwTerraria.WorldSys
{
    // 让雨世界寻路数据跟随挖放与竖杆改动：AImap 局部重算，寻路改动静止后重泛洪，热图后台重算。
    internal static class AimapSync
    {
        private const int Settle = 10, HeatSettle = 120;

        private sealed class State
        {
            internal bool Dirty;
            internal int X0, Y0, X1, Y1;
            internal int[] Known;
            internal int PathIn, HeatIn, Version;
            internal AImap Scratch, Probe;
            // 不计放置格的地形接近度及其对应的版本
            internal int[] Bare;
            internal int BareVersion = -1;
            internal AItile[,] Pool;
            internal AItile Sink;
            internal HeatJob Job;
        }

        private sealed class HeatJob
        {
            internal AImap Live, Snap;
            internal int Version;
            internal volatile bool Done;
            internal bool Failed;
        }

        private static readonly ConditionalWeakTable<Room, State> States = new ConditionalWeakTable<Room, State>();
        // 有改动的房间加载时待解压的可见性（房间文件第 11 行）
        private static readonly ConditionalWeakTable<Room, string> PendingVisibility = new ConditionalWeakTable<Room, string>();

        internal static void Enable()
        {
            FineGrid.TileChanged += Mark;
            FineGrid.BeamChanged += Mark;
            On.Room.Update += (orig, self) =>
            {
                orig(self);
                if (States.TryGetValue(self, out State s)) Tick(self, s);
            };
            // 预烘焙热图按当前可达格逐个对应，地形改过会错位越界：有改动的房间改为现场全算
            On.RoomPreparer.ctor += (orig, self, room, loadAiHeatMaps, falseBake, shortcutsOnly) =>
            {
                orig(self, room, loadAiHeatMaps, falseBake, shortcutsOnly);
                if (!loadAiHeatMaps || room.game == null || FineGrid.For(room).EditedTiles.Count == 0) return;
                self.loadAiHeatMaps = false;
                self.falseBake = false;
                PendingVisibility.Remove(room);
                if (self.aiHeatMapsData != null) PendingVisibility.Add(room, self.aiHeatMapsData);
            };
            // RoomPreparer 线程里构造；有改动房间的可见性改为解压烘焙值，跳过整房射线计数
            On.AIdataPreprocessor.ctor += (orig, self, aiMap, falseBake) =>
            {
                orig(self, aiMap, falseBake);
                if (!PendingVisibility.TryGetValue(aiMap.room, out string data)) return;
                PendingVisibility.Remove(aiMap.room);
                SkipVisibility(self);
                LoadVisibility(aiMap, data);
            };
        }

        private static void Mark(FineGrid g, int x, int y)
        {
            Room room = g.Room;
            State s = States.GetValue(room, r => new State());
            int i = x + y * room.TileWidth;
            if (s.Known != null)
            {
                int sig = Sig(room.Tiles[x, y]);
                if (s.Known[i] == sig) return;
                s.Known[i] = sig;
            }
            if (!s.Dirty) { s.Dirty = true; s.X0 = s.X1 = x; s.Y0 = s.Y1 = y; }
            else { s.X0 = Math.Min(s.X0, x); s.X1 = Math.Max(s.X1, x); s.Y0 = Math.Min(s.Y0, y); s.Y1 = Math.Max(s.Y1, y); }
        }

        private static int Sig(Room.Tile t) => (int)t.Terrain | (t.verticalBeam ? 0x100 : 0) | (t.horizontalBeam ? 0x200 : 0);

        private static void Tick(Room room, State s)
        {
            if (!room.readyForAI) return;
            Flush(room);
            if (s.PathIn > 0 && --s.PathIn == 0) RefreshPathing(room);
            if (s.HeatIn > 0 && --s.HeatIn == 0) StartHeat(room, s);
            HeatJob j = s.Job;
            if (j != null && j.Done)
            {
                s.Job = null;
                if (!j.Failed && j.Version == s.Version && room.aimap == j.Live) j.Live.creatureSpecificAImaps = j.Snap.creatureSpecificAImaps;
                else if (s.HeatIn == 0) s.HeatIn = HeatSettle;
            }
        }

        internal static double Flush(Room room)
        {
            if (!States.TryGetValue(room, out State s) || !room.readyForAI || room.aimap == null) return -1;
            if (s.Known == null)
            {
                s.Known = new int[room.TileWidth * room.TileHeight];
                for (int x = 0; x < room.TileWidth; x++)
                    for (int y = 0; y < room.TileHeight; y++) s.Known[x + y * room.TileWidth] = Sig(room.Tiles[x, y]);
            }
            if (!s.Dirty) return -1;
            s.Dirty = false;
            var sw = Stopwatch.StartNew();
            LocalUpdate(room, s, s.X0, s.Y0, s.X1, s.Y1);
            s.Version++;
            s.PathIn = Settle;
            s.HeatIn = HeatSettle;
            return sw.Elapsed.TotalMilliseconds;
        }

        internal static bool Settled(Room room) => !States.TryGetValue(room, out State s) || !s.Dirty && s.PathIn == 0;

        /// <summary>后台正在算热图（它读实况房间，期间不要临时改地形）。</summary>
        internal static bool HeatBusy(Room room) => States.TryGetValue(room, out State s) && s.Job != null;

        internal static int Version(Room room) => States.TryGetValue(room, out State s) ? s.Version : 0;

        /// <summary>(x, y) 回到原始地形（打碎其中放置的小格）时的 acc，其余格照当前地形；在草稿图上算，不动实况 AImap。</summary>
        internal static AItile.Accessibility AccIfRestored(Room room, int x, int y)
        {
            State s = States.GetValue(room, r => new State());
            if (s.Probe == null || s.Probe.width != room.TileWidth || s.Probe.height != room.TileHeight) s.Probe = new AImap(room, room.TileWidth, room.TileHeight);
            Room.Tile t = room.Tiles[x, y];
            Room.Tile.TerrainType was = t.Terrain;
            t.Terrain = FineGrid.For(room).OrigTerrain(x, y);
            try
            {
                AImapper m = Mapper(room, s.Probe);
                m.x = x;
                m.y = y;
                m.FindAccessibilityOfCurrentTile();
                return s.Probe.map[x, y].acc;
            }
            finally { t.Terrain = was; }
        }

        /// <summary>离 tile 最近的、对模板可达的格的格距（radius 内没有为 radius + 1）；ignorePlaced 时地形接近度不计放置格，其余照实况。
        /// 用来判断大型生物够不着玩家是不是放置方块造成的。</summary>
        internal static int NearestAccessible(Room room, IntVector2 tile, CreatureTemplate t, int radius, bool ignorePlaced)
        {
            AImap map = room.aimap;
            int[] live = map.terrainProximity;
            if (ignorePlaced)
            {
                State s = States.GetValue(room, r => new State());
                if (s.Bare == null || s.Bare.Length != live.Length || s.BareVersion != s.Version)
                {
                    if (s.Bare == null || s.Bare.Length != live.Length) s.Bare = new int[live.Length];
                    FineGrid g = FineGrid.For(room);
                    Proximity(map.width, map.height, s.Bare, (i, j) => room.HasAnySolid(i, j) && !g.PlacedTile(i, j));
                    s.BareVersion = s.Version;
                }
                map.terrainProximity = s.Bare;
            }
            try
            {
                int best = radius + 1;
                for (int dx = -radius; dx <= radius; dx++)
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        int d = (int)Math.Round(Math.Sqrt(dx * dx + dy * dy));
                        if (d < best && map.TileAccessibleToCreature(new IntVector2(tile.x + dx, tile.y + dy), t)) best = d;
                    }
                return best;
            }
            finally { map.terrainProximity = live; }
        }

        private static AImapper Mapper(Room room, AImap map)
        {
            var m = (AImapper)FormatterServices.GetUninitializedObject(typeof(AImapper));
            m.room = room;
            m.map = map;
            return m;
        }

        private static void LocalUpdate(Room room, State st, int x0, int y0, int x1, int y1)
        {
            int w = room.TileWidth, h = room.TileHeight;
            AImap live = room.aimap;
            AImapper lm = Mapper(room, live);
            for (int x = Math.Max(0, x0 - 1); x <= Math.Min(w - 1, x1 + 1); x++)
                for (int y = Math.Max(0, y0 - 1); y <= Math.Min(h - 1, y1 + 1); y++)
                {
                    AItile old = live.map[x, y];
                    lm.x = x;
                    lm.y = y;
                    lm.FindAccessibilityOfCurrentTile();
                    AItile f = live.map[x, y];
                    old.acc = f.acc;
                    old.walkable = f.walkable;
                    old.SetWater(f.waterInt);
                    live.map[x, y] = old;
                }
            FillVisibility(room, x0, y0, x1, y1);

            if (st.Scratch == null || st.Scratch.width != w || st.Scratch.height != h)
            {
                st.Scratch = new AImap(room, w, h);
                st.Pool = new AItile[w, h];
                st.Sink = new AItile(AItile.Accessibility.Solid, 0);
                for (int x = 0; x < w; x++)
                    for (int y = 0; y < h; y++) st.Scratch.map[x, y] = st.Sink;
            }
            AImap s = st.Scratch;
            AItile sink = st.Sink;
            // 连接与跌落的读写横跨不超过 ±3 列、平滑读 ±4 列，所以重放 ±10 列、搬回 ±7 列
            int sL = Math.Max(0, x0 - 10), sR = Math.Min(w - 1, x1 + 10);
            var fresh = new List<int>();
            void Fresh(int fx0, int fx1)
            {
                for (int x = Math.Max(0, fx0); x <= Math.Min(w - 1, fx1); x++)
                    for (int y = 0; y < h; y++)
                    {
                        if (s.map[x, y] != sink) continue;
                        AItile l = live.map[x, y], t = st.Pool[x, y];
                        if (t == null) st.Pool[x, y] = t = new AItile(l.acc, l.waterInt);
                        else
                        {
                            t.acc = l.acc;
                            t.walkable = t.acc != AItile.Accessibility.Air && t.acc != AItile.Accessibility.Solid;
                            t.SetWater(l.waterInt);
                            t.outgoingPaths.Clear();
                            t.incomingPaths.Clear();
                            t.narrowSpace = false;
                            t.floorAltitude = t.smoothedFloorAltitude = 100000;
                        }
                        t.fallRiskTile = new IntVector2(x, y);
                        s.map[x, y] = t;
                        fresh.Add(x * h + y);
                    }
            }
            Fresh(x0 - 13, x1 + 13);
            // 列带外的管口不受改动影响，但其捷径连接通到带内的管口：在扫描序里它的位置上，把它的出边推进目的格的入边
            var entRows = new Dictionary<int, List<int>>();
            foreach (ShortcutData sc in room.shortcuts)
            {
                IntVector2 e = sc.StartTile;
                if (room.GetTile(e).Terrain != Room.Tile.TerrainType.ShortcutEntrance || (e.x >= sL && e.x <= sR)) continue;
                if (!entRows.TryGetValue(e.y, out List<int> l)) entRows[e.y] = l = new List<int>();
                if (!l.Contains(e.x)) l.Add(e.x);
            }
            foreach (List<int> l in entRows.Values) l.Sort();
            AImapper sm = Mapper(room, s);
            for (int y = 0; y < h; y++)
            {
                entRows.TryGetValue(y, out List<int> row);
                int k = 0;
                void Push(int x)
                {
                    foreach (MovementConnection c in live.map[x, y].outgoingPaths)
                    {
                        AItile d = s.map[c.destinationCoord.x, c.destinationCoord.y];
                        if (d != sink) d.incomingPaths.Add(c);
                    }
                }
                if (row != null) while (k < row.Count && row[k] < sL) Push(row[k++]);
                for (int x = sL; x <= sR; x++)
                {
                    sm.x = x;
                    sm.y = y;
                    sm.FindPassagesOfCurrentTile();
                    sm.FindFallRiskOfCurrentTile();
                }
                if (row != null) while (k < row.Count) Push(row[k++]);
            }
            // 搬回时连接列表互换，实况的旧列表留给草稿格下次复用
            for (int x = Math.Max(0, x0 - 7); x <= Math.Min(w - 1, x1 + 7); x++)
                for (int y = 0; y < h; y++)
                {
                    AItile l = live.map[x, y], n = s.map[x, y];
                    List<MovementConnection> o = l.outgoingPaths, i = l.incomingPaths;
                    l.outgoingPaths = n.outgoingPaths;
                    l.incomingPaths = n.incomingPaths;
                    n.outgoingPaths = o;
                    n.incomingPaths = i;
                    l.narrowSpace = n.narrowSpace;
                    l.floorAltitude = n.floorAltitude;
                    l.fallRiskTile = n.fallRiskTile;
                    if (x >= x0 - 6 && x <= x1 + 6) l.smoothedFloorAltitude = n.smoothedFloorAltitude;
                }
            foreach (int i in fresh) s.map[i / h, i % h] = sink;
            // 重放时写到哑格上的（通往带外的捷径、跌落风险等）清掉，哑格只当实心读
            sink.outgoingPaths.Clear();
            sink.incomingPaths.Clear();
            Proximity(room, live);
        }

        private static readonly Queue<int> Q = new Queue<int>();
        private static bool[] _solid = new bool[0];

        internal static void Proximity(Room room, AImap map) => Proximity(map.width, map.height, map.terrainProximity, room.HasAnySolid);

        private static void Proximity(int w, int h, int[] p, Func<int, int, bool> solid)
        {
            int sw = w + 2;
            if (_solid.Length < sw * (h + 2)) _solid = new bool[sw * (h + 2)];
            for (int i = -1; i <= w; i++)
                for (int j = -1; j <= h; j++) _solid[i + 1 + (j + 1) * sw] = solid(i, j);
            Q.Clear();
            for (int i = 0; i < w; i++)
                for (int j = 0; j < h; j++)
                {
                    int k = i * h + j, c = i + 1 + (j + 1) * sw;
                    if (_solid[c]) { p[k] = 0; continue; }
                    p[k] = -1;
                    if (_solid[c - 1] || _solid[c + 1] || _solid[c - sw] || _solid[c + sw]) { p[k] = 1; Q.Enqueue(k); }
                }
            while (Q.Count > 0)
            {
                int k = Q.Dequeue();
                int i = k / h, j = k % h, v = p[k];
                for (int d = 0; d < 4; d++)
                {
                    int a = i + Custom.fourDirections[d].x, b = j + Custom.fourDirections[d].y;
                    if (a < 0 || b < 0 || a >= w || b >= h) continue;
                    int kk = a * h + b;
                    if (p[kk] < 0 || p[kk] > v + 1) { p[kk] = v + 1; Q.Enqueue(kk); }
                }
            }
        }

        private static void FillVisibility(Room room, int x0, int y0, int x1, int y1)
        {
            FineGrid g = FineGrid.For(room);
            AImap map = room.aimap;
            for (int x = Math.Max(0, x0); x <= Math.Min(room.TileWidth - 1, x1); x++)
                for (int y = Math.Max(0, y0); y <= Math.Min(room.TileHeight - 1, y1); y++)
                {
                    AItile t = map.map[x, y];
                    if (t.visibility != 0 || room.Tiles[x, y].Solid || g.OrigTerrain(x, y) != Room.Tile.TerrainType.Solid) continue;
                    int sum = 0, n = 0;
                    for (int d = 0; d < 8; d++)
                    {
                        int v = map.getAItile(x + Custom.eightDirections[d].x, y + Custom.eightDirections[d].y).visibility;
                        if (v > 0) { sum += v; n++; }
                    }
                    if (n > 0) t.visibility = sum / n;
                }
        }

        private static void LoadVisibility(AImap map, string data)
        {
            Room room = map.room;
            FineGrid g = FineGrid.For(room);
            int cut = data.IndexOf("<<DIV - A>>", StringComparison.Ordinal);
            int[] v;
            try { v = RoomPreprocessor.StringToIntArray(cut < 0 ? data : data.Substring(0, cut)); }
            catch (FormatException) { return; }
            int n = 0;
            for (int x = 0; x < room.TileWidth; x++)
                for (int y = 0; y < room.TileHeight; y++)
                    if (g.OrigTerrain(x, y) != Room.Tile.TerrainType.Solid) n++;
            if (n != v.Length) return;
            n = 0;
            for (int x = 0; x < room.TileWidth; x++)
                for (int y = 0; y < room.TileHeight; y++)
                    if (g.OrigTerrain(x, y) != Room.Tile.TerrainType.Solid) map.map[x, y].visibility = v[n++];
            FillVisibility(room, 0, 0, room.TileWidth - 1, room.TileHeight - 1);
        }

        // 换掉开头的可见性子程序：基类不写回可见性
        private static void SkipVisibility(AIdataPreprocessor p) =>
            p.currentSubRoutine = new AIdataPreprocessor.SubRoutine(p.aiMap, null) { done = true };

        private static void StartHeat(Room room, State s)
        {
            if (s.Job != null) { s.HeatIn = HeatSettle; return; }
            var j = new HeatJob { Live = room.aimap, Snap = Snapshot(room.aimap), Version = s.Version };
            s.Job = j;
            var t = new Thread(() =>
            {
                try
                {
                    var p = new AIdataPreprocessor(j.Snap, false);
                    SkipVisibility(p);
                    while (!p.done) p.Update();
                }
                catch (Exception e)
                {
                    j.Failed = true;
                    Core.Log.Warn($"AimapSync: heat map rebuild of {room.abstractRoom.name} failed: {e.Message}");
                }
                j.Done = true;
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
            t.Start();
        }

        // 后台只读的副本：连接列表复制一份，主线程之后的局部更新不影响它
        private static AImap Snapshot(AImap live)
        {
            var m = new AImap(live.room, live.width, live.height);
            for (int x = 0; x < live.width; x++)
                for (int y = 0; y < live.height; y++)
                {
                    AItile l = live.map[x, y];
                    m.map[x, y] = new AItile(l.acc, l.waterInt)
                    {
                        walkable = l.walkable,
                        narrowSpace = l.narrowSpace,
                        floorAltitude = l.floorAltitude,
                        smoothedFloorAltitude = l.smoothedFloorAltitude,
                        visibility = l.visibility,
                        fallRiskTile = l.fallRiskTile,
                        outgoingPaths = new List<MovementConnection>(l.outgoingPaths),
                        incomingPaths = new List<MovementConnection>(l.incomingPaths),
                    };
                }
            Array.Copy(live.terrainProximity, m.terrainProximity, live.terrainProximity.Length);
            return m;
        }

        // 每个寻路组先由一只从自身位置重新泛洪，同组位置在其可达且能回的交接拷表，其余各自泛洪
        private static void RefreshPathing(Room room)
        {
            var list = new List<PathFinder>();
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
            {
                PathFinder pf = ac.abstractAI?.RealAI?.pathFinder;
                if (pf != null && pf.realizedRoom == room) list.Add(pf);
            }
            if (list.Count == 0) return;
            var sw = Stopwatch.StartNew();
            int resets = 0;
            var bounds = new Dictionary<int, IntRect>();
            foreach (PathFinder pf in list)
            {
                int k = pf.creatureType.PreBakedPathingIndex;
                if (!bounds.TryGetValue(k, out IntRect b)) bounds[k] = b = AccessibleBounds(room, pf.creatureType);
                if (b.left < pf.coveredArea.left || b.bottom < pf.coveredArea.bottom || b.right > pf.coveredArea.right || b.top > pf.coveredArea.top)
                {
                    WorldCoordinate? entrance = pf.nonShortcutRoomEntrancePos;
                    pf.nonShortcutRoomEntrancePos = null;
                    pf.Reset(room);
                    pf.nonShortcutRoomEntrancePos = entrance;
                    resets++;
                }
            }
            foreach (PathFinder pf in list) pf.accessibilityMapper = null;
            var leaders = new Dictionary<int, PathFinder>();
            foreach (PathFinder pf in list)
            {
                int k = pf.creatureType.PreBakedPathingIndex;
                if (leaders.TryGetValue(k, out PathFinder lead) && Handover(lead, pf)) continue;
                pf.forbiddenNode = null;
                pf.accessibilityMapper = new PathFinder.AccessibilityMapper(pf, pf.creature.pos, null, false);
                for (int n = 0; pf.accessibilityMapper != null && n < 4000000; n++) pf.accessibilityMapper.UpdateAccessibilityMapping();
                if (!leaders.ContainsKey(k)) leaders[k] = pf;
            }
            AutoTest.Runner.Trace($"aimapSync {room.abstractRoom.name}: pathing of {list.Count} creatures ({leaders.Count} groups, {resets} reset) remapped in {sw.Elapsed.TotalMilliseconds:0.00} ms");
        }

        private static bool Handover(PathFinder from, PathFinder to)
        {
            if (!from.CoordinateReachableAndGetbackable(to.creature.pos) || from.WorldCells.Length != to.WorldCells.Length
                || from.CurrentRoomCells.GetLength(0) != to.CurrentRoomCells.GetLength(0) || from.CurrentRoomCells.GetLength(1) != to.CurrentRoomCells.GetLength(1)) return false;
            for (int j = 0; j < to.WorldCells.Length; j++)
                for (int k = 0; k < to.WorldCells[j].Length && k < from.WorldCells[j].Length; k++)
                {
                    to.WorldCells[j][k].reachable = from.WorldCells[j][k].reachable;
                    to.WorldCells[j][k].possibleToGetBackFrom = from.WorldCells[j][k].possibleToGetBackFrom;
                }
            for (int l = 0; l < to.CurrentRoomCells.GetLength(0); l++)
                for (int m = 0; m < to.CurrentRoomCells.GetLength(1); m++)
                {
                    to.CurrentRoomCells[l, m].reachable = from.CurrentRoomCells[l, m].reachable;
                    to.CurrentRoomCells[l, m].possibleToGetBackFrom = from.CurrentRoomCells[l, m].possibleToGetBackFrom;
                }
            to.forbiddenNode = null;
            to.AccessibilityMappingDone();
            return true;
        }

        private static IntRect AccessibleBounds(Room room, CreatureTemplate t)
        {
            int l = room.TileWidth, b = room.TileHeight, r = 0, top = 0;
            bool any = false;
            for (int x = 0; x < room.TileWidth; x++)
                for (int y = 0; y < room.TileHeight; y++)
                    if (room.aimap.TileAccessibleToCreature(x, y, t))
                    {
                        any = true;
                        l = Math.Min(l, x); b = Math.Min(b, y); r = Math.Max(r, x); top = Math.Max(top, y);
                    }
            return any ? new IntRect(l, b, r, top) : new IntRect(0, 0, 1, 1);
        }
    }
}
