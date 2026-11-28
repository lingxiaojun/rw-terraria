using System;
using System.Collections.Generic;
using System.Linq;
using MoreSlugcats;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Tribes
{
    // 部族存续：按名册重建在场的猫，屏外跟着酋长走，冬眠或离开区域时写回名册。
    internal static class Clans
    {
        internal static bool Tracing;

        internal enum Wrong { Struck, Kidnapped }

        internal const int Spawner = -7;
        internal const int SeedSalt = 7919;
        private static readonly string PendingTag = $"<cA>ID.{Spawner}.", SpearTag = $"ID.{Spawner}.";
        private static readonly GameTable<AbstractCreature, Cat> Members = new GameTable<AbstractCreature, Cat>();
        private static string _cause;
        internal static string HurtBy;

        internal static void Enable()
        {
            On.World.SpawnPupNPCs += (orig, self) =>
            {
                int pups = orig(self);
                if (Eligible(self)) Arrive(self);
                return pups;
            };
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                if (survived && Eligible(game.world)) { ClanFavor.Settle(game); ClanCycle.Hibernate(game); }
                orig(self, game, survived, malnourished);
            };
            On.RegionState.AdaptRegionStateToWorld += (orig, self, playerShelter, activeGate) =>
            {
                orig(self, playerShelter, activeGate);
                self.saveState.pendingFriendCreatures.RemoveAll(s => s.Contains(PendingTag));
                self.savedObjects.RemoveAll(s => s.StartsWith(SpearTag));
                self.saveState.pendingObjects.RemoveAll(s => s.StartsWith(SpearTag));
            };
            // 进房闸门：本房的族猫摆好前玩家进不来（管道、传送、开局都只认它）
            new MonoMod.RuntimeDetour.Hook(typeof(Room).GetProperty(nameof(Room.ReadyForPlayer)).GetGetMethod(), new Func<Func<Room, bool>, Room, bool>((orig, self) =>
                orig(self) && !self.abstractRoom.creatures.Exists(a => a.realizedCreature?.room == self && CatOf(a) is Cat c && c.Mind.Pending)));
            // 族猫等自己在这间房的图就绪才出管道
            On.ShortcutHandler.VesselAllowedInRoom += (orig, self, vessel) =>
                orig(self, vessel) && !(vessel.creature is Player p && p.AI != null && CatOf(p.abstractCreature) != null && vessel.room.realizedRoom is Room r && !CatRoute.Ready(r, p));
            On.MoreSlugcats.SlugNPCAbstractAI.AbstractBehavior += (orig, self, time) =>
            {
                if (!Members.TryGetValue(self.parent, out _)) orig(self, time);
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (!self.GamePaused && self.world != null && self.IsStorySession && Eligible(self.world)) { Update(self); ClanFavor.Update(self); }
            };
            On.WormGrass.WormGrassPatch.InteractWithCreature += (orig, self, cp) => Because("虫草埋", () =>
            {
                orig(self, cp);
                if (cp.creature.slatedForDeletetion && CatOf(cp.creature.abstractCreature) != null) cp.creature.abstractCreature.state.Die();
            });
            On.AbstractCreature.IsEnteringDen += (orig, self, den) => Because($"被 {self.creatureTemplate.type} 叼进巢", () => orig(self, den));
            On.CreatureState.Die += (orig, self) =>
            {
                if (self.alive && self.creature != null && CatOf(self.creature) is Cat cat) Log.Info($"clan {cat.Clan.Id}: cat {cat.Seed} died, {DeathCause(self.creature)}");
                orig(self);
            };
            ClanFavor.Enable();
            ClanGate.Enable();
        }

        private static void Because(string cause, Action act)
        {
            string prev = _cause;
            _cause = cause;
            try { act(); }
            finally { _cause = prev; }
        }

        private static string DeathCause(AbstractCreature body)
        {
            if (_cause != null) return _cause;
            if (body.realizedCreature is Creature c && Combat.CreatureHealth.TryGet(c, out Combat.CreatureHealth h) && h.Life <= 0)
                return "伤害归零，来源 " + (HurtBy ?? (h.LastAttacker == null ? "未知" : PlayerSys.TerraPlayers.IsTerra(h.LastAttacker.realizedCreature) ? "玩家" : h.LastAttacker.creatureTemplate.type.value));
            foreach (System.Diagnostics.StackFrame f in new System.Diagnostics.StackTrace(2).GetFrames() ?? new System.Diagnostics.StackFrame[0])
            {
                System.Reflection.MethodBase m = f.GetMethod();
                if (m?.DeclaringType?.Assembly != typeof(RainWorld).Assembly || m.Name.Contains("Die")) continue;
                return $"原版 {m.DeclaringType.Name}.{m.Name}";
            }
            return "原版 未知";
        }

        internal static bool Eligible(World world)
        {
            RainWorldGame game = world.game;
            return ModManager.MSC && game.session is StoryGameSession story && story.Players.Count > 0 && world.region != null && !world.singleRoomWorld
                && !game.rainWorld.safariMode && !game.wasAnArtificerDream && !Online.OnlineModule.InLobby;
        }

        internal static List<Clan> Present(RainWorldGame game) => Roster.Of(game).Clans.FindAll(c => c.Present(game.world));

        internal static Cat CatOf(AbstractCreature c) => Members.TryGetValue(c, out Cat cat) ? cat : null;

        internal static bool Wild(Creature c) => CatOf(c.abstractCreature) is Cat cat && !ClanGate.With(cat.Clan, c.abstractCreature.world.game);

        internal static void Wronged(Cat cat, Player by, Wrong what)
        {
            if (what == Wrong.Kidnapped) ClanFavor.Kidnapped(cat, by);
            else ClanFavor.Wronged(cat, by);
        }

        internal static void Kidnap(Cat pup, Player by)
        {
            Wronged(pup, by, Wrong.Kidnapped);
            pup.Clan.Cats.Remove(pup);
            Members.Remove(pup.Body);
            pup.Body.ID = new EntityID(-1, pup.Seed);
        }

        internal static EntityID IdOf(Cat cat) => new EntityID(Spawner, cat.Seed);

        internal static void Arrive(World world)
        {
            RainWorldGame game = world.game;
            Roster roster = Roster.Of(game);
            ClanRooms.Preload(world);
            foreach (Cat cat in roster.Clans.SelectMany(c => c.Cats))
                if (cat.Body != null && cat.Body.world.game != game) cat.Body = null;
            foreach (Clan clan in roster.Clans.ToArray())
                if (clan.Cats.Exists(c => c.Body != null && (c.Body.world != world || clan.Region != world.name))) Leave(roster, clan, world);
            Adopt(world, roster);

            UnityEngine.Random.State state = UnityEngine.Random.state;
            try
            {
                game.GetStorySession.SetRandomSeedToCycleSeed(world.region.regionNumber + SeedSalt);
                var taken = new List<AbstractRoom>();
                foreach (Clan clan in Choose(world, roster))
                {
                    if (clan.Cats.Exists(c => c.Living && c.Body == null)) Place(world, clan, taken);
                    else if (clan.Present(world)) taken.Add(clan.Life.Anchor);
                }
            }
            finally { UnityEngine.Random.state = state; }
            roster.Save(game);
        }

        private static void Leave(Roster roster, Clan clan, World world)
        {
            bool follows = ClanGate.With(clan, world.game);
            string room = clan.Life.Anchor?.name;
            foreach (Cat cat in clan.Cats)
            {
                if (cat.Body == null) continue;
                Keep(cat);
                if (cat.Body.world != world || !cat.Alive) cat.Body = null;
                else if (!follows) { Dismiss(cat.Body); cat.Body = null; }
            }
            if (follows) clan.Region = world.name;
            Report(roster, clan, room);
        }

        internal static void Keep(Cat cat)
        {
            cat.Food = cat.Stomach;
            cat.Alive = cat.Living;
            cat.Room = cat.Body?.Room?.name;
            if (cat.Body?.state is PlayerNPCState s) cat.Malnourished = s.Malnourished;
        }

        private static void Dismiss(AbstractCreature body)
        {
            body.realizedCreature?.Destroy();
            body.Room.RemoveEntity(body);
            body.Destroy();
        }

        internal static void Report(Roster roster, Clan clan, string room)
        {
            if (room != null) clan.Room = room;
            if (clan.Succeed() == null) roster.Remove(clan, Stages.Cycle());
        }

        internal static void ChiefChanged(Clan clan, Cat next, Cat old)
        {
            clan.Life.NewChief();
            if (old?.Body != null)
                foreach (Cat c in clan.Cats)
                    if (c.Body?.state.socialMemory?.GetRelationship(old.Body.ID) is SocialMemory.Relationship rel) rel.like = Math.Min(rel.like, 0.5f);
        }

        private static void Adopt(World world, Roster roster)
        {
            foreach (AbstractRoom room in world.abstractRooms)
                foreach (AbstractWorldEntity e in room.entities.Concat(room.entitiesInDens))
                {
                    if (!(e is AbstractCreature ac) || ac.ID.spawner != Spawner) continue;
                    Cat cat = roster.Clans.SelectMany(c => c.Cats).FirstOrDefault(c => c.Seed == ac.ID.number);
                    if (cat != null && cat.Alive && cat.Body == null) Bind(cat, ac);
                }
        }

        private static void Bind(Cat cat, AbstractCreature body)
        {
            cat.Body = body;
            cat.Mind = new CatMind();
            Members.Remove(body);
            Members.Add(body, cat);
        }

        private static List<Clan> Choose(World world, Roster roster)
        {
            List<Clan> here = roster.Clans.FindAll(c => c.Region == world.name);
            for (int i = here.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (here[i], here[j]) = (here[j], here[i]);
            }
            int count = UnityEngine.Random.value < ContentDb.Float(Roster.Cfg, "twoClanChance", 0.12f) ? 2 : 1;
            int now = Stages.Cycle(world.game);
            return here.OrderByDescending(c => ClanGate.With(c, world.game)).ThenByDescending(c => c.LastSeen >= now).Take(count).ToList();
        }

        private static void Place(World world, Clan clan, List<AbstractRoom> taken)
        {
            RainWorldGame game = world.game;
            int now = Stages.Cycle(game), away = clan.LastSeen < 0 ? int.MaxValue : now - clan.LastSeen;
            AbstractRoom player = game.GetStorySession.Players[0].Room;
            // 没隔周期就回各自原来的房间（含玩家所在的避难所；开发者指定出场点时 away 为负），否则按远近另找
            var own = clan.Cats.Where(c => c.Alive && c.Body == null).ToDictionary(c => c, c => away <= 0 && world.GetAbstractRoom(c.Room) is AbstractRoom r && !r.offScreenDen ? r : null);
            AbstractRoom room = own.Values.Where(r => r != null).GroupBy(r => r).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
                ?? (away > ContentDb.Int(Roster.Cfg, "staleCycles", 6) || world.GetAbstractRoom(clan.Room) == null
                ? ClanRooms.Far(player, taken)
                : ClanRooms.Near(world.GetAbstractRoom(clan.Room), player, taken) ?? ClanRooms.Far(player, taken));
            if (room == null) return;
            taken.Add(room);
            if (clan.LastSeen >= 0 && away > 0) ClanCycle.Settle(clan, Math.Min(away, ContentDb.Int(Roster.Cfg, "catchUpCap", 8)), now);
            clan.LastSeen = now;
            foreach (var kv in own) Spawn(world, kv.Value ?? room, kv.Key);
            clan.Room = room.name;
        }

        // 开发者：指定一族下次进区域时整族在这间避难所出场（在场的先撤下），并优先出场
        internal static string Pin(RainWorldGame game, string shelter)
        {
            Roster roster = Roster.Of(game);
            string region = ContentDb.Str(Roster.Cfg, "region");
            Clan clan = roster.Clans.FirstOrDefault(c => c.Region == region && c.Present(game.world)) ?? roster.Clans.FirstOrDefault(c => c.Id == roster.Following) ?? roster.Clans.FirstOrDefault(c => c.Region == region);
            if (clan == null) return "no clan";
            foreach (Cat cat in clan.Cats.Where(c => c.Body != null))
            {
                Keep(cat);
                if (cat.Body.world == game.world) Dismiss(cat.Body);
                cat.Body = null;
            }
            int now = Stages.Cycle(game), away = now - clan.LastSeen;
            if (clan.LastSeen >= 0 && away > 0) ClanCycle.Settle(clan, Math.Min(away, ContentDb.Int(Roster.Cfg, "catchUpCap", 8)), now);
            if (clan.Succeed() == null) { roster.Remove(clan, now); roster.Save(game); return "clan died out"; }
            foreach (Cat cat in clan.Cats) cat.Room = shelter;
            clan.Room = shelter;
            clan.LastSeen = now + 1;
            roster.Save(game);
            return $"clan {clan.Id} ({clan.Cats.Count(c => c.Alive)} cats) -> {shelter}";
        }

        internal static void Spawn(World world, AbstractRoom room, Cat cat, RWCustom.IntVector2? tile = null)
        {
            int[] exits = Enumerable.Range(0, room.connections.Length).Where(i => room.connections[i] >= 0).ToArray();
            int node = exits.Length > 0 ? exits[UnityEngine.Random.Range(0, exits.Length)] : 0;
            WorldCoordinate at = tile is RWCustom.IntVector2 t ? new WorldCoordinate(room.index, t.x, t.y, -1) : new WorldCoordinate(room.index, -1, -1, node);
            AbstractCreature body = Slugcats.Create(world, at, IdOf(cat), new SlugcatStats.Name(cat.Class), cat.Adult);
            if (body == null) return;
            Bind(cat, body);
            ((PlayerState)body.state).foodInStomach = cat.Food;
            if (body.state is PlayerNPCState s) s.Malnourished = cat.Malnourished;
            room.AddEntity(body);
            CatMind m = cat.Mind;
            m.Since = world.game.clock - world.rainCycle.timer;
            m.Due = m.Since + (long)cat.Clan.Life.Cross(room);
            if (room.realizedRoom?.readyForAI == true) body.RealizeInRoom();
        }

        private static void Update(RainWorldGame game)
        {
            foreach (Clan clan in Present(game)) Tick(clan);
        }

        internal static void Tick(Clan clan)
        {
            if (clan.Succeed() == null) return;
            clan.Life.Tick(clan);
            foreach (Cat cat in clan.Cats)
            {
                if (!cat.Living || cat.Body == null) continue;
                if (cat.Mind.Pending && cat.Body.realizedCreature is Player p && p.room != null) CatBrain.Settle(p, cat);
                else WalkUnseen(clan, cat);
            }
        }

        // 离屏的猫：按估算时长跨房，到床就睡，按时长吃
        private static void WalkUnseen(Clan clan, Cat cat)
        {
            AbstractCreature body = cat.Body;
            if (body.realizedCreature != null || body.stuckObjects.Exists(s => s.B == body && (s is AbstractPhysicalObject.CreatureGripStick || s is Player.AbstractOnBackStick))) return;
            CatMind m = cat.Mind;
            AbstractRoom here = body.Room, next = here.offScreenDen ? clan.Life.Anchor : clan.Life.NextFor(cat);
            long now = body.world.game.clock;
            Feed(cat, body.world);
            if (next == null || next.offScreenDen || !here.offScreenDen && !clan.Life.Released(cat, here) || now < m.Due) return;
            body.Move(new WorldCoordinate(next.index, -1, -1, Math.Max(0, next.ExitIndex(here.index))));
            m.Since = now;
            m.Due = clan.Life.NextFor(cat) == null ? now : now + (long)clan.Life.Cross(next);
        }

        // 离屏半个周期就吃够冬眠的量
        private static void Feed(Cat cat, World world)
        {
            if (!(cat.Body.state is PlayerState s) || s.foodInStomach >= cat.Full) return;
            cat.Mind.Meal += 2f * cat.Need / Math.Max(1, world.rainCycle.cycleLength);
            if (cat.Mind.Meal < 1f) return;
            cat.Mind.Meal -= 1f;
            s.foodInStomach++;
        }

        internal static float HopTicks(AbstractRoom room, int from, int to)
        {
            CreatureTemplate t = CatFoe.Cat;
            bool Has(int n) => n >= 0 && n < room.nodes.Length;
            var ends = Enumerable.Range(0, room.nodes.Length);
            var lengths = (Has(from) ? new[] { from } : ends).SelectMany(a => (Has(to) ? new[] { to } : ends).Where(b => b != a).Select(b => room.ConnectionLength(a, b, t))).Where(l => l >= 0).ToList();
            return lengths.Count == 0 ? 0f : (float)lengths.Average() * (UnityEngine.Mathf.Floor(1f / t.offScreenSpeed) + 1f);
        }

        internal static void Move(AbstractCreature body, AbstractRoom to, WorldCoordinate at)
        {
            Developer.DeveloperSpawns.LeaveShortcuts(body);
            (body.realizedCreature as Player)?.slugOnBack?.DropSlug();
            body.realizedCreature?.Destroy();
            body.realizedCreature = null;
            body.abstractAI.RealAI = null;
            body.Room.RemoveEntity(body);
            body.pos = at;
            to.AddEntity(body);
            if (to.realizedRoom?.readyForAI == true) body.RealizeInRoom();
        }
    }
}
