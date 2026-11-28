using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.City
{
    // 工人：白天背料一格格盖房，料用完去最近料场取。
    internal static class Workers
    {
        private sealed class Worker
        {
            internal AbstractCreature Who;
            internal string Home;
            internal int Carry, Full, Timer, Source = -1, Retry, Walk;
            internal float Closest = float.MaxValue, Nearest = float.MaxValue;
            internal IntVector2? Stand;
            // 够不着时退而求其次挑的站位，这一格放完前不重挑
            internal Vector2 For;
            internal Duty.Spot? Spot;
            internal PhysicalObject Load;
            // 寻路器说走得到、实际走不到的站位，取料回来再试
            internal readonly HashSet<IntVector2> Bad = new HashSet<IntVector2>();
        }

        private const float Reach = 60f, Chest = 18f;
        private const int Search = 6, RetryTicks = 40, GiveUpTicks = 400, FetchTicks = 80, SalvageTicks = 240, MaxBundle = 40, GuessTiles = 30;

        private static readonly GameTable<AbstractCreature, Worker> Of = new GameTable<AbstractCreature, Worker>();
        private static readonly GameTable<World, Dictionary<string, List<Worker>>> Homes = new GameTable<World, Dictionary<string, List<Worker>>>();

        internal static void Enable()
        {
            On.ScavengerAI.Update += (orig, self) =>
            {
                orig(self);
                if (Of.TryGetValue(self.creature, out Worker w)) Tick(self.scavenger, w);
            };
            On.ScavengerAbstractAI.AbstractBehavior += (orig, self, time) =>
            {
                if (self.parent.realizedCreature == null && Of.TryGetValue(self.parent, out Worker w)) Offscreen(self, w, time);
                orig(self, time);
            };
            // 拦在决定去捡的那一步、不改物品的分：手里低于 1 分的东西会被扔掉
            On.ScavengerAI.CheckForScavangeItems += (orig, self, conservative) =>
            {
                if (!Is(self.creature) || self.giftForMe != null) orig(self, conservative);
            };
            On.Scavenger.LookForItemsToPickUp += (orig, self) =>
            {
                if (!Is(self.abstractCreature) || self.AI.giftForMe != null) orig(self);
            };
        }

        internal static bool Is(AbstractCreature ac) => Of.TryGetValue(ac, out _);

        internal static Scavenger Watch(Room room)
        {
            foreach (Worker w in Crew(room.world, room.abstractRoom.name))
                if (w.Who.realizedCreature is Scavenger s && s.room == room) return s;
            return null;
        }

        internal static bool Working(Room room) => Crew(room.world, room.abstractRoom.name).Count > 0;

        private static List<Worker> Crew(World world, string home)
        {
            Dictionary<string, List<Worker>> homes = Homes.GetValue(world, _ => new Dictionary<string, List<Worker>>());
            if (!homes.TryGetValue(home, out List<Worker> crew)) homes[home] = crew = new List<Worker>();
            crew.RemoveAll(w => w.Who.slatedForDeletion || w.Who.state.dead || !Of.TryGetValue(w.Who, out _));
            return crew;
        }

        private static bool OnDuty(World world, string home) =>
            !Settlement.Night(world) && !Settlement.Hiding(world.game) && !Settlement.Fallen(world.game)
            && (Settlement.Building(world.game, home) || world.GetAbstractRoom(home)?.realizedRoom is Room r && CityDecor.Pending(r) > 0);

        private static int TilesLeft(World world, string home)
        {
            int size = world.GetAbstractRoom(home)?.realizedRoom is Room r ? CityDecor.SiteSize(r) : 0;
            return Mathf.CeilToInt(Settlement.Budget(world, home) * (size > 0 ? size : GuessTiles));
        }

        internal static void Populate(World world)
        {
            RainWorldGame game = world.game;
            int born = 0;
            foreach (KeyValuePair<string, Dictionary<string, object>> file in ContentDb.ReadAll("city"))
            {
                if (!(world.GetAbstractRoom(file.Key) is AbstractRoom ar) || !OnDuty(world, ar.name) || !(Settlement.Of(game, ar.name) is Settlement.Progress p) || p.Built >= p.Order.Count) continue;
                List<object> buildings = ContentDb.List(CityDecor.LayoutOf(game, ar.name, file.Value), "buildings");
                if (!(p.Order[p.Built] < buildings.Count && buildings[p.Order[p.Built]] is Dictionary<string, object> e)) continue;
                BuildingItem b = BuildingItem.Read(e);
                List<Worker> crew = Crew(world, ar.name);
                if (crew.Count == 0 && Monsters.Create("Scavenger", world, new WorldCoordinate(ar.index, (int)(b.Foot.x / 20f), b.Y, -1), game.GetNewID()) is AbstractCreature ac)
                {
                    ac.saveCreature = false;
                    var w = new Worker { Who = ac, Home = ar.name };
                    w.Full = w.Carry = Bundle(world, w);
                    Of.Add(ac, w);
                    crew.Add(w);
                    Duty.Assign(ac, () => w.Spot);
                    ar.AddEntity(ac);
                    if (ar.realizedRoom != null) ac.RealizeInRoom();
                    born++;
                }
            }
        }

        private static void Retire(Worker w)
        {
            Of.Remove(w.Who);
            Duty.Release(w.Who);
        }

        private static int Source(World world, AbstractRoom from, Scavenger s = null)
        {
            if (s?.room?.abstractRoom == from)
            {
                int best = -1;
                float near = float.MaxValue;
                foreach (int c in from.connections)
                {
                    if (c < 0 || !(world.GetAbstractRoom(c) is AbstractRoom n) || !Settlement.HasYard(world.game, n.name)) continue;
                    float d = Vector2.Distance(s.mainBodyChunk.pos, s.room.MiddleOfTile(s.room.LocalCoordinateOfNode(from.ExitIndex(c))));
                    if (d < near) { near = d; best = c; }
                }
                if (best >= 0) return best;
            }
            var seen = new HashSet<int> { from.index };
            var queue = new Queue<AbstractRoom>();
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                AbstractRoom r = queue.Dequeue();
                if (Settlement.HasYard(world.game, r.name)) return r.index;
                foreach (int c in r.connections)
                    if (c >= 0 && seen.Add(c) && world.GetAbstractRoom(c) is AbstractRoom n) queue.Enqueue(n);
            }
            return -1;
        }

        // 只往路上的下一间走：给不相邻房间的管道口会让它乱找，钻进巢穴从别处出来
        private static WorldCoordinate Toward(World world, int from, int to)
        {
            var back = new Dictionary<int, int> { [to] = to };
            var queue = new Queue<int>();
            queue.Enqueue(to);
            while (queue.Count > 0 && !back.ContainsKey(from))
            {
                AbstractRoom r = world.GetAbstractRoom(queue.Dequeue());
                foreach (int c in r.connections)
                    if (c >= 0 && !back.ContainsKey(c)) { back[c] = r.index; queue.Enqueue(c); }
            }
            int next = back.TryGetValue(from, out int n) ? n : to;
            return new WorldCoordinate(next, -1, -1, world.GetAbstractRoom(next).ExitIndex(from));
        }

        private static IntVector2? Stand(Room room, Scavenger s, Worker w, Vector2 first, int ahead)
        {
            var run = new List<Vector2> { first };
            while (run.Count < ahead && CityDecor.NextSpot(room, run.Count) is Vector2 v) run.Add(v);
            IntVector2 t = room.GetTilePosition(first);
            IntVector2? best = null;
            (bool, int, int, float) cost = (true, int.MaxValue, 0, float.MaxValue);
            for (int dx = -Search; dx <= Search; dx++)
                for (int dy = -Search; dy <= Search; dy++)
                {
                    var at = new IntVector2(t.x + dx, t.y + dy);
                    if (w.Bad.Contains(at) || !s.AI.pathFinder.CoordinateViable(room.GetWorldCoordinate(at))) continue;
                    AItile ai = room.aimap.getAItile(at.x, at.y);
                    int bad = (ai.acc == AItile.Accessibility.Floor ? 0 : 10000) + (ai.narrowSpace ? 3000 : 0) + (NearPipe(room, at) ? 3000 : 0), n = 0;
                    while (n < run.Count && InReach(room, at, run[n])) n++;
                    var c = (n == 0, bad, -n, n > 0 ? Vector2.Distance(s.mainBodyChunk.pos, room.MiddleOfTile(at)) : dx * dx + dy * dy);
                    if (c.CompareTo(cost) < 0) { cost = c; best = at; }
                }
            return best;
        }

        // 手臂长 50 从胸口（主体块）量起，加 10 余量
        private static bool InReach(Room room, IntVector2 stand, Vector2 cell) => Custom.DistLess(room.MiddleOfTile(stand) + new Vector2(0f, Chest), cell, Reach);

        private static bool NearPipe(Room room, IntVector2 at)
        {
            for (int dx = -2; dx <= 2; dx++)
                if (room.GetTile(at.x + dx, at.y).Terrain == Room.Tile.TerrainType.ShortcutEntrance) return true;
            return false;
        }

        private static Duty.Spot Yard(Room room, Scavenger s, BuildingItem yard)
        {
            IntVector2 mid = room.GetTilePosition(yard.Foot + new Vector2(0f, 10f)), at = mid;
            for (int dx = 0; dx < yard.W; dx++)
            {
                int x = mid.x + (dx % 2 == 0 ? dx / 2 : -(dx + 1) / 2);
                if (x < yard.X || x >= yard.X + yard.W || !s.AI.pathFinder.CoordinateViable(room.GetWorldCoordinate(new IntVector2(x, yard.Y)))) continue;
                at = new IntVector2(x, yard.Y);
                break;
            }
            return new Duty.Spot { At = room.GetWorldCoordinate(at), Rad = yard.W * 10f };
        }

        private static void Tick(Scavenger s, Worker w)
        {
            Room room = s.room;
            if (room == null || s.dead) return;
            RainWorldGame game = room.game;
            if (!OnDuty(room.world, w.Home)) { Retire(w); return; }
            ((ScavengerAbstractAI)s.abstractCreature.abstractAI).dontMigrate = 1000;
            WorkerView.Carry(s, () => w.Full > 0 ? w.Carry / (float)w.Full : 0f);
            if (w.Carry > 0 && w.Load == null && !s.inShortcut) s.PickUpAndPlaceInInventory(w.Load = Residents.Scrap(room, w, s.mainBodyChunk.pos), true);
            int at = room.abstractRoom.index, home = room.world.GetAbstractRoom(w.Home).index;
            if (w.Carry == 0)
            {
                if (w.Source < 0 && (w.Source = Source(room.world, room.world.GetAbstractRoom(w.Home), s)) < 0)
                {
                    Log.Error($"city: no yard reachable from {w.Home}");
                    if (AutoTest.Runner.Game != null) AutoTest.Runner.Fail($"city: no yard reachable from {w.Home}");
                    Retire(w);
                    return;
                }
                if (at != w.Source) { w.Spot = new Duty.Spot { At = Toward(room.world, at, w.Source) }; return; }
                BuildingItem yard = CityDecor.For(room).Buildings.Find(b => b.Kind == "yard");
                if (yard == null) { w.Spot = null; return; }
                w.Spot = Yard(room, s, yard);
                // 闲逛时站定就会翻找：在堆料范围里翻满时长算取到
                if (s.Rummaging && Custom.DistLess(s.mainBodyChunk.pos, yard.Foot, w.Spot.Value.Rad + 20f)
                    && ++w.Timer >= (Settlement.Built(game, room.abstractRoom.name, "yard") ? FetchTicks : SalvageTicks)) Fetched(game, w);
                return;
            }
            if (at != home) { w.Spot = new Duty.Spot { At = Toward(room.world, at, home) }; return; }
            Vector2 next = CityDecor.NextSpot(room) ?? CityDecor.NextFoot(room) ?? room.MiddleOfTile(room.TileWidth / 2, room.TileHeight / 2);
            if (w.Stand is IntVector2 st && next != w.For && !InReach(room, st, next)) w.Stand = null;
            if (w.Stand == null && --w.Retry <= 0)
            {
                w.Stand = Stand(room, s, w, next, w.Carry);
                w.For = next;
                w.Walk = 0;
                w.Closest = w.Nearest = float.MaxValue;
                if (w.Stand == null)
                {
                    w.Retry = RetryTicks;
                    w.Bad.Clear();
                }
            }
            w.Spot = w.Stand is IntVector2 stand
                ? new Duty.Spot { At = room.GetWorldCoordinate(stand), Stay = true }
                : new Duty.Spot { At = room.GetWorldCoordinate(next), Rad = Reach };
            if (w.Stand == null) return;
            // 贴着柱子等处可能一直挪不进那一格
            if (!Custom.DistLess(s.mainBodyChunk.pos, room.MiddleOfTile(w.Stand.Value), 40f))
            {
                PathFinder pf = s.AI.pathFinder;
                WorldCoordinate here = s.abstractCreature.pos;
                if (s.AI.behavior != ScavengerAI.Behavior.GuardOutpost || pf.GetDestination != room.GetWorldCoordinate(w.Stand.Value)) return;
                float dist = Vector2.Distance(s.mainBodyChunk.pos, room.MiddleOfTile(w.Stand.Value));
                bool costed = pf.CoordinateAtCurrentPathingGeneration(here);
                float left = costed ? pf.PathingCellAtWorldCoordinate(here).costToGoal.resistance : float.MaxValue;
                if (costed && left < w.Closest - 1f || !costed && dist < w.Nearest - 20f) w.Walk = 0;
                if (costed) w.Closest = Mathf.Min(w.Closest, left);
                w.Nearest = Mathf.Min(w.Nearest, dist);
                if (++w.Walk < GiveUpTicks) return;
                w.Bad.Add(w.Stand.Value);
                w.Stand = null;
                return;
            }
            s.lookPoint = next;
            if (!CityDecor.NextIsRepair(room) && Settlement.Budget(room.world, w.Home) <= 0f || !WorkerView.Swing(s, next)) return;
            CityDecor.Step(room);
            if (--w.Carry > 0) return;
            w.Stand = null;
            w.Timer = 0;
        }

        private static int Bundle(World world, Worker w) => Mathf.Clamp(TilesLeft(world, w.Home), 1, MaxBundle);

        private static void Fetched(RainWorldGame game, Worker w)
        {
            string source = game.world.GetAbstractRoom(w.Source).name;
            if (Settlement.Built(game, source, "yard")) Settlement.UseStock(game, source);
            w.Full = w.Carry = Bundle(game.world, w);
            w.Timer = 0;
            w.Source = -1;
            w.Bad.Clear();
            if (w.Load != null && !w.Load.grabbedBy.Exists(g => g.grabber.abstractCreature == w.Who)) w.Load = null;
        }

        private static void Offscreen(ScavengerAbstractAI ai, Worker w, int time)
        {
            World world = ai.parent.world;
            if (!OnDuty(world, w.Home)) { Retire(w); return; }
            if (w.Carry == 0 && w.Source < 0 && (w.Source = Source(world, world.GetAbstractRoom(w.Home))) < 0) { Retire(w); return; }
            int home = world.GetAbstractRoom(w.Home).index, to = w.Carry == 0 ? w.Source : home;
            if (to != home && ai.parent.pos.room == to && (w.Timer += time) >= SalvageTicks) Fetched(world.game, w);
            // 不带格也不带节点的坐标会被补成本房随机节点，一路乱逛到隔壁房
            WorldCoordinate dest = ai.parent.pos.room == to ? ai.parent.pos : new WorldCoordinate(to, -1, -1, -1);
            ai.longTermMigration = dest;
            ai.dontMigrate = 1000;
            if (ai.destination.room != to) ai.SetDestination(dest);
        }
    }
}
