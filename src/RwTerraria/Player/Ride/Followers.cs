using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 哨子召来的朋友：跟着玩家站位、帮玩家打敌人，玩家进了它们去不了的地方就在门边等。
    internal static class Followers
    {
        private const int Max = 4, Hops = 2, GiveUp = 40 * 60, Retarget = 40, PaceLeg = 80, Memory = 200, PerFoe = 2, Pace = 4, Back = 10, CallTicks = 600;
        private const float Near = 30f, Start = 60f, Guard = 300f, GiftFloor = 0.2f;

        private sealed class Follow
        {
            internal AbstractCreature Ac;
            internal int Apart;
            internal Creature Foe;
            internal int Seat;
        }

        private sealed class Spot
        {
            internal WorldCoordinate? Slot;
            internal bool Moving;
        }

        private sealed class Post
        {
            internal WorldCoordinate At;
        }

        private sealed class Goal
        {
            internal WorldCoordinate Dest;
            internal int Tick;
        }

        // 右键叫来的生物 → 叫的时刻；这个玩家吹任何哨子都清掉
        private static readonly GameTable<Player, Dictionary<Creature, int>> Calls = new GameTable<Player, Dictionary<Creature, int>>();
        private static readonly GameTable<AbstractCreature, Spot> Spots = new GameTable<AbstractCreature, Spot>();
        private static readonly GameTable<AbstractCreature, Goal> Goals = new GameTable<AbstractCreature, Goal>();
        private static readonly GameTable<Player, List<Follow>> Lists = new GameTable<Player, List<Follow>>();
        private static readonly GameTable<AbstractCreature, Player> Leaders = new GameTable<AbstractCreature, Player>();
        private static readonly GameTable<Player, Dictionary<Creature, int>> Hits = new GameTable<Player, Dictionary<Creature, int>>();
        private static readonly GameTable<Player, Post> Posts = new GameTable<Player, Post>();
        private static readonly GameTable<Creature, StrongBox<float>> KillGifts = new GameTable<Creature, StrongBox<float>>();
        private static float? _forcedGift;
        private static float _communityScale = 1f;

        private static readonly CreatureTemplate.Relationship Ignore = new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Ignores, 0f);
        private static readonly CreatureTemplate.Relationship Attack = new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Attacks, 1f);

        internal static Player Leader(Creature c) => c == null ? null : Leaders.TryGetValue(c.abstractCreature, out Player p) ? p : Riding.RiderOf(c) ?? Projectiles.SwarmSpiders.Owner(c);

        internal static bool Follows(AbstractCreature ac) => Leaders.TryGetValue(ac, out _);

        internal static Player Side(Creature c) => c is Player k && TerraPlayers.IsTerra(k) ? k : Leader(c);

        /// <summary>打死的尸体当礼物时的折算（亲手扔的为 1）。</summary>
        internal static float GiftScale(PhysicalObject item) => item is Creature c && KillGifts.TryGetValue(c, out StrongBox<float> k) ? k.Value : 1f;

        /// <summary>它跟着 p 时在做什么（"ride" 被骑、"fight" 协战、"hold" 原地驻守、"follow" 跟随），不跟着为 null。</summary>
        internal static string Duty(Creature c, Player p)
        {
            if (Riding.RiderOf(c) == p) return "ride";
            bool mine = Leaders.TryGetValue(c.abstractCreature, out Player l) && l == p;
            if (mine && Foe(c) != null) return "fight";
            if (Caller(c) == p) return "come";
            if (!mine) return null;
            return Posts.TryGetValue(p, out _) ? "hold" : "follow";
        }

        internal static void Go(Creature c, WorldCoordinate dest)
        {
            Goal g = Goals.GetValue(c.abstractCreature, _ => new Goal());
            g.Dest = dest;
            g.Tick = c.room.game.clock;
            PathFinder pf = c.abstractCreature.abstractAI.RealAI?.pathFinder;
            if (pf != null && !pf.DoneMappingAccessibility && c.room.Tiles != null) pf.accessibilityStepsPerFrame = c.room.Tiles.Length;
            c.abstractCreature.abstractAI.SetDestination(dest);
        }

        internal static Creature Focus(Player p)
        {
            Creature mark = Projectiles.ProjectileHost.For(p).MinionTarget;
            if (Valid(p, mark)) return mark;
            Creature last = null;
            int when = int.MinValue;
            if (Hits.TryGetValue(p, out Dictionary<Creature, int> hits))
                foreach (KeyValuePair<Creature, int> kv in hits)
                    if (kv.Value > when && Valid(p, kv.Key)) { last = kv.Key; when = kv.Value; }
            return last;
        }

        internal static bool Barred(AbstractRoom r) => r != null && (Off(r.world.region?.name) || r.gate && r.name.Split('_').Skip(1).Any(Off)
            || r.subregionName == "Depths" || Stranded(r) || Bosses.BossDirector.SoloArena(r.name));

        private static bool Off(string region) => region == "SS" || region == "LC";

        private static bool Stranded(AbstractRoom r) => !r.offScreenDen && !r.world.singleRoomWorld && r.connections.All(c => c < 0);

        internal static AbstractRoom Through(Room room, RWCustom.IntVector2 entrance)
        {
            ShortcutData sc = room.shortcutData(entrance);
            int to = sc.shortCutType == ShortcutData.Type.RoomExit && sc.destNode >= 0 && sc.destNode < room.abstractRoom.connections.Length ? room.abstractRoom.connections[sc.destNode] : -1;
            return to > -1 ? room.world.GetAbstractRoom(to) : room.abstractRoom;
        }

        // 不叼活物：雨世界碰到想吃的会叼住不放
        internal static void LetGo(Creature c)
        {
            if (c?.grasps == null) return;
            for (int g = 0; g < c.grasps.Length; g++)
                if (c.grasps[g]?.grabbed is Creature held && !(held is Player) && (!held.dead || Projectiles.Targeting.IsFriendly(held))) c.ReleaseGrasp(g);
        }

        private static void KillGift(Creature dead, Player p, float share)
        {
            SocialEventRecognizer social = dead.room.socialEventRecognizer;
            KillGifts.GetValue(dead, _ => new StrongBox<float>()).Value = Mathf.Lerp(GiftFloor, 1f, share);
            social.CreaturePutItemOnGround(dead, p);
            SocialEventRecognizer.OwnedItemOnGround gift = social.ItemOwnership(dead);
            _forcedGift = GiftFloor;
            try
            {
                foreach (AbstractCreature ac in dead.room.abstractRoom.creatures)
                {
                    if (!(ac.realizedCreature is Creature c) || c.dead || c.room != dead.room || Leader(c) != p
                        || !(dead is TerraCreature) && c.Template.CreatureRelationship(dead.Template).type == CreatureTemplate.Relationship.Type.Eats) continue;
                    if (c is Lizard l) l.AI.GiftRecieved(gift);
                    else if (c is Vulture v && VultureSocial.Member(v)) VultureSocial.Gift(v, p, true, GiftFloor);
                }
            }
            finally { _forcedGift = null; }
        }

        internal static void Provoked(Creature victim, Creature by)
        {
            Player p = victim as Player ?? Leader(victim);
            if (p?.room == null || by == null || by == p || by.dead || Leader(by) == p || PlayerSys.TerraPlayers.IsTerra(by) || !Projectiles.Targeting.Hittable(by)) return;
            Hits.GetValue(p, _ => new Dictionary<Creature, int>())[by] = p.room.game.clock;
        }

        private static bool Valid(Player p, Creature c) => c != null && !c.dead && !c.slatedForDeletetion && !c.inShortcut && c.room != null && c.room == p.room && Leader(c) != p;

        internal static void Enable()
        {
            On.AbstractRoom.AttractionForCreature_AbstractCreature += (orig, self, crit) =>
                crit != null && Leaders.TryGetValue(crit, out _) && Barred(self) ? AbstractRoom.CreatureRoomAttraction.Forbidden : orig(self, crit);
            CreatureHealth.OnPlayerStrike += (p, c, dealt) =>
            {
                if (Leader(c) != p && p.room != null && Projectiles.Targeting.Hittable(c)) Hits.GetValue(p, _ => new Dictionary<Creature, int>())[c] = p.room.game.clock;
            };
            PlayerHealth.OnHit += h =>
            {
                if (!h.Dot) Provoked(h.Player, PlayerHealth.For(h.Player).LastHurt?.Attacker);
            };
            On.Creature.Violence += (orig, self, source, dir, hitChunk, onAppendage, type, damage, stunBonus) =>
            {
                orig(self, source, dir, hitChunk, onAppendage, type, damage, stunBonus);
                Provoked(self, CreatureFights.Attacker(source));
            };
            On.Creature.Die += (orig, self) =>
            {
                bool was = self.dead;
                Player p = Side(self.killTag?.realizedCreature);
                float share = p != null ? 1f : 0f;
                if (!(self is Player) && CreatureHealth.TryGet(self, out CreatureHealth h))
                {
                    share = h.PartyShare(self.killTag);
                    p = p ?? Side(h.PartyBy?.realizedCreature);
                }
                orig(self);
                if (!was && self.dead && p != null && self.room != null && p.room == self.room && !(self is Player) && Leader(self) == null && !Bosses.BossDirector.IsBody(self)
                    && !CreatureHealth.IsCritter(self) && self.room.socialEventRecognizer.ItemOwnership(self) == null)
                    KillGift(self, p, share);
            };
            // 雨世界收礼的个体好感除以驯服难度、社群好感是定值：两处一起缩
            On.LizardAI.GiftRecieved += (orig, self, gift) =>
            {
                float k = _forcedGift ?? GiftScale(gift.item), difficulty = self.friendTracker.tamingDifficlty;
                self.friendTracker.tamingDifficlty = difficulty / k;
                _communityScale = k;
                try { orig(self, gift); }
                finally
                {
                    self.friendTracker.tamingDifficlty = difficulty;
                    _communityScale = 1f;
                }
            };
            On.CreatureCommunities.InfluenceLikeOfPlayer += (orig, self, comm, region, player, influence, regionBleed, commBleed) =>
                orig(self, comm, region, player, influence * _communityScale, regionBleed, commBleed);
            On.AbstractCreatureAI.SetDestination += (orig, self, dest) =>
            {
                if (Goals.TryGetValue(self.parent, out Goal g) && self.world.game.clock - g.Tick <= 1) dest = g.Dest;
                orig(self, dest);
            };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (TerraBody.Of(self) != null) Tick(self);
            };
            On.RelationshipTracker.DynamicRelationship.Update += (orig, self) =>
            {
                orig(self);
                CreatureTemplate.Relationship? r = Override(self.rt.AI.creature.realizedCreature, self.trackerRep.representedCreature.realizedCreature);
                if (r == null) return;
                if (r.Value.type != self.currentRelationship.type) self.rt.SortCreatureIntoModule(self, r.Value);
                self.trackerRep.priority = r.Value.intensity * self.trackedByModuleWeigth;
                self.currentRelationship = r.Value;
            };
        }

        private static CreatureTemplate.Relationship? Override(Creature me, Creature other)
        {
            if (me == null || other == null) return null;
            if (other is Player pl && Bosses.BossDirector.Peaceful(me, pl)) return Ignore;
            Player p = Leader(me);
            if (p == null && Bosses.BossDirector.Fighting(me) && Leader(other) != null) return Attack;
            if (p == null) return other is TerraCreature && CreatureHealth.For(other).Boss || Leader(other) != null && Projectiles.Targeting.IsFriendly(me) ? Ignore : (CreatureTemplate.Relationship?)null;
            if (Leader(other) == p) return Ignore;
            Follow f = FollowOf(p, me);
            if (other == (f != null ? f.Foe : Focus(p))) return Attack;
            return Projectiles.Targeting.IsFriendly(other) ? Ignore : (CreatureTemplate.Relationship?)null;
        }

        internal static void Summon(Player p, Creature c)
        {
            Calls.GetValue(p, _ => new Dictionary<Creature, int>())[c] = c.room.game.clock;
            Spots.Remove(c.abstractCreature);
        }

        internal static Player Caller(Creature c)
        {
            if (c?.room == null) return null;
            foreach (AbstractCreature pa in c.room.game.Players)
            {
                if (!(pa.realizedCreature is Player p) || !Calls.TryGetValue(p, out Dictionary<Creature, int> calls) || !calls.TryGetValue(c, out int at)) continue;
                if (c.room.game.clock - at <= CallTicks && p.room == c.room && PlayerStats.Of(p).CanInteract && Riding.Of(p) == null && Riding.RiderOf(c) == null && c.Consious) return p;
                calls.Remove(c);
            }
            return null;
        }

        internal static bool Coming(Creature c) => Caller(c) != null;

        internal static void Call(Player p, bool gather)
        {
            if (p.room == null) return;
            Calls.Remove(p);
            if (Barred(p.room.abstractRoom))
            {
                return;
            }
            if (gather) Posts.GetValue(p, _ => new Post()).At = p.abstractCreature.pos;
            else Posts.Remove(p);
            List<Follow> list = Lists.GetValue(p, _ => new List<Follow>());
            if (Bosses.BossDirector.Arena(p.room.abstractRoom) != null)
            {
                return;
            }
            World world = p.room.world;
            bool sky = System.Array.Exists(p.room.abstractRoom.nodes, n => n.type == AbstractRoomNode.Type.SkyExit);
            List<AbstractRoom> near = Nearby(p.room.abstractRoom, world, Hops);
            List<Bosses.Boss> called = Bosses.BossDirector.Called(p), bosses = Bosses.BossDirector.Callable(p);
            var taken = new HashSet<string>(list.Select(f => Single(f.Ac.creatureTemplate.type)).Concat(called.Select(b => Single(b.Def.MonsterDef?.Body?.Template))));
            int pending = called.Count;
            void Take(Pick c)
            {
                string one = Single(c.Type);
                if (one != null && taken.Contains(one) || list.Count + pending >= Max) return;
                if (c.Boss != null)
                {
                    Bosses.BossDirector.Summon(c.Boss, p);
                    pending++;
                }
                else if (!Add(p, c.Ac)) return;
                else if (IsVulture(c.Type)) FlyIn(c.Ac, p);
                if (one != null) taken.Add(one);
            }
            if (sky)
            {
                List<AbstractRoom> all = Nearby(p.room.abstractRoom, world, int.MaxValue);
                if (world.offScreenDen != null) all.Add(world.offScreenDen);
                Pick first = Picks(all, p, bosses, true).OrderBy(c => all.IndexOf(c.Room)).FirstOrDefault();
                if (first != null) Take(first);
            }
            float Dist(Pick c) => c.Ac?.realizedCreature is Creature x && x.room == p.room ? Vector2.Distance(x.mainBodyChunk.pos, p.mainBodyChunk.pos) : 0f;
            List<Pick> order = Picks(near, p, bosses, false).OrderBy(c => StaticWorld.GetCreatureTemplate(c.Type).TopAncestor().type == CreatureTemplate.Type.LizardTemplate ? 0 : 1)
                .ThenBy(c => near.IndexOf(c.Room)).ThenBy(Dist).ToList();
            if (OpenWater(p) && order.Find(c => c.Type == CreatureTemplate.Type.JetFish) is Pick fish) Take(fish);
            foreach (Pick c in order) Take(c);
        }

        private sealed class Pick
        {
            internal AbstractCreature Ac;
            internal Bosses.Boss Boss;
            internal AbstractRoom Room;
            internal CreatureTemplate.Type Type;
        }

        private static List<Pick> Picks(List<AbstractRoom> rooms, Player p, List<Bosses.Boss> bosses, bool vultures)
        {
            var found = new List<AbstractCreature>();
            foreach (AbstractRoom r in rooms) Collect(r, p, found, vultures);
            List<Pick> picks = found.Select(ac => new Pick { Ac = ac, Room = ac.Room, Type = ac.creatureTemplate.type }).ToList();
            foreach (Bosses.Boss b in bosses)
            {
                CreatureTemplate.Type t = b.Def.MonsterDef?.Body?.Template;
                AbstractRoom home = rooms.Find(r => r.name == b.Def.Room);
                if (t != null && home != null && IsVulture(t) == vultures) picks.Add(new Pick { Boss = b, Room = home, Type = t });
            }
            return picks;
        }

        // 房外的秃鹫照原版远飞计时要十几秒：叫到就从玩家头顶最近的天空入口飞进来
        private static void FlyIn(AbstractCreature ac, Player p)
        {
            AbstractRoom r = p.room.abstractRoom;
            if (ac.realizedCreature != null || ac.Room == r) return;
            int node = SkyExit(p.room, p.abstractCreature.pos.x);
            if (node < 0) return;
            if (ac.InDen) ac.Room.MoveEntityOutOfDen(ac);
            ac.Move(new WorldCoordinate(r.index, -1, -1, node));
        }

        internal static int SkyExit(Room room, int x)
        {
            int node = -1;
            float best = float.MaxValue;
            for (int i = 0; i < room.abstractRoom.nodes.Length; i++)
            {
                if (room.abstractRoom.nodes[i].type != AbstractRoomNode.Type.SkyExit) continue;
                float d = Mathf.Abs(room.LocalCoordinateOfNode(i).x - x);
                if (d < best) { best = d; node = i; }
            }
            return node;
        }

        private static bool OpenWater(Player p) => p.room.water && (p.mainBodyChunk.submersion > 0f || p.room.FloatWaterLevel(p.mainBodyChunk.pos) > p.room.PixelHeight / 3f);

        private static string Single(CreatureTemplate.Type t) =>
            IsVulture(t) ? "vulture" : t == CreatureTemplate.Type.JetFish ? "jetfish" : t == CreatureTemplate.Type.CicadaA || t == CreatureTemplate.Type.CicadaB ? "cicada" : null;

        private static bool IsVulture(CreatureTemplate.Type t) => t == CreatureTemplate.Type.Vulture || t == CreatureTemplate.Type.KingVulture;

        internal static void Company(Player p, List<AbstractCreature> into)
        {
            AbstractCreature steed = Riding.Of(p)?.Steed?.abstractCreature;
            if (Lists.TryGetValue(p, out List<Follow> list))
                foreach (Follow f in list)
                    if (f.Ac != steed) into.Add(f.Ac);
            World world = p.abstractCreature.world;
            Tribes.Roster roster = Tribes.Roster.Of(world.game);
            foreach (Tribes.Clan clan in roster.Clans)
                if (clan.Id == roster.Following)
                    foreach (Tribes.Cat cat in clan.Cats)
                        if (cat.Body != null && cat.Living) into.Add(cat.Body);
            if (world.scavengersWorldAI == null) return;
            foreach (ScavengerAbstractAI.ScavengerSquad squad in world.scavengersWorldAI.playerAssignedSquads)
                if (squad.targetCreature == p.abstractCreature && squad.missionType == ScavengerAbstractAI.ScavengerSquad.MissionID.ProtectCreature)
                    foreach (AbstractCreature ac in squad.members)
                        if (ac.state.alive) into.Add(ac);
        }

        internal static void Dismiss(Player p)
        {
            Calls.Remove(p);
            Posts.Remove(p);
            if (!Lists.TryGetValue(p, out List<Follow> list)) return;
            foreach (Follow f in list) Leaders.Remove(f.Ac);
            list.Clear();
        }

        internal static bool Add(Player p, AbstractCreature ac)
        {
            List<Follow> list = Lists.GetValue(p, _ => new List<Follow>());
            if (list.Count >= Max || Leaders.TryGetValue(ac, out _)) return false;
            int seat = 0;
            while (list.Exists(f => f.Seat == seat)) seat++;
            list.Add(new Follow { Ac = ac, Seat = seat });
            Leaders.Add(ac, p);
            return true;
        }

        private static List<AbstractRoom> Nearby(AbstractRoom from, World world, int hops)
        {
            var rooms = new List<AbstractRoom> { from };
            int start = 0;
            for (int hop = 0; hop < hops && start < rooms.Count; hop++)
            {
                int end = rooms.Count;
                for (int i = start; i < end; i++)
                    foreach (int c in rooms[i].connections)
                    {
                        AbstractRoom r = c > -1 ? world.GetAbstractRoom(c) : null;
                        if (r != null && !rooms.Contains(r)) rooms.Add(r);
                    }
                start = end;
            }
            return rooms;
        }

        private static void Collect(AbstractRoom r, Player p, List<AbstractCreature> found, bool vultures)
        {
            var all = new List<AbstractCreature>(r.creatures);
            foreach (AbstractWorldEntity e in r.entitiesInDens)
                if (e is AbstractCreature ac) all.Add(ac);
            foreach (AbstractCreature ac in all)
                if (ac.state.alive && !found.Contains(ac) && !Leaders.TryGetValue(ac, out _) && Riding.RiderOf(ac.realizedCreature) == null
                    && IsVulture(ac.creatureTemplate.type) == vultures
                    && Riding.Befriends(ac, p))
                    found.Add(ac);
        }

        private static void Tick(Player p)
        {
            if (Hits.TryGetValue(p, out Dictionary<Creature, int> hits) && p.room != null)
            {
                var old = new List<Creature>();
                foreach (KeyValuePair<Creature, int> kv in hits)
                    if (p.room.game.clock - kv.Value > Memory || !Valid(p, kv.Key)) old.Add(kv.Key);
                foreach (Creature c in old) hits.Remove(c);
            }
            if (!Lists.TryGetValue(p, out List<Follow> list) || list.Count == 0) return;
            bool raining = p.room != null && p.room.world.rainCycle.TimeUntilRain <= 100 * 40;
            bool dead = p.dead || PlayerHealth.For(p).Dead;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                Follow f = list[i];
                AbstractCreature ac = f.Ac;
                LetGo(ac.realizedCreature);
                bool carrying = ac.stuckObjects.Exists(s => s is AbstractPhysicalObject.CreatureGripStick && s.A == ac);
                f.Apart = carrying || Posts.TryGetValue(p, out _) || ac.Room == p.abstractCreature.Room || Barred(p.abstractCreature.Room) ? 0 : f.Apart + 1;
                string why = dead ? "leader dead" : raining ? "rain" : !ac.state.alive || ac.slatedForDeletion ? "dead"
                    : ac.world != p.abstractCreature.world ? "region" : !Riding.Befriends(ac, p) ? "dislike" : f.Apart > GiveUp ? "unreachable" : null;
                if (why != null)
                {
                    list.RemoveAt(i);
                    Leaders.Remove(ac);
                    continue;
                }
                if (ac.realizedCreature?.room == null && !carrying && p.room != null && p.room.game.clock % Retarget == 0)
                    ac.abstractAI?.SetDestination(Barred(p.room.abstractRoom) ? ac.pos : Center(p));
            }
        }

        private static Follow FollowOf(Player p, Creature c)
        {
            if (p == null || !Lists.TryGetValue(p, out List<Follow> list)) return null;
            foreach (Follow f in list)
                if (f.Ac == c.abstractCreature) return f;
            return null;
        }

        private static WorldCoordinate Center(Player p) => Posts.TryGetValue(p, out Post post) ? post.At : p.abstractCreature.pos;

        internal static Creature Foe(Creature c)
        {
            Player p = c?.room == null || !Leaders.TryGetValue(c.abstractCreature, out Player l) ? null : l;
            Follow me = FollowOf(p, c);
            if (me == null || !Riding.Fights(c)) return null;
            Posts.TryGetValue(p, out Post post);
            if (post == null ? c.room != p.room : c.room.abstractRoom.index != post.At.room) return null;
            bool Fair(Creature x) => x != null && !x.dead && !x.slatedForDeletetion && !x.inShortcut && x.room == c.room && Leader(x) != p
                && (post == null || RWCustom.Custom.DistLess(x.mainBodyChunk.pos, c.room.MiddleOfTile(post.At), Guard * 1.5f));
            Creature mark = Projectiles.ProjectileHost.For(p).MinionTarget;
            if (Fair(mark) && mark.room == p.room) return Assign(me, mark);
            if (Fair(me.Foe)) return me.Foe;
            me.Foe = null;
            var pool = new List<Creature>();
            if (Hits.TryGetValue(p, out Dictionary<Creature, int> hits))
                foreach (Creature x in hits.Keys)
                    if (Fair(x)) pool.Add(x);
            foreach (AbstractCreature ac in c.room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature x && Bosses.BossDirector.Fighting(x) && !Bosses.BossProxy.Is(x) && Fair(x) && !pool.Contains(x)) pool.Add(x);
            if (post != null)
                foreach (AbstractCreature ac in c.room.abstractRoom.creatures)
                    if (ac.realizedCreature is Creature x && Fair(x) && !pool.Contains(x) && !Projectiles.Targeting.IsFriendly(x) && Projectiles.Targeting.CanBeChasedBy(x, c.room)
                        && RWCustom.Custom.DistLess(x.mainBodyChunk.pos, c.room.MiddleOfTile(post.At), Guard))
                        pool.Add(x);
            Creature best = null, any = null;
            float bestD = float.MaxValue, anyD = float.MaxValue;
            foreach (Creature x in pool)
            {
                float d = Vector2.Distance(c.mainBodyChunk.pos, x.mainBodyChunk.pos);
                if (d < anyD) { anyD = d; any = x; }
                if (d < bestD && Lists.GetValue(p, _ => new List<Follow>()).FindAll(f => f.Foe == x).Count < PerFoe) { bestD = d; best = x; }
            }
            return Assign(me, best ?? any);
        }

        private static Creature Assign(Follow f, Creature foe)
        {
            return f.Foe = foe;
        }

        private static void Rank(Player p, Creature c, out int side, out int row)
        {
            int i = FollowOf(p, c)?.Seat ?? 0;
            side = i % 2 == 0 ? -1 : 1;
            row = i / 2;
        }

        /// <summary>rise 为站位比中心高的格数。</summary>
        internal static bool Steer(ArtificialIntelligence ai, out bool near, int? rise = null)
        {
            near = false;
            Creature c = ai.creature.realizedCreature;
            if (c?.room == null || Foe(c) != null) return false;
            if (Caller(c) is Player caller)
            {
                int dir = c.mainBodyChunk.pos.x < caller.mainBodyChunk.pos.x ? -1 : 1;
                near = Settle(c, Reachable(c, caller.room.GetTilePosition(caller.mainBodyChunk.pos) + new RWCustom.IntVector2(dir, rise ?? 0)));
                return true;
            }
            Player p = !Leaders.TryGetValue(c.abstractCreature, out Player l) ? null : l;
            if (p == null) return false;
            WorldCoordinate center = Center(p);
            if (Barred(c.room.world.GetAbstractRoom(center.room)))
            {
                if (!BarredDoor(c, out RWCustom.IntVector2 door, out _)) return true;
                WorldCoordinate spot = Balk(ai, door, FollowOf(p, c).Seat, rise ?? (c.Template.canFly ? 6 : 0));
                near = RWCustom.Custom.DistLess(c.mainBodyChunk.pos, c.room.MiddleOfTile(spot), Near);
                Go(c, spot);
                return true;
            }
            if (center.room != c.room.abstractRoom.index)
            {
                Spots.Remove(c.abstractCreature);
                Go(c, center);
                return true;
            }
            Rank(p, c, out int side, out int row);
            near = Settle(c, Reachable(c, Anchor(p) + new RWCustom.IntVector2(side * (3 + 2 * row), rise ?? (c.Template.canFly ? 6 : 0))));
            return true;
        }

        // 站定后新站位离它超过 Start 才动身、走到 Near 内才停，玩家小挪或起跳时不跟着挪；返回是否站定
        private static bool Settle(Creature c, WorldCoordinate slot)
        {
            Spot s = Spots.GetValue(c.abstractCreature, _ => new Spot());
            if (s.Moving || s.Slot?.room != slot.room || !RWCustom.Custom.DistLess(c.mainBodyChunk.pos, c.room.MiddleOfTile(slot), Start))
            {
                s.Slot = slot;
                s.Moving = !RWCustom.Custom.DistLess(c.mainBodyChunk.pos, c.room.MiddleOfTile(slot), Near);
            }
            Go(c, s.Slot.Value);
            return !s.Moving;
        }

        internal static RWCustom.IntVector2 Anchor(Player p) => Posts.TryGetValue(p, out _) || p.room == null ? Center(p).Tile : p.room.GetTilePosition(p.mainBodyChunk.pos);

        /// <summary>站位中心格离下方地面的格数；不在同一房间为 null。</summary>
        internal static int? AnchorAltitude(Creature c)
        {
            if (Caller(c) is Player caller) return c.room.aimap.getAItile(caller.mainBodyChunk.pos).floorAltitude;
            Player p = c?.room == null || !Leaders.TryGetValue(c.abstractCreature, out Player l) ? null : l;
            if (p == null || Center(p).room != c.room.abstractRoom.index) return null;
            return c.room.aimap.getAItile(Anchor(p)).floorAltitude;
        }

        internal static bool BarredDoor(Creature c, out RWCustom.IntVector2 door, out int dir)
        {
            door = default;
            dir = 0;
            Player p = c?.room == null || !Leaders.TryGetValue(c.abstractCreature, out Player l) ? null : l;
            if (p == null) return false;
            AbstractRoom target = c.room.world.GetAbstractRoom(Center(p).room);
            if (!Barred(target)) return false;
            int[] links = c.room.abstractRoom.connections;
            int pick = System.Array.IndexOf(links, target.index);
            if (pick < 0) pick = System.Array.FindIndex(links, r => r > -1 && Barred(c.room.world.GetAbstractRoom(r)));
            if (pick < 0) return false;
            door = c.room.ShortcutLeadingToNode(pick).StartTile;
            dir = Inward(c.room, door);
            return true;
        }

        private static int Inward(Room room, RWCustom.IntVector2 door)
        {
            int dir = room.ShorcutEntranceHoleDirection(door).x;
            return dir != 0 ? dir : door.x < room.TileWidth / 2 ? 1 : -1;
        }

        internal static WorldCoordinate Balk(ArtificialIntelligence ai, RWCustom.IntVector2 door, int slot, int lift = 0)
        {
            int leg = (ai.creature.world.game.clock / PaceLeg + slot) % 8;
            return OffDoor(ai, door, (leg >= 5 ? Back : leg % 2 == 0 ? 0 : Pace) + 2 * slot, lift);
        }

        internal static WorldCoordinate OffDoor(ArtificialIntelligence ai, RWCustom.IntVector2 door, int off, int lift = 0)
        {
            Creature c = ai.creature.realizedCreature;
            return Reachable(c, door + new RWCustom.IntVector2(Inward(c.room, door) * (2 + off), lift));
        }

        internal static WorldCoordinate Charge(Creature c, Creature foe)
        {
            Rank(Leader(c), c, out int side, out _);
            RWCustom.IntVector2 at = foe.room.GetTilePosition(foe.mainBodyChunk.pos);
            bool close = RWCustom.Custom.DistLess(c.mainBodyChunk.pos, foe.mainBodyChunk.pos, 90f);
            return Reachable(c, close ? at : at + new RWCustom.IntVector2(side * 2, c.Template.canFly ? 4 : 0));
        }

        // 只挑它从当前位置去得了的格：玩家钻进它进不去的窄处时，停在外面最近处，不硬挤；附近都去不了就原地不动
        internal static WorldCoordinate Reachable(Creature c, RWCustom.IntVector2 at)
        {
            PathFinder pf = c.abstractCreature.abstractAI?.RealAI?.pathFinder;
            bool mapped = pf != null && pf.DoneMappingAccessibility;
            for (int d = 0; d <= 10; d++)
                for (int x = -d; x <= d; x++)
                    foreach (int y in new[] { -(d - Mathf.Abs(x)), d - Mathf.Abs(x) })
                    {
                        RWCustom.IntVector2 t = at + new RWCustom.IntVector2(x, y);
                        if (!c.room.aimap.TileAccessibleToCreature(t, c.Template) || c.room.GetTile(t).Terrain == Room.Tile.TerrainType.ShortcutEntrance) continue;
                        WorldCoordinate w = c.room.GetWorldCoordinate(t);
                        if (!mapped || pf.CoordinateViable(w)) return w;
                    }
            return mapped ? c.room.GetWorldCoordinate(c.mainBodyChunk.pos) : c.room.GetWorldCoordinate(at);
        }
    }
}
