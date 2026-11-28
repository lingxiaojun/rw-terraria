using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MoreSlugcats;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 部族猫在房间里怎么走：上层定目标，导航给按键；图没好、出错或身体被带着时交还原版。
    internal static class CatRoute
    {
        private sealed class RoomNav
        {
            internal readonly Dictionary<string, Slot> Graphs = new Dictionary<string, Slot>();
            internal readonly NavTraffic Traffic = new NavTraffic();
            internal float[,] Air;
            internal Tuple<int, List<(IntVector2 door, int to)>> Exits;
            internal readonly Dictionary<(NavGraph, PhysicalObject), (Vector2 at, HashSet<string> spots)> Grabs = new Dictionary<(NavGraph, PhysicalObject), (Vector2, HashSet<string>)>();
        }

        private sealed class Slot
        {
            internal NavGraph Done, Exact; internal NavCat Nav; internal int DoneAt, ExactAt, JobAt, FineAt, MarkAt, FailAt = -1; internal volatile int Now; internal long NowAt; internal bool FineWhole, Unbridged;
            // 粗修可以不按先后补：Fixed 是 DoneAt 之后已补过的版，Batch 是正在补的
            internal readonly SortedSet<int> Fixed = new SortedSet<int>(); internal int[] Batch;
            internal Task<(NavGraph g, bool exact)> Job; internal Task<NavGraph> Fine;
        }

        private sealed class Walk
        {
            internal Room Room; internal NavGraph Graph; internal NavWalker Walker; internal string GoalKey, FollowWhy; internal bool Broken, Drove; internal int Breaks; internal long BrokeAt; internal IntVector2? Stay;
            internal Dictionary<string, float> Cost; internal Task<(Dictionary<string, float>, Dictionary<string, Peril.Trip>, (string, float), Dictionary<string, float>)> CostTask; internal long CostAt; internal float CostWaitMs = -1f, CostRunMs = -1f; internal string CostParts; internal readonly CatHunt.Commit<string> Refuge = new CatHunt.Commit<string>(); internal int CostStill = -1, CostMark = -1; internal string GrabMiss; internal NavGraph CostIn; internal CatHunt.Load? CostLoad; internal string CostFrom, From;
            internal Dictionary<string, Peril.Trip> Trips; internal Dictionary<string, float> Risks; internal (string node, float loss) Retreat = (null, float.MaxValue); internal string NextWhy, RetreatWhy; internal Peril Peril, Next, Fresh; internal long CheckAt = -1, TripsAt;
        }

        private static readonly GameTable<Room, RoomNav> rooms = new GameTable<Room, RoomNav>();
        private static readonly Dictionary<Player, Walk> walks = new Dictionary<Player, Walk>();

        internal static void Enable()
        {
            WorldSys.FineGrid.TileChanged += (g, x, y) => NavCat.Edited(g.Room);
            WorldSys.FineGrid.BeamChanged += (g, x, y) => NavCat.Edited(g.Room);
            NavThreads.Run(() => { NavStore.Check(); return 0; });
            // 部族猫按 Remix 默认的墙面扑跃、游泳加速耗气走，和预建的导航图一致，不随玩家的 Remix 设置变
            IL.Player.TerrainImpact += il => ClanDefault(il, "cfgWallpounce", Pounce);
            IL.Player.UpdateAnimation += il => ClanDefault(il, "cfgFreeSwimBoosts", FreeSwim);
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                foreach (var kv in walks.ToList())
                {
                    Player p = kv.Key; Walk w = kv.Value;
                    if (p.inShortcut && p.inShortcutVessel?.room == w.Room.abstractRoom)
                    {
                        if (w.Walker != null && !w.Broken) Guard(p, w, () => w.Walker.Hold());
                        w.Drove = false;
                        continue;
                    }
                    if (p.room != w.Room || p.slatedForDeletetion || p.dead || p.onBack != null) { Drop(p); continue; }
                    if (w.Walker == null) continue;
                    if (!w.Broken) Guard(p, w, () => w.Walker.Sync(p, self.clock));
                    if (!w.Drove) Guard(p, w, () => w.Walker.Hold());
                    w.Drove = false;
                }
            };
        }

        internal static bool Drive(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat;
            Room room = p.room;
            if (room == null || p.dead || room.gravity != 1f) return false;
            bool entered = !walks.TryGetValue(p, out Walk w) || w.Room != room;
            if (entered && rooms.TryGetValue(room, out RoomNav nav) && nav.Graphs.TryGetValue(Class(p), out Slot slot)) slot.FailAt = -1;
            NavGraph graph = Graph(p);

            if (entered || w.Graph == null || graph == null)
            {
                if (entered || w.Graph != graph)
                {
                    Drop(p);
                    walks[p] = w = new Walk { Room = room, Graph = graph };
                }
            }
            else if (w.Graph != graph)
            {
                w.Graph = graph; w.Broken = false; w.Breaks = 0;
                if (w.Walker != null) Guard(p, w, () => w.Walker.Rebind(graph));
            }
            if (w.Broken && w.Breaks < Tries && room.game.clock - w.BrokeAt >= CatHunt.W("planEvery")) { Drop(w); w.Broken = false; }
            if (w.Broken || p.grabbedBy.Count > 0 && !NavWalker.Caught(p) || w.Walker?.Unruly == true) return false;
            if (p.enteringShortCut.HasValue && p.enteringShortCut == cat.Mind.Door) return Stand(p);
            if (w.Graph == null) return p.animation == Player.AnimationIndex.DeepSwim && Breathe(p, rooms.GetOrCreateValue(room), room.game.clock);
            HashSet<string> goal = Ends(ai, cat, w.Graph, out string key, out bool stay, out Player contact);
            if (goal == null)
            {
                w.Stay = w.Stay ?? room.GetTilePosition(p.mainBodyChunk.pos);
                goal = Stays(p, w.Graph, w.Stay.Value, true); key = "守" + w.Stay.Value; stay = true;
            }
            else w.Stay = null;
            long now = room.game.clock;
            if (w.Walker == null)
            {
                RoomNav rn = rooms.GetOrCreateValue(room);
                w.Walker = new NavWalker(w.Graph, goal, stay, key, new NavCat(p), rn.Traffic);
                if (!Guard(p, w, () => w.Walker.Sync(p, now))) return false;
                if (w.Walker.Unruly) return false;
            }
            else
            {
                if ((key != w.Walker.Key || !w.Walker.Asked.SetEquals(goal)) && !Guard(p, w, () => w.Walker.Aim(goal, stay, key, now))) return false;
            }
            w.GoalKey = key;
            if (!Guard(p, w, () => { Touches(ai, cat, contact, w.Walker.Contact); rooms.GetOrCreateValue(room).Traffic.Scan(room, p.collisionLayer, now, c => CatHunt.Feared(cat.Clan, c)); })) return false;
            w.Walker.Status = cat == (cat.Clan.Life.Van ?? cat.Clan.Lead) ? 2 : cat.Adult ? 1 : 0;
            if (now % NavThreat.Every == 0 && !Guard(p, w, () => w.Walker.Threat = NavThreat.Of(p, w.Graph, w.Walker.Threat))) return false;
            w.Drove = true;
            if (p.Sleeping) return Guard(p, w, () => w.Walker.Doze()) && Stand(p);
            if (w.Walker.Handed(now)) return false;
            Player.InputPackage i = default;
            if (!Guard(p, w, () => i = w.Walker.Next(p, now))) return false;
            w.Breaks = 0;
            if (w.Walker.Unreachable || w.Walker.Handed(now)) return false;
            if (w.Walker.Recovering) return Stand(p);
            Player.InputPackage o = p.input[0];
            o.x = i.x; o.y = i.y; o.jmp = i.jmp; o.analogueDir = Vector2.zero; o.downDiagonal = 0;
            p.input[0] = o;
            return true;
        }

        private static void Touches(SlugNPCAI ai, Cat cat, Player carry, HashSet<PhysicalObject> to)
        {
            Player p = ai.cat;
            to.Clear();
            if (carry != null) to.Add(carry);
            if (ai.grabTarget != null) to.Add(ai.grabTarget);
            if (CatHunt.Target(cat, p.room) is Creature prey) to.Add(prey);
            foreach (var g in p.grasps) if (g?.grabbed != null) to.Add(g.grabbed);
            if (p.slugOnBack?.slugcat != null) to.Add(p.slugOnBack.slugcat);
        }

        internal static (int ticks, IntVector2 exit)? PipeTicks(Creature c, AbstractRoom room)
        {
            if (!(room.realizedRoom is Room r)) return null;
            foreach (var v in r.game.shortcuts.transportVessels) if (v.creature == c) return Pipe(v, r);
            return null;
        }

        internal static (int ticks, IntVector2 exit)? Pipe(ShortcutHandler.ShortCutVessel v, Room room)
        {
            if (v.room != room.abstractRoom) return null;
            IntVector2 at = v.pos, last = v.lastPos; int steps = 0;
            while (steps < 200 && room.GetTile(at).Terrain != Room.Tile.TerrainType.ShortcutEntrance) { IntVector2 nx = ShortcutHandler.NextShortcutPosition(at, last, room); if (nx == at) break; last = at; at = nx; steps++; }
            return room.GetTile(at).Terrain == Room.Tile.TerrainType.ShortcutEntrance ? ((v.wait + steps) * 3, at) : ((int, IntVector2)?)null;
        }

        internal static string DoorKey(IntVector2 door) => $"门{door.x},{door.y}";

        internal static bool Reached(Player p, string at) => at != null && p.room != null && walks.TryGetValue(p, out Walk w) && w.GoalKey == at && w.Walker?.Arrived == true;

        private static string GrabKey(PhysicalObject o) => "取" + o.abstractPhysicalObject.ID;

        internal static bool Lost(Player p, IntVector2 door) => Lost(p, DoorKey(door), g => Mouth(g, p.room, door));

        internal static bool Lost(Player p, PhysicalObject o) => Lost(p, GrabKey(o), g => Grabs(p, g, o));

        private static bool Lost(Player p, string key, Func<NavGraph, HashSet<string>> nodes)
        {
            if (p.room == null || p.grabbedBy.Count > 0 || p.inShortcut || !walks.TryGetValue(p, out Walk w) || w.Graph == null) return false;
            if (w.Walker != null && w.Walker.Key == key && w.Walker.Unreachable) return true;
            if (Trips(p).trips == null || w.From == null || w.From != w.Graph.Near(Here(p))) return false;
            return Chosen(p, nodes) == null;
        }

        internal static bool Heading(Player p, string at) => p.room != null && walks.TryGetValue(p, out Walk w) && w.Walker != null && w.GoalKey == at && !w.Walker.Unreachable;

        internal static string At(Player p) => walks.TryGetValue(p, out Walk w) ? w.Walker?.At : null;

        internal static string Here(Player p)
        {
            if (p.room == null) return null;
            if (walks.TryGetValue(p, out Walk w) && w.Room == p.room && w.Walker?.Now is string k) return k;
            if (!loose.TryGetValue(p, out NavCat cat) || cat.Room != p.room) { loose.Remove(p); loose.Add(p, cat = new NavCat(p)); }
            return NavPhys.From(p, cat).Key();
        }
        private static readonly GameTable<Player, NavCat> loose = new GameTable<Player, NavCat>();

        internal static bool? Reaches(Player p, IntVector2 door) => Trips(p).trips == null ? (bool?)null : DoorTrip(p, door) != null;

        internal static float? DoorTicks(Player p, IntVector2 door) => DoorTrip(p, door)?.trip.Ticks;

        // 整个换引用，后台不会读到半新半旧；调用方不要改返回的表
        internal static List<(IntVector2 door, int to)> Exits(Room room)
        {
            RoomNav r = rooms.GetOrCreateValue(room); int v = WorldSys.AimapSync.Version(room);
            var c = r.Exits;
            if (c != null && c.Item1 == v) return c.Item2;
            int[] links = room.abstractRoom.connections;
            var l = room.shortcuts.Where(s => s.shortCutType == ShortcutData.Type.RoomExit && s.destNode >= 0 && s.destNode < links.Length && links[s.destNode] > -1).Select(s => (s.StartTile, links[s.destNode])).ToList();
            r.Exits = Tuple.Create(v, l);
            return l;
        }

        internal static float? CrossTicks(Room room, Player p) => room.fullyLoaded && Graph(room, p) is NavGraph g && crosses.TryGetValue(g, out Cross c) ? c.Ticks : null;

        private sealed class Cross { internal float? Ticks; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, Cross> crosses = new System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, Cross>();

        internal static float? CrossOf(NavGraph g, Room room, List<IntVector2> exits)
        {
            float sum = 0f; int n = 0;
            System.Threading.Tasks.Parallel.For(0, exits.Count, NavThreads.Options, i => g.Est(Mouth(g, room, exits[i])));
            foreach (IntVector2 a in exits)
            {
                NavPlan.Est est = g.Est(Mouth(g, room, a));
                foreach (IntVector2 b in exits)
                {
                    if (a == b) continue;
                    float t = Mouth(g, room, b).Select(k => est.Of(k) is float c && c < float.MaxValue ? c - est.Route(null, k).Sum(e => NavWorms.Price(e.Danger)) : float.MaxValue).DefaultIfEmpty(float.MaxValue).Min();
                    if (t < float.MaxValue) { sum += t; n++; }
                }
            }
            return n > 0 ? sum / n : (float?)null;
        }

        internal static HashSet<string> Mouth(NavGraph g, Room room, IntVector2 door) => g.Around(door + room.ShorcutEntranceHoleDirection(door), 1f);

        private static bool Stand(Player p) { p.input[0] = new Player.InputPackage(); return true; }

        private static bool Breathe(Player p, RoomNav r, long now)
        {
            Room room = p.room; int W = room.TileWidth, H = room.TileHeight, L = room.defaultWaterLevel;
            bool Block(int x, int y) => x < 0 || y < 0 || x >= W || y >= H || room.Tiles[x, y].Terrain == Room.Tile.TerrainType.Solid || room.Tiles[x, y].Terrain == Room.Tile.TerrainType.Slope;
            bool Wet(int x, int y) => !Block(x, y) && y <= L;
            float At(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? float.MaxValue : r.Air[x, y];
            if (r.Air == null)
            {
                var f = new float[W, H]; var q = new NavPlan.Heap();
                for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) { f[x, y] = Wet(x, y) && y == L && !Block(x, y + 1) ? 0f : float.MaxValue; if (f[x, y] == 0f) q.Push((0f, 0f, y * W + x)); }
                while (q.Count > 0)
                {
                    var (d, _, id) = q.Pop(); int ux = id % W, uy = id / W;
                    if (d > f[ux, uy]) continue;
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                    {
                        int x = ux + dx, y = uy + dy;
                        if (dx == 0 && dy == 0 || !Wet(x, y) || dx != 0 && dy != 0 && (!Wet(ux + dx, uy) || !Wet(ux, uy + dy))) continue;
                        bool wall = false; for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) wall |= Block(x + i, y + j);
                        float nd = d + (dx != 0 && dy != 0 ? 1.4142f : 1f) * (wall ? 1.6f : 1f);
                        if (nd < f[x, y]) { f[x, y] = nd; q.Push((nd, 0f, y * W + x)); }
                    }
                }
                r.Air = f;
            }
            Vector2 head = p.bodyChunks[0].pos; IntVector2 c = room.GetTilePosition(head), aim = c;
            for (int k = 0; k < 8; k++)
            {
                IntVector2 nx = aim;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (At(aim.x + dx, aim.y + dy) < At(nx.x, nx.y)) nx = new IntVector2(aim.x + dx, aim.y + dy);
                if (nx == aim || !room.VisualContact(head, room.MiddleOfTile(nx))) break;
                aim = nx;
            }
            Vector2 dir = aim == c ? Vector2.up : room.MiddleOfTile(aim) - head;
            float ang = Mathf.Atan2(dir.y, dir.x) + (At(c.x, c.y) < 3f ? 0f : (now / 4 % 2 == 0 ? 1f : -1f) * Mathf.PI / 4f);
            p.input[0] = new Player.InputPackage { x = Mathf.Abs(Mathf.Cos(ang)) > 0.38f ? Math.Sign(Mathf.Cos(ang)) : 0, y = Mathf.Abs(Mathf.Sin(ang)) > 0.38f ? Math.Sign(Mathf.Sin(ang)) : 0 };
            return true;
        }

        internal static (bool driving, IntVector2? to) NpcTo(Player p) => walks.TryGetValue(p, out Walk w) && w.Walker != null && !w.Broken ? (true, w.Walker.NpcTo) : (false, null);

        internal static string Dbg(Player p) => walks.TryGetValue(p, out Walk w) ? (w.Walker?.Dbg ?? "没有步行者") + (w.Broken ? " 本房图失效" : "") + (w.Graph == null ? " 本房无图" : "") + (w.Trips == null ? (w.CostTask != null ? $" 行程在算{(p.room?.game.clock ?? 0) - w.CostAt}拍({NavThreads.Queue})" : " 行程未交") : "") + (w.CostRunMs < 0f ? "" : $" 上份行程等{w.CostWaitMs:0}ms算{w.CostRunMs:0}ms({w.CostParts})") + " 目标档" + Tier(w.GoalKey) + " 目标" + w.GoalKey + (w.GoalKey?.StartsWith("随") == true ? " 随站" + w.FollowWhy : "") : "不导航";

        private static string Tier(string key) => key == null ? "-" : key.StartsWith("投") ? "作战" : key.StartsWith("取") ? "取物" : key.StartsWith("门") ? "门" : key.StartsWith("随") ? "跟随"
            : key.StartsWith("守") ? "守" : key.StartsWith("站") ? "站位" : key == "脱" ? "挣脱" : char.IsLetter(key[0]) ? "退避" : "原版";


        internal static bool Clear(Player p) => !(Graph(p) is NavGraph g)
            || NavWorms.Shares(g.Cat, p.bodyChunks[0].pos, p.bodyChunks[1].pos) + NavWorms.PlantShares(NavWorms.PlantsOf(p.room), g.Cat, p.bodyChunks[0].pos, p.bodyChunks[1].pos) == 0f;

        internal static bool Midway(Player p) => walks.TryGetValue(p, out Walk w) && w.Walker?.Landing != null;

        internal static bool Unreachable(Player p) => walks.TryGetValue(p, out Walk w) && w.Walker?.Unreachable == true;

        internal static Func<Vector2, float> Costs(SlugNPCAI ai, bool time = false)
        {
            Player p = ai.cat;
            if (!walks.TryGetValue(p, out Walk w) || w.Graph == null || p.room == null) return null;
            var landing = w.Walker?.Landing;
            string land = w.Graph.Near(landing?.node), at = land ?? w.Graph.Near(w.Walker?.At ?? Here(p));
            float lead = land != null ? landing.Value.left : 0;
            long now = p.room.game.clock;
            if (w.CostTask != null && w.CostTask.IsCompleted)
            {
                if (w.CostTask.Status == TaskStatus.RanToCompletion) { (w.Cost, w.Trips, w.Retreat, w.Risks) = w.CostTask.Result; w.RetreatWhy = w.NextWhy; w.Peril = w.Next; w.TripsAt = w.CostAt; w.From = w.CostFrom; Commit(w); }
                else Log.Warn($"CatRoute: costs of {p.abstractCreature.ID} failed: {w.CostTask.Exception?.InnerException}");
                w.CostTask = null;
            }
            if (at != null && w.CheckAt != now) { w.CheckAt = now; w.Fresh = Peril.Of(p, w.Graph, w.Fresh); }
            RoomNav rn = rooms.GetOrCreateValue(p.room); NavTraffic traffic = rn.Traffic;
            int mark = rn.Graphs.TryGetValue(Class(p), out Slot slot) ? slot.MarkAt : 0;
            Cat cat = Clans.CatOf(p.abstractCreature);
            CatHunt.Load? load = cat == null ? (CatHunt.Load?)null : CatHunt.LoadOf(p, cat);
            if (at != null && w.Fresh != null && w.CostTask == null && (w.Cost == null || at != w.CostFrom || w.CostIn != w.Graph || !Nullable.Equals(w.CostLoad, load) || w.CostStill != traffic.StillVersion || w.CostMark != mark || !w.Fresh.Same(w.Next)))
            {
                NavGraph g = w.Graph;
                Peril peril = w.Next = w.Fresh;
                w.CostAt = now; w.CostFrom = at; w.CostIn = g; w.CostLoad = load; w.CostStill = traffic.StillVersion; w.CostMark = mark;
                long queued = System.Diagnostics.Stopwatch.GetTimestamp();
                w.CostTask = NavThreads.Run(() =>
                {
                    long start = System.Diagnostics.Stopwatch.GetTimestamp();
                    var still = traffic.Still(g);
                    long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                    NavPlan.Linger(g); NavPlan.Rates(g);
                    int pending = 0; foreach (NavEdge e in g.Ix.edge) if (e.RunsPending) pending++;
                    long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
                    var (trips, cost) = peril.Along(at, now, lead, (o, t) => still(o));
                    long t3 = System.Diagnostics.Stopwatch.GetTimestamp();
                    var risks = new Dictionary<string, float>();
                    var retreat = load is CatHunt.Load l && CatHunt.Refuge(l, peril, g, trips, risks, at, Clans.Tracing ? x => w.NextWhy = x : (Action<string>)null) is var (node, _, _, _, h) ? (node, h) : ((string, float))(null, float.MaxValue);
                    long end = System.Diagnostics.Stopwatch.GetTimestamp();
                    float Ms(long a, long b) => (b - a) * 1000f / System.Diagnostics.Stopwatch.Frequency;
                    w.CostWaitMs = Ms(queued, start); w.CostRunMs = Ms(start, end);
                    if (Clans.Tracing) w.CostParts = $"静{Ms(start, t1):0}草{Ms(t1, t2):0}程{Ms(t2, t3):0}退{Ms(t3, end):0} 待重放{pending}/{g.Ix.edge.Length}边";
                    return (cost, trips, retreat, risks);
                });
            }
            if (w.Cost == null) return null;
            NavGraph graph = w.Graph; Room room = p.room; var c0 = w.Cost; var t0 = w.Trips;
            float Of(string n) => time ? (t0.TryGetValue(n, out Peril.Trip t) ? t.Ticks : float.MaxValue) : c0.TryGetValue(n, out float c) ? c : float.MaxValue;
            return v => { float m = float.MaxValue; foreach (string n in Spot(graph, room.GetTilePosition(v))) m = Mathf.Min(m, Of(n)); return m; };
        }

        private static void Commit(Walk w)
        {
            if (!(w.Retreat.node is string pick) || w.Risks == null) return;
            string held = w.Refuge.Held;
            var all = new List<(string, float)> { (pick, -w.Retreat.loss) };
            if (held != null && held != pick && w.Risks.TryGetValue(held, out float kept)) all.Add((held, -kept));
            string chosen = w.Refuge.Pick(all, (w.Risks.TryGetValue(w.From, out float here) ? here : w.Retreat.loss) / Peril.Ahead);
            if (chosen != pick) w.Retreat = (chosen, w.Risks[chosen]);
        }

        internal static float Linger(Player p, IntVector2 at)
        {
            if (!walks.TryGetValue(p, out Walk w) || w.Graph == null) return 0f;
            var l = NavPlan.Linger(w.Graph);
            return Spot(w.Graph, at).Select(n => l.TryGetValue(n, out var v) ? v.cost : 0f).DefaultIfEmpty(0f).Min();
        }

        internal static string Near(Player p, string node) => node == null ? null : Graph(p)?.Near(node);



        internal static (Peril peril, Dictionary<string, Peril.Trip> trips) Trips(Player p)
        {
            Costs(p.AI);
            return walks.TryGetValue(p, out Walk w) && w.Trips != null ? (w.Fresh ?? w.Peril, w.Trips) : (null, null);
        }

        internal static string RetreatWhy(Player p) => walks.TryGetValue(p, out Walk w) ? w.RetreatWhy : null;

        internal static (string node, float loss) Retreat(Player p) { Costs(p.AI); return walks.TryGetValue(p, out Walk w) ? w.Retreat : (null, float.MaxValue); }

        internal static (string node, Peril.Trip trip)? Start(Player p) =>
            Trips(p).trips is Dictionary<string, Peril.Trip> trips && walks[p].From is string n && trips.TryGetValue(n, out Peril.Trip t) ? (n, t) : ((string, Peril.Trip)?)null;

        internal static (Peril peril, Dictionary<string, Peril.Trip> trips, NavGraph graph, string at) Peek(Player p) =>
            walks.TryGetValue(p, out Walk w) ? (w.Fresh ?? w.Peril, w.Trips, w.Graph, w.From) : (null, null, null, null);

        internal static (Dictionary<string, Peril.Trip> trips, long at) TripsFrom(Player p) => walks.TryGetValue(p, out Walk w) ? (w.Trips, w.TripsAt) : (null, 0L);

        internal static (string node, Peril.Trip trip)? TripTo(Player p, Vector2 at) => Chosen(p, g => Spot(g, p.room.GetTilePosition(at)));

        internal static (string node, Peril.Trip trip)? DoorTrip(Player p, IntVector2 door) => Chosen(p, g => Mouth(g, p.room, door));

        private static (string node, Peril.Trip trip)? Chosen(Player p, Func<NavGraph, HashSet<string>> nodes)
        {
            if (!(Trips(p).trips is Dictionary<string, Peril.Trip> trips)) return null;
            var cost = walks[p].Cost;
            float Of(string n, Peril.Trip t) => cost != null && cost.TryGetValue(n, out float c) ? c : t.Ticks;
            (string, Peril.Trip)? best = null; float top = float.MaxValue;
            foreach (string n in nodes(walks[p].Graph))
                if (trips.TryGetValue(n, out Peril.Trip t) && Of(n, t) < top) { best = (n, t); top = Of(n, t); }
            return best;
        }

        private static string Class(Player p) => p.SlugCatClass.value + (p.isSlugpup ? "/幼崽" : "");

        internal static bool Building(Player p) => p.room != null && rooms.TryGetValue(p.room, out RoomNav r) && r.Graphs.TryGetValue(Class(p), out Slot s) && s.Job != null;

        private const int PreloadEvery = 40, PreloadNear = 3;
        // 玩家持续改地形时：一块改动连同周围 QuickMargin 格停手 QuickQuiet 拍就算改完，粗修只补改完的块（正在改的那片保持禁行，也不挡别处），一次最多 QuickTiles 格；
        // 停手 ExactQuiet 拍的才精确更新，补连招等整间房都停手。粗修、精确更新全局各只跑一个（线程数见 NavThreads.Quick、Patch）；
        // 每拍收集各猫的粗修请求，下一拍挑一个：画面里的猫优先，再按离猫近
        private const int QuickQuiet = 80, QuickMargin = 2, ExactQuiet = 400, QuickTiles = 96;
        private static int quickRunning, fineRunning;
        private static readonly List<(float score, Action go)> wants = new List<(float, Action)>();
        private static long wantsAt = -1;

        internal static void Ahead(Player p, Cat cat, AbstractRoom next)
        {
            Room room = p.room;
            if (room == null || next == cat.Mind.Ahead && room.game.clock % PreloadEvery != 0) return;
            cat.Mind.Ahead = next;
            bool ready = Graph(p) != null && !Building(p);
            IntVector2 at = room.GetTilePosition(p.mainBodyChunk.pos);
            var ahead = !ready ? new List<AbstractRoom>() : ClanRooms.Neighbors(room.abstractRoom).Where(r => r != next && ClanRooms.Passable(r, cat.Clan))
                .OrderBy(r => CatHunt.ExitTo(room, r) is IntVector2 d ? d.FloatDist(at) : float.MaxValue).Take(PreloadNear).ToList();
            if (next != null) ahead.Insert(0, next);
            var kin = cat.Clan.Cats.Where(c => c.Living).Select(c => c.Body?.realizedCreature as Player).Where(q => q != null).GroupBy(Class).Select(g => g.First()).ToList();
            foreach (AbstractRoom r in ahead)
                if (r.realizedRoom is Room nr && nr.fullyLoaded) foreach (Player q in kin) Graph(nr, q, r == next);
        }

        internal static NavGraph Graph(Player p) => p.room == null ? null : Graph(p.room, p, true);

        internal static (int now, int done, int exact, int mark) Versions(Player p) =>
            p.room != null && rooms.TryGetValue(p.room, out RoomNav r) && r.Graphs.TryGetValue(Class(p), out Slot s)
                ? (s.Now, s.Done == null ? -1 : s.DoneAt, s.Exact == null ? -1 : s.ExactAt, s.Done == null ? -1 : Math.Max(s.MarkAt, s.DoneAt)) : (-1, -1, -1, -1);

        private static NavGraph Graph(Room room, Player p, bool first = false)
        {
            if (room.game.clock != wantsAt)
            {
                if (quickRunning == 0 && wants.Count > 0) wants.OrderBy(w => w.score).First().go();
                wants.Clear(); wantsAt = room.game.clock;
            }
            RoomNav r = rooms.GetOrCreateValue(room);
            string cls = Class(p);
            int version = WorldSys.AimapSync.Version(room);
            if (!r.Graphs.TryGetValue(cls, out Slot s)) r.Graphs[cls] = s = new Slot();
            if (s.Now != version) s.NowAt = room.game.clock;
            s.Now = version;
            if (s.Done != null && Math.Max(s.MarkAt, s.DoneAt) < version)
            {
                NavGen.Break(s.Done, WorldSys.AimapSync.Edits(room, Math.Max(s.MarkAt, s.DoneAt), version), version);
                s.MarkAt = version;
                foreach (var kv in walks.ToList()) if (kv.Value.Room == room && kv.Value.Walker != null && Class(kv.Key) == cls) Guard(kv.Key, kv.Value, () => kv.Value.Walker.Refresh());
            }
            List<IntVector2> exits = null; IntVector2? toward = null;
            void Snap() { exits = Exits(room).Select(e => e.door).ToList(); toward = p.room == room ? Clans.CatOf(p.abstractCreature)?.Mind.Door : null; }
            string Ready(NavGraph g, System.Diagnostics.Stopwatch sw)
            {
                var parts = new System.Text.StringBuilder(); long at = sw.ElapsedMilliseconds;
                void Step(string name, Action a) { a(); long now = sw.ElapsedMilliseconds; parts.Append($" {name}{now - at}"); at = now; }
                Step("索引", () => { _ = g.Ix; });
                Step("近邻", () => g.Around(default, 0f));
                Step("停留", () => NavPlan.Linger(g));
                // 图里存了穿房拍数就只备族群正要去的那个出口，其余出口用到时再算
                Step("出口", () =>
                {
                    crosses.Remove(g); crosses.Add(g, new Cross { Ticks = g.CrossKnown ? g.Cross : CrossOf(g, room, exits) });
                    if (g.CrossKnown && toward is IntVector2 d && exits.Contains(d)) g.Est(Mouth(g, room, d));
                });
                return parts.ToString();
            }
            NavGraph Bound(NavGraph g, string what, System.Diagnostics.Stopwatch sw, bool warm = true)
            {
                if (g == null || room.abstractRoom.realizedRoom != room) return null;
                long t = sw.ElapsedMilliseconds;
                NavWorms.Bind(g, false);
                long b = sw.ElapsedMilliseconds;
                string parts = Ready(g, sw);
                Log.Info($"CatRoute: {room.abstractRoom.name} {cls} graph {what} in {t} ms, bound in {b - t} ms, ready in {sw.ElapsedMilliseconds - b} ms ({parts.Trim()}) at clock {room.game.clock}, {g.Moves.Count()} edges");
                NavThreads.Run(() => { var bg = System.Diagnostics.Stopwatch.StartNew(); if (warm) NavWorms.Bind(g, true); long tw = bg.ElapsedMilliseconds; NavGen.Near(g); long tn = bg.ElapsedMilliseconds; CatFoe.Falls(g); long tf = bg.ElapsedMilliseconds; NavTraffic.Prepare(g); Log.Info($"CatRoute: {room.abstractRoom.name} {cls} background prep: warm {tw} ms, blocks {tn - tw} ms, falls {tf - tn} ms, yields {bg.ElapsedMilliseconds - tf} ms"); return 0; });
                return room.abstractRoom.realizedRoom == room ? g : null;
            }
            if (s.Job?.IsCompleted == true)
            {
                if (s.Job.IsFaulted) { s.FailAt = version; Log.Warn($"CatRoute: {cls} graph of {room.abstractRoom.name} failed: {s.Job.Exception?.Flatten().InnerException}"); }
                else if (s.Job.Result.g != null && s.Job.Result.exact) { s.Done = s.Job.Result.g; s.DoneAt = s.Done.Version = s.JobAt; s.Exact = s.Done; s.ExactAt = s.JobAt; }
                else if (s.Job.Result.g != null && s.Batch != null)
                {
                    s.Done = s.Job.Result.g; s.Fixed.UnionWith(s.Batch);
                    while (s.Fixed.Remove(s.DoneAt)) s.DoneAt++;
                    s.Done.Version = s.DoneAt;
                }
                s.Job = null; s.Batch = null;
            }
            if (s.Fine?.IsCompleted == true)
            {
                if (s.Fine.Status == TaskStatus.RanToCompletion && s.Fine.Result != null)
                {
                    s.Exact = s.Fine.Result; s.ExactAt = s.Exact.Version = s.FineAt; s.Unbridged = !s.FineWhole;
                    if (s.DoneAt <= s.FineAt && s.Fixed.Count == 0) { s.Done = s.Exact; s.DoneAt = s.Done.Version = s.FineAt; }
                }
                else if (s.Fine.IsFaulted && s.Now == s.FineAt && !(s.Fine.Exception?.InnerException is OperationCanceledException)) Log.Warn($"CatRoute: {cls} exact update of {room.abstractRoom.name} failed: {s.Fine.Exception?.Flatten().InnerException}");
                s.Fine = null;
            }
            if (s.Done?.Span.Count > 0)
            {
                if (s.Job == null && s.FailAt != version && s.DoneAt != version)
                {
                    bool seen = room.game.cameras[0].room == room;
                    wants.Add((seen ? 0f : 1f, () =>
                    {
                        if (s.Job != null || room.abstractRoom.realizedRoom != room) return;
                        IntVector2 at = room.GetTilePosition(p.mainBodyChunk.pos);
                        float Far(IntRect b) => Mathf.Max(0, Mathf.Max(b.left - at.x, at.x - b.right)) + Mathf.Max(0, Mathf.Max(b.bottom - at.y, at.y - b.top));
                        var pick = new List<int>(); var edits = new List<IntRect>(); var cells = new HashSet<int>(); int tiles = 0;
                        foreach (int v in WorldSys.AimapSync.Quiet(room, s.DoneAt, WorldSys.AimapSync.Version(room), QuickQuiet, QuickMargin).Where(v => !s.Fixed.Contains(v))
                            .OrderBy(v => WorldSys.AimapSync.Edit(room, v).Select(Far).DefaultIfEmpty(0f).Min()))
                        {
                            // 同一片反复改会有很多版，按不重复的格数算
                            IntRect[] e = WorldSys.AimapSync.Edit(room, v);
                            var add = e.SelectMany(b => Enumerable.Range(b.left, b.right - b.left + 1).SelectMany(x => Enumerable.Range(b.bottom, b.top - b.bottom + 1).Select(y => x << 16 | y))).Where(c => !cells.Contains(c)).Distinct().ToList();
                            if (pick.Count > 0 && tiles + add.Count > QuickTiles) break;
                            pick.Add(v); edits.AddRange(e); cells.UnionWith(add); tiles += add.Count;
                        }
                        if (pick.Count == 0) return;
                        var nav = s.Nav ?? (s.Nav = new NavCat(p, room));
                        NavGraph old = s.Done;
                        Snap();
                        s.Batch = pick.ToArray();
                        System.Threading.Interlocked.Increment(ref quickRunning);
                        s.Job = NavThreads.Run(() =>
                        {
                            try { var sw = System.Diagnostics.Stopwatch.StartNew(); return (Bound(NavGen.Quick(old, nav, edits), "patched for terrain edits", sw, false), false); }
                            finally { System.Threading.Interlocked.Decrement(ref quickRunning); }
                        });
                        Log.Info($"CatRoute: {room.abstractRoom.name} {cls} patch of {pick.Count} edit batch(es), {tiles} tiles, queued at clock {room.game.clock}");
                    }));
                }
            }
            else if (s.Job == null && s.FailAt != version && (s.Done == null || s.DoneAt != version))
            {
                var nav = s.Nav ?? (s.Nav = new NavCat(p, room));
                Snap();
                s.JobAt = version;
                string path = StorePath(room, p);
                bool restored = WorldSys.AimapSync.Restored(room);
                s.Job = NavThreads.Run(() =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    // 存档写回过地形改动的房间：先读原始地形的图，记作改动前（版本 0），之后照常把改动补上
                    if (restored && NavStore.Load(nav, path, true) is NavGraph before) { s.JobAt = 0; return Task.FromResult((Bound(before, "read from file for the terrain before saved edits", sw), true)); }
                    if (NavStore.Load(nav, path) is NavGraph read) return Task.FromResult((Bound(read, "read from file", sw), true));
                    return NavThreads.Next(() =>
                    {
                        sw.Restart();
                        NavGraph built = NavGen.Build(nav), bound = Bound(built, "built", sw);
                        if (bound != null) try { NavStore.Save(built, nav, path); } catch (Exception e) { Log.Warn($"CatRoute: saving {path} failed: {e.GetType().Name} HResult {e.HResult:X8} {e}"); }
                        return (bound, true);
                    }, first);
                }).Unwrap();
                Log.Info($"CatRoute: {room.abstractRoom.name} {cls} graph job queued at clock {room.game.clock}");
            }
            int calm = WorldSys.AimapSync.Settled(room, ExactQuiet);
            if (s.Fine == null && s.Exact != null && (calm > s.ExactAt || s.Unbridged && calm == version) && fineRunning == 0)
            {
                var nav = s.Nav ?? (s.Nav = new NavCat(p, room));
                NavGraph exact = s.Exact; var since = WorldSys.AimapSync.Edits(room, s.ExactAt, calm);
                bool whole = calm == version;
                Snap();
                System.Threading.Interlocked.Increment(ref fineRunning);
                s.Fine = NavThreads.Run(() =>
                {
                    try
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        var u = NavGen.Update(exact, nav, since, () => room.abstractRoom.realizedRoom != room);
                        return Bound(whole ? u.rest() : u.now, whole ? "updated exactly" : "updated exactly, combos later", sw);
                    }
                    finally { System.Threading.Interlocked.Decrement(ref fineRunning); }
                });
                s.FineAt = calm; s.FineWhole = whole;
            }
            return s.Done;
        }

        internal const bool Pounce = true, FreeSwim = false;

        private static void ClanDefault(ILContext il, string cfg, bool value)
        {
            var c = new ILCursor(il);
            if (!c.TryGotoNext(MoveType.After, i => i.MatchLdsfld(typeof(MMF).GetField(cfg)), i => i.MatchCallvirt(out _))) { Log.Warn($"CatRoute: no {cfg} in Player.{il.Method.Name}"); return; }
            c.Emit(OpCodes.Ldarg_0);
            c.EmitDelegate<Func<bool, Player, bool>>((set, p) => Clans.CatOf(p.abstractCreature) == null ? set : value);
        }

        internal static string StorePath(Room room, Player p) => System.IO.Path.Combine(NavStore.CacheDir, $"{room.abstractRoom.name}_{p.SlugCatClass.value}{(p.isSlugpup ? "_pup" : "")}.nav");

        private static HashSet<string> Spot(NavGraph g, IntVector2 at) { var s = g.Around(at, 1.5f); return s.Count > 0 ? s : g.Around(at, 3f); }

        internal static bool Stops(NavGraph g, string n) => !NavWorms.Touches(g, n) && "GSPTH".IndexOf(n[0]) >= 0;

        private static HashSet<string> Stays(Player p, NavGraph g, IntVector2 at, bool self = false)
        {
            var wide = g.Around(at, 3f);
            bool Ok(string n) => Stops(g, n);
            var near = g.Around(at, 1.5f); near.RemoveWhere(n => !Ok(n));
            if (near.Count > 0) return Safest(p, near);
            wide.RemoveWhere(n => !Ok(n));
            if (wide.Count > 0) return Safest(p, wide);
            string best = self ? Trips(p).trips?.Where(kv => g.Out.ContainsKey(kv.Key) && Ok(kv.Key)).OrderBy(kv => kv.Value.Ticks).Select(kv => kv.Key).FirstOrDefault() : Closest(g, at, Ok);
            return best != null ? new HashSet<string> { best } : new HashSet<string>();
        }

        private static HashSet<string> Follow(Player p, SlugNPCAI ai, NavGraph g, Creature friend)
        {
            Room room = p.room; IntVector2 lead = room.GetTilePosition(friend.mainBodyChunk.pos), self = room.GetTilePosition(p.mainBodyChunk.pos);
            var pool = g.Around(lead, 20f);
            var trips = Trips(p).trips;
            float Score(string n)
            {
                IntVector2 t = NavPose.Tile(n); float d = t.FloatDist(lead), s = Mathf.Abs(5f - d);
                if (d < ai.friendTracker.desiredCloseness && room.VisualContact(room.MiddleOfTile(t), room.MiddleOfTile(lead))) s -= 10f;
                if (room.aimap.getAItile(t).narrowSpace) s += room.abstractRoom.shelter ? 100f : 2f;
                if (t.x < lead.x == self.x < lead.x) s -= 6f;
                return s;
            }
            var ok = pool.Where(n => Stops(g, n) && (trips == null || trips.ContainsKey(n))).Select(n => (n, s: Score(n))).ToList();
            HashSet<string> set = ok.Count == 0 ? Stays(p, g, lead, true) : Safest(p, new HashSet<string>(ok.Where(x => x.s < ok.Min(y => y.s) + 2f).Select(x => x.n)));
            if (Clans.Tracing && walks.TryGetValue(p, out Walk mine)) mine.FollowWhy = $"(可站{ok.Count} 选[{string.Join(" ", set?.Take(6) ?? Enumerable.Empty<string>())}])";
            return set;
        }

        private static HashSet<string> Safest(Player p, HashSet<string> set)
        {
            if (!walks.TryGetValue(p, out Walk w) || w.Risks == null) return set;
            float Of(string n) => w.Risks.TryGetValue(n, out float r) ? r : float.MaxValue;
            float least = set.Min(Of);
            if (least < float.MaxValue) set.RemoveWhere(n => Of(n) > least + CatHunt.W("minGain"));
            return set;
        }

        private static string Closest(NavGraph g, IntVector2 at, Func<string, bool> ok)
        {
            var dist = new Dictionary<string, float>(); var open = new SortedSet<(float d, string n)>();
            foreach (string n in Spot(g, at)) { dist[n] = 0f; open.Add((0f, n)); }
            for (int k = 0; open.Count > 0 && k < 4000; k++)
            {
                var (d, n) = open.Min; open.Remove(open.Min);
                if (ok(n)) return n;
                if (!g.Out.TryGetValue(n, out var outs)) continue;
                foreach (NavEdge e in outs)
                {
                    if (e.Broke > g.Version) continue;
                    float nd = d + e.Ticks;
                    if (dist.TryGetValue(e.To, out float o)) { if (o <= nd) continue; open.Remove((o, e.To)); }
                    dist[e.To] = nd; open.Add((nd, e.To));
                }
            }
            return null;
        }

        private static bool Within(Player p, Vector2 head, PhysicalObject o, float slack, Room room = null)
        {
            BodyChunk k = Drag(p, o) ? o.bodyChunks.OrderBy(b => (b.pos - head).sqrMagnitude).First() : o.bodyChunks[0];
            return Custom.DistLess(head, k.pos, k.rad + 40f - slack) && (Custom.DistLess(head, k.pos, k.rad + 20f - slack) || (room ?? p.room).VisualContact(head, k.pos));
        }

        internal static bool CanGrab(Player p, PhysicalObject o) => !(o is PlayerCarryableItem c && c.forbiddenToPlayer > 0) && Within(p, p.bodyChunks[0].pos, o, 0f);

        private static bool Drag(Player p, PhysicalObject o) => p.Grabability(o) == Player.ObjectGrabability.Drag;

        // 阈值扣 Drift 抵消头的晃动
        private static HashSet<string> Grabs(Player p, NavGraph g, PhysicalObject o, Room room = null)
        {
            room = room ?? p.room; var cache = rooms.GetOrCreateValue(room).Grabs;
            IntVector2 at = room.GetTilePosition(o.firstChunk.pos);
            if (cache.TryGetValue((g, o), out var c) && (c.at - o.firstChunk.pos).magnitude <= NavDrive.Drift) return c.spots;
            foreach (var gone in cache.Keys.Where(k => k.Item2.room != room || k.Item2.slatedForDeletetion).ToList()) cache.Remove(gone);
            var spots = new HashSet<string>();
            if (o.room == room)
                foreach (string n in g.Around(at, (o.bodyChunks.Max(k => (k.pos - o.firstChunk.pos).magnitude + k.rad) + 40f) / 20f + 2f))
                    if (Within(p, g.Rest(n).head, o, NavDrive.Drift, room)) spots.Add(n);
            cache[(g, o)] = (o.firstChunk.pos, spots);
            return spots;
        }

        private static HashSet<string> Grab(Player p, NavGraph g, PhysicalObject o, string key)
        {
            var spots = Grabs(p, g, o);
            if (walks.TryGetValue(p, out Walk w) && w.GoalKey == key && w.Walker?.Arrived == true && w.Walker.At is string n && spots.Contains(n) && w.GrabMiss != n && !Within(p, p.bodyChunks[0].pos, o, 0f))
            {
                w.GrabMiss = n;
                RwTerraria.Core.Log.Warn($"CatRoute: {p.abstractCreature.ID} at grab spot {n} can't reach {o.abstractPhysicalObject.type}: head {p.bodyChunks[0].pos} vs rest {g.Rest(n).head}, {p.bodyMode}/{p.animation}, item at {o.firstChunk.pos}");
            }
            return spots;
        }

        internal static HashSet<string> GrabSpots(Player p, PhysicalObject o) => p.room != null && Graph(p) is NavGraph g ? Grabs(p, g, o) : new HashSet<string>();

        internal static bool Grabbable(Player p, PhysicalObject o) => p.room != null && Graph(p) is NavGraph g && Grabs(p, g, o).Count > 0;

        internal static (string node, Peril.Trip trip)? GrabTrip(Player p, PhysicalObject o) => Chosen(p, g => Grabs(p, g, o));

        internal static Func<PhysicalObject, float> FromDoor(Player p, Room room, IntVector2 door)
        {
            if (!(Graph(room, p) is NavGraph g)) return null;
            var est = g.Est(Mouth(g, room, door));
            return o => Grabs(p, g, o, room).Select(n => est.Of(n)).DefaultIfEmpty(float.MaxValue).Min();
        }

        internal static HashSet<IntVector2> DoorPath(Player p, IntVector2 door)
        {
            if (!(Graph(p) is NavGraph g) || !(Start(p) is var (at, _))) return null;
            var tiles = new HashSet<IntVector2>();
            IntVector2 last = NavPose.Tile(at); tiles.Add(last);
            foreach (NavEdge e in g.Est(Mouth(g, p.room, door)).Route(null, at))
            {
                IntVector2 next = NavPose.Tile(e.To);
                int n = Math.Max(Math.Abs(next.x - last.x), Math.Abs(next.y - last.y));
                for (int i = 1; i <= n; i++) tiles.Add(new IntVector2(last.x + (next.x - last.x) * i / n, last.y + (next.y - last.y) * i / n));
                last = next;
            }
            return tiles;
        }

        // 避难所里这只猫能睡的点：腔室里着地停稳、从入口走得到的节点，离入口远的在前
        internal static List<string> SleepSpots(Player p, Room room) => Graph(room, p) is NavGraph g ? SleepSpots(g, room) : null;

        internal static List<string> SleepSpots(NavGraph g, Room room)
        {
            if (sleepSpots.TryGetValue(g, out var got)) return got;
            var entries = room.shortCutsReady ? ClanRooms.Entries(room) : null;
            if (entries == null || entries.Count == 0) return null;
            var seen = new HashSet<string>(); var used = new HashSet<NavEdge>(); var q = new Queue<NavEdge>();
            void From(NavEdge e, string at) { foreach (var st in g.Next(e, at)) { seen.Add(st.to); if (used.Add(st.o)) q.Enqueue(st.o); } }
            foreach (string n in entries.SelectMany(e => g.Around(e, 2f))) { seen.Add(n); From(null, n); }
            while (q.Count > 0) { NavEdge e = q.Dequeue(); From(e, e.To); }
            int From0(string n) => entries.Min(e => Custom.ManhattanDistance(NavPose.Tile(n), e));
            var spots = seen.Where(n => n[0] == 'G' && g.Out.ContainsKey(n) && ClanRooms.Chamber(room.abstractRoom, entries, NavPose.Tile(n)))
                .OrderByDescending(From0).ThenBy(n => n, StringComparer.Ordinal).ToList();
            return sleepSpots.GetValue(g, _ => spots);
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, List<string>> sleepSpots = new System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, List<string>>();

        internal static (Vector2 head, Vector2 foot)? Rest(Player p, string n) => Graph(p) is NavGraph g ? g.Rest(n) : ((Vector2, Vector2)?)null;

        internal static bool Ready(Room room, Player p) => Graph(room, p) != null;

        // 镜头正看着的房间没有闸门可挡，只好当拍等图，最多等 ms 毫秒
        internal static NavGraph Await(Player p, int ms)
        {
            if (Graph(p) == null && rooms.TryGetValue(p.room, out RoomNav r) && r.Graphs.TryGetValue(Class(p), out Slot s) && s.Job != null) s.Job.Wait(ms);
            return Graph(p);
        }

        // 交接：从起点沿本拍计划的路线走离屏已过的拍数，落在走到的最后一个能停稳、不叠同伴、最安全的点；睡着的直接落在铺位。没图返回 false
        internal static bool Place(Player p, Cat cat, IntVector2? from, float walked)
        {
            if (!(Graph(p) is NavGraph g)) return false;
            Room room = p.room;
            if (cat.Clan.Life.Sleeps(cat, room.abstractRoom) && CatBrain.Berth(cat, room) is string berth) { Put(p, g, berth); return true; }
            float rh = p.bodyChunks[0].rad, rf = p.bodyChunks[1].rad;
            bool Free(string n) => g.Rest(n) is var (h, f) && !cat.Clan.Cats.Exists(c => c != cat && c.Living && !c.Mind.Pending && c.Body?.realizedCreature is Player q && q.room == room
                && Overlap((h, f, rh, rf), (q.bodyChunks[0].pos, q.bodyChunks[1].pos, q.bodyChunks[0].rad, q.bodyChunks[1].rad)));
            bool Ok(string n) => n[0] == 'G' && g.Out.ContainsKey(n) && Stops(g, n) && Free(n);
            string start = Closest(g, from ?? room.GetTilePosition(p.bodyChunks[1].pos), Ok);
            if (start == null) return true;
            var picks = new List<string> { start };
            if (walks.TryGetValue(p, out Walk w) && w.Room == room && w.Walker != null)
            {
                float t = 0f;
                foreach (NavEdge e in g.Est(w.Walker.Asked).Route(null, start)) { t += e.Ticks; if (t > walked) break; if (Ok(e.To)) picks.Add(e.To); }
            }
            Peril peril = Peril.Of(p, g, null);
            long now = room.game.clock; float stay = CatHunt.W("planEvery");
            var risk = picks.Distinct().ToDictionary(n => n, n => peril?.Hold(Peril.Head(g, n), now, stay) ?? 0f);
            float least = risk.Values.Min();
            Put(p, g, picks.Last(n => risk[n] <= least));
            Drop(p);
            return true;
        }

        private static void Put(Player p, NavGraph g, string n)
        {
            var (h, f) = g.Rest(n);
            p.bodyChunks[0].HardSetPosition(h); p.bodyChunks[1].HardSetPosition(f);
            foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
            p.graphicsModule?.Reset();
        }

        // 两只猫按停稳姿势放着，头脚两块身体有没有叠上
        internal static bool Overlap((Vector2 h, Vector2 f, float rh, float rf) a, (Vector2 h, Vector2 f, float rh, float rf) b) =>
            Vector2.Distance(a.h, b.h) < a.rh + b.rh || Vector2.Distance(a.f, b.f) < a.rf + b.rf || Vector2.Distance(a.h, b.f) < a.rh + b.rf || Vector2.Distance(a.f, b.h) < a.rf + b.rh;

        internal static bool OnPath(HashSet<IntVector2> path, IntVector2 at) => path != null && path.Any(t => Math.Abs(t.x - at.x) <= 1 && Math.Abs(t.y - at.y) <= 1);

        // 跟随时键是对象身份，不每走一格就算新的一趟
        private static HashSet<string> Ends(SlugNPCAI ai, Cat cat, NavGraph g, out string key, out bool stay, out Player contact)
        {
            key = null; stay = true; contact = null;
            Player p = ai.cat; Room room = p.room; CatMind m = cat.Mind;
            if (m.Carry != null && m.Fetch != null) { stay = false; key = GrabKey(m.Carry); contact = p.slugOnBack?.HasASlug == true ? null : m.Carry; return Grab(p, g, m.Carry, key); }
            switch (m.Goal)
            {
                case CatBrain.Goal.Eat: case CatBrain.Goal.Rest: return null;
                // 被虫草拽着时退避就是挣脱，交给步行者推演：不另挑点，免得两套估计各指一边
                case CatBrain.Goal.Refuge:
                    if (Peril.Grass(p) > 0f) { key = "脱"; return new HashSet<string>(g.Out.Keys.Where(n => Stops(g, n))); }
                    if (m.Refuge != null && g.Out.ContainsKey(m.Refuge)) { key = m.Refuge; return new HashSet<string> { m.Refuge }; } return null;
                case CatBrain.Goal.Door:
                    if (!(m.Door is IntVector2 door)) break;
                    if (!m.DoorOpen) { key = "站门" + DoorKey(door); return Waits(p, g, room, door, cat.Clan.Life.Van?.Body?.realizedCreature is Player van && van != p && van.room == room ? DoorPath(van, door) : null); }
                    stay = false; key = DoorKey(door); return Mouth(g, room, door);
                case CatBrain.Goal.Job:
                    if (m.Aim == null) break;
                    var aims = new HashSet<string>((m.Aims ?? new HashSet<string> { m.Aim }).Where(g.Out.ContainsKey));
                    if (aims.Count > 0) { key = "投" + CatHunt.Target(cat, room)?.abstractCreature.ID; return aims; }
                    break;
            }
            if (ai.grabTarget is PhysicalObject o) { stay = false; key = GrabKey(o); return Grab(p, g, o, key); }
            if (ai.behaviorType == SlugNPCAI.BehaviorType.Following && ai.friendTracker.friend is Creature friend && friend.room == room) { key = "随" + friend.abstractCreature.ID.number; return Follow(p, ai, g, friend); }
            WorldCoordinate d = ai.pathFinder.GetDestination;
            if (ai.behaviorType == SlugNPCAI.BehaviorType.Fleeing || d.room != room.abstractRoom.index || !d.TileDefined) return null;
            key = (m.Steered ? "站" : "") + $"{d.x},{d.y}";
            if (CatBrain.Bedding(cat, room))
            {
                if (CatBrain.Berth(cat, room) is string berth) return new HashSet<string> { berth };
            }
            return Stays(p, g, d.Tile);
        }

        private const float WaitNear = 3f, WaitFar = 6f;
        private static HashSet<string> Waits(Player p, NavGraph g, Room room, IntVector2 door, HashSet<IntVector2> van)
        {
            var mouth = Mouth(g, room, door);
            bool Ok(string n) { var t = NavPose.Tile(n); float d = Mathf.Max(Mathf.Abs(t.x - door.x), Mathf.Abs(t.y - door.y)); return d >= WaitNear && Stops(g, n) && !mouth.Contains(n) && NavTraffic.Yield(g, n) < float.MaxValue && !OnPath(van, t); }
            foreach (float far in new[] { WaitFar, 2f * WaitFar })
            {
                var ring = g.Around(door, far); ring.RemoveWhere(n => !Ok(n));
                if (ring.Count > 0) return Safest(p, ring);
            }
            return Stays(p, g, door);
        }

        private static bool Guard(Player p, Walk w, Action a)
        {
            try { a(); return true; }
            catch (Exception e)
            {
                w.Broken = true; w.Breaks++; w.BrokeAt = p.room?.game.clock ?? 0;
                Log.Warn($"CatRoute: {p.abstractCreature.ID} in {w.Room?.abstractRoom.name} stopped navigating: {e}");
                return false;
            }
        }

        private static void Drop(Player p)
        {
            if (!walks.TryGetValue(p, out Walk w)) return;
            walks.Remove(p);
            Drop(w);
        }

        private static void Drop(Walk w)
        {
            w.Walker?.Cancel();
            if (w.Walker != null && w.Room != null && rooms.TryGetValue(w.Room, out RoomNav r)) r.Traffic.Remove(w.Walker);
            w.Walker = null;
        }

        private const int Tries = 3;
    }
}
