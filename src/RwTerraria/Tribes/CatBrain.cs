using System.Collections.Generic;
using System.Linq;
using MonoMod.Cil;
using MoreSlugcats;
using RWCustom;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Tribes
{
    internal sealed class CatMind
    {
        internal IntVector2? Door, JoinDoor; internal bool DoorOpen;
        internal readonly Dictionary<AbstractRoom, long> Blocked = new Dictionary<AbstractRoom, long>(), BlockedAt = new Dictionary<AbstractRoom, long>(); internal AbstractRoom In;
        internal bool Armed, Steered;
        internal CatBrain.Goal Goal; internal readonly CatHunt.Commit<CatBrain.Goal> Chose = new CatHunt.Commit<CatBrain.Goal>(g => g == CatBrain.Goal.Own); internal readonly CatHunt.Commit<PhysicalObject> Job = new CatHunt.Commit<PhysicalObject>(); internal long GoalCheck = -1; internal bool Fed;
        internal string Options;
        internal IntVector2? Refuge; internal long RefugeAt;
        internal long Since, Due;
        internal bool Pending; internal IntVector2? From; internal long Shown; internal float Meal;
        internal readonly Dictionary<float, (float h, float v)> Risks = new Dictionary<float, (float, float)>();
        internal readonly Dictionary<PhysicalObject, long> Lost = new Dictionary<PhysicalObject, long>();
        internal readonly Pace Grab = new Pace(), Come = new Pace();
        internal Creature ChaseOf; internal int ChaseTicks;
        internal CatMelee.Kind Melee;
        internal Creature Prey;
        internal int Phase, PhaseTicks, MeleeCooldown, RollDir;
        internal Player Carry;
        internal IntVector2? Fetch;
        internal string BearWhy;
        internal readonly Dictionary<IntVector2, (long at, Cat bearer, float v, CatHunt.Commit<Cat> pick)> Bearers = new Dictionary<IntVector2, (long, Cat, float, CatHunt.Commit<Cat>)>();
        internal long ArmAt = -1; internal Spear ArmSpear; internal float ArmWant, ArmH;
        internal IntVector2? Aim; internal string ShotWhy, ThrowCheck; internal HashSet<IntVector2> Aims; internal long AimAt = -1;
        internal int HoldDir, HoldTicks;
        internal readonly Dictionary<string, CatHunt.Soon> Later = new Dictionary<string, CatHunt.Soon>(); internal CatNav.NavGraph LaterIn; internal long LaterSwept;
        internal int Crouch;
        internal AbstractRoom Ahead;
    }

    internal sealed class Pace
    {
        private object For; private float Near; private int Slow; private long At = -1; private bool Last;

        internal bool Stalled(object target, float? ticks, Player p, bool heading)
        {
            long now = p.room?.game.clock ?? 0;
            if (now == At && Equals(target, For)) return Last;
            if (!Equals(target, For)) { For = target; Near = float.MaxValue; Slow = 0; }
            if (ticks < Near) { Near = ticks.Value; Slow = 0; }
            else if (heading && !CatRoute.Excused(p)) Slow++;
            At = now;
            return Last = Slow > ClanLife.L("forageGiveUp");
        }

        internal void Reset() { For = null; }
    }

    // 猫的大脑：给原版 NPC AI 喂朋友、猎物和目的地，补上背矛、抢食和睡觉；走路交给 CatRoute。
    internal static class CatBrain
    {
        private const float Tile = CatFoe.Tile;

        internal static void Enable()
        {
            HookMind();
            HookMoves();
            HookItems(); HookThrows();
            HookMeals();
            HookBody();
        }

        private static void HookMind()
        {
            On.MoreSlugcats.SlugNPCAI.DecideBehavior += (orig, self) =>
            {
                orig(self);
                if (!(Clans.CatOf(self.creature) is Cat cat)) return;
                Creature target = self.cat.room == null ? null : CatHunt.Target(cat, self.cat.room);
                bool fight = target != null && cat.Mind.Goal == Goal.Job && self.behaviorType != SlugNPCAI.BehaviorType.BeingHeld && self.behaviorType != SlugNPCAI.BehaviorType.OnHead;
                if (fight)
                {
                    Arm arm = Wield(self.cat, cat);
                    if (CatHunt.Bare(target)) self.behaviorType = SlugNPCAI.BehaviorType.GrabItem;
                    else if (arm == Arm.Spear || arm == Arm.Rock || arm == Arm.Melee && self.grabTarget == null) self.behaviorType = SlugNPCAI.BehaviorType.Attacking;
                    else if (self.grabTarget != null) self.behaviorType = SlugNPCAI.BehaviorType.GrabItem;
                }
                else if (self.behaviorType == SlugNPCAI.BehaviorType.Attacking)
                    self.behaviorType = self.utilityComparer.HighestUtilityModule() is ThreatTracker ? SlugNPCAI.BehaviorType.Fleeing : SlugNPCAI.BehaviorType.Idle;
                var tw = System.Diagnostics.Stopwatch.StartNew();
                Think(self, cat);
                ThinkMs += tw.Elapsed.TotalMilliseconds;
                if (self.behaviorType == SlugNPCAI.BehaviorType.GrabItem && self.grabTarget == null) self.behaviorType = SlugNPCAI.BehaviorType.Idle;
            };
            On.MoreSlugcats.SlugNPCAI.IUseARelationshipTracker_UpdateDynamicRelationship += (orig, self, rel) =>
            {
                CreatureTemplate.Relationship result = orig(self, rel);
                return Clans.CatOf(self.creature) is Cat cat ? CatHunt.Judge(self, cat, rel) : result;
            };
            On.MoreSlugcats.SlugNPCAI.IdleBehavior += (orig, self) =>
            {
                if (!(Clans.CatOf(self.creature) is Cat cat)) return orig(self);
                CatMind m = cat.Mind;
                WorldCoordinate? ours = Own(self, cat);
                if (ours == null && m.Steered) self.lastIdleSpot = null;
                m.Steered = ours != null;
                return ours ?? orig(self);
            };
            On.ThreatTracker.FleeTo_WorldCoordinate_int_int_bool_bool += (orig, self, at, tries, distance, leaveRoom, goHome) =>
                Clans.CatOf(self.AI.creature) != null ? orig(self, at, tries, distance, false, false) : orig(self, at, tries, distance, leaveRoom, goHome);
            On.MoreSlugcats.SlugNPCAI.Communicate += (orig, self, player) =>
            {
                if (Clans.CatOf(self.creature) == null) orig(self, player);
            };
        }

        private static void HookMoves()
        {
            On.AbstractCreature.Abstractize += (orig, self, coord) =>
            {
                if (Clans.CatOf(self) is Cat cat && self.realizedCreature is Player p && p.AI != null)
                {
                    ClanLife life = cat.Clan.Life;
                    AbstractRoom room = p.room?.abstractRoom;
                    long now = self.world.game.clock;
                    cat.Mind.Since = now;
                    cat.Mind.Due = now + (long)(room == null ? life.Cross(self.world.GetAbstractRoom(coord))
                        : life.ExitFor(cat, p.room) is IntVector2 e && CatRoute.DoorTicks(p, e) is float go ? go
                        : life.NextFor(cat) is AbstractRoom next ? Clans.HopTicks(room, self.pos.abstractNode, room.ExitIndex(next.index)) : 0f);
                }
                orig(self, coord);
            };
            On.MoreSlugcats.SlugNPCAI.Move += (orig, self) =>
            {
                orig(self);
                if (!(Clans.CatOf(self.creature) is Cat cat)) return;
                if (self.cat.room?.shelterDoor is ShelterDoor door && door.IsClosing && door.closedFac > 0.87f) self.cat.sleepWhenStill = true;
                var pw = System.Diagnostics.Stopwatch.StartNew();
                Press(self, cat);
                PressMs += pw.Elapsed.TotalMilliseconds;
                if (cat.Mind.Pending) { self.cat.input[0] = new Player.InputPackage(); self.cat.enteringShortCut = null; }
            };
            // 避难所里原版把生物都放到门内出生点，先记下离屏时的格子
            On.AbstractCreature.RealizeInRoom += (orig, self) =>
            {
                IntVector2? from = self.pos.TileDefined ? self.pos.Tile : (IntVector2?)null;
                orig(self);
                if (!(Clans.CatOf(self) is Cat cat) || !(self.realizedCreature is Player p) || p.room == null) return;
                CatMind m = cat.Mind;
                m.Pending = true; m.From = from; m.Shown = p.room.game.clock;
            };
            On.Creature.Update += (orig, self, eu) =>
            {
                if (self.enteringShortCut is IntVector2 tile && self is Player p && p.AI != null && Clans.CatOf(self.abstractCreature) is Cat cat && !MayEnter(p, cat, tile))
                {
                    self.enteringShortCut = null;
                    p.shortcutDelay = Mathf.Max(p.shortcutDelay, 20);
                }
                orig(self, eu);
            };
        }

        private static void HookItems()
        {
            // 族猫副手要拿着吃的，不每拍放掉
            IL.Player.Update += il =>
            {
                var c = new ILCursor(il);
                while (c.TryGotoNext(i => i.MatchCallOrCallvirt(out var m) && m.Name == "ReleaseGrasp"))
                {
                    bool npc = false;
                    for (var k = c.Prev; k != null && !npc && k.Offset >= c.Prev.Offset - 40; k = k.Previous) npc = k.MatchCallOrCallvirt(out var g) && g.Name == "get_isNPC";
                    if (!(c.Prev.MatchLdcI4(1) && npc)) { c.Index++; continue; }
                    c.Remove();
                    c.EmitDelegate<System.Action<Player, int>>((p, i) => { if (Clans.CatOf(p.abstractCreature) == null) p.ReleaseGrasp(i); });
                    return;
                }
                RwTerraria.Core.Log.Warn("CatBrain: no NPC off-hand release in Player.Update");
            };
            On.Player.PickupCandidate += (orig, self, favor) => Clans.CatOf(self.abstractCreature) != null ? null : orig(self, favor);
            On.MoreSlugcats.SlugNPCAI.NearestLethalWeapon += (orig, self, target) =>
                Clans.CatOf(self.creature) is Cat cat && self.cat.room != null ? Weapon(self, cat, target, orig) : orig(self, target);
            On.MoreSlugcats.SlugNPCAI.SpearThrowPositionScore += (On.MoreSlugcats.SlugNPCAI.orig_SpearThrowPositionScore orig, SlugNPCAI self, WorldCoordinate tst, IntVector2 at, ref List<IntVector2> area) =>
                Clans.CatOf(self.creature) != null && tst.TileDefined && CatRoute.Costs(self) is System.Func<Vector2, float> cost && cost(self.cat.room.MiddleOfTile(tst.Tile)) == float.MaxValue ? float.MinValue : orig(self, tst, at, ref area);
            On.Player.NPCForceGrab += (orig, self, obj) =>
            {
                if (!(Clans.CatOf(self.abstractCreature) is Cat cat)) { orig(self, obj); return; }
                if (self.dontGrabStuff == 0 && !(self.AI is SlugNPCAI ai && obj != ai.grabTarget && cat.Clan.Cats.Exists(c => c != cat && c.Living && (c.Body?.realizedCreature as Player)?.AI?.grabTarget == obj))) Take(self, cat, obj);
            };
            On.MoreSlugcats.SlugNPCAI.PassingGrab += (orig, self) => { if (Clans.CatOf(self.creature) == null) orig(self); };
            On.Player.CanIPickThisUp += (orig, self, obj) => !(obj is Player && Clans.CatOf(self.abstractCreature) != null) && orig(self, obj);
        }

        private static void HookMeals()
        {
            On.MoreSlugcats.SlugNPCAI.TheoreticallyEatMeat += (orig, self, crit, excludeCentipedes) =>
                Clans.CatOf(self.creature) is Cat cat && cat.Adult && !(crit is IPlayerEdible) ? crit.dead && crit.State.meatLeft > 0 && !(crit is Player) : orig(self, crit, excludeCentipedes);
            On.Player.CanEatMeat += (orig, self, crit) =>
                Clans.CatOf(self.abstractCreature) is Cat cat && cat.Adult && !(crit is IPlayerEdible) ? crit.dead && !(crit is Player) : orig(self, crit);
            // 镜头外的房原版吃肉不扣肉，族猫自己扣
            On.Player.EatMeatUpdate += (orig, self, grasp) =>
            {
                orig(self, grasp);
                if (self.graphicsModule != null || !(Clans.CatOf(self.abstractCreature) is Cat) || !(self.grasps[grasp]?.grabbed is Creature c)
                    || self.eatMeat <= 40 || self.eatMeat % 15 != 3 || c.State.meatLeft <= 0 || self.FoodInStomach >= self.MaxFoodInStomach) return;
                c.State.meatLeft--;
                if (self.SlugCatClass == MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Gourmand && !(c is Centipede)) { self.AddQuarterFood(); self.AddQuarterFood(); }
                else self.AddFood(1);
            };
            On.MoreSlugcats.SlugNPCAI.WantsToEatThis += (orig, self, obj) =>
            {
                bool want = orig(self, obj);
                if (!want || !(Clans.CatOf(self.creature) is Cat cat)) return want;
                return !(obj is Creature) || obj is IPlayerEdible || CatHunt.Pip(cat, cat.Stomach) > 0f;
            };
        }

        private static void HookBody()
        {
            On.Player.ctor += (orig, self, body, world) =>
            {
                orig(self, body, world);
                if (!(Clans.CatOf(body) is Cat cat)) return;
                if (cat.Adult) self.spearOnBack = new Player.SpearOnBack(self);
                self.sleepCounter = 0;
            };
        }

        private static bool MayEnter(Player p, Cat cat, IntVector2 tile)
        {
            ShortcutData d = p.room.shortcutData(tile);
            if (d.shortCutType == ShortcutData.Type.NPCTransportation)
                return p.AI.transportDelay > 0 && (!(CatRoute.NpcTo(p) is var (driving, to) && driving) || to is IntVector2 dst && p.NPCTransportationDestination.room == p.room.abstractRoom.index && p.NPCTransportationDestination.Tile == dst);
            if (d.shortCutType != ShortcutData.Type.RoomExit) return d.shortCutType == ShortcutData.Type.Normal;
            int[] links = p.room.abstractRoom.connections;
            if (d.destNode < 0 || d.destNode >= links.Length || links[d.destNode] < 0 || !ClanRooms.Passable(p.room.world.GetAbstractRoom(links[d.destNode]), cat.Clan)) return false;
            return cat.Mind.Door is IntVector2 door && door.x == tile.x && door.y == tile.y;
        }

        private static void Think(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat;
            CatMind m = cat.Mind;
            if (p.room == null || p.onBack != null) return;
            ai.pathFinder.reAssignDestinationOnceAccessibilityMappingIsDone = false;
            if (ai.grabTarget is PhysicalObject t && (t.grabbedBy.Count > 0 || (t as global::Weapon)?.mode == global::Weapon.Mode.OnBack || t.room != p.room || t.slatedForDeletetion)) ai.grabTarget = null;
            if (!m.Armed) Equip(p, m);
            RecoverBack(p);
            ClanLife life = cat.Clan.Life;
            if (life.Sees(cat)) life.Saw(p.room.abstractRoom, CatHunt.Seen(cat.Clan, p.room));
            Recall(p, cat);
            AbstractRoom next = life.NextFor(cat);
            m.Door = next != null && !(p.room.abstractRoom == life.Anchor && CatHunt.Fighting(cat.Clan)) ? CatHunt.ExitTo(p.room, next) : null;
            m.DoorOpen = life.Released(cat, p.room.abstractRoom);
            CatRoute.Ahead(p, cat, next ?? (p.room.abstractRoom == life.Anchor ? life.Way : null));
            if (m.Door is IntVector2 door && (!p.isSlugpup || Bearer(cat, p, door).bearer == null) && CatRoute.Lost(p, door))
            {
                life.Unreached(cat, p.room.abstractRoom, next, CatRoute.TripsFrom(p).at);
                m.Door = null;
            }
            if (m.Goal == Goal.Join && m.JoinDoor is IntVector2 jd && !CatRoute.Lost(p, jd)) { m.Door = jd; m.DoorOpen = true; }
            bool busy = Carry(ai, cat) | Wait(ai, cat);
            ai.friendTracker.followClosestFriend = false;
            Choose(ai, cat, busy);
            GiveUp(ai, cat);
            if (m.Goal == Goal.Job) CatMelee.Pick(ai, cat);
            Aim(ai, cat);
            Glance(p, cat);
        }

        private static void Recall(Player p, Cat cat)
        {
            CatMind m = cat.Mind;
            AbstractRoom here = p.room.abstractRoom;
            if (m.In != here) { m.In = here; m.JoinDoor = null; m.Blocked.Clear(); m.BlockedAt.Clear(); m.Lost.Clear(); m.Risks.Clear(); }
            if (m.BlockedAt.Count > 0) Unblock(p, m);
            if (CatRoute.Trips(p).trips == null || p.grabbedBy.Count > 0 || p.inShortcut) return;
            long at = CatRoute.TripsFrom(p).at;
            bool lead = cat == (cat.Clan.Life.Van ?? cat.Clan.Life.Head);
            if (Stale(m.Blocked, at) || lead && Stale(cat.Clan.Life.Blocked, at) || Stale(m.Lost, at)) Recheck(p, cat, here, at, lead);
        }

        private static void Recheck(Player p, Cat cat, AbstractRoom here, long at, bool lead)
        {
            CatMind m = cat.Mind;
            bool Door(AbstractRoom r) => CatHunt.ExitTo(p.room, r) is IntVector2 d && !CatRoute.Lost(p, d);
            Recheck(m.Blocked, at, Door);
            if (lead && Recheck(cat.Clan.Life.Blocked, at, k => k.from != here || Door(k.next))) cat.Clan.Life.Forget();
            Recheck(m.Lost, at, o => !CatRoute.Lost(p, o));
        }

        private static void Unblock(Player p, CatMind m)
        {
            foreach (AbstractRoom k in m.BlockedAt.Where(kv => p.room.game.clock - kv.Value >= ClanLife.L("blockedTicks")).Select(kv => kv.Key).ToList()) { m.Blocked.Remove(k); m.BlockedAt.Remove(k); }
        }

        private static bool Stale<T>(Dictionary<T, long> table, long at)
        {
            foreach (var kv in table) if (kv.Value != at) return true;
            return false;
        }

        private static bool Recheck<T>(Dictionary<T, long> table, long at, System.Func<T, bool> reaches)
        {
            bool freed = false;
            foreach (T k in table.Where(kv => kv.Value != at).Select(kv => kv.Key).ToList())
            {
                if (reaches(k)) { table.Remove(k); freed = true; }
                else table[k] = at;
            }
            return freed;
        }

        private const int AimEvery = 10;

        private static void Aim(SlugNPCAI ai, Cat cat)
        {
            CatMind m = cat.Mind;
            Player p = ai.cat;
            Creature target = ai.behaviorType == SlugNPCAI.BehaviorType.Attacking && Armed(p) ? CatHunt.Target(cat, p.room) : null;
            if (target == null || CatHunt.Bare(target)) { m.Aim = null; m.Aims = null; return; }
            long now = p.room.game.clock;
            if (now - m.AimAt < AimEvery) return;
            m.Aims = CatHunt.AimSpots(cat, p, target) is HashSet<IntVector2> spots ? new HashSet<IntVector2>(spots, CatNav.Cmp) : null;
            m.Aim = m.Aims == null ? null : m.Aim is IntVector2 aim && m.Aims.Contains(aim) ? aim : m.Aims.First();
            m.AimAt = now;
        }

        private static bool CanCarry(Player q, Player pup) => q.room == pup.room && pup.Consious && pup.grabbedBy.Count == 0 && (pup.onBack == null || pup.onBack == q)
            && q.Consious && q.grabbedBy.Count == 0 && !(q.AI != null && q.AI.HasEdible());

        internal static (Cat bearer, float v) Bearer(Cat pc, Player pup, IntVector2 door, bool fresh = false)
        {
            CatMind m = pc.Mind;
            long now = pup.room.game.clock;
            bool had = m.Bearers.TryGetValue(door, out var got);
            if (had && !fresh && now - got.at < CatHunt.W("planEvery")) return (got.bearer, got.v);
            var walk = CatRoute.DoorTrip(pup, door);
            float own = CatHunt.Fetch(pup, pc, walk, t => 0f, float.MaxValue), ownTicks = walk?.trip.Ticks ?? 0f;
            var all = pc.Clan.Cats
                .Where(c => c.Living && c.Body?.realizedCreature is Player q && !q.isSlugpup && q.slugOnBack?.HasASlug == false && (c.Mind.Carry == null || c.Mind.Carry == pup)
                    && CanCarry(q, pup) && !c.Mind.Lost.ContainsKey(pup))
                .Select(c => (c, q: (Player)c.Body.realizedCreature))
                .Select(x => (x.c, v: CatHunt.Carry(x.q, x.c, pup, pc, door, own, ownTicks), d: Vector2.Distance(x.q.mainBodyChunk.pos, pup.mainBodyChunk.pos)))
                .ToList();
            var pick = had ? got.pick : new CatHunt.Commit<Cat>();
            Cat bearer = pick.Pick(all.OrderBy(x => CatHunt.Weight(x.c)).ThenBy(x => x.d).Select(x => (x.c, x.v)).Append(((Cat)null, CatHunt.W("minGain"))), CatHunt.Stay(pup, pc, CatHunt.W("horizon")).v / Peril.Ahead);
            var res = bearer == null ? ((Cat)null, 0f) : (bearer, all.First(x => x.c == bearer).v);
            if (Clans.Tracing) m.BearWhy = $"门{door.x};{door.y} 自走{own:0.00} " + string.Join(" ", all.Select(x => $"{x.c.Body.ID.number}:{x.v:0.00}"));
            m.Bearers[door] = (now, res.Item1, res.Item2, pick);
            return res;
        }

        private static Cat Lift(Cat pc, Player pup, bool fresh = false) =>
            pup.isSlugpup && pup.onBack == null && pc.Clan.Life.ExitFor(pc, pup.room) is IntVector2 door ? Bearer(pc, pup, door, fresh).bearer : null;

        private static bool DropSpot(Player p) => CatRoute.Here(p) is IntVector2 k && CatNav.S(k) == CatNav.G && CatRoute.Graph(p) is CatNav.NavGraph g && g.Stops(k);

        private static void Stop(CatMind m) { m.Carry = null; m.Fetch = null; }

        private static bool Carry(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat;
            CatMind m = cat.Mind;
            if (p.isSlugpup || p.slugOnBack == null) return false;
            Player pup = p.slugOnBack.slugcat;
            if (pup == null)
            {
                if (!(m.Carry is Player want)) return false;
                if (!CanCarry(p, want) || !(Clans.CatOf(want.abstractCreature) is Cat pc) || Lift(pc, want) != cat || m.Fetch == null || !Custom.DistLess(want.mainBodyChunk.pos, p.room.MiddleOfTile(CatNav.T(m.Fetch.Value)), 3f * Tile)) { Stop(m); return false; }
                if (CatRoute.CanGrab(p, want))
                {
                    p.spearOnBack?.DropSpear();
                    p.slugOnBack.SlugToBack(want);
                }
                else if (CatRoute.Lost(p, want)) { m.Lost[want] = CatRoute.TripsFrom(p).at; Stop(m); return false; }
            }
            else
            {
                if (DropSpot(p) && (!CanCarry(p, pup) || cat.Clan.Life.Anchor == p.room.abstractRoom && !cat.Clan.Life.Leaving)) p.slugOnBack.DropSlug();
                Stop(m);
            }
            ai.grabTarget = null;
            return true;
        }

        private static bool Wait(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat;
            if (!p.isSlugpup) return false;
            bool waited = cat.Clan.Cats.Exists(c => c.Living && c.Mind.Carry == p && c.Body?.realizedCreature is Player q && CanCarry(q, p));
            Cat b = waited ? null : Lift(cat, p);
            if (b != null && b.Mind.Carry != null && b.Mind.Carry != p) b = Lift(cat, p, true);
            if (b != null && (b.Mind.Carry == null || b.Mind.Carry == p))
            {
                b.Mind.Carry = p;
                b.Mind.Fetch = CatRoute.Near((Player)b.Body.realizedCreature, CatRoute.Here(p));
                waited = true;
            }
            if (waited)
            {
                cat.Mind.Door = null;
                ai.grabTarget = null;
                if (ai.abstractAI.toldToStay == null) ai.abstractAI.toldToStay = ai.creature.pos;
            }
            else ai.abstractAI.toldToStay = null;
            return waited;
        }

        internal enum Goal { Own, Refuge, Job, Eat, Spear, Door, Rest, Join }

        private static void Choose(SlugNPCAI ai, Cat cat, bool busy)
        {
            Player p = ai.cat;
            CatMind m = cat.Mind;
            ClanLife life = cat.Clan.Life;
            long now = p.room.game.clock;
            Creature prey = busy ? null : CatHunt.Target(cat, p.room);
            bool bedding = Bedding(cat, p.room);
            PhysicalObject meal = busy || bedding || prey != null ? null : CatHunt.Food(cat, p.room);
            if (meal != null && m.Lost.ContainsKey(meal)) meal = null;
            Spear spear = !busy && !bedding && cat.Adult && Arms(p) != Arm.Melee && CatHunt.Spears(p) < (p.slugOnBack?.HasASlug == true ? 1 : 2) ? ai.NearestLethalWeapon(p) as Spear : null;
            if ((now - m.GoalCheck >= CatHunt.W("planEvery") || ai.HasEdible() != m.Fed) && CatRoute.Start(p) is var (node, trip))
            {
                m.GoalCheck = now; m.Fed = ai.HasEdible();
                float h = CatHunt.W("horizon"), gain = CatHunt.W("minGain");
                var why = new Dictionary<Goal, string>();
                X Note<X>(Goal g, System.Func<X> f) { Peril.Want = Clans.Tracing; Peril.Shown = null; try { return f(); } finally { Peril.Want = false; why[g] = Peril.Shown; } }
                var (shelterH, shelter) = Note(Goal.Refuge, () => CatHunt.Sheltered(p, cat, h));
                (Goal g, float v, float h) hide = (Goal.Refuge, -shelter + life.Rally(p.room.abstractRoom, h), shelterH);
                var go = OwnTo(ai, cat, h);
                (Goal g, float v, float h) own = Add(go.g, Note(go.g, () => CatHunt.Weigh(p, cat, go.to, t => 0f, go.floor, go.dwell)), go.rally);
                if (own.g == Goal.Door && life.NextFor(cat) is AbstractRoom ahead && own.v > float.MinValue) own.v += CatHunt.RescueGain(cat, ahead) - life.Beyond(cat, ahead);
                var options = new List<(Goal g, float v, float h)> { (own.g, own.v + gain, own.h), hide };
                (IntVector2 door, float v, float h)? join = null;
                foreach (AbstractRoom n in life.Joins(cat))
                    if (CatHunt.ExitTo(p.room, n) is IntVector2 jd && CatRoute.DoorTrip(p, jd) is var (jn, jt) && !m.Blocked.ContainsKey(n))
                    {
                        var (jv, jh) = Note(Goal.Join, () => CatHunt.Weigh(p, cat, (jn, jt), t => 0f, float.MaxValue));
                        jv += life.Rally(p.room.abstractRoom, jt.Ticks + life.Cross(n)) - life.Beyond(cat, n) + CatHunt.RescueGain(cat, n);
                        if (join == null || jv > join.Value.v) join = (jd, jv, jh);
                    }
                if (join is var (jDoor, jVal, jH)) options.Add((Goal.Join, jVal, jH));
                CatHunt.Orders orders = CatHunt.OrdersOf(cat.Clan);
                if (orders.Flee) options.RemoveAt(0);
                else if (prey != null && orders.Prey == prey.abstractCreature) { options.Clear(); options.Add((Goal.Job, 0f, 0f)); }
                else
                {
                    if (prey != null || meal != null) options.Add(Add(Goal.Job, CatHunt.Worth(cat, p.room), 0f));
                    if (p.slugOnBack?.HasASlug != true && Held(ai) is var (held, heavy))
                        options.Add(Add(Goal.Eat, Note(Goal.Eat, () => CatHunt.Weigh(p, cat, (node, trip), t => CatHunt.Feed(cat, p, held), float.MinValue, heavy ? EatTicks(p) : 0f, after: heavy ? 0f : EatTicks(p))), life.Rally(p.room.abstractRoom, EatTicks(p))));
                    if (spear != null) options.Add((Goal.Spear, m.ArmWant, m.ArmH));
                    if (p.grabbedBy.Count == 0 && (m.Goal == Goal.Rest ? p.aerobicLevel > ClanLife.L("restedAt") : Tired(p))) options.Add(Note(Goal.Rest, () => RestWorth(p, cat)));
                }
                // 近乎必死时收益和损失都封顶、比不出差别，改按风险率比
                bool doomed = options.All(o => CatHunt.Doomed(p, cat, o.h));
                Goal pick = m.Chose.Pick(options.Select(o => (o.g, doomed ? -o.h : o.v)), shelter / Peril.Ahead);
                var best = options.First(o => o.g == pick);
                m.Goal = best.g;
                m.JoinDoor = best.g == Goal.Join ? join?.door : null;
                if (m.JoinDoor is IntVector2 jdoor) { m.Door = jdoor; m.DoorOpen = true; }
                string W(Goal g) => why.TryGetValue(g, out string w) && !string.IsNullOrEmpty(w) ? $"[{w.Trim()}]" : "";
                if (Clans.Tracing) m.Options = $"原{own.g}{own.v:0.000}/{own.h:0.00}{W(own.g)} 躲{hide.v:0.000}/{hide.h:0.00}{W(Goal.Refuge)} " + string.Join(" ", options.Where(o => o.g != own.g && o.g != Goal.Refuge).Select(o => $"{o.g}{o.v:0.000}/{o.h:0.00}{W(o.g)}"))
                    + " 险源[" + CatRoute.Trips(p).peril?.Dbg + " 起" + CatNav.Nm(node) + " 程龄" + (now - CatRoute.TripsFrom(p).at) + " 程剂" + (trip.Worm / NavWorms.Lethal).ToString("0.00") + "]";
            }
            Goal goal = m.Goal;
            ai.grabTarget = goal == Goal.Job ? (prey == null ? meal : CatHunt.Bare(prey) ? prey : Wield(p, cat) == Arm.Fetch ? ai.NearestLethalWeapon(prey) : null)
                : goal == Goal.Spear ? spear : null;
        }

        private static (Goal g, float v, float h) Add(Goal g, (float v, float h) x, float plus) => (g, x.v == float.MinValue ? float.MinValue : x.v + plus, x.h);

        private static (Goal g, (IntVector2 node, Peril.Trip trip)? to, float floor, float dwell, float rally) OwnTo(SlugNPCAI ai, Cat cat, float h)
        {
            Player p = ai.cat; ClanLife life = cat.Clan.Life;
            if (cat.Mind.Door is IntVector2 door) return (Goal.Door, CatRoute.DoorTrip(p, door), float.MaxValue, 0f, 0f);
            if (ai.behaviorType == SlugNPCAI.BehaviorType.Fleeing) return (Goal.Own, null, float.MinValue, 0f, 0f);
            return (Goal.Own, CatRoute.OwnTrip(ai, cat), float.MinValue, h, life.Rally(p.room.abstractRoom, h));
        }

        // 成年猫主手矛、背上矛，副手只拿要吃的；幼崽主手只拿要吃的。族猫拿东西只走这里
        internal static bool Take(Player p, Cat cat, PhysicalObject o)
        {
            if (o is Spear s)
            {
                if (!cat.Adult) return false;
                if (p.grasps[0] == null || p.grasps[0].grabbed is Rock) { if (p.grasps[0] != null) p.ReleaseGrasp(0); p.SlugcatGrab(s, 0); return true; }
                if (!BackFree(p)) return false;
                p.spearOnBack.SpearToBack(s); return true;
            }
            int hand = cat.Adult ? 1 : 0;
            if (Edible(p.AI, o) && p.grasps[hand] == null) { p.SlugcatGrab(o, hand); return true; }
            if (o is Rock && cat.Adult && p.grasps[0] == null && !HasSpear(p) && !SpearOnBack(p)) { p.SlugcatGrab(o, 0); return true; }
            return false;
        }

        private static bool BackFree(Player p) => p.spearOnBack != null && p.spearOnBack.spear == null && p.slugOnBack?.HasASlug != true;

        private static void Tidy(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat; Goal goal = cat.Mind.Goal;
            bool Food(PhysicalObject o) => Edible(ai, o) && ai.WantsToEatThis(o);
            for (int i = 0; i < 2; i++)
            {
                PhysicalObject o = p.grasps[i]?.grabbed;
                if (o == null || o is Player) continue;
                bool fits = cat.Adult ? (i == 0 ? o is Spear || o is Rock && !SpearOnBack(p) : Food(o)) : i == 0 && Food(o);
                if (fits) continue;
                p.ReleaseGrasp(i);
                if (o is Spear || Food(o)) Take(p, cat, o);
            }
            bool eating = goal == Goal.Eat || goal == Goal.Job && !(CatHunt.Target(cat, p.room) is Creature t && !CatHunt.Bare(t));
            if (p.grasps[1]?.grabbed is PhysicalObject load && p.HeavyCarry(load) && (CatNav.NavWalker.Caught(p) || !eating && !Blocks(p, cat))) p.ReleaseGrasp(1);
            if (cat.Adult && !(p.grasps[0]?.grabbed is Spear) && SpearOnBack(p))
            {
                if (p.grasps[0]?.grabbed is Rock) p.ReleaseGrasp(0);
                if (p.grasps[0] == null) p.spearOnBack.SpearToHand(p.evenUpdate);
            }
        }

        private static void GiveUp(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat;
            CatMind m = cat.Mind;
            PhysicalObject t = ai.grabTarget;
            if (t == null) return;
            if (CatRoute.Lost(p, t)) { m.Lost[t] = CatRoute.TripsFrom(p).at; ai.grabTarget = null; return; }
            if (!m.Grab.Stalled(t, CatRoute.GrabTrip(p, t)?.trip.Ticks, p, CatRoute.Heading(p, "取" + t.abstractPhysicalObject.ID))) return;
            GiveUp(p, m, t);
            ai.grabTarget = null;
        }

        private static void GiveUp(Player p, CatMind m, PhysicalObject o)
        {
            RwTerraria.Core.Log.Warn($"CatBrain: {p.abstractCreature.ID} stalled on {o.abstractPhysicalObject.type} {o.abstractPhysicalObject.ID} in {p.room?.abstractRoom.name} at {CatRoute.At(p)} after {ClanLife.L("forageGiveUp")} ticks without getting closer");
            m.Lost[o] = CatRoute.TripsFrom(p).at;
            m.Grab.Reset();
        }

        private static PhysicalObject Weapon(SlugNPCAI ai, Cat cat, Creature target, On.MoreSlugcats.SlugNPCAI.orig_NearestLethalWeapon orig)
        {
            Player p = ai.cat;
            CatMind m = cat.Mind;
            if (SpearOnBack(p) && p.grasps[0] == null) return null;
            long now = p.room.game.clock;
            if (now - m.ArmAt >= CatHunt.W("planEvery") && CatRoute.Trips(p).trips != null)
            {
                m.ArmAt = now;
                float need = 1f / (1f + CatHunt.Spears(p)), top = CatHunt.W("minGain");
                var errand = Errand(p, cat);
                m.ArmSpear = null;
                foreach (PhysicalObject o in CatHunt.Known(cat.Clan, p.room))
                {
                    if (!(o is Spear spear) || o.grabbedBy.Count > 0 || m.Lost.ContainsKey(o) || !p.CanIPickThisUp(o) || !CatRoute.Grabbable(p, o)) continue;
                    var (v, risk) = CatHunt.Weigh(p, cat, CatRoute.GrabTrip(p, o), t => CatHunt.W("spearValue") * CatHunt.Disc(t) * need - errand(o, t), top, 0f);
                    if (v <= top || Claimed(cat, o, v)) continue;
                    m.ArmSpear = spear; top = v; m.ArmH = risk;
                }
                m.ArmWant = m.ArmSpear == null ? 0f : top;
                ClanFavor.Chose(m.ArmSpear, m.ArmWant);
            }
            Spear best = m.ArmSpear;
            return best == null || best.room != p.room || best.grabbedBy.Count > 0 || best.mode == global::Weapon.Mode.OnBack && best != p.spearOnBack?.spear ? null : best;
        }

        private static bool Claimed(Cat cat, PhysicalObject o, float v) => cat.Clan.Cats.Exists(c => c != cat && c.Living && c.Body?.realizedCreature is Player q && q.AI?.grabTarget == o && c.Mind.ArmWant >= v);

        private static System.Func<PhysicalObject, float, float> Errand(Player p, Cat cat)
        {
            ClanLife life = cat.Clan.Life; AbstractRoom here = p.room.abstractRoom;
            if (life.Holds(here).stake <= 0f) return (o, t) => 0f;
            var hold = CatHunt.Hold(cat, p);
            return (o, t) => -life.Rally(here, hold(o, t));
        }

        private static WorldCoordinate? Stand(SlugNPCAI ai, Cat cat)
        {
            ClanLife life = cat.Clan.Life;
            Room room = ai.cat.room;
            if (life.Barrier is AbstractRoom gate && CatHunt.ExitTo(room, gate) is IntVector2 gateDoor)
            {
                if (ai.cat.graphicsModule is PlayerGraphics look) look.LookAtPoint(room.MiddleOfTile(gateDoor), 100f);
                return Followers.Balk(ai, gateDoor, cat.Clan.Cats.IndexOf(cat));
            }
            if (ClanGate.Station(ai, cat) is WorldCoordinate gateSpot) return gateSpot;
            if (Bedding(cat, room) && CatRoute.Bed(cat, room) is IntVector2 bed) return room.GetWorldCoordinate(CatNav.T(bed));
            return null;
        }

        // 放门口会堵门：抱重物时导航不接手，挪不开
        private static bool Blocks(Player p, Cat cat) =>
            cat.Clan.Life.ExitFor(cat, p.room) is IntVector2 door && CatRoute.Graph(p) is CatNav.NavGraph g && CatRoute.Here(p) is IntVector2 at && g.Mouth(door).Contains(at);

        internal static bool Bedding(Cat cat, Room room) => cat.Clan.Life.Now == ClanLife.Mode.Sleep && !cat.Clan.Life.Leaving && cat.Clan.Life.Bed == room.abstractRoom;

        private static WorldCoordinate? Own(SlugNPCAI ai, Cat cat) =>
            cat.Mind.Door is IntVector2 door ? ai.cat.room.GetWorldCoordinate(door) : Stand(ai, cat);

        private const int PlaceWait = 200, WatchedWaitMs = 200;

        // 交接：刚实体化的猫冻住，图和计划一到就按离屏已过的拍数落点；摆好前玩家进不了这间房（Clans 的进房闸门）
        internal static double ThinkMs, PressMs, SettleMs;

        internal static void Settle(Player p, Cat cat)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { SettleNow(p, cat); } finally { SettleMs += sw.Elapsed.TotalMilliseconds; }
        }

        private static void SettleNow(Player p, Cat cat)
        {
            CatMind m = cat.Mind;
            long now = p.room.game.clock;
            bool free = p.Consious && p.grabbedBy.Count == 0 && p.onBack == null && p.AI != null;
            bool watched = now == m.Shown && p.room.game.cameras[0].room == p.room;
            if (free && watched && CatRoute.Await(p, WatchedWaitMs) != null) Think(p.AI, cat);
            if (free && CatRoute.Graph(p) != null) { CatRoute.Drive(p.AI, cat); p.input[0] = new Player.InputPackage(); }
            if (!(free && CatRoute.Place(p, cat, m.From, now - m.Since)))
            {
                if (free && now - m.Shown < PlaceWait) return;
                if (free) RwTerraria.Core.Log.Warn($"clan {cat.Clan.Id}: cat {cat.Seed} got no graph in {p.room.abstractRoom.name} within {PlaceWait} ticks, left where it spawned");
            }
            m.Pending = false;
        }

        private static void Glance(Player p, Cat cat)
        {
            if (!(p.graphicsModule is PlayerGraphics look)) return;
            if (ClanFavor.Friend(cat.Clan, p.room.abstractRoom) is Player you && Random.value < ClanLife.L("friendGlance")) { look.LookAtPoint(you.mainBodyChunk.pos, 80f); return; }
            if (Random.value >= ClanLife.L("glanceChance")) return;
            Player mate = cat.Clan.Cats.Where(c => c != cat && c.Living).Select(c => c.Body?.realizedCreature as Player)
                .FirstOrDefault(q => q?.room == p.room && Custom.DistLess(q.firstChunk.pos, p.firstChunk.pos, ClanLife.L("shareRange") * Tile));
            if (mate != null) look.LookAtPoint(mate.firstChunk.pos, 80f);
        }

        private static void Press(SlugNPCAI ai, Cat cat)
        {
            Player p = ai.cat;
            CatMind m = cat.Mind;
            if (p.room == null || ai.creature.controlled || p.onBack != null) return;
            Tidy(ai, cat);
            if (CatNav.NavWalker.Caught(p) && CatRoute.Drive(ai, cat)) return;
            if (m.Melee != CatMelee.Kind.None) { CatMelee.Drive(ai, cat); return; }
            bool eat = m.Goal == Goal.Eat && ai.HasEdible();
            if (m.Goal != Goal.Refuge) m.Refuge = null;
            else if (m.Refuge == null || CatRoute.TripsFrom(p).at != m.RefugeAt) { m.Refuge = CatRoute.Retreat(p).node ?? m.Refuge; m.RefugeAt = CatRoute.TripsFrom(p).at; }
            if (m.Door is IntVector2 door && p.shortcutDelay < 1 && !p.enteringShortCut.HasValue && CatRoute.Reached(p, CatRoute.DoorKey(door)))
                p.enteringShortCut = door;
            bool pup = p.slugOnBack?.HasASlug == true;
            if (ai.grabTarget is PhysicalObject want && !pup && CatRoute.CanGrab(p, want) && Take(p, cat, want)) { ai.grabTarget = null; p.input[0] = new Player.InputPackage(); return; }
            CatRoute.Drive(ai, cat);
            if (m.Goal != Goal.Job && ai.grabTarget == null && (CatRoute.Arrived(p) || CatRoute.Settled(p))) Posture(ai, p);
            if ((eat || m.Goal == Goal.Rest) && !p.inShortcut && (CatRoute.Settled(p) || eat && Held(ai)?.heavy == true))
            {
                p.input[0] = new Player.InputPackage { pckp = eat };
                return;
            }
            if (cat.Adult && m.Goal == Goal.Job) Throw(p, cat);
            if (p.input[0].x != 0 || p.input[0].y != 0 || p.input[0].jmp || p.input[0].thrw || ai.HasEdible() || pup) p.input[0].pckp = false;
        }

        private static void Posture(SlugNPCAI ai, Player p)
        {
            float energy = ai.creature.personality.energy;
            if (Random.value < Mathf.Lerp(0f, 0.01f, Mathf.InverseLerp(0.35f, 0f, energy))) p.standing = false;
            else if (Random.value < Mathf.Lerp(0f, 0.01f, Mathf.InverseLerp(0.65f, 1f, energy))) p.standing = true;
        }

        private static void Throw(Player p, Cat cat)
        {
            CatMind m = cat.Mind;
            Creature target = CatHunt.Target(cat, p.room);
            Player.InputPackage i = p.input[0];
            i.thrw = false;
            if (m.HoldTicks > 0) { m.HoldTicks--; if (i.x == -m.HoldDir) i.x = 0; }
            else if (target != null && !CatHunt.Bare(target) && Wield(p, cat) is Arm w && w != Arm.Melee && (p.grasps[0]?.grabbed is Spear || p.grasps[0]?.grabbed is Rock && w == Arm.Rock) && !p.input[1].thrw)
            {
                int dir = CatHunt.Shot(p, false, target);
                Chase(p, m, target, dir != 0 || m.Crouch > 0);
                if (dir != 0)
                {
                    i.x = dir; i.thrw = true;
                    m.HoldDir = dir; m.HoldTicks = HoldAfterThrow; m.Crouch = 0;
                }
                else if (m.Crouch > 0 || p.bodyMode == Player.BodyModeIndex.Stand && CatHunt.Shot(p, true, target) != 0)
                {
                    if (m.Crouch == 0) m.Crouch = CrouchTicks;
                    m.Crouch--;
                    i.x = 0; i.y = p.standing && p.input[1].y == -1 ? 0 : -1;
                }
            }
            else m.Crouch = 0;
            p.input[0] = i;
        }

        private const int HoldAfterThrow = 4, CrouchTicks = 8;

        private static void Chase(Player p, CatMind m, Creature t, bool line)
        {
            if (m.ChaseOf != t) { m.ChaseOf = t; m.ChaseTicks = 0; }
            if (line) { m.ChaseTicks = 0; return; }
            if (++m.ChaseTicks < ClanLife.L("forageGiveUp")) return;
            RwTerraria.Core.Log.Warn($"CatBrain: {p.abstractCreature.ID} chased {t.abstractCreature.ID} {ClanLife.L("forageGiveUp")} ticks without a line of fire");
            m.ChaseTicks = 0;
        }

        internal static event System.Action<Player, Creature> Threw;
        internal static event System.Action<Player, Creature, PhysicalObject, (float harm, int chunk, int stun)> Landed;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<global::Weapon, Shot> Flying = new System.Runtime.CompilerServices.ConditionalWeakTable<global::Weapon, Shot>();
        private sealed class Shot { internal Player By; internal Creature At; }

        private static void HookThrows()
        {
            // 出手后原版还会改速度，等整个 ThrowObject 走完才是投出去的样子
            On.Player.ThrowObject += (orig, self, grasp, eu) =>
            {
                var w = self.grasps[grasp]?.grabbed as global::Weapon;
                Cat cat = w != null && self.room != null ? Clans.CatOf(self.abstractCreature) : null;
                CatThrow.Shot? guess = cat != null && Clans.Tracing ? CatThrow.Start(self.room, CatThrow.Kit.Of(self, w is Spear, w as Spear), CatThrow.Body.Of(self), self.input[0].x) : null;
                orig(self, grasp, eu);
                if (cat == null || w.mode != global::Weapon.Mode.Thrown || w.thrownBy != self) return;
                Creature t = CatHunt.Target(cat, self.room);
                Flying.Remove(w); Flying.Add(w, new Shot { By = self, At = t });
                if (Clans.Tracing) cat.Mind.ThrowCheck = guess is CatThrow.Shot g
                    ? $"核 向{g.Dir.x};{g.Dir.y}/{w.throwDir.x};{w.throwDir.y} 位差{Vector2.Distance(g.Pos, w.firstChunk.pos):0.0} 速差{Vector2.Distance(g.Vel, w.firstChunk.vel):0.00}"
                    : "核 估为不投";
                Threw?.Invoke(self, t);
            };
            // 同一拍可能先撞墙停下再打中，等这拍走完还没打中才算落空
            On.Weapon.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.mode != global::Weapon.Mode.Thrown && Flying.TryGetValue(self, out _)) Land(self, null);
            };
            On.Creature.Violence += (orig, self, src, dir, ch, app, type, dmg, stun) =>
            {
                float was = Health(self);
                orig(self, src, dir, ch, app, type, dmg, stun);
                if (src?.owner is global::Weapon w) Land(w, self, (was - Health(self), ch?.index ?? -1, self.stun));
            };
            // 蜥蜴的 Violence 不调 base，要单独挂
            On.Lizard.Violence += (orig, self, src, dir, ch, app, type, dmg, stun) =>
            {
                float was = Health(self), jaw = self.JawOpen;
                Vector2 face = (self.bodyChunks[0].pos - self.bodyChunks[2].pos).normalized;
                orig(self, src, dir, ch, app, type, dmg, stun);
                if (src?.owner is global::Weapon w) { Hurt = Clans.Tracing && dir is Vector2 d ? $"实 来{d.normalized.x:0.00};{d.normalized.y:0.00} 朝{face.x:0.00};{face.y:0.00} 嘴{jaw:0.00}" : ""; Land(w, self, (was - Health(self), ch?.index ?? -1, self.stun)); Hurt = ""; }
            };
        }

        private static float Health(Creature c) => c.State is HealthState h ? h.health : float.NaN;

        internal static string Hurt = "";

        private static void Land(global::Weapon w, PhysicalObject hit, (float harm, int chunk, int stun) got = default)
        {
            if (!Flying.TryGetValue(w, out Shot s)) return;
            Flying.Remove(w);
            Landed?.Invoke(s.By, s.At, hit, got);
        }

        internal static float ThrowRest(Player p)
        {
            bool gourmand = p.SlugCatClass == MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Gourmand;
            float a = gourmand ? 1f : Mathf.Min(1f, p.aerobicLevel + 0.75f / 9f);
            return gourmand || a >= 1f && (p.Malnourished || p.Wounded) ? Recover(a, gourmand, p.Malnourished) : 0f;
        }

        // 静止比走动恢复快：歇的收益是累着的时间缩短省下的险
        private static (Goal g, float v, float h) RestWorth(Player p, Cat cat)
        {
            float step = CatHunt.W("restStep"), a = p.aerobicLevel;
            bool gourmand = p.SlugCatClass == MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Gourmand;
            float still = a - Fatigue.Rest(a, gourmand, false, false, p.Malnourished), walk = a - Fatigue.Rest(a, gourmand, true, false, p.Malnourished);
            float saved = walk > 0f ? step * (still / walk - 1f) : 0f;
            float rate = CatHunt.Stay(p, cat, CatHunt.W("horizon")).h / Peril.Ahead;
            var (h, v) = CatHunt.Stay(p, cat, step);
            return (Goal.Rest, -v + cat.Clan.Life.Rally(p.room.abstractRoom, step) + (CatHunt.W("tiredRisk") - 1f) * rate * saved, h);
        }

        internal static float Recover(float a, bool gourmand, bool malnourished)
        {
            int n = 0;
            for (; a > ClanLife.L("restedAt") && n < 2000; n++) a = Fatigue.Rest(a, gourmand, false, false, malnourished);
            return n;
        }

        internal static bool Tired(Player p) => p.gourmandExhausted || p.exhausted || p.lungsExhausted;

        private static float EatTicks(Player p) => System.Array.Exists(p.grasps, g => g?.grabbed is Creature && !(g.grabbed is IPlayerEdible))
            ? (p.eatMeat < 48 ? 48 - p.eatMeat : 15 - (p.eatMeat - 48) % 15)
            : Mathf.Max(1, p.eatCounter);

        // 重物不拖着走，原地抓着吃
        internal static bool Heavy(Player p, PhysicalObject o) => p.HeavyCarry(o);

        internal static (PhysicalObject food, bool heavy)? Held(SlugNPCAI ai) =>
            ai.cat.grasps.Select(g => g?.grabbed).FirstOrDefault(o => o != null && ai.WantsToEatThis(o)) is PhysicalObject f ? (f, Heavy(ai.cat, f)) : ((PhysicalObject, bool)?)null;

        internal static bool Edible(SlugNPCAI ai, PhysicalObject o) => !CatHunt.Spared(o) && (o is IPlayerEdible e && e.Edible || o is Creature c && c.dead && ai.TheoreticallyEatMeat(c, false));

        internal enum Arm { None, Rock, Melee, Fetch, Spear }

        internal static Arm Arms(Player p) => HasSpear(p) || SpearOnBack(p) ? Arm.Spear : p.AI?.NearestLethalWeapon(p) is Spear ? Arm.Fetch
            : CatMelee.Fit(p) ? Arm.Melee : p.grasps[0]?.grabbed is Rock ? Arm.Rock : Arm.None;

        internal static Arm Wield(Player p, Cat cat) => p.room != null && CatHunt.Fists(cat, p.room) ? Arm.Melee : Arms(p);

        private static bool Armed(Player p) => Arms(p) is Arm a && a != Arm.None && a != Arm.Fetch;

        internal static bool HasSpear(Player p) => System.Array.Exists(p.grasps, g => g?.grabbed is Spear);

        internal static bool SpearOnBack(Player p) => p.spearOnBack?.HasASpear == true;

        private static void Equip(Player p, CatMind m)
        {
            m.Armed = true;
            if (!Clans.CatOf(p.abstractCreature).Adult) return;
            int hand = p.FreeHand();
            if (!HasSpear(p) && hand >= 0) p.SlugcatGrab(NewSpear(p), hand);
            if (p.spearOnBack != null && !p.spearOnBack.HasASpear) p.spearOnBack.SpearToBack(NewSpear(p));
        }

        private static void RecoverBack(Player p)
        {
            foreach (AbstractPhysicalObject.AbstractObjectStick stick in p.abstractCreature.stuckObjects.ToArray())
            {
                if (!(stick is Player.AbstractOnBackStick) || stick.A != p.abstractCreature) continue;
                if (stick.B is AbstractCreature c)
                {
                    if (p.slugOnBack?.slugcat?.abstractCreature == c || c.realizedCreature == null) continue;
                    stick.Deactivate();
                    if (c.realizedCreature is Player pup && pup.room == p.room && p.slugOnBack?.slugcat == null) p.slugOnBack.SlugToBack(pup);
                }
                else if (stick.B.realizedObject is Spear spear && p.spearOnBack != null && !p.spearOnBack.HasASpear)
                {
                    stick.Deactivate();
                    p.spearOnBack.SpearToBack(spear);
                }
            }
        }

        private static Spear NewSpear(Player p)
        {
            var spear = new AbstractSpear(p.room.world, null, p.room.GetWorldCoordinate(p.mainBodyChunk.pos), new EntityID(Clans.Spawner, p.room.game.GetNewID().number), false);
            p.room.abstractRoom.AddEntity(spear);
            spear.RealizeInRoom();
            return (Spear)spear.realizedObject;
        }
    }

    internal static class Fatigue
    {
        internal static float Rest(float aerobic, bool tired, bool moving, bool crawl, bool mal)
        {
            float tiring = 1f + 3f * Mathf.InverseLerp(0.9f, 1f, aerobic), rec = mal ? 1.2f : 1f;
            return aerobic - rec / ((tired ? (crawl ? (moving ? 400f : 125f) : (moving ? 800f : 200f)) : (moving ? 1100f : 400f)) * tiring);
        }

        internal static int Drag(float aerobic, bool exhausted) => exhausted ? (int)Custom.LerpMap(aerobic, 0.7f, 0.4f, 6f, 0f) : (int)Custom.LerpMap(aerobic, 1f, 0.4f, 2f, 0f, 2f);
    }
}
