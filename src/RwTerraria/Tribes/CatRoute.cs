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
using static RwTerraria.Tribes.CatNav;

namespace RwTerraria.Tribes
{
    // 部族猫在房间里怎么走：上层定目标，导航给按键；图没好、出错或身体被带着时交还原版。
    internal static class CatRoute
    {
        private sealed class RoomNav
        {
            internal readonly Dictionary<string, Slot> Graphs = new Dictionary<string, Slot>();
            internal float[,] Air;
            internal Tuple<int, List<(IntVector2 door, int to)>> Exits;
            internal readonly Dictionary<(NavGraph, PhysicalObject), (Vector2 at, HashSet<IntVector2> spots)> Grabs = new Dictionary<(NavGraph, PhysicalObject), (Vector2, HashSet<IntVector2>)>();
            internal readonly Dictionary<(NavGraph, IntVector2, bool), double[]> FromDoor = new Dictionary<(NavGraph, IntVector2, bool), double[]>();
            internal readonly Dictionary<Player, (IntVector2 n, long at)> Claims = new Dictionary<Player, (IntVector2, long)>();
        }

        private sealed class Slot { internal NavGraph Done; internal Task<NavGraph> Job; internal int JobVersion, DoneVersion = -1, FailedVersion = -1, Seen; internal long DirtyAt, StartedAt = long.MinValue / 2; }

        private sealed class Walk
        {
            internal Room Room; internal NavGraph Graph; internal NavWalker Walker; internal string GoalKey; internal bool Broken, Drove, Idle; internal int Breaks; internal long BrokeAt; internal IntVector2? Stay; internal (string key, IntVector2 n)? Bad; internal (string key, HashSet<IntVector2> n)? GaveUp; internal int FailBase;
            internal Dictionary<IntVector2, float> Cost; internal Task<(Dictionary<IntVector2, float>, Dictionary<IntVector2, Peril.Trip>, Dictionary<IntVector2, Edge>, (IntVector2?, float), Dictionary<IntVector2, float>, (NavGraph, Peril.HazField))> CostTask; internal long CostAt; internal float CostWaitMs = -1f, CostRunMs = -1f; internal readonly CatHunt.Commit<IntVector2?> Refuge = new CatHunt.Commit<IntVector2?>(); internal (string key, HashSet<IntVector2> n)? Missed; internal NavGraph CostIn; internal CatHunt.Load? CostLoad; internal IntVector2? CostFrom, From;
            internal Dictionary<IntVector2, Peril.Trip> Trips; internal Dictionary<IntVector2, Edge> Via; internal Dictionary<IntVector2, float> Risks; internal (IntVector2? node, float loss) Retreat = (null, float.MaxValue); internal string NextWhy, RetreatWhy; internal Peril Peril, Next, Fresh; internal long CheckAt = -1, TripsAt; internal (NavGraph g, Peril.HazField field) Haz;
        }

        private static readonly GameTable<Room, RoomNav> rooms = new GameTable<Room, RoomNav>();
        private static readonly Dictionary<Player, Walk> walks = new Dictionary<Player, Walk>();

        internal static void Enable()
        {
            IL.Player.TerrainImpact += il => ClanDefault(il, "cfgWallpounce", Pounce);
            IL.Player.UpdateAnimation += il => ClanDefault(il, "cfgFreeSwimBoosts", FreeSwim);
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                Lanes.ScanAll(self);
                foreach (var kv in walks.ToList())
                {
                    Player p = kv.Key; Walk w = kv.Value;
                    if (p.abstractCreature.realizedCreature != p
                        || !(p.inShortcut && p.inShortcutVessel?.room == w.Room.abstractRoom) && (p.room != w.Room || p.slatedForDeletetion || p.dead || p.onBack != null)) { Drop(p); continue; }
                    if (!w.Drove) w.Idle = true;
                    w.Drove = false;
                }
            };
        }

        internal static double DriveMs;

        internal static bool Drive(SlugNPCAI ai, Cat cat)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return DriveNow(ai, cat); } finally { DriveMs += sw.Elapsed.TotalMilliseconds; }
        }

        private static bool DriveNow(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat;
            Room room = p.room;
            if (room == null || p.dead || room.gravity != 1f) return false;
            bool entered = !walks.TryGetValue(p, out Walk w) || w.Room != room;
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
            if (w.Broken || p.grabbedBy.Count > 0 && !NavWalker.Caught(p)) return false;
            if (p.enteringShortCut.HasValue && p.enteringShortCut == cat.Mind.Door) return Stand(p);
            if (w.Graph == null) return p.animation == Player.AnimationIndex.DeepSwim && Breathe(p, rooms.GetOrCreateValue(room), room.game.clock);
            HashSet<IntVector2> goal = Ends(ai, cat, w.Graph, out string key, out bool stay, out Pick pick);
            if (goal == null)
            {
                w.Stay = w.Stay ?? room.GetTilePosition(p.mainBodyChunk.pos);
                goal = Stays(p, w.Graph, w.Stay.Value, true); key = "守" + w.Stay.Value; stay = true; pick = Pick.Far;
            }
            else w.Stay = null;
            if (pick != Pick.None) goal = Claim(p, w, goal, key, room.game.clock, pick == Pick.Far);
            bool trapped = w.Graph.Trapped(w.Graph.Near(Here(p)));
            if (w.Walker is NavWalker nw && (nw.Key == key && nw.Unreachable || nw.Key == "脱" && !nw.Arrived) && !(nw.Now is IntVector2 h0 && w.Graph.Stops(h0, trapped))) { key = "脱"; goal = w.Graph.StopsFor(trapped); stay = false; }
            long now = room.game.clock;
            if (w.Walker == null)
            {
                if (!Guard(p, w, () => w.Walker = NavWalker.For(w.Graph, room, goal, stay, key, now))) return false;
                w.Idle = false;
            }
            else if ((key != w.Walker.Key || !w.Walker.Asked.SetEquals(goal)) && !Guard(p, w, () => w.Walker.Aim(goal, stay, key, now))) return false;
            w.GoalKey = key;
            w.Walker.Door = cat.Mind.Door is IntVector2 dr && key == DoorKey(dr) ? dr : (IntVector2?)null;
            w.Walker.Haz = w.Haz.g == w.Graph ? w.Haz.field?.Edges : null;
            w.Walker.Contact = cat.Mind.Carry != null && cat.Mind.Fetch != null ? cat.Mind.Carry : ai.grabTarget as PhysicalObject;
            w.Walker.Goal = $"{cat.Mind.Goal}{cat.Mind.Door}";
            if (p.Sleeping) return Stand(p);
            if (w.Idle && !Guard(p, w, () => w.Walker.Reset())) return false;
            w.Idle = false;
            Player.InputPackage i = default;
            if (!Guard(p, w, () => i = w.Walker.Next(p, now))) return false;
            w.Breaks = 0;
            w.Drove = true;
            if (!w.Walker.Wiggling && w.Walker.Unreachable) return Stand(p);
            if (!w.Walker.Wiggling && w.Walker.Recovering) return Stand(p);
            Player.InputPackage o = p.input[0];
            o.x = i.x; o.y = i.y; o.jmp = i.jmp; o.analogueDir = Vector2.zero; o.downDiagonal = 0;
            if (ai.HasEdible()) o.pckp = false;
            p.input[0] = o;
            return true;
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

        internal static bool Lost(Player p, IntVector2 door) => Lost(p, DoorKey(door), g => g.Mouth(door));

        internal static bool Lost(Player p, PhysicalObject o) => Lost(p, GrabKey(o), g => Grabs(p, g, o));

        private static bool Lost(Player p, string key, Func<NavGraph, HashSet<IntVector2>> nodes)
        {
            if (p.room == null || p.grabbedBy.Count > 0 || p.inShortcut || !walks.TryGetValue(p, out Walk w) || w.Graph == null) return false;
            if (w.Walker != null && w.Walker.Key == key && (w.Walker.Unreachable || w.Walker.Stalled)) return true;
            if (Trips(p).trips == null || w.From == null || w.From != w.Graph.Near(Here(p))) return false;
            return Chosen(p, nodes) == null;
        }

        internal static bool Excused(Player p) => walks.TryGetValue(p, out Walk w) && w.Walker != null && w.Walker.Excused(p.room?.game.clock ?? 0);
        internal static bool Heading(Player p, string at) => p.room != null && walks.TryGetValue(p, out Walk w) && w.Walker != null && w.GoalKey == at && !w.Walker.Unreachable;

        internal static HashSet<IntVector2> Goal(Player p) => walks.TryGetValue(p, out Walk w) ? w.Walker?.Asked : null;

        internal static IntVector2? At(Player p) => walks.TryGetValue(p, out Walk w) ? w.Walker?.At : null;

        internal static IntVector2? Here(Player p)
        {
            if (p.room == null) return null;
            if (walks.TryGetValue(p, out Walk w) && w.Room == p.room && w.Walker != null) return w.Walker.Now;
            return Graph(p) is NavGraph g ? CatNav.Here(p, p.room, g) : null;
        }

        internal static bool? Reaches(Player p, IntVector2 door) => Trips(p).trips == null ? (bool?)null : DoorTrip(p, door) != null;

        internal static float? DoorTicks(Player p, IntVector2 door) => DoorTrip(p, door)?.trip.Ticks;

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

        internal static float? CrossTicks(Room room, Player p) => room.fullyLoaded && Graph(room, p) is NavGraph g ? g.Cross : null;

        // 走不通为无穷；没建图为 null
        internal static float? PassTicks(Room room, Player p, IntVector2 a, IntVector2 b) => room.fullyLoaded && Graph(room, p) is NavGraph g && g.Pass != null && g.Pass.TryGetValue((a, b), out float t) ? t : (float?)null;

        private static bool Stand(Player p) { p.input[0] = new Player.InputPackage(); return true; }

        private static bool Breathe(Player p, RoomNav r, long now)
        {
            Room room = p.room; int W = room.TileWidth, H = room.TileHeight, L = room.defaultWaterLevel;
            bool Block(int x, int y) => x < 0 || y < 0 || x >= W || y >= H || room.Tiles[x, y].Terrain == Room.Tile.TerrainType.Solid || room.Tiles[x, y].Terrain == Room.Tile.TerrainType.Slope;
            bool Wet(int x, int y) => !Block(x, y) && y <= L;
            float At(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? float.MaxValue : r.Air[x, y];
            if (r.Air == null)
            {
                var f = new float[W, H]; var q = new Heap();
                for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) { f[x, y] = Wet(x, y) && y == L && !Block(x, y + 1) ? 0f : float.MaxValue; if (f[x, y] == 0f) q.Push(0, y * W + x); }
                while (q.Pop(out double dd, out int id))
                {
                    float d = (float)dd; int ux = id % W, uy = id / W;
                    if (d > f[ux, uy]) continue;
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                    {
                        int x = ux + dx, y = uy + dy;
                        if (dx == 0 && dy == 0 || !Wet(x, y) || dx != 0 && dy != 0 && (!Wet(ux + dx, uy) || !Wet(ux, uy + dy))) continue;
                        bool wall = false; for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) wall |= Block(x + i, y + j);
                        float nd = d + (dx != 0 && dy != 0 ? 1.4142f : 1f) * (wall ? 1.6f : 1f);
                        if (nd < f[x, y]) { f[x, y] = nd; q.Push(nd, y * W + x); }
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

        internal static string Dbg(Player p) => walks.TryGetValue(p, out Walk w) ? (w.Walker?.Dbg ?? "没有步行者") + (w.Broken ? " 本房图失效" : "") + (w.Graph == null ? " 本房无图" : "") + (w.Trips == null ? (w.CostTask != null ? $" 行程在算{(p.room?.game.clock ?? 0) - w.CostAt}拍({NavThreads.Queue})" : " 行程未交") : "") + (w.CostRunMs < 0f ? "" : $" 上份行程等{w.CostWaitMs:0}ms算{w.CostRunMs:0}ms") + " 目标档" + Tier(w.GoalKey) + " 目标" + w.GoalKey : "不导航";

        private static string Tier(string key) => key == null ? "-" : key.StartsWith("投") ? "作战" : key.StartsWith("取") ? "取物" : key.StartsWith("门") ? "门"
            : key.StartsWith("守") ? "守" : key.StartsWith("站") ? "站位" : key == "脱" ? "挣脱" : char.IsLetter(key[0]) ? "退避" : "原版";

        internal static bool Settled(Player p) => Graph(p) == null || walks.TryGetValue(p, out Walk w) && w.Stay != null && w.Walker?.Arrived == true;

        internal static bool Arrived(Player p) => walks.TryGetValue(p, out Walk w) && w.Walker?.Arrived == true;

        internal static bool Unreachable(Player p) => walks.TryGetValue(p, out Walk w) && w.Walker?.Unreachable == true;

        internal static Func<Vector2, float> Costs(SlugNPCAI ai, bool time = false)
        {
            Player p = ai.cat;
            if (!walks.TryGetValue(p, out Walk w) || w.Graph == null || p.room == null) return null;
            var landing = w.Walker?.Landing;
            IntVector2? land = landing == null ? null : w.Graph.Near(landing.Value.node), at = land ?? w.Graph.Near(w.Walker?.At ?? Here(p));
            float lead = land != null ? landing.Value.left : 0;
            long now = p.room.game.clock;
            if (w.CostTask != null && w.CostTask.IsCompleted)
            {
                if (w.CostTask.Status == TaskStatus.RanToCompletion) { (w.Cost, w.Trips, w.Via, w.Retreat, w.Risks, w.Haz) = w.CostTask.Result; w.RetreatWhy = w.NextWhy; w.Peril = w.Next; w.TripsAt = w.CostAt; w.From = w.CostFrom; Commit(w); }
                else Log.Warn($"CatRoute: costs of {p.abstractCreature.ID} failed: {w.CostTask.Exception?.InnerException}");
                w.CostTask = null;
            }
            if (at != null && w.CheckAt != now) { w.CheckAt = now; w.Fresh = Peril.Of(p, w.Graph, w.Fresh); }
            Cat cat = Clans.CatOf(p.abstractCreature);
            CatHunt.Load? load = cat == null ? (CatHunt.Load?)null : CatHunt.LoadOf(p, cat);
            if (at is IntVector2 from && w.Fresh != null && w.CostTask == null && (w.Cost == null || at != w.CostFrom || w.CostIn != w.Graph || !Nullable.Equals(w.CostLoad, load) || !w.Fresh.Same(w.Next)))
            {
                NavGraph g = w.Graph;
                Peril peril = w.Next = w.Fresh;
                w.CostAt = now; w.CostFrom = at; w.CostIn = g; w.CostLoad = load;
                long queued = System.Diagnostics.Stopwatch.GetTimestamp();
                w.CostTask = NavThreads.Run(() =>
                {
                    long start = System.Diagnostics.Stopwatch.GetTimestamp();
                    var (trips, cost, via) = peril.Along(from, now, lead);
                    var risks = new Dictionary<IntVector2, float>(trips.Count, Cmp);
                    var retreat = load is CatHunt.Load l && CatHunt.Refuge(l, peril, g, trips, risks, from, Clans.Tracing ? x => w.NextWhy = x : (Action<string>)null) is var (node, _, _, _, h) ? ((IntVector2?)node, h) : ((IntVector2?)null, float.MaxValue);
                    var haz = (g, peril.Field());
                    long end = System.Diagnostics.Stopwatch.GetTimestamp();
                    float Ms(long a, long b) => (b - a) * 1000f / System.Diagnostics.Stopwatch.Frequency;
                    w.CostWaitMs = Ms(queued, start); w.CostRunMs = Ms(start, end);
                    return (cost, trips, via, retreat, risks, haz);
                });
            }
            if (w.Cost == null) return null;
            NavGraph graph = w.Graph; Room room = p.room; var c0 = w.Cost; var t0 = w.Trips;
            float Of(IntVector2 n) => time ? (t0.TryGetValue(n, out Peril.Trip t) ? t.Ticks : float.MaxValue) : c0.TryGetValue(n, out float c) ? c : float.MaxValue;
            return v => { float m = float.MaxValue; foreach (IntVector2 n in Spot(graph, room.GetTilePosition(v))) m = Mathf.Min(m, Of(n)); return m; };
        }

        private static void Commit(Walk w)
        {
            if (!(w.Retreat.node is IntVector2 pick) || w.Risks == null) return;
            IntVector2? held = w.Refuge.Held;
            var all = new List<(IntVector2?, float)> { (pick, -w.Retreat.loss) };
            if (held is IntVector2 hd && hd != pick && w.Risks.TryGetValue(hd, out float kept)) all.Add((hd, -kept));
            IntVector2? chosen = w.Refuge.Pick(all, (w.From is IntVector2 f && w.Risks.TryGetValue(f, out float here) ? here : w.Retreat.loss) / Peril.Ahead);
            if (chosen != pick) w.Retreat = (chosen, w.Risks[chosen.Value]);
        }

        internal static IntVector2? Near(Player p, IntVector2? node) => node == null ? null : Graph(p)?.Near(node);

        internal static (Peril peril, Dictionary<IntVector2, Peril.Trip> trips) Trips(Player p)
        {
            Costs(p.AI);
            return walks.TryGetValue(p, out Walk w) && w.Trips != null ? (w.Fresh ?? w.Peril, w.Trips) : (null, null);
        }

        internal static string RetreatWhy(Player p) => walks.TryGetValue(p, out Walk w) ? w.RetreatWhy : null;

        internal static (IntVector2? node, float loss) Retreat(Player p) { Costs(p.AI); return walks.TryGetValue(p, out Walk w) ? w.Retreat : (null, float.MaxValue); }

        internal static (IntVector2 node, Peril.Trip trip)? Start(Player p) =>
            Trips(p).trips is Dictionary<IntVector2, Peril.Trip> trips && walks[p].From is IntVector2 n && trips.TryGetValue(n, out Peril.Trip t) ? (n, t) : ((IntVector2, Peril.Trip)?)null;

        internal static (Peril peril, Dictionary<IntVector2, Peril.Trip> trips, NavGraph graph, IntVector2? at) Peek(Player p) =>
            walks.TryGetValue(p, out Walk w) ? (w.Fresh ?? w.Peril, w.Trips, w.Graph, w.From) : (null, null, null, null);

        internal static (Dictionary<IntVector2, Peril.Trip> trips, long at) TripsFrom(Player p) => walks.TryGetValue(p, out Walk w) ? (w.Trips, w.TripsAt) : (null, 0L);

        internal static (IntVector2 node, Peril.Trip trip)? DoorTrip(Player p, IntVector2 door) => Chosen(p, g => g.Mouth(door));

        internal static (IntVector2 node, Peril.Trip trip)? OwnTrip(SlugNPCAI ai, Cat cat)
        {
            if (!walks.TryGetValue(ai.cat, out Walk w) || w.Graph == null) return null;
            HashSet<IntVector2> own = Own(ai, cat, w.Graph, out _);
            return (own == null ? null : Chosen(ai.cat, _ => own)) ?? Start(ai.cat);
        }

        private static (IntVector2 node, Peril.Trip trip)? Chosen(Player p, Func<NavGraph, HashSet<IntVector2>> nodes)
        {
            if (!(Trips(p).trips is Dictionary<IntVector2, Peril.Trip> trips)) return null;
            var cost = walks[p].Cost;
            float Of(IntVector2 n, Peril.Trip t) => cost != null && cost.TryGetValue(n, out float c) ? c : t.Ticks;
            (IntVector2, Peril.Trip)? best = null; float top = float.MaxValue;
            foreach (IntVector2 n in nodes(walks[p].Graph))
                if (trips.TryGetValue(n, out Peril.Trip t) && Of(n, t) < top) { best = (n, t); top = Of(n, t); }
            return best;
        }

        internal static bool Building(Player p) => p.room != null && rooms.TryGetValue(p.room, out RoomNav r) && r.Graphs.TryGetValue(KitName(p), out Slot s) && s.Job != null && s.Done == null;

        private const int PreloadEvery = 40, PreloadNear = 3;
        private const int Quiet = 20, Every = 200;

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
            var kin = cat.Clan.Cats.Where(c => c.Living).Select(c => c.Body?.realizedCreature as Player).Where(q => q != null).GroupBy(KitName).Select(g => g.First()).ToList();
            foreach (AbstractRoom r in ahead)
                if (r.realizedRoom is Room nr && nr.fullyLoaded) foreach (Player q in kin) Graph(nr, q, r == next);
        }

        internal static NavGraph Graph(Player p) => p.room == null ? null : Graph(p.room, p, true);

        private static readonly HashSet<string> noTmpl = new HashSet<string>();

        internal static NavGraph GraphIn(Room room, Player p) => Graph(room, p);

        private static NavGraph Graph(Room room, Player p, bool first = false)
        {
            RoomNav r = rooms.GetOrCreateValue(room);
            string cls = KitName(p);
            Kit kit = KitOf(p);
            if (kit.Tmpls.Count == 0) { if (noTmpl.Add(cls)) Log.Warn($"CatRoute: no jump templates at {kit.File}, {cls} cats won't navigate"); return null; }
            int version = (WorldSys.AimapSync.Version(room) * 2 + (DoorShut(room) ? 1 : 0)) * 2 + (VinesSettled(room) ? 1 : 0);
            long clock = room.game.clock;
            if (!r.Graphs.TryGetValue(cls, out Slot s)) r.Graphs[cls] = s = new Slot { Seen = version };
            if (s.Seen != version) { s.Seen = version; s.DirtyAt = clock; }
            if (s.Job?.IsCompleted == true)
            {
                if (s.Job.Status == TaskStatus.RanToCompletion && s.Job.Result != null) { s.Done = s.Job.Result; s.DoneVersion = s.JobVersion; }
                else if (s.Job.IsFaulted) { s.FailedVersion = s.JobVersion; Log.Warn($"CatRoute: {cls} graph of {room.abstractRoom.name} failed: {s.Job.Exception?.Flatten().InnerException}"); }
                s.Job = null;
            }
            bool due = s.FailedVersion != version && (s.Done == null || s.DoneVersion != version && (clock - s.DirtyAt >= Quiet || clock - s.StartedAt >= Every));
            if (s.Job == null && due)
            {
                var grass = GrassOf(room); var exits = Exits(room).Select(e => e.door).ToList();
                s.JobVersion = version; s.StartedAt = clock;
                s.Job = NavThreads.Next(() =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    NavGraph g = Build(room, kit, grass);
                    long built = sw.ElapsedMilliseconds;
                    g.ToAir(default); g.Crossing(exits); g.FindEscapes(exits); g.Falls = CatFoe.Falls(g);
                    Log.Info($"CatRoute: {room.abstractRoom.name} {cls} graph v{version}: {g.Out.Count} nodes {g.InE.Length} edges, built in {built} ms, ready in {sw.ElapsedMilliseconds} ms");
                    return room.abstractRoom.realizedRoom == room ? g : null;
                }, first);
            }
            return s.Done;
        }

        internal const bool Pounce = true, FreeSwim = false;
        internal static Func<Player, bool> Tested = _ => false;

        private static void ClanDefault(ILContext il, string cfg, bool value)
        {
            var c = new ILCursor(il);
            if (!c.TryGotoNext(MoveType.After, i => i.MatchLdsfld(typeof(MMF).GetField(cfg)), i => i.MatchCallvirt(out _))) { Log.Warn($"CatRoute: no {cfg} in Player.{il.Method.Name}"); return; }
            c.Emit(OpCodes.Ldarg_0);
            c.EmitDelegate<Func<bool, Player, bool>>((set, p) => Clans.CatOf(p.abstractCreature) == null && !Tested(p) ? set : value);
        }

        private static Func<IntVector2, bool> Open(Player p, NavGraph g) { Lanes l = Lanes.Of(p.room); bool trapped = g.Trapped(Here(p)); return n => g.Stops(n, trapped) && !l.Taken(T(n), p); }

        private static HashSet<IntVector2> Spot(NavGraph g, IntVector2 at) { var s = g.Around(at, 1.5f); return s.Count > 0 ? s : g.Around(at, 3f); }

        private static HashSet<IntVector2> Stays(Player p, NavGraph g, IntVector2 at, bool self = false)
        {
            var wide = g.Around(at, 3f);
            var open = Open(p, g);
            var near = g.Around(at, 1.5f); near.RemoveWhere(n => !open(n));
            if (near.Count > 0) return near;
            wide.RemoveWhere(n => !open(n));
            if (wide.Count > 0) return wide;
            if (self) return new HashSet<IntVector2>((Trips(p).trips?.Keys ?? Enumerable.Empty<IntVector2>()).Where(n => g.Out.ContainsKey(n) && open(n)), Cmp);
            return Closest(g, at, open) is IntVector2 b ? new HashSet<IntVector2>(Cmp) { b } : new HashSet<IntVector2>(Cmp);
        }

        private enum Pick { None, Near, Far }
        private const int GiveUpFails = 3;

        private static HashSet<IntVector2> Claim(Player p, Walk w, HashSet<IntVector2> set, string key, long now, bool far)
        {
            var claims = rooms.GetOrCreateValue(p.room).Claims;
            foreach (Player k in claims.Where(kv => now - kv.Value.at > 40).Select(kv => kv.Key).ToList()) claims.Remove(k);
            if (w.Walker is NavWalker nw && nw.Unreachable && nw.Key == key && nw.Asked.Count == 1) w.Bad = (key, nw.Asked.First());
            if (w.Bad?.key != key) w.Bad = null;
            int fails = w.Walker is NavWalker nf && nf.Key == key ? nf.Fails : 0;
            if (fails < w.FailBase) w.FailBase = fails;
            if (w.GaveUp?.key != key) w.GaveUp = null;
            if (claims.TryGetValue(p, out var held) && fails - w.FailBase >= GiveUpFails)
            {
                if (w.GaveUp == null) w.GaveUp = (key, new HashSet<IntVector2>(Cmp));
                w.GaveUp.Value.n.Add(held.n); claims.Remove(p);
            }
            var trips = Trips(p).trips;
            var others = claims.Where(kv => kv.Key != p && now - kv.Value.at <= 1 && kv.Key.room == p.room).Select(kv => Pose(p.room, kv.Key, kv.Value.n)).ToList();
            float rh = p.bodyChunks[0].rad, rf = p.bodyChunks[1].rad;
            bool Open(IntVector2 n) { if (w.Bad?.n == n || w.GaveUp?.n.Contains(n) == true || w.Walker?.Yields(n) == true) return false; var (h, f) = w.Graph.Rest(n); return !others.Any(o => Overlap((h, f, rh, rf), o)); }
            float Ticks(IntVector2 n) => trips != null && trips.TryGetValue(n, out Peril.Trip t) ? t.Ticks : float.MaxValue;
            IntVector2? pick = claims.TryGetValue(p, out var mine) && set.Contains(mine.n) && Open(mine.n) ? mine.n : (IntVector2?)null;
            if (pick == null)
            {
                var cand = new HashSet<IntVector2>(set.Where(Open), Cmp);
                if (far && cand.Count > 0 && Reach(p, w.Graph, others, Safest(p, cand).Contains, CatHunt.W("stayFar")) is var r && r.Count > 0) pick = r[r.Count - 1].n;
                if (pick == null) pick = cand.OrderBy(Ticks).Select(n => (IntVector2?)n).FirstOrDefault();
            }
            if (!(pick is IntVector2 c)) { claims.Remove(p); return set; }
            if (!(claims.TryGetValue(p, out var was) && was.n == c)) w.FailBase = fails;
            claims[p] = (c, now);
            return new HashSet<IntVector2>(Cmp) { c };
        }

        private static HashSet<IntVector2> Safest(Player p, HashSet<IntVector2> set)
        {
            if (!walks.TryGetValue(p, out Walk w) || w.Risks == null) return set;
            float Of(IntVector2 n) => w.Risks.TryGetValue(n, out float r) ? r : float.MaxValue;
            float least = set.Min(Of);
            if (least < float.MaxValue) set.RemoveWhere(n => Of(n) > least + CatHunt.W("riskNeglect"));
            return set;
        }

        private static IntVector2? Closest(NavGraph g, IntVector2 at, Func<IntVector2, bool> ok)
        {
            var dist = new Dictionary<int, double>(); var open = new Heap();
            foreach (IntVector2 n in Spot(g, at)) if (g.Id.TryGetValue(n, out int i)) { dist[i] = 0; open.Push(0, i); }
            for (int k = 0; k < 4000 && open.Pop(out double d, out int u); k++)
            {
                if (d > dist[u]) continue;
                IntVector2 n = g.Pos[u];
                if (ok(n)) return n;
                if (!g.Out.TryGetValue(n, out var outs)) continue;
                foreach (Edge e in outs)
                {
                    int v = g.ETo[e.Id]; double nd = d + e.Ticks;
                    if (dist.TryGetValue(v, out double o) && o <= nd) continue;
                    dist[v] = nd; open.Push(nd, v);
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

        private const float Drift = 2f;
        private static HashSet<IntVector2> Grabs(Player p, NavGraph g, PhysicalObject o, Room room = null)
        {
            room = room ?? p.room; var cache = rooms.GetOrCreateValue(room).Grabs;
            IntVector2 at = room.GetTilePosition(o.firstChunk.pos);
            if (cache.TryGetValue((g, o), out var c) && (c.at - o.firstChunk.pos).magnitude <= Drift) return c.spots;
            foreach (var gone in cache.Keys.Where(k => k.Item1 != g || k.Item2.room != room || k.Item2.slatedForDeletetion).ToList()) cache.Remove(gone);
            var spots = new HashSet<IntVector2>(Cmp);
            bool heavy = p.AI != null && CatBrain.Edible(p.AI, o) && CatBrain.Heavy(p, o);
            if (o.room == room)
                foreach (IntVector2 n in g.Around(at, (o.bodyChunks.Max(k => (k.pos - o.firstChunk.pos).magnitude + k.rad) + 40f) / 20f + 2f))
                    if (g.Escapes(n) && (!heavy || g.Clean(n)) && Within(p, g.Rest(n).head, o, Drift, room)) spots.Add(n);
            cache[(g, o)] = (o.firstChunk.pos, spots);
            return spots;
        }

        private static HashSet<IntVector2> Grab(Player p, NavGraph g, PhysicalObject o, string key)
        {
            var spots = Grabs(p, g, o);
            if (!walks.TryGetValue(p, out Walk w)) return spots;
            if (w.Missed?.key != key) w.Missed = null;
            if (w.GoalKey == key && w.Walker?.Arrived == true && w.Walker.At is IntVector2 n && spots.Contains(n) && !Within(p, p.bodyChunks[0].pos, o, 0f))
            {
                if (w.Missed == null) w.Missed = (key, new HashSet<IntVector2>(Cmp));
                w.Missed.Value.n.Add(n);
                Log.Warn($"CatRoute: {p.abstractCreature.ID} at grab spot {Nm(n)} can't reach {o.abstractPhysicalObject.type}: head {p.bodyChunks[0].pos} vs rest {g.Rest(n).head}, {p.bodyMode}/{p.animation}, item at {o.firstChunk.pos}");
            }
            return w.Missed is var (_, bad) ? new HashSet<IntVector2>(spots.Where(x => !bad.Contains(x)), Cmp) : spots;
        }

        internal static HashSet<IntVector2> GrabSpots(Player p, PhysicalObject o) => p.room != null && Graph(p) is NavGraph g ? Grabs(p, g, o) : new HashSet<IntVector2>(Cmp);

        internal static bool Grabbable(Player p, PhysicalObject o) => p.room != null && Graph(p) is NavGraph g && Grabs(p, g, o).Count > 0;

        internal static (IntVector2 node, Peril.Trip trip)? GrabTrip(Player p, PhysicalObject o) => Chosen(p, g => Grabs(p, g, o));

        internal static Func<PhysicalObject, float> FromDoor(Player p, Room room, IntVector2 door)
        {
            if (!(Graph(room, p) is NavGraph g)) return null;
            double[] dist = Sweep(g, room, door, false);
            return o => (float)Grabs(p, g, o, room).Select(n => g.Id.TryGetValue(n, out int i) ? dist[i] : double.PositiveInfinity).DefaultIfEmpty(double.PositiveInfinity).Min() is float f && !float.IsInfinity(f) ? f : float.MaxValue;
        }

        // 先到 o 再去门比直接去门多出的路（不含走到 o 那段）；o 去不了门为 MaxValue
        internal static Func<PhysicalObject, float> Detour(Player p, IntVector2 door)
        {
            if (!(FromDoor(p, p.room, door) is Func<PhysicalObject, float> from) || !(Graph(p) is NavGraph g) || !(Here(p) is IntVector2 at) || !g.Id.TryGetValue(at, out int h)) return null;
            double here = Sweep(g, p.room, door, false)[h];
            if (double.IsInfinity(here)) return null;
            return o => from(o) is float f && f < float.MaxValue ? f - (float)here : float.MaxValue;
        }

        internal static HashSet<IntVector2> DoorPath(Player p, IntVector2 door)
        {
            if (!(Graph(p) is NavGraph g) || !walks.TryGetValue(p, out Walk w) || w.Via == null || !(DoorTrip(p, door) is var (end, _))) return null;
            var tiles = new HashSet<IntVector2>(Cmp) { T(end) };
            for (IntVector2 n = end; w.Via.TryGetValue(n, out Edge e); n = e.From)
                foreach (int c in e.Cells) tiles.Add(new IntVector2(c / g.H, c % g.H));
            return tiles;
        }

        private static double[] Sweep(NavGraph g, Room room, IntVector2 door, bool inward)
        {
            var cache = rooms.GetOrCreateValue(room).FromDoor;
            if (cache.TryGetValue((g, door, inward), out double[] dist)) return dist;
            foreach (var old in cache.Keys.Where(k => k.Item1 != g && k.Item1.Kit == g.Kit).ToList()) cache.Remove(old);
            dist = Enumerable.Repeat(double.PositiveInfinity, g.Pos.Length).ToArray(); var open = new Heap();
            foreach (IntVector2 m in g.Mouth(door)) if (g.Id.TryGetValue(m, out int i)) { dist[i] = 0; open.Push(0, i); }
            while (open.Pop(out double d, out int u))
            {
                if (d > dist[u]) continue;
                var next = inward ? (g.Out.TryGetValue(g.Pos[u], out var l) ? l : new List<Edge>()) : g.InE.Skip(g.InAt[u]).Take(g.InAt[u + 1] - g.InAt[u]);
                foreach (Edge e in next)
                {
                    int v = inward ? g.ETo[e.Id] : g.EFrom[e.Id]; double nd = d + e.Ticks + WormWeight * e.Danger + e.Pen;
                    if (nd < dist[v]) { dist[v] = nd; open.Push(nd, v); }
                }
            }
            return cache[(g, door, inward)] = dist;
        }

        private static readonly GameTable<Room, Dictionary<Cat, IntVector2>> beds = new GameTable<Room, Dictionary<Cat, IntVector2>>();
        internal static IntVector2? Bed(Cat cat, Room room)
        {
            if (!room.abstractRoom.shelter || !room.shortCutsReady || !(cat.Body?.realizedCreature is Player p) || p.room != room) return null;
            var claims = beds.GetOrCreateValue(room);
            foreach (Cat c in claims.Keys.Where(c => !CatBrain.Bedding(c, room) || !(c.Body?.realizedCreature is Player q) || q.room != room || q.dead).ToList()) claims.Remove(c);
            if (claims.TryGetValue(cat, out IntVector2 mine) && !(walks.TryGetValue(p, out Walk w) && w.Walker != null && (w.Walker.Key == "站" + Nm(mine) || w.Walker.Key == "脱") && w.Walker.Unreachable)) return mine;
            claims.Remove(cat);
            if (!(Graph(p) is NavGraph g) || !(Depth(g, room) is Dictionary<IntVector2, double> deep)) return null;
            var others = claims.Select(kv => Pose(room, (Player)kv.Key.Body.realizedCreature, kv.Value)).ToList();
            float rh = p.bodyChunks[0].rad, rf = p.bodyChunks[1].rad;
            bool Ok(IntVector2 n) { if (S(n) != G || !deep.TryGetValue(n, out double d) || d == double.PositiveInfinity) return false; var (h, f) = g.Rest(n); return !others.Any(o => Overlap((h, f, rh, rf), o)); }
            IntVector2? best = Reach(p, g, others, Ok, double.PositiveInfinity).Select(x => (IntVector2?)x.n).OrderByDescending(n => deep[n.Value]).FirstOrDefault();
            if (best is IntVector2 b) claims[cat] = b;
            return best;
        }

        private static List<(IntVector2 n, double d)> Reach(Player p, NavGraph g, List<(Vector2 h, Vector2 f, float rh, float rf)> walls, Func<IntVector2, bool> ok, double budget)
        {
            var got = new List<(IntVector2 n, double d)>();
            if (!((Near(p, Here(p)) ?? At(p)) is IntVector2 from) || !g.Id.TryGetValue(from, out int s0)) return got;
            bool[] taken = Lanes.Of(p.room).View(g, p, null).Taken;
            var wall = new HashSet<int>();
            foreach (var o in walls) foreach (Vector2 v in new[] { o.h, o.f }) { IntVector2 t = p.room.GetTilePosition(v); if ((uint)t.x < (uint)g.W && (uint)t.y < (uint)g.H) wall.Add(t.x * g.H + t.y); }
            bool Blocked(int c) => taken[c] || wall.Contains(c);
            var dist = new Dictionary<int, double> { [s0] = 0 }; var open = new Heap(); open.Push(0, s0);
            double stop = double.PositiveInfinity;
            while (open.Pop(out double d, out int u))
            {
                if (d > dist[u]) continue;
                if (d > stop) break;
                IntVector2 n = g.Pos[u];
                if (ok(n)) { got.Add((n, d)); if (got.Count == 1) stop = d + budget; }
                if (!g.Out.TryGetValue(n, out var outs)) continue;
                foreach (Edge e in outs)
                {
                    bool blocked = false;
                    for (int k = 1; k < e.Cells.Length && !blocked; k++) blocked = Blocked(e.Cells[k]);
                    if (blocked) continue;
                    int v = g.ETo[e.Id]; double nd = d + e.Ticks;
                    if (dist.TryGetValue(v, out double o2) && o2 <= nd) continue;
                    dist[v] = nd; open.Push(nd, v);
                }
            }
            return got;
        }


        private static (Vector2 h, Vector2 f, float rh, float rf) Pose(Room room, Player q, IntVector2 n)
        {
            var (h, f) = CatNav.Rest(room, KitName(q), n);
            return (h, f, q.bodyChunks[0].rad, q.bodyChunks[1].rad);
        }

        private static readonly Dictionary<AbstractRoom, (NavGraph g, Dictionary<IntVector2, double> d)> depths = new Dictionary<AbstractRoom, (NavGraph, Dictionary<IntVector2, double>)>();
        private static Dictionary<IntVector2, double> Depth(NavGraph g, Room room)
        {
            bool shut = CatNav.DoorShut(room);
            if (depths.TryGetValue(room.abstractRoom, out var c) && (c.g == g || shut)) return c.d;
            var entries = ClanRooms.Entries(room);
            if (shut || entries.Count == 0) return null;
            var sweeps = entries.Select(e => Sweep(g, room, e, true)).ToList();
            var d = g.Id.ToDictionary(kv => kv.Key, kv => sweeps.Min(x => x[kv.Value]), Cmp);
            depths[room.abstractRoom] = (g, d);
            return d;
        }

        internal static bool Ready(Room room, Player p) => Graph(room, p) != null;

        internal static NavGraph Await(Player p, int ms)
        {
            if (Graph(p) == null && rooms.TryGetValue(p.room, out RoomNav r) && r.Graphs.TryGetValue(KitName(p), out Slot s) && s.Job != null) s.Job.Wait(ms);
            return Graph(p);
        }

        internal static bool Place(Player p, Cat cat, IntVector2? from, float walked)
        {
            if (!(Graph(p) is NavGraph g)) return false;
            Room room = p.room;
            float rh = p.bodyChunks[0].rad, rf = p.bodyChunks[1].rad;
            bool Free(IntVector2 n) => g.Rest(n) is var (h, f) && !cat.Clan.Cats.Exists(c => c != cat && c.Living && !c.Mind.Pending && c.Body?.realizedCreature is Player q && q.room == room
                && Overlap((h, f, rh, rf), (q.bodyChunks[0].pos, q.bodyChunks[1].pos, q.bodyChunks[0].rad, q.bodyChunks[1].rad)));
            bool Ok(IntVector2 n) => S(n) == G && g.Out.ContainsKey(n) && g.Stops(n) && Free(n);
            if (!(Closest(g, from ?? room.GetTilePosition(p.bodyChunks[1].pos), Ok) is IntVector2 start)) return true;
            var picks = new List<IntVector2> { start };
            if (walks.TryGetValue(p, out Walk w) && w.Room == room && w.Walker != null && !double.IsInfinity(w.Walker.Left(start)))
            {
                float t = 0f; IntVector2 n = start;
                for (int k = 0; k < 1000 && w.Walker.Best(n) is Edge e; k++) { t += e.Ticks; if (t > walked) break; n = e.To; if (Ok(n)) picks.Add(n); }
            }
            Peril peril = Peril.Of(p, g, null);
            long now = room.game.clock; float stay = CatHunt.W("planEvery");
            var risk = picks.Distinct().ToDictionary(n => n, n => peril?.Hold(Peril.Head(g, n), now, stay) ?? 0f, Cmp);
            float least = risk.Values.Min();
            Put(p, g, picks.Last(n => risk[n] <= least));
            Drop(p);
            return true;
        }

        private static void Put(Player p, NavGraph g, IntVector2 n)
        {
            var (h, f) = g.Rest(n);
            p.bodyChunks[0].HardSetPosition(h); p.bodyChunks[1].HardSetPosition(f);
            foreach (BodyChunk c in p.bodyChunks) c.vel = Vector2.zero;
            p.graphicsModule?.Reset();
        }

        internal static bool Overlap((Vector2 h, Vector2 f, float rh, float rf) a, (Vector2 h, Vector2 f, float rh, float rf) b) =>
            Vector2.Distance(a.h, b.h) < a.rh + b.rh || Vector2.Distance(a.f, b.f) < a.rf + b.rf || Vector2.Distance(a.h, b.f) < a.rh + b.rf || Vector2.Distance(a.f, b.h) < a.rf + b.rh;

        internal static bool OnPath(HashSet<IntVector2> path, IntVector2 at) => path != null && path.Any(t => Math.Abs(t.x - at.x) <= 1 && Math.Abs(t.y - at.y) <= 1);

        private static HashSet<IntVector2> Ends(SlugNPCAI ai, Cat cat, NavGraph g, out string key, out bool stay, out Pick pick)
        {
            key = null; stay = false; pick = Pick.None;
            Player p = ai.cat; Room room = p.room; CatMind m = cat.Mind;
            if (m.Carry != null && m.Fetch != null) { key = GrabKey(m.Carry); return Grab(p, g, m.Carry, key); }
            switch (m.Goal)
            {
                case CatBrain.Goal.Eat when CatBrain.Held(ai)?.heavy == true:
                    if (!(Here(p) is IntVector2 at)) return null;
                    key = "原地吃"; stay = true; return new HashSet<IntVector2>(Cmp) { at };
                case CatBrain.Goal.Eat: case CatBrain.Goal.Rest: return null;
                case CatBrain.Goal.Refuge:
                    if (Peril.Grass(p) > 0f) { key = "脱"; return g.StopsFor(g.Trapped(Here(p))); }
                    if (m.Refuge is IntVector2 rf && g.Out.ContainsKey(rf)) { key = Nm(rf); pick = Pick.Near; return new HashSet<IntVector2>(Cmp) { rf }; }
                    return null;
                case CatBrain.Goal.Door:
                case CatBrain.Goal.Join:
                    if (!(m.Door is IntVector2 door)) break;
                    if (!m.DoorOpen) { key = "站门" + DoorKey(door); stay = true; pick = Pick.Far; return Waits(p, g, room, door, cat.Clan.Life.Van?.Body?.realizedCreature is Player van && van != p && van.room == room ? DoorPath(van, door) : null); }
                    key = DoorKey(door); return g.Mouth(door);
                case CatBrain.Goal.Job:
                    if (m.Aim == null) break;
                    var aims = new HashSet<IntVector2>((m.Aims ?? new HashSet<IntVector2> { m.Aim.Value }).Where(g.Out.ContainsKey), Cmp);
                    if (aims.Count > 0) { key = "投" + CatHunt.Target(cat, room)?.abstractCreature.ID; pick = Pick.Near; return aims; }
                    break;
            }
            if (ai.grabTarget is PhysicalObject o) { key = GrabKey(o); return Grab(p, g, o, key); }
            stay = true; pick = Pick.Far;
            if (CatBrain.Bedding(cat, room) && Bed(cat, room) is IntVector2 bed) { key = "站" + Nm(bed); pick = Pick.Near; return new HashSet<IntVector2>(Cmp) { bed }; }
            return Own(ai, cat, g, out key);
        }

        private static HashSet<IntVector2> Own(SlugNPCAI ai, Cat cat, NavGraph g, out string key)
        {
            key = null;
            Player p = ai.cat; Room room = p.room;
            if (ai.behaviorType == SlugNPCAI.BehaviorType.Fleeing) return null;
            Player you = ClanFavor.Friend(cat.Clan, room.abstractRoom);
            WorldCoordinate d = ai.pathFinder.GetDestination;
            if (d.room != room.abstractRoom.index || !d.TileDefined) return null;
            key = (cat.Mind.Steered ? "站" : "") + $"{d.x},{d.y}";
            if (you == null) return Stays(p, g, d.Tile);
            IntVector2 y = room.GetTilePosition(you.mainBodyChunk.pos); float lean = ClanLife.L("friendLean");
            return Stays(p, g, new IntVector2(d.x + Mathf.RoundToInt((y.x - d.x) * lean), d.y + Mathf.RoundToInt((y.y - d.y) * lean)));
        }

        private const float WaitNear = 3f, WaitFar = 6f;
        private static HashSet<IntVector2> Waits(Player p, NavGraph g, Room room, IntVector2 door, HashSet<IntVector2> van)
        {
            var mouth = g.Mouth(door);
            var open = Open(p, g);
            bool Ok(IntVector2 n) { var t = T(n); float d = Mathf.Max(Mathf.Abs(t.x - door.x), Mathf.Abs(t.y - door.y)); return d >= WaitNear && open(n) && !mouth.Contains(n) && !OnPath(van, t); }
            foreach (float far in new[] { WaitFar, 2f * WaitFar })
            {
                var ring = g.Around(door, far); ring.RemoveWhere(n => !Ok(n));
                if (ring.Count > 0) return ring;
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

        private static void Drop(Walk w) => w.Walker = null;

        private const int Tries = 3;
    }
}
