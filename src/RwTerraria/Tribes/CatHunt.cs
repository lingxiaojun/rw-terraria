using System.Collections.Generic;
using System.Linq;
using MoreSlugcats;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 部族层的分派：把同房各猫打哪只怪、拿哪个食物按净收益贪心派开，并估各种险和投矛命中。
    internal static class CatHunt
    {
        internal sealed class Orders { internal AbstractCreature Prey; internal bool Flee; }
        private static readonly GameTable<Clan, Orders> Forced = new GameTable<Clan, Orders>();
        internal static Orders OrdersOf(Clan clan) => Forced.GetOrCreateValue(clan);

        private const float Tile = CatFoe.Tile;

        internal static float W(string key) => ContentDb.Float(ContentDb.Obj(Roster.Cfg, "hunt"), key, 0f);

        internal static float Disc(float t) => W("reachHalf") / (W("reachHalf") + t);

        internal static float Far(float t) => W("foodHalf") / (W("foodHalf") + t);

        // 营养不良的猫冬眠线就是满格，这段按 starveValue
        internal static float Pip(Cat cat, float s) => s >= cat.Full ? 0f : s >= cat.Need ? W("spareValue") : cat.Need == cat.Full ? W("starveValue") : W("needValue");

        internal static float Pips(PhysicalObject o) => o is Creature c && !(c is IPlayerEdible) ? c.State.meatLeft : (o as IPlayerEdible)?.FoodPoints ?? 0;

        internal static float Feed(Cat cat, Player p, PhysicalObject o) => Feed(cat, o, cat.Stomach, 1f);

        private static float Feed(Cat cat, PhysicalObject o, float s, float part)
        {
            float pips = Gulp(cat, o) * part, v = 0f;
            for (; pips > 0f && s < cat.Full; s++, pips--) v += Mathf.Min(1f, pips) * Pip(cat, s);
            return Weight(cat) * v;
        }

        private static float Gulp(Cat cat, PhysicalObject o) => Pips(o) * (o is Creature && !(o is IPlayerEdible) && cat.Class == MoreSlugcatsEnums.SlugcatStatsName.Gourmand.value ? 0.5f : 1f);

        internal static int Intent(Creature c)
        {
            if (c == null || c.dead || c is Player || c.inShortcut || c.room == null || CreatureHealth.IsCritter(c)) return 0;
            if (c is Scavenger s) return s.AI is ScavengerAI sai && sai.behavior == ScavengerAI.Behavior.Attack && sai.focusCreature?.representedCreature is AbstractCreature fa && Clans.CatOf(fa) != null
                || System.Array.Exists(s.grasps, g => g?.grabbed is Player q && Clans.CatOf(q.abstractCreature) != null) ? 2 : Grudge(s.abstractCreature) ? 1 : 0;
            ArtificialIntelligence ai = c.abstractCreature.abstractAI?.RealAI;
            int most = 0;
            foreach (AbstractCreature a in c.room.abstractRoom.creatures)
            {
                if (!(a.realizedCreature is Player p) || !p.isNPC || p.dead) continue;
                CreatureTemplate.Relationship.Type type = (ai?.tracker != null ? ai.DynamicRelationship(a) : c.Template.CreatureRelationship(a.creatureTemplate)).type;
                if (type == CreatureTemplate.Relationship.Type.Eats || type == CreatureTemplate.Relationship.Type.Attacks) return 2;
                if (type == CreatureTemplate.Relationship.Type.Antagonizes) most = 1;
            }
            // 按静态关系算、不看一时的 Afraid：否则它情绪一翻，全房的险就在 0 和满之间跳
            return Foe(c.abstractCreature) ? 2 : most;
        }

        internal static bool Feared(Clan clan, Creature c) => Intent(c) > 0 || c is Player q && !q.isNPC && !q.dead && q.room != null && ClanFavor.Feared(clan, q);

        internal static bool Hostile(Clan clan, Creature c) => Intent(c) == 2 || c is Player q && !q.isNPC && !q.dead && q.room != null && ClanFavor.Hostile(clan, q);

        internal static bool Foe(AbstractCreature a) => !(MonsterDefs.Of(a)?.Critter ?? false)
            && a.creatureTemplate.CreatureRelationship(CatFoe.Cat).type is CreatureTemplate.Relationship.Type t && (t == CreatureTemplate.Relationship.Type.Eats || t == CreatureTemplate.Relationship.Type.Attacks);

        internal static bool HostileIn(AbstractRoom r, Clan clan)
        {
            bool cats = r.creatures.Exists(a => a.realizedCreature is Player p && p.isNPC && !p.dead);
            return r.creatures.Exists(a => a.state.alive && (cats && a.realizedCreature is Creature c ? Feared(clan, c) : Foe(a)));
        }

        private static bool Grudge(AbstractCreature a) => a.state.socialMemory?.relationShips.Exists(r => r.like < 0f && r.subjectID.spawner == Clans.Spawner) == true;

        // 小针虫不碰：吃、抓它会招来母虫报复
        internal static bool Spared(PhysicalObject o) => o is SmallNeedleWorm;

        private static bool Prey(Clan clan, Creature c) => c != null && !Spared(c) && !c.dead && !(c is Player) && !(c is Scavenger) && !c.inShortcut && (c is IPlayerEdible || c.State.meatLeft > 0)
            && !Caught(clan, c) && !(Followers.Leader(c) is Player lead && !ClanFavor.Hostile(clan, lead));

        private static bool Caught(Clan clan, Creature c) => c is IPlayerEdible e && e.Edible && c.grabbedBy.Exists(g => g.grabber is Player q && Clans.CatOf(q.abstractCreature)?.Clan == clan);

        private static bool Eats(Cat cat, Creature c) => c is IPlayerEdible || cat.Adult;

        internal static CreatureTemplate.Relationship Judge(SlugNPCAI ai, Cat cat, RelationshipTracker.DynamicRelationship rel)
        {
            Creature c = rel.trackerRep?.representedCreature?.realizedCreature;
            Room room = ai.cat.room;
            if (c == null || room == null || c.room != room) return new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Ignores, 0f);
            if (OrdersOf(cat.Clan).Flee && Feared(cat.Clan, c)) return Afraid(1f);
            return new CreatureTemplate.Relationship(Target(cat, room) == c ? CreatureTemplate.Relationship.Type.Eats : CreatureTemplate.Relationship.Type.Ignores, 1f);
        }

        internal static PhysicalObject JobTrace(Cat cat, Room room) => PlanOf(cat.Clan, room).Targets.TryGetValue(cat, out PhysicalObject job) ? job : null;

        internal static string WhyTrace(Cat cat, Room room)
        {
            Plan q = PlanOf(cat.Clan, room);
            return (q.Prey.Count == 0 ? "" : "猎" + string.Join("/", q.Prey.Select(c => c.abstractCreature.ID.number))) + (q.Targets.ContainsKey(cat) || !q.Why.TryGetValue(cat, out string w) ? "" : " 因" + w)
                + (q.Calc.TryGetValue(cat, out string calc) ? " 算" + calc : "") + NotPrey(cat.Clan, room, q);
        }

        private static string NotPrey(Clan clan, Room room, Plan q)
        {
            var here = clan.Cats.Where(k => k.Living && k.Body?.realizedCreature is Player p && p.room == room).Select(k => (k, (Player)k.Body.realizedCreature)).ToList();
            var eaters = here.Where(x => Wants(clan, x.Item1, x.Item2)).ToList();
            var why = new List<string>();
            foreach (AbstractCreature a in room.abstractRoom.creatures)
            {
                if (!(a.realizedCreature is Creature c) || c.dead || c is Player || c.room != room || q.Prey.Contains(c) || q.Foes.Contains(c)) continue;
                string r = Spared(c) ? "不吃" : c is Scavenger ? "拾荒者" : c.inShortcut ? "管道里" : Caught(clan, c) ? "已到手" : !(c is IPlayerEdible) && c.State.meatLeft <= 0 ? "没肉"
                    : Followers.Leader(c) is Player lead && !ClanFavor.Hostile(clan, lead) ? "跟着玩家" : eaters.Count == 0 ? "没猫要吃"
                    : !eaters.Exists(x => Eats(x.Item1, c)) ? "幼崽不吃肉" : !eaters.Exists(x => Eats(x.Item1, c) && CatRoute.GrabTrip(x.Item2, c) != null) ? "够不着" + string.Join("", eaters.Select(x => $"(点{CatRoute.GrabSpots(x.Item2, c).Count} 程{(CatRoute.Trips(x.Item2).trips is Dictionary<string, Peril.Trip> tr ? CatRoute.GrabSpots(x.Item2, c).Count(tr.ContainsKey).ToString() : "无")})")) : "值为0";
                why.Add($"{c.abstractCreature.creatureTemplate.type.value}{c.abstractCreature.ID.number % 1000}:{r}");
            }
            return why.Count == 0 ? "" : " 不猎" + string.Join("/", why);
        }

        internal static Creature Target(Cat cat, Room room)
        {
            if (cat.Adult && OrdersOf(cat.Clan).Prey?.realizedCreature is Creature prey && prey.room == room) return prey;
            return PlanOf(cat.Clan, room).Targets.TryGetValue(cat, out PhysicalObject job) && job is Creature target && !target.dead && target.room == room
                && (!(cat.Body?.realizedCreature is Player p) || p.room != room || Able(cat, p, target)) ? target : null;
        }

        internal static bool Fists(Cat cat, Room room) => Target(cat, room) != null && PlanOf(cat.Clan, room).Hand.TryGetValue(cat, out var h) && h.melee;

        internal static PhysicalObject Food(Cat cat, Room room) =>
            PlanOf(cat.Clan, room).Targets.TryGetValue(cat, out PhysicalObject job) && !(job is Creature c && !c.dead) && job.room == room && job.grabbedBy.Count == 0 ? job : null;

        // 房里没有行程已算好的族猫时不知道，报 -1
        internal static float Seen(Clan clan, Room room) { Plan q = PlanOf(clan, room); return q.Fed.Count == 0 ? -1f : q.Pips; }

        internal static string FoodTrace(Clan clan, Room room) { Plan q = PlanOf(clan, room); return $"手里{q.Held:0.00} 记份{q.Pips:0.#} {q.Foods}"; }

        internal static string Expected(Cat cat, Room room) => Plans.TryGetValue(room, out var ps) && ps.TryGetValue(cat.Clan, out Plan q) && q.Expect.TryGetValue(cat, out string s) ? s : "预-";

        internal static PhysicalObject Assigned(Cat cat, Room room) => Plans.TryGetValue(room, out var ps) && ps.TryGetValue(cat.Clan, out Plan q) && q.Targets.TryGetValue(cat, out PhysicalObject t) ? t : null;

        internal static (long at, bool fight, bool leave, bool blind, float stay)? Brief(Clan clan, Room room) =>
            Plans.TryGetValue(room, out var ps) && ps.TryGetValue(clan, out Plan q) ? (q.At, q.Fight, clan.Life.Leaving, q.Blind || q.Pending, q.Stay) : ((long, bool, bool, bool, float)?)null;

        internal static bool Fighting(Clan clan) => clan.Life.Anchor?.realizedRoom is Room room && Plans.TryGetValue(room, out var ps) && ps.TryGetValue(clan, out Plan q) && q.Fight;

        private static CreatureTemplate.Relationship Afraid(float intensity) => new CreatureTemplate.Relationship(CreatureTemplate.Relationship.Type.Afraid, intensity);

        private sealed class Plan
        {
            internal long At, Seen;
            internal bool Fight, Blind, Pending;
            internal float Stay, Held, Pips; internal string Foods = ""; internal List<Option> Larder = new List<Option>(); internal HashSet<Cat> Fed = new HashSet<Cat>(); internal List<PhysicalObject> Items = new List<PhysicalObject>();
            internal HashSet<Creature> Foes = new HashSet<Creature>();
            internal readonly Dictionary<Cat, PhysicalObject> Targets = new Dictionary<Cat, PhysicalObject>();
            internal readonly Dictionary<Cat, Dictionary<Creature, HashSet<string>>> Spots = new Dictionary<Cat, Dictionary<Creature, HashSet<string>>>();
            internal readonly Dictionary<Cat, float> Duty = new Dictionary<Cat, float>();
            internal List<Creature> Prey = new List<Creature>(); internal readonly Dictionary<Cat, string> Why = new Dictionary<Cat, string>(), Calc = new Dictionary<Cat, string>();
            internal readonly Dictionary<Cat, (float alt, float h)> Of = new Dictionary<Cat, (float, float)>();
            internal readonly Dictionary<(Cat, Creature), float> Contact = new Dictionary<(Cat, Creature), float>();
            internal readonly Dictionary<Cat, System.Threading.Tasks.Task<List<Res>>> Next = new Dictionary<Cat, System.Threading.Tasks.Task<List<Res>>>();
            internal readonly Dictionary<Cat, List<Res>> Got = new Dictionary<Cat, List<Res>>();
            internal readonly Dictionary<Cat, Basis> Basis = new Dictionary<Cat, Basis>();
            internal readonly Dictionary<Cat, float> Kill = new Dictionary<Cat, float>(), Edge = new Dictionary<Cat, float>();
            internal readonly Dictionary<Cat, string> Expect = new Dictionary<Cat, string>();
            internal readonly Dictionary<Cat, (bool melee, HeadShield.Result part)> Hand = new Dictionary<Cat, (bool, HeadShield.Result)>();
        }

        private sealed class Basis
        {
            internal string At; internal CatBrain.Arm Arm; internal bool Melee; internal int Spears; internal Peril Peril; internal List<Creature> Foes;
            internal bool Same(Basis o) => o != null && o.At == At && o.Arm == Arm && o.Melee == Melee && o.Spears == Spears && (Peril?.Same(o.Peril) ?? o.Peril == null) && o.Foes.SequenceEqual(Foes);
        }

        private sealed class Job
        {
            internal PhysicalObject Of; internal Creature C => Of as Creature;
            // Stake 为 NaN 是不变
            internal float Meat, Value, Saves, Deadline = float.MaxValue, Stake = float.NaN; internal System.Func<float, float> Late;
            internal Player Victim;
            internal List<(IntVector2 at, float t)> Path;
        }

        private struct Option { internal bool Melee; internal HeadShield.Result Part; internal List<(float a, float h, float loose)> Shots; internal CatFoe.Blow Blow; internal Cat Cat; internal Player Body; internal Job T; internal float P, Eat, Worth, Risk, H, Base, Wv, Alt, Leave, Fire, Hit, Kill, Stun, Due; internal long Clock; internal string Spot; internal IntVector2 At; internal Peril Peril; internal Peril.Trip? Trip, Fetch; internal IntVector2 FetchAt; internal float Go; internal (Peril.Trip trip, IntVector2 at, float leave)? Then; internal string Why;
            internal float Cost => Base + Risk - Alt;
        }

        private const float Tie = 1e-3f;
        private static bool Better(float v, float h, float top, float topH) => v > top + Tie || v > top - Tie && h < topH;

        private static readonly GameTable<Room, Dictionary<Clan, Plan>> Plans = new GameTable<Room, Dictionary<Clan, Plan>>();

        internal static double AssignMs, WithoutMs, AllotMs, ComputeMs, SpotsMs, ThenMs; internal static int Computes, Thens, Cands, Withouts;
        private static void Add(ref double into, System.Diagnostics.Stopwatch sw) { lock (Plans) into += sw.Elapsed.TotalMilliseconds; }
        private static readonly HashSet<(Clan, Room)> Assigning = new HashSet<(Clan, Room)>();

        private static Plan PlanOf(Clan clan, Room room)
        {
            Dictionary<Clan, Plan> plans = Plans.GetOrCreateValue(room);
            long now = room.game.clock;
            bool had = plans.TryGetValue(clan, out Plan old);
            if (had && now - old.At < W("planEvery"))
            {
                if (old.Seen == now) return old;
                old.Seen = now;
                if (Foes(clan, room).SetEquals(old.Foes)) return old;
            }
            // 房间的值和本房进食计划互相读：重算当中再来读的给上一份
            if (!Assigning.Add((clan, room))) return had ? old : new Plan();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Plan plan;
            try { plan = Assign(clan, room, had ? old : null); }
            finally { Assigning.Remove((clan, room)); }
            AssignMs += sw.Elapsed.TotalMilliseconds;
            plan.At = now;
            plans[clan] = plan;
            return plan;
        }

        private static HashSet<Creature> Foes(Clan clan, Room room) =>
            new HashSet<Creature>(room.abstractRoom.creatures.Select(a => a.realizedCreature).Where(c => c?.room == room && Hostile(clan, c)));

        private static Plan Assign(Clan clan, Room room, Plan last)
        {
            var plan = new Plan { Foes = Foes(clan, room) };
            List<(Cat cat, Player p)> here = clan.Cats.Where(k => k.Living && k.Body?.realizedCreature is Player q && q.room == room && !q.inShortcut)
                .Select(k => (k, (Player)k.Body.realizedCreature)).ToList();
            plan.Fed = new HashSet<Cat>(here.Where(x => x.p.AI != null && CatRoute.Trips(x.p).trips != null).Select(x => x.cat));
            var eaters = here.Where(x => Wants(clan, x.cat, x.p)).ToList();
            List<Creature> near = plan.Foes.ToList();
            plan.Prey = room.abstractRoom.creatures.Select(a => a.realizedCreature).Where(c => c?.room == room && !plan.Foes.Contains(c) && Prey(clan, c) && Meat(c, eaters) > 0f).ToList();
            near.AddRange(plan.Prey);
            foreach (Creature c in near) if (!(c is Player)) CatFoe.Mobility(c);
            var sheltered = new Dictionary<Cat, (float h, float v)>();
            (float h, float v) Shel(Cat k, Player q) => sheltered.TryGetValue(k, out var x) ? x : sheltered[k] = Sheltered(q, k);
            List<Job> threats = near.Select(c => Assess(clan, c, here, eaters, plan, last)).ToList();
            plan.Blind = threats.Count > 0 && here.Exists(x => x.cat.Adult && CatRoute.Trips(x.p).trips == null && CatRoute.Building(x.p));
            bool same = last != null && last.Foes.SetEquals(plan.Foes);

            var options = new List<Option>();
            foreach ((Cat cat, Player p) in threats.Count == 0 ? new List<(Cat, Player)>() : here)
            {
                List<Res> got = null;
                if (same && last.Next.TryGetValue(cat, out var job))
                {
                    if (!job.IsCompleted) plan.Next[cat] = job;
                    else if (job.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) got = job.Result;
                }
                if (got == null && last != null && last.Got.TryGetValue(cat, out var kept)) got = kept;
                var fits = threats.Where(t => Able(cat, p, t.C)).ToList();
                if (got != null && fits.Count > 0) plan.Got[cat] = got;
                var basis = new Basis { At = CatRoute.Start(p)?.node, Arm = CatBrain.Arms(p), Melee = CatMelee.Fit(p), Spears = Spears(p), Peril = CatRoute.Trips(p).peril, Foes = fits.Select(t => t.C).ToList() };
                Basis was = last != null && last.Basis.TryGetValue(cat, out Basis b) ? b : null;
                plan.Basis[cat] = got != null && basis.Same(was) ? was : basis;
                if (!plan.Next.ContainsKey(cat) && fits.Count > 0 && (got == null || !basis.Same(was)) && Prepare(cat, p, fits) is Ask ask) plan.Next[cat] = NavThreads.Run(() => Compute(ask));
                var spots = plan.Spots[cat] = new Dictionary<Creature, HashSet<string>>();
                foreach (Job t in fits)
                {
                    Res r = got?.Find(x => x.C == t.C) ?? default;
                    if (got == null || r.C == null) plan.Why[cat] = "没估完";
                    else if (!r.Has) plan.Why[cat] = "没站位";
                    if (got == null || r.C == null)
                    {
                        plan.Pending = true;
                        continue;
                    }
                    if (!r.Has) continue;
                    var o = new Option { Cat = cat, Body = p, T = t, P = r.P, Base = r.Cost - r.Risk, Wv = Weight(cat) * Aversion(cat), Alt = Shel(cat, p).v * Aversion(cat), H = r.H, Due = r.Due, Spot = r.Spot, At = r.At,
                        Shots = r.Shots, Blow = r.Blow, Clock = r.Clock, Leave = r.Leave, Fire = r.Fire, Hit = r.Hit, Kill = r.Kill, Stun = r.Stun, Melee = r.Melee, Part = r.Part, Then = r.Then, Peril = CatRoute.Trips(p).peril, Trip = r.Trip, Fetch = r.Fetch, FetchAt = r.FetchAt, Go = r.Go };
                    options.Add(Rerisk(o, Enumerable.Empty<Option>(), o.Kill)); spots[t.C] = new HashSet<string>(r.Spots);
                }
            }
            var meals = FoodJobs(clan, room, here, plan, Shel);
            // 手里正要吃的也算本房吃到的，捡起来到吃完之间族群的账才不跳
            foreach ((Cat cat, Player p) in here)
                if (p.AI != null && p.grasps.Select(g => g?.grabbed).FirstOrDefault(o => o != null && p.AI.WantsToEatThis(o)) is PhysicalObject held) plan.Held += Feed(cat, p, held);
            options.AddRange(meals);
            var allot = System.Diagnostics.Stopwatch.StartNew();
            Allot(plan, options, last, clan.Life, room.game.clock);
            AllotMs += allot.Elapsed.TotalMilliseconds;
            if (Clans.Tracing) foreach (var g in options.Where(o => !plan.Targets.ContainsKey(o.Cat)).GroupBy(o => o.Cat)) plan.Why[g.Key] = $"不值(最高{g.Max(o => Gain(o, 1f)):0.00}{(plan.Edge.TryGetValue(g.Key, out float edge) ? $" 加入{edge:0.00}" : "")})";
            if (Clans.Tracing) foreach (var g in options.Where(o => o.T.C != null && !o.T.C.dead).GroupBy(o => o.Cat))
                plan.Calc[g.Key] = string.Join(" ", g.Select(o => $"[{o.T.C.abstractCreature.ID.number} {(o.Melee ? "近" : o.Part == HeadShield.Result.Shield ? "投盾" : o.Part == HeadShield.Result.Mouth ? "投嘴" : "投")}值{Gain(o, 1f):0.00}=(肉{o.T.Meat:0.00}+除{o.T.Value:0.00}−救{o.T.Saves:0.00}×(1−急{o.Due:0.00}) 后族值{o.T.Stake:0.00})×中{o.P:0.00}−代{o.Cost:0.00}(底{o.Base:0.00} 险{o.Risk:0.00}/{o.Leave:0}拍 躲{o.Alt:0.00}){(string.IsNullOrEmpty(o.Why) ? "" : " 分" + o.Why.Trim())}]")) + (plan.Kill.TryGetValue(g.Key, out float kk) ? $" 合打死{kk:0.00}" : "");
            Spread(plan);
            foreach (var kv in plan.Targets) if (!(kv.Value is Creature c && !c.dead)) ClanFavor.Chose(kv.Value, plan.Duty[kv.Key]);
            plan.Fight = plan.Targets.Values.Any(t => t is Creature c && !c.dead);
            // 没算完时整份沿用上一份，不只沿用打不打
            if ((plan.Blind || plan.Pending) && last != null && last.Fight)
            {
                plan.Targets.Clear(); plan.Duty.Clear(); plan.Of.Clear(); plan.Hand.Clear();
                foreach (var kv in last.Hand) plan.Hand[kv.Key] = kv.Value;
                foreach (var kv in last.Expect) plan.Expect[kv.Key] = kv.Value;
                foreach (var kv in last.Targets) plan.Targets[kv.Key] = kv.Value;
                foreach (var kv in last.Duty) plan.Duty[kv.Key] = kv.Value;
                foreach (var kv in last.Of) plan.Of[kv.Key] = kv.Value;
                foreach (var kv in last.Spots) if (!plan.Spots.ContainsKey(kv.Key)) plan.Spots[kv.Key] = kv.Value;
                plan.Stay = last.Stay; plan.Fight = true;
            }
            return plan;
        }

        private static void Spread(Plan plan)
        {
            var taken = new Dictionary<Creature, HashSet<string>>();
            foreach (var kv in plan.Targets)
            {
                if (!(kv.Value is Creature c) || !plan.Spots.TryGetValue(kv.Key, out var by) || !by.TryGetValue(c, out var set)) continue;
                if (!taken.TryGetValue(c, out var used)) taken[c] = used = new HashSet<string>();
                if (!set.IsSubsetOf(used)) set.ExceptWith(used);
                used.UnionWith(set);
            }
        }

        private static List<Option> FoodJobs(Clan clan, Room room, List<(Cat cat, Player p)> here, Plan plan, System.Func<Cat, Player, (float h, float v)> shel)
        {
            var foods = Known(clan, room).Where(o => o.grabbedBy.Count == 0 && !(o is Creature c && !c.dead)).ToList();
            var offered = new Dictionary<PhysicalObject, float>();
            var jobs = new Dictionary<PhysicalObject, Job>();
            var options = new List<Option>();
            float gain = W("minGain");
            var dbg = new Dictionary<PhysicalObject, System.Text.StringBuilder>();
            void Note(PhysicalObject o, Cat c, string s) { if (!Clans.Tracing) return; if (!dbg.TryGetValue(o, out var sb)) dbg[o] = sb = new System.Text.StringBuilder(); sb.Append($" {c.Class[0]}{s}"); }
            foreach ((Cat cat, Player p) in here)
            {
                if (p.AI == null || CatRoute.Trips(p).trips == null) continue;
                bool wants = Wants(clan, cat, p);
                foreach (PhysicalObject o in foods)
                {
                    if (!CatBrain.Edible(p.AI, o)) { Note(o, cat, "不可吃"); continue; }
                    if (cat.Mind.Lost.ContainsKey(o) || !CatRoute.Grabbable(p, o)) { Note(o, cat, "够不着"); continue; }
                    if (!(CatRoute.GrabTrip(p, o) is var (node, trip))) { Note(o, cat, "没路"); continue; }
                    bool want = wants && p.AI.WantsToEatThis(o);
                    float feed = Feed(cat, p, o);
                    var (net, risk) = Weigh(p, cat, (node, trip), t => feed * Far(t), want ? float.MinValue : gain, Chew(cat, p, o));
                    if (Clans.Tracing) Note(o, cat, $"{(want ? "想" : wants ? "原版不想" : Busy(clan, cat, p) ? "忙" : "不饿")}{net:0.00}");
                    if (net > gain) offered[o] = Mathf.Max(offered.TryGetValue(o, out float v) ? v : 0f, net);
                    if (!jobs.TryGetValue(o, out Job j)) jobs[o] = j = new Job { Of = o };
                    float worth = feed * Far(trip.Ticks);
                    var meal = new Option { Cat = cat, Body = p, T = j, P = 1f, Eat = Share(cat, p, o), Worth = worth, Risk = worth - net, Alt = shel(cat, p).v, H = risk, Leave = trip.Ticks + W("pickTicks") + Chew(cat, p, o), Trip = trip };
                    plan.Larder.Add(meal);
                    if (want) options.Add(meal);
                }
            }
            plan.Pips = offered.Keys.Sum(Pips); plan.Items = foods;
            if (Clans.Tracing) plan.Foods = string.Join(" ", foods.Select(o => $"{o.GetType().Name}@{room.GetTilePosition(o.firstChunk.pos).x},{room.GetTilePosition(o.firstChunk.pos).y}{(offered.ContainsKey(o) ? "(记)" : "")}[{(dbg.TryGetValue(o, out var sb) ? sb.ToString().Trim() : "")}]"));
            return options;
        }

        private static float Chew(Cat cat, Player p, PhysicalObject o) => o is Creature c ? 48f + 15f * Mathf.Max(1f, Share(cat, p, o) * c.State.meatLeft) : 15f * Mathf.Max(1, (o as IPlayerEdible)?.BitesLeft ?? 1);

        private static float Share(Cat cat, Player p, PhysicalObject o) => Share(cat, o, cat.Stomach);

        private static float Share(Cat cat, PhysicalObject o, float s)
        {
            if (!(o is Creature c) || c.State.meatLeft <= 0) return 1f;
            float units = Mathf.Max(1f, cat.Need - s) * (cat.Class == MoreSlugcatsEnums.SlugcatStatsName.Gourmand.value ? 2f : 1f);
            return Mathf.Min(1f, units / c.State.meatLeft);
        }

        private static bool Wants(Clan clan, Cat cat, Player p) => Pip(cat, cat.Stomach) > 0f && p.AI != null && !p.AI.HasEdible() && !Busy(clan, cat, p);

        private static bool Busy(Clan clan, Cat cat, Player p) => p.slugOnBack?.HasASlug == true || cat.Mind.Carry != null || clan.Cats.Exists(c => c.Living && c.Mind.Carry != null && c.Mind.Carry.abstractCreature == cat.Body);

        private static (Cat cat, Player pup)? Bears(Player p) => p.slugOnBack?.slugcat is Player pup && Clans.CatOf(pup.abstractCreature) is Cat pc ? (pc, pup) : ((Cat, Player)?)null;

        internal static bool Bare(Creature c) => c is IPlayerEdible && !c.dead;

        private static float Meat(Creature c, List<(Cat cat, Player p)> eaters) => c is Player || !(c is IPlayerEdible) && c.State.meatLeft <= 0 ? 0f
            : eaters.Where(x => Eats(x.cat, c)).Select(x => CatRoute.GrabTrip(x.p, c) is var (_, t) ? Feed(x.cat, x.p, c) * Far(t.Ticks) : 0f).DefaultIfEmpty(0f).Max();

        private static void Allot(Plan plan, List<Option> options, Plan last, ClanLife life, long now)
        {
            float min = W("minGain");
            float Keep(Option o) => last != null && last.Targets.TryGetValue(o.Cat, out PhysicalObject old) && old == o.T.Of ? o.Cat.Mind.Job.Keep(o.T.Of, o.Alt / Peril.Ahead) : 0f;
            float Mix(Job t, float kill, float a, float b)
            {
                float Seg(System.Func<float, float> late, float cap) => ClanLife.Delay(late, cap, b) - ClanLife.Delay(late, cap, a);
                float now0 = Seg(life.Delayed, life.Stake);
                return float.IsNaN(t.Stake) ? now0 : Mathf.Lerp(now0, Seg(t.Late, t.Stake), kill);
            }

            var cats = options.Select(o => o.Cat).Distinct().ToList();
            var fights = cats.Select(c => options.Where(o => o.Cat == c && o.Eat <= 0f).ToList()).ToList();
            while (fights.Aggregate(1L, (n, f) => n * (f.Count + 1)) > MaxPicks)
            {
                var most = fights.OrderByDescending(f => f.Count).First();
                most.Remove(most.OrderBy(o => Gain(o, 1f)).First());
            }
            var groups = new Dictionary<(Job, int), (float edge, float leave, float kill, float p, List<Option> sent)>();
            (float edge, float leave, float kill, float p, List<Option> sent) Group(Job t, int mask, int[] pick)
            {
                if (groups.TryGetValue((t, mask), out var got)) return got;
                var g = Enumerable.Range(0, cats.Count).Where(i => (mask >> i & 1) != 0).Select(i => fights[i][pick[i]]).ToList();
                g = g.OrderBy(o => o.Fire).ToList();
                float kill = 0f, done = 0f, p = 0f, worth = 0f;
                var sent = new List<Option>();
                for (int k = 1; k <= g.Count; k++)
                {
                    var head = g.GetRange(0, k);
                    kill = Together(head);
                    float now = 1f - (1f - kill) * head.SelectMany(o => o.Shots).Aggregate(1f, (f, s) => f * (1f - s.a * s.loose)), more = (now - done) * Disc(g[k - 1].Fire);
                    p += more; worth += (t.Meat + Rescue(t.Value, t.Saves, g[k - 1].Due)) * more; done = now;
                    sent.Add(Rerisk(g[k - 1], g.GetRange(0, k - 1), kill));
                }
                worth += Again(g, t, sent.Sum(o => o.Cost));
                float edge = worth - sent.Sum(o => o.Cost - Keep(o) + min);
                return groups[(t, mask)] = (edge, g.Max(o => o.Leave), kill, p, sent);
            }
            var jobs = new Job[cats.Count]; var masks = new int[cats.Count]; var lined = new (Job t, float edge, float leave, float p)[cats.Count];
            var order = Comparer<float>.Default;
            // 各目标按首个出手的猫排先后，再按离开早晚稳定排序
            float Total(int[] pick)
            {
                int n = 0;
                for (int i = 0; i < cats.Count; i++)
                {
                    if (pick[i] < 0) continue;
                    Job t = fights[i][pick[i]].T; int k = 0;
                    while (k < n && jobs[k] != t) k++;
                    if (k == n) { jobs[n] = t; masks[n++] = 0; }
                    masks[k] |= 1 << i;
                }
                for (int k = 0; k < n; k++)
                {
                    var g = Group(jobs[k], masks[k], pick);
                    var x = (jobs[k], g.edge, g.leave, g.p); int j = k - 1;
                    for (; j >= 0 && order.Compare(lined[j].leave, x.leave) > 0; j--) lined[j + 1] = lined[j];
                    lined[j + 1] = x;
                }
                float sum = 0f, done = 0f;
                for (int k = 0; k < n; k++)
                {
                    sum += lined[k].edge - Mix(lined[k].t, lined[k].p, done, Mathf.Max(done, lined[k].leave));
                    done = Mathf.Max(done, lined[k].leave);
                }
                return sum;
            }
            var cur = Enumerable.Repeat(-1, cats.Count).ToArray();
            int[] best = (int[])cur.Clone(); float top = 0f;
            void Walk(int i)
            {
                if (i == cats.Count) { float v = Total(cur); if (v > top + Tie) { top = v; best = (int[])cur.Clone(); } return; }
                for (int j = -1; j < fights[i].Count; j++) { cur[i] = j; Walk(i + 1); }
                cur[i] = -1;
            }
            Walk(0);
            if (Clans.Tracing) for (int i = 0; i < cats.Count; i++)
                if (best[i] < 0 && fights[i].Count > 0)
                {
                    var alt = (int[])best.Clone(); float most = float.MinValue;
                    for (int j = 0; j < fights[i].Count; j++) { alt[i] = j; most = Mathf.Max(most, Total(alt) - top); }
                    plan.Edge[cats[i]] = most;
                }
            void Take(Option o, float duty)
            {
                plan.Targets[o.Cat] = o.T.Of;
                if (last != null) o.Cat.Mind.Job.Took(o.T.Of);
                plan.Duty[o.Cat] = duty; plan.Of[o.Cat] = (o.Alt, o.H);
                plan.Hand[o.Cat] = (o.Melee, o.Part);
                if (Clans.Tracing) plan.Expect[o.Cat] = o.Shots == null || o.Shots.Count == 0 ? "" : $"预 估于{o.Clock} 出{o.Clock + o.Fire:0} 位{o.Spot} {(o.Melee ? "近" : "投")}{o.Part} {o.Shots.Count}手 中{o.Shots[0].a:0.00} 伤[{string.Join(" ", o.Shots.Select(s => s.h.ToString("0.00")))}] 成{o.P:0.00} 死{o.Kill:0.00}";
                plan.Stay += duty;
            }
            float done0 = 0f;
            for (int i = 0; i < cats.Count; i++)
            {
                if (best[i] < 0) continue;
                Job t = fights[i][best[i]].T;
                var g = Group(t, Enumerable.Range(0, cats.Count).Where(k => best[k] >= 0 && fights[k][best[k]].T == t).Sum(k => 1 << k), best);
                Option o = g.sent.First(x => x.Cat == cats[i]);
                int had = best[i]; best[i] = -1; float without = Total(best); best[i] = had;
                Take(o, top - without - Keep(o) + min);
                plan.Kill[o.Cat] = g.kill;
                done0 = Mathf.Max(done0, o.Leave);
            }
            var rest = new Dictionary<Job, float>();
            while (true)
            {
                Option pick = default; float gain = min, h0 = float.MaxValue;
                foreach (Option o in options)
                {
                    if (o.Eat <= 0f || plan.Targets.ContainsKey(o.Cat)) continue;
                    float g = Gain(o, rest.TryGetValue(o.T, out float l) ? l : 1f) + Keep(o) - Mix(o.T, 0f, done0, Mathf.Max(done0, o.Leave));
                    if (Better(g, o.H, gain, h0)) { pick = o; gain = g; h0 = o.H; }
                }
                if (pick.Cat == null) break;
                Take(pick, gain - Keep(pick));
                rest[pick.T] = After(pick, rest.TryGetValue(pick.T, out float was) ? was : 1f);
                done0 = Mathf.Max(done0, pick.Leave);
            }
        }

        private const long MaxPicks = 4096;

        private static float Again(List<Option> g, Job t, float cost)
        {
            if (g[0].Blow == null) return 0f;
            var shots = g.SelectMany(o => o.Shots).Select(s => (s.a, s.h)).ToList();
            var live = new List<(float p, float harm)>();
            g[0].Blow.Kill(shots, W("horizon"), 0f, live);
            float held = g.SelectMany(o => o.Shots).Aggregate(1f, (f, s) => f * (1f - s.a * s.loose)), later = (t.Meat + Rescue(t.Value, t.Saves, 0f)) * Disc(g.Max(o => o.Leave));
            var seen = new Dictionary<int, float>();
            float sum = 0f;
            foreach (var (p, harm) in live)
            {
                int b = Mathf.RoundToInt(harm * 100f);
                if (!seen.TryGetValue(b, out float k2)) seen[b] = k2 = g[0].Blow.Kill(shots, W("horizon"), harm);
                sum += p * held * Mathf.Max(0f, later * k2 - cost);
            }
            return sum;
        }

        private static float Together(List<Option> g) => g[0].Blow == null ? 1f - g.SelectMany(o => o.Shots).Aggregate(1f, (f, s) => f * (1f - s.a))
            : g[0].Blow.Kill(g.SelectMany(o => o.Shots).Select(s => (s.a, s.h)).ToList(), W("horizon"));

        private static float After(Option o, float left) => Mathf.Max(0f, left - o.Eat);

        internal static float? Stock(Clan clan, Room room, System.Func<Cat, (float at, IntVector2? door)?> arrive)
        {
            Plan q = PlanOf(clan, room);
            if (q.Fed.Count == 0) return null;
            var ways = q.Larder.Select(o => (cat: o.Cat, of: o.T.Of, trip: o.Trip.Value.Ticks, leave: o.Leave, cost: o.Cost)).ToList();
            var risk = q.Larder.GroupBy(o => o.T.Of).ToDictionary(g => g.Key, g => g.Min(o => o.Cost));
            foreach (Cat c in clan.Cats)
            {
                if (!c.Living || q.Fed.Contains(c) || !(arrive(c) is var (at, door))) continue;
                if (c.Body?.realizedCreature is Player p && p.AI != null && door is IntVector2 d && CatRoute.FromDoor(p, room, d) is System.Func<PhysicalObject, float> grab)
                    foreach (PhysicalObject o in q.Items)
                    {
                        if (!CatBrain.Edible(p.AI, o) || c.Mind.Lost.ContainsKey(o) || !(grab(o) is float t && t < float.MaxValue)) continue;
                        ways.Add((c, o, at + t, t + W("pickTicks") + Chew(c, p, o), risk.TryGetValue(o, out float k) ? k : 0f));
                    }
                else foreach (PhysicalObject o in risk.Keys) ways.Add((c, o, at, 0f, 0f));
            }
            var clock = new Dictionary<Cat, float>(); var belly = new Dictionary<Cat, float>(); var rest = new Dictionary<PhysicalObject, float>();
            float Belly(Cat c) => belly.TryGetValue(c, out float b) ? b : c.Stomach;
            float Clock(Cat c) => clock.TryGetValue(c, out float t) ? t : 0f;
            float Left(PhysicalObject o) => rest.TryGetValue(o, out float l) ? l : 1f;
            float sum = q.Held, min = W("minGain");
            while (true)
            {
                int pick = -1; float best = min, part = 0f;
                for (int i = 0; i < ways.Count; i++)
                {
                    var w = ways[i];
                    float s = Belly(w.cat), share = Mathf.Min(Left(w.of), Share(w.cat, w.of, s));
                    if (share <= 0f) continue;
                    float g = Feed(w.cat, w.of, s, share) * Far(Clock(w.cat) + w.trip) - w.cost;
                    if (g > best) { pick = i; best = g; part = share; }
                }
                if (pick < 0) return sum;
                var x = ways[pick];
                sum += best;
                rest[x.of] = Left(x.of) - part;
                clock[x.cat] = Clock(x.cat) + x.leave;
                belly[x.cat] = Mathf.Min(x.cat.Full, Belly(x.cat) + Gulp(x.cat, x.of) * part);
            }
        }

        // 换主意的统一规则：手上的要被别的超过门槛（minGain + 换一次的代价）才换。
        internal sealed class Commit<T>
        {
            internal T Held { get; private set; }
            private bool has;

            internal float Bar(float rate) => W("minGain") + W("switchTicks") * Mathf.Max(0f, rate);

            internal float Keep(T option, float rate) => has && EqualityComparer<T>.Default.Equals(option, Held) ? Bar(rate) : 0f;

            internal void Took(T option) { Held = option; has = true; }

            internal T Pick(IEnumerable<(T option, float value)> all, float rate)
            {
                var list = all.ToList();
                if (list.Count == 0) return default;
                var eq = EqualityComparer<T>.Default;
                float bar = Bar(rate);
                var best = list.OrderByDescending(x => x.value > float.MinValue && has && eq.Equals(x.option, Held) ? x.value + bar : x.value).First();
                Took(best.option);
                return best.option;
            }
        }

        private static Option Rerisk(Option o, IEnumerable<Option> mates, float kill)
        {
            float from = o.Fire, miss = 1f - o.Hit, stun = o.Stun;
            foreach (Option m in mates) { from = Mathf.Min(from, m.Fire); miss *= 1f - m.Hit; stun = Mathf.Max(stun, m.Stun); }
            Peril.Want = Clans.Tracing; Peril.Shown = null;
            float h;
            try { h = o.Trip is Peril.Trip t && o.Peril != null ? o.Peril.Lives(t, o.At, o.Leave, o.Fetch, o.FetchAt, o.Go, o.Then?.trip, o.Then?.at ?? default, o.Then?.leave ?? 0f, o.T.C, from, 1f - miss, stun, Mathf.Min(kill, 1f - miss)) : o.H; }
            finally { Peril.Want = false; }
            o.Why = Peril.Shown; o.H = h; o.Risk = o.Wv * Peril.Loss(h);
            return o;
        }

        internal static float Duty(Cat cat, Room room) => PlanOf(cat.Clan, room).Duty.TryGetValue(cat, out float d) ? d : 0f;

        // Duty 相对躲着计，加回 Alt 才和其它候选同一基准
        internal static (float v, float h) Worth(Cat cat, Room room)
        {
            Plan q = PlanOf(cat.Clan, room);
            var (alt, h) = q.Of.TryGetValue(cat, out var o) ? o : (0f, 0f);
            float v = q.Duty.TryGetValue(cat, out float d) ? d - alt : 0f;
            return (v, h);
        }

        private static float Rescue(float value, float saves, float due) => value - saves * (1f - due);

        private static float Gain(Option o, float left) => (o.Worth + o.T.Meat + Rescue(o.T.Value, o.T.Saves, o.Due)) * (o.Eat > 0f ? Mathf.Min(1f, left / o.Eat) : left * o.P) - o.Cost;

        internal const float AdultWeight = 1f;

        internal static float Weight(Cat k) => !k.Adult ? W("pupWeight") : k == k.Clan.Lead ? W("chiefWeight") : AdultWeight;

        private static Job Assess(Clan clan, Creature c, List<(Cat cat, Player p)> here, List<(Cat cat, Player p)> eaters, Plan plan, Plan last)
        {
            bool hostile = Hostile(clan, c), held = false; Cat victim = null;
            var t = new Job { Of = c, Meat = Meat(c, eaters), Path = c is Player ? null : CatFoe.Path(c) };
            foreach ((Cat cat, Player p) in here)
            {
                bool holds = CatFoe.Holds(c, p);
                if (!holds && !hostile) continue;
                float contact = holds ? 0f : Peril.ContactOf(c, p) ?? (last != null && last.Contact.TryGetValue((cat, c), out float was) ? was : float.MaxValue);
                plan.Contact[(cat, c)] = contact;
                float rate = Peril.Rate(p, c);
                float due = holds ? CatFoe.Doom(c, p) ?? (t.Path != null ? t.Path[t.Path.Count - 1].t : 0f) : contact < float.MaxValue && rate > 0f ? contact + Mathf.Log(2f) / rate : float.MaxValue;
                if (!holds && (held || due >= t.Deadline)) continue;
                held |= holds; t.Victim = p; t.Deadline = due; victim = cat;
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (hostile || held) (t.Value, t.Stake, t.Late) = clan.Life.Without(c.room, c);
            WithoutMs += sw.Elapsed.TotalMilliseconds; Withouts++;
            if (victim != null) t.Saves = Mathf.Min(t.Value, clan.Life.Saves(victim, t.Victim, c));
            float alive = 1f - CatFoe.DiesAnyway(c, W("horizon"));
            t.Meat *= alive; t.Value *= alive; t.Saves *= alive;
            return t;
        }

        private static float Fetched(System.Func<Vector2, float> cost, Vector2 at)
        {
            float c = cost?.Invoke(at) ?? float.MaxValue;
            return c == float.MaxValue ? 0f : Disc(c);
        }

        internal sealed class Cut { internal Creature Gone; }

        internal static (float h, float v) Stay(Player p, Cat cat, float dwell, Cut cut = null)
        {
            Peril peril = CatRoute.Trips(p).peril;
            long now = p.room.game.clock;
            if (Measure(p, cat, dwell, cut) is var (h, v)) return cut != null ? (h, v) : cat.Mind.Risks[dwell] = (h, v);
            // 量不出时沿用本房最近一次实测：拿旧险表硬算在被拖走时会算出 0
            if (cat.Mind.Risks.TryGetValue(dwell, out var was)) return was;
            if (peril == null) { float u = Unknown(p, cat); return (u, u); }
            float w = Carried(p, cat); IntVector2 at = p.room.GetTilePosition(p.mainBodyChunk.pos);
            return (w * peril.Hold(at, now, dwell), w * peril.StayLoss(at, now, dwell, null));
        }

        internal static float Span(RainWorldGame g) => Mathf.Clamp(g.world.rainCycle.TimeUntilRain, W("horizon"), W("spanMax"));

        private static (float h, float v)? Measure(Player p, Cat cat, float dwell, Cut cut = null) =>
            CatRoute.Start(p) is var (here, t) ? Risk(LoadOf(p, cat), CatRoute.Trips(p).peril, t, Peril.Head(CatRoute.Graph(p), here), p.room.game.clock - t.At + dwell, cut: cut) : ((float, float)?)null;

        internal static string ShelterTrace(Player p, Cat cat)
        {
            if (p.room == null) return "";
            float horizon = W("horizon");
            string stay = Measure(p, cat, horizon) is var (h, _) ? h.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : "";
            string haven = Haven(p, cat, horizon) is var (hh, _) ? hh.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) : "";
            var (node, _) = CatRoute.Retreat(p);
            return $"{stay}|{node}|{haven}|{CatRoute.TripsFrom(p).at}|{CatRoute.RetreatWhy(p)}";
        }

        // 按格距连续估，免得在有、无之间跳
        private static float Unknown(Player p, Cat cat)
        {
            float safe = 1f; Room room = p.room;
            foreach (AbstractCreature a in room.abstractRoom.creatures)
                if (a.state.alive && a.realizedCreature is Creature c && c.room == room && Feared(cat.Clan, c))
                    safe *= 1f - Mathf.Exp(-Vector2.Distance(c.mainBodyChunk.pos, p.mainBodyChunk.pos) / (UnknownNear * Tile));
            return Carried(p, cat) * (1f - safe);
        }

        private const float UnknownNear = 20f;

        internal struct Load { internal float Self, Pup, Heavier; }

        internal static Load LoadOf(Player p, Cat cat) => Bears(p) is var (pc, pup)
            ? new Load { Self = Weight(cat), Pup = Weight(pc), Heavier = p.TotalMass / pup.TotalMass } : new Load { Self = Weight(cat) };

        internal static float Carried(Player p, Cat cat) { Load l = LoadOf(p, cat); return l.Self + l.Pup; }

        private static (float h, float v) Risk(Load l, Peril peril, Peril.Trip t, IntVector2 at, float leave, Peril.Trip? back = null, IntVector2 refuge = default, float until = 0f, Cut cut = null)
        {
            float self = Mathf.Max(0f, peril.Lives(t, at, leave, back, refuge, until, without: cut?.Gone));
            string shown = Peril.Shown;
            float pup = l.Pup > 0f ? peril.Rider(t, at, leave, l.Heavier, 0f, cut?.Gone) : 0f;
            Peril.Shown = shown;
            return (l.Self * self + l.Pup * pup, l.Self * Peril.Loss(self) + l.Pup * Peril.Loss(pup));
        }

        internal static bool Calm(Player p, Cat cat, float dwell) => Stay(p, cat, dwell).h < W("minGain");

        private static (float h, float v)? Haven(Player p, Cat cat, float span, Cut cut = null)
        {
            var (node, _) = CatRoute.Retreat(p);
            var (peril, trips) = CatRoute.Trips(p);
            if (node == null || trips == null || CatRoute.Start(p) == null || !trips.TryGetValue(node, out Peril.Trip t)) return null;
            return Risk(LoadOf(p, cat), peril, t, Peril.Head(CatRoute.Graph(p), node), Mathf.Max(t.Ticks, span), cut: cut);
        }

        internal static (float h, float v) Sheltered(Player p, Cat cat, float span = 0f, Cut cut = null)
        {
            if (span <= 0f) span = W("horizon");
            var stay = Stay(p, cat, span, cut);
            string shown = Peril.Shown;
            if (Haven(p, cat, span, cut) is var (h, v) && h < stay.h) return (h, v);
            Peril.Shown = shown;
            return stay;
        }

        internal static float Shelter(Player p, Cat cat, Cut cut = null) => Sheltered(p, cat, 0f, cut).v;

        internal static bool Doomed(Player p, Cat cat, float h) => h >= Carried(p, cat) * -Mathf.Log(W("minGain"));

        internal static float Fetch(Player p, Cat cat, (string node, Peril.Trip trip)? to, System.Func<float, float> worth, float floor, float dwell = 0f, Cut cut = null) => Weigh(p, cat, to, worth, floor, dwell, cut: cut).v;

        // 要离开本房的传 floor = MaxValue，不算撤回
        internal static (float v, float h) Weigh(Player p, Cat cat, (string node, Peril.Trip trip)? to, System.Func<float, float> worth, float floor, float dwell = 0f, Cut cut = null)
        {
            if (to == null) return (float.MinValue, float.MaxValue);
            var (node, t) = to.Value;
            Peril peril = CatRoute.Trips(p).peril;
            float pick = t.Ticks + W("pickTicks") + dwell, v = worth(t.Ticks);
            NavGraph g = CatRoute.Graph(p); Load l = LoadOf(p, cat); IntVector2 at = Peril.Head(g, node);
            var r = Risk(l, peril, t, at, pick, cut: cut);
            if (cut != null || v - r.v <= floor || !(Back(p, cat, peril, node, t.At, pick) is var (back, refuge, leave))) return (v - r.v, r.h);
            r = Risk(l, peril, t, at, pick, back, refuge, leave);
            return (v - r.v, r.h);
        }

        internal static float Reach(Player p, Cat cat, (string node, Peril.Trip trip)? to, Cut cut = null) => Fetch(p, cat, to, t => 0f, float.MaxValue, 0f, cut) is float go && go > float.MinValue ? go : -Unknown(p, cat);

        internal static (float h, float v) ExitLoss(Cat c, Player q, IntVector2? door, Cut cut = null)
        {
            if (q?.room == null || q.inShortcut || !(door is IntVector2 d)) return (0f, 0f);
            if (CatRoute.Reaches(q, d) == false) return q.isSlugpup && Borne(c, q, d, cut) is var (bh, bv) ? (bh, bv) : (Weight(c) * Sure, Weight(c));
            var (gv, gh) = Weigh(q, c, CatRoute.DoorTrip(q, d), t => 0f, float.MaxValue, 0f, cut: cut);
            return gv > float.MinValue ? (gh, -gv) : Unsure(q, c);
        }

        internal const float Sure = 20f;

        private static (float h, float v) Unsure(Player p, Cat cat)
        {
            float v = Unknown(p, cat), w = Carried(p, cat);
            return (w <= 0f ? 0f : -w * Mathf.Log(Mathf.Max(1f - v / w, Mathf.Exp(-Sure))), v);
        }

        private static (float h, float v)? Borne(Cat pc, Player pup, IntVector2 door, Cut cut = null)
        {
            if (!(CatBrain.Bearer(pc, pup, door).bearer?.Body?.realizedCreature is Player q) || q.room != pup.room || !(Home(q, pup, door) is var (_, _, exit, home, worst)) || !(CatRoute.Trips(q).peril is Peril peril)) return null;
            float h = Weight(pc) * peril.Rider(home, Peril.Head(CatRoute.Graph(q), exit), home.Ticks, 0f, worst / NavWorms.Lethal, cut?.Gone);
            return (h, Weight(pc) * Peril.Loss(h / Weight(pc)));
        }

        private static (string node, Peril.Trip trip, string exit, Peril.Trip home, float worst)? Home(Player q, Player pup, IntVector2 door)
        {
            if (!(CatRoute.GrabTrip(q, pup) is var (node, t)) || !(CatRoute.DoorTrip(q, door) is var (exit, _)) || !(CatRoute.Graph(q) is NavGraph g) || !(Clans.CatOf(q.abstractCreature)?.Mind is CatMind m)) return null;
            Peril peril = CatRoute.Trips(q).peril;
            float pick = t.Ticks + W("pickTicks");
            var rider = new NavCat(pup, q.room); var mouth = CatRoute.Mouth(g, q.room, door);
            (Peril.Trip, float)? Make()
            {
                if (!peril.Along(node, t.At, pick).trips.TryGetValue(exit, out Peril.Trip h)) return null;
                var dose = (worst: 0f, now: 0f);
                foreach (NavEdge e in g.Est(mouth).Route(null, node)) dose = NavWorms.Dose(dose, NavWorms.Carried(e, rider));
                return (h, dose.worst);
            }
            return Later(m, g, "home " + pup.abstractCreature.ID + " " + door, new From { Peril = peril, Node = node }, q.room.game.clock, Make) is var (home, worst) ? (node, t, exit, home, worst) : ((string, Peril.Trip, string, Peril.Trip, float)?)null;
        }

        internal static float? CarryTicks(Player q, Player pup, IntVector2 door) => Home(q, pup, door) is var (_, t, _, home, _) ? t.Ticks + W("pickTicks") + home.Ticks : (float?)null;

        internal static float Carry(Player q, Cat bearer, Player pup, Cat pc, IntVector2 door, float own, float ownTicks)
        {
            if (!(Home(q, pup, door) is var (node, t, exit, home, worst)) || !(CatRoute.DoorTrip(q, door) is var (_, solo))) return float.MinValue;
            Peril peril = CatRoute.Trips(q).peril; NavGraph g = CatRoute.Graph(q);
            float back = Weight(bearer) * Peril.Loss(peril.Lives(home, Peril.Head(g, exit), home.Ticks)) + Weight(pc) * Peril.Loss(peril.Rider(home, Peril.Head(g, exit), home.Ticks, 0f, worst / NavWorms.Lethal));
            ClanLife life = pc.Clan.Life;
            float carry = Fetch(q, bearer, (node, t), s => -back, float.MaxValue), alone = Fetch(q, bearer, CatRoute.DoorTrip(q, door), s => 0f, float.MaxValue);
            if (carry == float.MinValue) return float.MinValue;
            if (own == float.MinValue || alone == float.MinValue) return float.MaxValue;
            return carry + life.Rally(home.Ticks) - (own + alone + life.Rally(Mathf.Max(ownTicks, solo.Ticks)));
        }

        internal sealed class Soon { internal object Stamp; internal System.Threading.Tasks.Task<object> Job; internal object Got; internal long Used; }

        private sealed class From
        {
            internal Peril Peril; internal string Node; internal Load Load;
            public override bool Equals(object o) => o is From x && x.Node == Node && x.Load.Self == Load.Self && x.Load.Pup == Load.Pup && x.Load.Heavier == Load.Heavier && (Peril?.Same(x.Peril) ?? x.Peril == null);
            public override int GetHashCode() => Node?.GetHashCode() ?? 0;
        }

        private static T Later<T>(CatMind m, NavGraph g, string key, From stamp, long now, System.Func<T> make)
        {
            if (m.LaterIn != g) { m.Later.Clear(); m.LaterIn = g; }
            if (now - m.LaterSwept >= W("planEvery"))
            {
                foreach (string k in m.Later.Where(kv => kv.Value.Used < m.LaterSwept && kv.Value.Job == null).Select(kv => kv.Key).ToList()) m.Later.Remove(k);
                m.LaterSwept = now;
            }
            if (!m.Later.TryGetValue(key, out Soon s)) m.Later[key] = s = new Soon();
            s.Used = now;
            for (int k = 0; k < 2; k++)
            {
                if (s.Job != null && s.Job.IsCompleted)
                {
                    if (s.Job.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) s.Got = s.Job.Result;
                    else s.Stamp = null;
                    s.Job = null;
                }
                if (s.Job != null || Equals(s.Stamp, stamp)) break;
                s.Stamp = stamp; s.Job = NavThreads.Run(() => (object)make());
            }
            return s.Got == null ? default : (T)s.Got;
        }

        private static (Peril.Trip trip, IntVector2 at, float leave)? Back(Player p, Cat cat, Peril peril, string node, long at, float start)
        {
            if (peril.Count == 0) return null;
            NavGraph g = CatRoute.Graph(p);
            Load load = LoadOf(p, cat);
            return Later(cat.Mind, g, "back " + node, new From { Peril = peril, Node = node, Load = load }, p.room.game.clock, () => Refuge(load, peril, g, peril.Along(node, at, start).trips) is var (_, t, a, l, _) ? (t, a, l) : ((Peril.Trip, IntVector2, float)?)null);
        }

        internal static (string node, Peril.Trip trip, IntVector2 at, float leave, float h)? Refuge(Load load, Peril peril, NavGraph g, Dictionary<string, Peril.Trip> trips, Dictionary<string, float> risks = null, string here = null, System.Action<string> show = null)
        {
            float horizon = W("horizon");
            var all = trips.Where(kv => g.Out.ContainsKey(kv.Key) && CatRoute.Stops(g, kv.Key)).Select(kv =>
            {
                float leave = Mathf.Max(kv.Value.Ticks, horizon); IntVector2 at = Peril.Head(g, kv.Key);
                float h = peril.Lives(kv.Value, at, leave);
                return (node: kv.Key, trip: kv.Value, at, leave, h, risk: load.Self * Mathf.Max(0f, h) + (load.Pup > 0f ? load.Pup * peril.Rider(kv.Value, at, leave, load.Heavier, 0f) : 0f));
            }).ToList();
            if (risks != null) foreach (var x in all) risks[x.node] = x.risk;
            if (risks != null && here != null && trips.TryGetValue(here, out Peril.Trip t0)) risks[here] = Risk(load, peril, t0, Peril.Head(g, here), Mathf.Max(t0.Ticks, horizon)).h;
            if (all.Count == 0) return null;
            float least = all.Min(x => x.risk) + W("minGain");
            var best = all.Where(x => x.risk <= least).OrderBy(x => x.trip.Ticks).First();
            if (show != null)
            {
                string One((string node, Peril.Trip trip, IntVector2 at, float leave, float h, float risk) x)
                {
                    Peril.Want = true; Peril.Shown = null;
                    try { peril.Lives(x.trip, x.at, x.leave); } finally { Peril.Want = false; }
                    return $"{x.node}:{x.trip.Ticks:0}拍险{x.risk:0.00}[{Peril.Shown?.Trim()}]";
                }
                var listed = all.OrderBy(x => x.risk).Take(3).Concat(all.OrderByDescending(x => x.trip.Ticks).Take(3)).Where(x => x.node != best.node).Distinct().ToList();
                show($"选{One(best)} 候{all.Count}处 " + string.Join(" ", listed.Select(One)));
            }
            return (best.node, best.trip, best.at, best.leave, best.h);
        }

        private static bool Able(Cat cat, Player p, Creature c) =>
            !CatBrain.Tired(p) && p.Consious && p.onBack == null && !p.inShortcut && p.AI != null && !Busy(cat.Clan, cat, p) && (Bare(c) ? !cat.Mind.Lost.ContainsKey(c) : cat.Adult && CatBrain.Arms(p) != CatBrain.Arm.None);


        internal static int Spears(Player p) => p.grasps.Count(g => g?.grabbed is Spear) + (CatBrain.SpearOnBack(p) ? 1 : 0);

        private sealed class Ask
        {
            internal Cat Cat; internal Player P; internal Load Load; internal Room Room; internal Field Field; internal Peril Peril; internal Dictionary<string, Peril.Trip> Trips, Direct; internal NavGraph Graph;
            internal string Here, Aim, FetchNode; internal Peril.Trip Stay; internal Peril.Trip? Fetch; internal IntVector2 FetchAt;
            internal long Clock; internal int Spears; internal float Draw, Rest, Weight, Len, FeetRad, Aerobic, Damage, Tired, Bonus, Negate; internal bool Grabbed, Throw, Melee;
            internal System.Func<Vector2, float> Cost; internal CatThrow.Kit Kit;
            internal readonly List<Mark> Foes = new List<Mark>();
            internal readonly HashSet<IntVector2> Bodies = new HashSet<IntVector2>();
            internal List<(IntVector2 at, Creature c)> Bystanders;
        }

        private sealed class Mark
        {
            internal Creature C; internal IntVector2 Cur; internal Vector2 Pos; internal List<(IntVector2 at, float t)> Path;
            internal float Deadline, Meat, Value, Saves, Drift, Stunned; internal bool Holds, Now, Skip, Bare; internal string Grab; internal HashSet<Creature> Moved; internal IntVector2[] Body; internal CatFoe.Blow Blow, Fists;
        }

        private struct Res { internal Creature C; internal bool Has, Melee; internal HeadShield.Result Part; internal List<(float a, float h, float loose)> Shots; internal CatFoe.Blow Blow; internal float Due, P, Cost, Risk, H, Leave, Fire, Hit, Kill, Stun, Go; internal long Clock; internal string Spot; internal HashSet<string> Spots; internal IntVector2 At; internal Peril.Trip Trip; internal Peril.Trip? Fetch; internal IntVector2 FetchAt; internal (Peril.Trip trip, IntVector2 at, float leave)? Then; }

        private static Ask Prepare(Cat cat, Player p, List<Job> threats)
        {
            var (peril, trips) = CatRoute.Trips(p);
            if (!(CatRoute.Start(p) is var (here, stay))) return null;
            var a = new Ask
            {
                Cat = cat, P = p, Room = p.room, Field = FieldOf(p.room), Peril = peril, Trips = trips, Direct = trips, Graph = CatRoute.Graph(p), Here = here, Aim = cat.Mind.Aim,
                Clock = p.room.game.clock, Load = LoadOf(p, cat), Stay = stay, Spears = Spears(p), Rest = CatBrain.ThrowRest(p), Weight = Weight(cat) * Aversion(cat), Len = Len(p), FeetRad = p.bodyChunks[1].rad, Grabbed = p.grabbedBy.Count > 0, Cost = CatRoute.Costs(p.AI, true)
            };
            CatBrain.Arm arm = CatBrain.Arms(p);
            bool rock = arm == CatBrain.Arm.Rock;
            a.Throw = arm != CatBrain.Arm.Melee && arm != CatBrain.Arm.None;
            a.Melee = CatMelee.Fit(p); a.Negate = p.gourmandAttackNegateTime;
            var weapon = rock ? AbstractPhysicalObject.AbstractObjectType.Rock : AbstractPhysicalObject.AbstractObjectType.Spear;
            a.Damage = rock ? 0.01f : CatFoe.SpearDamage(p); a.Bonus = rock ? 45f : 20f;
            // 美食家投出矛就累，之后的矛按累了的伤害
            a.Tired = !rock && ModManager.MSC && p.SlugCatClass == MoreSlugcatsEnums.SlugcatStatsName.Gourmand ? 0.3f : a.Damage;
            if (rock) a.Spears = 1;
            a.Kit = CatThrow.Kit.Of(p, !rock, p.grasps[0]?.grabbed as Spear);
            if (arm == CatBrain.Arm.Fetch && p.AI.NearestLethalWeapon(p) is Spear w && CatRoute.GrabTrip(p, w) is var to && to != null) { a.Fetch = to.Value.trip; a.FetchNode = to.Value.node; a.FetchAt = Peril.Head(a.Graph, to.Value.node); a.Spears = 1; }
            a.Draw = arm == CatBrain.Arm.Spear && !CatBrain.HasSpear(p) ? 20f : 0f;
            if (a.Melee) a.Bystanders = CatMelee.Bystanders(p.room, cat.Clan, p);
            a.Aerobic = p.aerobicLevel;
            foreach (Job t in threats)
            {
                Creature c = t.C;
                if (Hostile(cat.Clan, c)) foreach (BodyChunk b in c.bodyChunks) a.Bodies.Add(p.room.GetTilePosition(b.pos));

                a.Foes.Add(new Mark
                {
                    C = c, Drift = CatFoe.Speed(c), Stunned = c.stun, Cur = p.room.GetTilePosition(c.mainBodyChunk.pos), Pos = c.mainBodyChunk.pos, Path = t.Path, Deadline = t.Deadline, Meat = t.Meat, Value = t.Value, Saves = t.Saves,
                    Blow = a.Throw ? new CatFoe.Blow(c, p, weapon, t.Victim) : null, Fists = a.Melee ? new CatFoe.Blow(c, p, null, t.Victim) : null, Body = c.bodyChunks.Select(b => p.room.GetTilePosition(b.pos)).ToArray(),
                    Holds = t.Victim != null && CatFoe.Holds(c, t.Victim),
                    Now = a.Grabbed, Skip = a.Grabbed && (!p.grabbedBy.Exists(g => g.grabber == c) || a.Fetch != null), Bare = Bare(c), Grab = Bare(c) ? CatRoute.GrabTrip(p, c)?.node : null,
                    Moved = new HashSet<Creature>(new[] { c, CatFoe.Holding(c) }.Where(x => x != null))
                });
            }
            return a;
        }

        private static List<Res> Compute(Ask a)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return Estimate(a); } finally { Add(ref ComputeMs, sw); System.Threading.Interlocked.Increment(ref Computes); }
        }

        private static List<Res> Estimate(Ask a)
        {
            var list = new List<Res>();
            if (a.Fetch is Peril.Trip f) a.Trips = a.Peril.Along(a.FetchNode, f.At, f.Ticks + W("pickTicks")).trips;
            var cache = new Dictionary<long, List<(string, float, HeadShield.Result[])>>();
            var after = new Dictionary<(string, int), (Peril.Trip, IntVector2, float)?>();
            foreach (Mark m in a.Foes)
            {
                if (m.Skip) { list.Add(new Res { C = m.C }); continue; }
                if (m.Bare) { list.Add(Grab(a, m, after)); continue; }
                cache.Clear();
                Res best = a.Throw ? Throws(a, m, cache, after) : new Res { C = m.C };
                if (a.Melee && Melee(a, m, after) is Res r && r.Has && (!best.Has || Better(Score(m, r), r.H, Score(m, best), best.H))) best = r;
                list.Add(best);
            }
            return list.Select(r => { r.Clock = a.Clock; return r; }).ToList();
        }

        private static float Score(Mark m, Res r) => (m.Meat + Rescue(m.Value, m.Saves, r.Due)) * r.P - r.Cost;

        private static Res Throws(Ask a, Mark m, Dictionary<long, List<(string, float, HeadShield.Result[])>> cache, Dictionary<(string, int), (Peril.Trip, IntVector2, float)?> after)
        {
            float aim = W("aimTicks"), every = W("throwTicks"), go = a.Fetch?.Ticks ?? 0f;
            var cand = new List<(float score, float h, Res r, float spent)>();
            foreach (var (at, when) in Stops(m))
            {
                var spots = m.Now && when == 0f ? new List<(string, float, HeadShield.Result[])> { (a.Here, 1f, new[] { HeadShield.Result.None }) } : ShotSpots(a, m, at, cache);
                foreach (var (k, rate, parts) in spots)
                {
                    HeadShield.Result part = parts.GroupBy(x => x).OrderByDescending(x => x.Count()).ThenBy(x => HeadShield.Mult(x.Key)).First().Key;
                    Peril.Trip trip = k == a.Here && a.Fetch == null ? a.Stay : a.Trips[k];
                    float arrive = trip.Ticks + a.Draw + aim;
                    if (when > 0f && arrive > when + every) continue;
                    float fire = Mathf.Max(arrive, when);
                    bool inTime = fire < m.Deadline;
                    float due = a.Peril.Before(fire, m.Deadline);
                    int shots = when > 0f ? 1 : m.Deadline < float.MaxValue && inTime ? Mathf.Min(a.Spears, 1 + (int)((m.Deadline - fire) / every)) : a.Spears;
                    float aimHit = rate;
                    var hand = Enumerable.Range(0, shots).Select(n => n == 0 ? a.Damage : a.Tired).Select(d => (aimHit, parts.Average(x => m.Blow.Harm(d, x)), m.Holds ? parts.Average(x => m.Blow.Loosen(d, a.Bonus, x)) : 0f)).ToList();
                    float hit = 1f - Mathf.Pow(1f - aimHit, shots), kill = m.Blow.Kill(hand.Select(s => (aimHit, s.Item2)).ToList(), W("horizon")), leave = fire + (shots - 1) * every + a.Rest + W("throwEscape");
                    float stun = parts.Average(x => m.Blow.Stun(a.Damage, a.Bonus, x));
                    float chance = (1f - (1f - kill) * hand.Aggregate(1f, (f, s) => f * (1f - aimHit * s.Item3))) * Disc(fire);
                    float spent = shots * W("spearValue") * (1f - Fetched(a.Cost, a.Room.MiddleOfTile(at))), worth = (m.Meat + Rescue(m.Value, m.Saves, due)) * chance;
                    float h = a.Peril.Lives(trip, Peril.Head(a.Graph, k), leave, a.Fetch, a.FetchAt, go, null, default, 0f, m.C, fire, hit, stun, kill);
                    cand.Add((worth - spent - a.Weight * Peril.Loss(h), h, new Res { C = m.C, Has = true, Due = due, P = chance, Leave = leave, Fire = fire, Hit = hit, Kill = kill, Stun = stun, Part = part, Shots = hand, Blow = m.Blow, Spot = k, At = Peril.Head(a.Graph, k), Trip = trip, Fetch = a.Fetch, FetchAt = a.FetchAt, Go = go }, spent));
                }
            }
            System.Threading.Interlocked.Add(ref Cands, cand.Count);
            int i = Top(cand.Select(x => (x.score, x.h)).ToList());
            if (i < 0) return new Res { C = m.C };
            var (top, _, best, sp) = cand[i];
            var then = Then(a, best.Spot, best.Trip.At, best.Leave, after);
            float hb = then is var (bt, ba, bl) ? a.Peril.Lives(best.Trip, best.At, best.Leave, a.Fetch, a.FetchAt, go, bt, ba, bl, m.C, best.Fire, best.Hit, best.Stun, best.Kill) : cand[i].h;
            float risk = a.Weight * Peril.Loss(hb);
            best.Cost = sp + risk; best.Risk = risk; best.H = hb; best.Then = then;
            best.Spots = new HashSet<string>(cand.Where(x => x.score > top - Tie).Select(x => x.r.Spot)) { best.Spot };
            return best;
        }

        private static Res Grab(Ask a, Mark m, Dictionary<(string, int), (Peril.Trip, IntVector2, float)?> after)
        {
            if (m.Grab == null || !a.Direct.TryGetValue(m.Grab, out Peril.Trip trip)) return new Res { C = m.C };
            float fire = trip.Ticks, due = a.Peril.Before(fire, m.Deadline), leave = fire + W("pickTicks");
            IntVector2 at = Peril.Head(a.Graph, m.Grab);
            var then = Then(a, m.Grab, trip.At, leave, after);
            float h = then is var (bt, ba, bl) ? a.Peril.Lives(trip, at, leave, null, default, 0f, bt, ba, bl, m.C, fire, 1f, 0f, 1f) : a.Peril.Lives(trip, at, leave, null, default, 0f, null, default, 0f, m.C, fire, 1f, 0f, 1f);
            float risk = a.Weight * Peril.Loss(h);
            return new Res { C = m.C, Has = true, Due = due, P = Disc(fire), Cost = risk, Risk = risk, H = h, Leave = leave, Fire = fire, Hit = 1f, Kill = 1f, Shots = new List<(float, float, float)> { (1f, 0f, 0f) }, Then = then, Spot = m.Grab, Spots = new HashSet<string> { m.Grab }, At = at, Trip = trip };
        }

        private static Res Melee(Ask a, Mark m, Dictionary<(string, int), (Peril.Trip, IntVector2, float)?> after)
        {
            var cand = new List<(float score, float h, Res r)>();
            foreach (var kv in a.Trips)
            {
                string k = kv.Key;
                if (!a.Graph.Out.ContainsKey(k) || !CatRoute.Stops(a.Graph, k)) continue;
                Vector2 from = a.Room.MiddleOfTile(NavPose.Tile(k));
                CatMelee.Kind kind = CatMelee.Can(a.Graph.Cat, a.Room, from, k[0] == 'G', m.Pos, Vector2.zero, a.Bystanders, m.C);
                if (kind == CatMelee.Kind.None) continue;
                float fall = kind == CatMelee.Kind.Slam ? CatMelee.Fall(a.Room, from.y - m.Pos.y) : 0f, speed = CatMelee.FallSpeed(a.Room, fall);
                (float damage, float bonus) hit = kind == CatMelee.Kind.Slam ? CatMelee.Slam(from.y - m.Pos.y, speed, speed) : CatMelee.RollHit;
                if (hit.damage <= 0f) continue;
                Peril.Trip trip = kv.Value;
                float fire = Mathf.Max(trip.Ticks + (kind == CatMelee.Kind.Slam ? fall : W("rollRunTicks")), a.Negate);
                float due = a.Peril.Before(fire, m.Deadline);
                HeadShield.Result part = m.Fists.Hit(kind == CatMelee.Kind.Slam ? Vector2.down : new Vector2(Mathf.Sign(m.Pos.x - from.x), 0f), Face(a.Field, m.C, fire, Vector2.zero, null));
                float every = W("rollRunTicks") + RollNegate;
                float harm = m.Fists.Harm(hit.damage, part), loose = m.Holds ? m.Fists.Loosen(hit.damage, hit.bonus, part) : 0f;
                int n = kind == CatMelee.Kind.Slam ? 1 : Mathf.Min(1 + (int)(Mathf.Max(0f, W("horizon") - fire) / every), m.Holds && loose > 0f ? 1 : m.Fists.Enough(harm));
                float kill = m.Fists.Kill(Enumerable.Repeat((1f, harm), n).ToList(), W("horizon"));
                float chance = (1f - (1f - kill) * Mathf.Pow(1f - loose, n)) * Disc(fire);
                float leave = fire + (n - 1) * every + Exhaust(a.Aerobic + n * 0.75f / 9f);
                float stun = m.Fists.Stun(hit.damage, hit.bonus, part);
                float worth = (m.Meat + Rescue(m.Value, m.Saves, due)) * chance;
                float hz = a.Peril.Lives(trip, m.Cur, leave, null, default, 0f, null, default, 0f, m.C, fire, 1f, stun, kill);
                cand.Add((worth - a.Weight * Peril.Loss(hz), hz, new Res { C = m.C, Has = true, Due = due, P = chance, Leave = leave, Fire = fire, Hit = 1f, Kill = kill, Stun = stun, Melee = true, Part = part, Shots = Enumerable.Repeat((1f, harm, loose), n).ToList(), Blow = m.Fists, Spot = k, Spots = new HashSet<string> { k }, At = m.Cur, Trip = trip }));
            }
            int i = Top(cand.Select(x => (x.score, x.h)).ToList());
            if (i < 0) return new Res { C = m.C };
            Res best = cand[i].r;
            var then = Then(a, best.Spot, best.Trip.At, best.Leave, after);
            float hb = then is var (bt, ba, bl) ? a.Peril.Lives(best.Trip, m.Cur, best.Leave, null, default, 0f, bt, ba, bl, m.C, best.Fire, 1f, best.Stun, best.Kill) : cand[i].h;
            best.Cost = best.Risk = a.Weight * Peril.Loss(hb); best.H = hb; best.Then = then;
            return best;
        }

        private static int Top(List<(float score, float h)> c)
        {
            int best = -1;
            for (int i = 0; i < c.Count; i++) if (best < 0 || Better(c[i].score, c[i].h, c[best].score, c[best].h)) best = i;
            return best;
        }

        private static (Peril.Trip trip, IntVector2 at, float leave)? Then(Ask a, string k, long at, float leave, Dictionary<(string, int), (Peril.Trip, IntVector2, float)?> after)
        {
            if (a.Peril.Count == 0) return null;
            var key = (k, Mathf.RoundToInt(leave));
            if (!after.TryGetValue(key, out var got)) { var sw = System.Diagnostics.Stopwatch.StartNew(); System.Threading.Interlocked.Increment(ref Thens); after[key] = got = Refuge(a.Load, a.Peril, a.Graph, a.Peril.Along(k, at, leave).trips) is var (_, t, ra, rl, _) ? (t, ra, rl) : ((Peril.Trip, IntVector2, float)?)null; Add(ref ThenMs, sw); }
            return got;
        }

        private const float RollNegate = 20f;

        private static float Exhaust(float a) => a < 0.95f ? 0f : CatBrain.Recover(Mathf.Min(1f, a), true, false);

        private static IEnumerable<(IntVector2 at, float when)> Stops(Mark m)
        {
            yield return (m.Cur, 0f);
            if (m.Path == null) yield break;
            float next = W("throwTicks");
            foreach (var (at, when) in m.Path)
                if (when >= next && when < m.Deadline) { yield return (at, when); next = when + W("throwTicks"); }
        }

        private const int FlightTicks = 20;

        internal sealed class Field
        {
            internal long At;
            internal readonly List<(Creature c, int index, Vector2 pos, Vector2 vel, float rad, bool blockR, bool blockL)> Chunks = new List<(Creature, int, Vector2, Vector2, float, bool, bool)>();
            internal readonly HashSet<(Creature, Creature)> Struck = new HashSet<(Creature, Creature)>();
        }

        private static readonly GameTable<Room, System.Runtime.CompilerServices.StrongBox<Field>> Fields = new GameTable<Room, System.Runtime.CompilerServices.StrongBox<Field>>();

        internal static Field FieldOf(Room room)
        {
            var box = Fields.GetOrCreateValue(room);
            if (box.Value != null && box.Value.At == room.game.clock) return box.Value;
            var f = new Field { At = room.game.clock };
            foreach (AbstractCreature a in room.abstractRoom.creatures)
                if (a.realizedCreature is Creature c && c.room == room && !c.inShortcut && c.canBeHitByWeapons)
                    foreach (BodyChunk ch in c.bodyChunks) f.Chunks.Add((c, ch.index, ch.pos, c.Consious ? ch.vel : Vector2.zero, ch.rad, Blocks(c, ch, Vector2.right), Blocks(c, ch, Vector2.left)));
            var players = room.abstractRoom.creatures.Select(a => a.realizedCreature as Player).Where(q => q?.room == room).ToList();
            foreach (Player cat in players) foreach (Player q in players) if (SlugcatCombat.Foe(cat, q)) f.Struck.Add((cat, q));
            return box.Value = f;
        }

        // 判挡不挡时顺带的音效、状态改动要撤掉
        private static bool Blocks(Creature c, BodyChunk ch, Vector2 dir)
        {
            if (c is Lizard) return false;
            Room room = c.room;
            bool loud = c is Watcher.Barnacle || c is Watcher.BoxWorm;
            if (loud) c.room = null;
            try
            {
                switch (c)
                {
                    case Centipede k: { int fell = k.shellJustFellOff; bool stick = k.SpearStick(null, 0f, ch, null, dir); k.shellJustFellOff = fell; return !stick; }
                    case Watcher.BoxWorm w when w.graphicsModule is Watcher.BoxWormGraphics g: { bool re = g.rearrange; bool stick = w.SpearStick(null, 0f, ch, null, dir); g.rearrange = re; return !stick; }
                }
                return !c.SpearStick(null, 0f, ch, null, dir);
            }
            finally { if (loud) c.room = room; }
        }

        // 蜥蜴头节朝向以尾节 bodyChunks[2] 为参照
        private static Vector2 Face(Field f, Creature c, float t, Vector2 shift, HashSet<Creature> moved)
        {
            Vector2 head = default, tail = default; int n = 0;
            foreach (var ch in f.Chunks)
                if (ch.c == c && (ch.index == 0 || ch.index == 2))
                {
                    Vector2 q = ch.pos + ch.vel * Mathf.Min(t, 8f) + (moved != null && moved.Contains(c) ? shift : Vector2.zero);
                    if (ch.index == 0) head = q; else tail = q;
                    n++;
                }
            return n == 2 ? (head - tail).normalized : Vector2.up;
        }

        // 先判还是不是投出态、再扫生物、最后才移动，先后不能换
        private static (Creature c, int index, Vector2 vel, int t, bool blocked) Flight(Room room, Field f, CatThrow.Shot s, Creature thrower, Vector2 shift = default, HashSet<Creature> moved = null)
        {
            Vector2 pos = s.Pos, vel = s.Vel;
            float range = W("throwTiles") * Tile, pad = thrower is Player ? CatThrow.Pad : 0f;
            for (int t = 1; t <= FlightTicks && Mathf.Abs(pos.x - s.Pos.x) <= range; t++)
            {
                if (vel.magnitude < s.Exit || s.Frames >= 0 && t >= s.Frames) return (null, -1, vel, t, false);
                Vector2 next = pos + vel, tail = t == 1 ? s.From : pos;
                for (int k = 1; k <= 4; k++) if (room.GetTile(Vector2.Lerp(pos, next, k / 4f)).Solid) return (null, -1, vel, t, false);
                Creature hit = null; int index = -1; bool blocked = false; float first = float.MaxValue;
                foreach (var ch in f.Chunks)
                {
                    if (ch.c == thrower || Passes(f, thrower, ch.c)) continue;
                    Vector2 q = ch.pos + ch.vel * Mathf.Min(t, 8) + (moved != null && moved.Contains(ch.c) ? shift : Vector2.zero);
                    Vector2 near = Custom.ClosestPointOnLineSegment(tail, next, q);
                    float along = Vector2.Distance(tail, near);
                    if (along < first && Custom.DistLess(near, q, ch.rad + CatThrow.Rad + pad)) { hit = ch.c; index = ch.index; blocked = vel.x > 0f ? ch.blockR : ch.blockL; first = along; }
                }
                if (hit != null) return (hit, index, vel, t, blocked);
                CatThrow.Step(room, ref pos, ref vel, s.Lift);
            }
            return (null, -1, vel, 0, false);
        }

        private static bool Passes(Field f, Creature thrower, Creature c) => thrower is Player && c is Player && !(ModManager.CoopAvailable && Custom.rainWorld.options.friendlyFire) && !f.Struck.Contains((thrower, c));

        private static float Len(Player p) => p.bodyChunkConnections[0].distance;

        internal static int Shot(Player p, bool crouch, Creature target)
        {
            if (crouch && !p.IsTileSolid(1, 0, -1)) return 0;
            Field f = FieldOf(p.room);
            bool deep = Clans.CatOf(p.abstractCreature) is Cat cat && PlanOf(cat.Clan, p.room).Hand.TryGetValue(cat, out var hand) && hand.part != HeadShield.Result.Shield;
            CatFoe.Blow blow = null;
            var kit = CatThrow.Kit.Of(p, !(p.grasps[0]?.grabbed is Rock), p.grasps[0]?.grabbed as Spear);
            for (int k = 0; k < 2; k++)
            {
                int dir = k == 0 ? p.ThrowDirection : -p.ThrowDirection;
                var body = CatThrow.Body.Of(p);
                if (crouch) { body.Head = body.Hips + new Vector2(dir * Len(p), 0f); body.Free = false; }
                if (!(CatThrow.Start(p.room, kit, body, dir) is CatThrow.Shot s) || s.Dir.x != dir) continue;
                var (c, index, vel, t, blocked) = Flight(p.room, f, s, p);
                if (c != target || blocked) continue;
                Vector2 face = Face(f, c, t, Vector2.zero, null);
                HeadShield.Result part = index == 0 ? (blow ?? (blow = new CatFoe.Blow(c, p, AbstractPhysicalObject.AbstractObjectType.Spear, null))).Hit(vel, face) : HeadShield.Result.None;
                if (deep && part == HeadShield.Result.Shield) continue;
                if (Clans.Tracing && Clans.CatOf(p.abstractCreature) is Cat me) me.Mind.ShotWhy = $"判 节{index} {part} 来{vel.normalized.x:0.00};{vel.normalized.y:0.00} 朝{face.x:0.00};{face.y:0.00} 嘴{(c as Lizard)?.JawOpen ?? 0f:0.00} 拍{t}";
                return dir;
            }
            return 0;
        }

        private static HeadShield.Result? Hits(Room room, Field f, Vector2 feet, float len, Creature c, float cx, Creature thrower, CatThrow.Kit kit, CatFoe.Blow blow, Vector2 shift = default, HashSet<Creature> moved = null)
        {
            int dir = cx > feet.x ? 1 : -1;
            int ways = room.GetTile(feet - new Vector2(0f, Tile)).Solid ? 2 : 1;
            HeadShield.Result? got = null;
            for (int k = 0; k < ways && got != HeadShield.Result.Mouth; k++)
            {
                Vector2 head = k == 0 ? feet + new Vector2(0f, len) : feet + new Vector2(dir * len, 0f);
                if (!(CatThrow.Start(room, kit, CatThrow.Body.Still(head, feet, dir), dir) is CatThrow.Shot s) || s.Dir.x != dir) continue;
                var (hit, index, vel, t, blocked) = Flight(room, f, s, thrower, shift, moved);
                if (hit != c || blocked) continue;
                HeadShield.Result part = index == 0 ? blow.Hit(vel, Face(f, c, t, shift, moved)) : HeadShield.Result.None;
                if (got == null || got == HeadShield.Result.Shield || part == HeadShield.Result.Mouth) got = part;
            }
            return got;
        }


        private static List<(string k, float rate, HeadShield.Result[] parts)> ShotSpots(Ask a, Mark m, IntVector2 at, Dictionary<long, List<(string, float, HeadShield.Result[])>> cache)
        {
            long key = ((long)at.x << 32) | (uint)at.y;
            if (cache.TryGetValue(key, out var got)) return got;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return cache[key] = Spots(a, m, at); } finally { Add(ref SpotsMs, sw); }
        }

        private static List<(string k, float rate, HeadShield.Result[] parts)> Spots(Ask a, Mark m, IntVector2 at)
        {
            Room room = a.Room;
            Vector2 shift = at == m.Cur ? Vector2.zero : room.MiddleOfTile(at) - room.MiddleOfTile(m.Cur), aimAt = m.Pos + shift;
            float range = W("throwTiles") * Tile + a.Len + Tile, drop = 0.5f * CatThrow.Gravity * room.gravity * FlightTicks * FlightTicks;
            IntVector2 d = at - m.Cur;
            (float, HeadShield.Result[])? Good(string k)
            {
                bool up = NavPose.HeadNamed(k[0]);
                IntVector2 t = NavPose.Tile(k), other = new IntVector2(t.x, up ? t.y - 1 : t.y + 1);
                if (a.Bodies.Contains(t) || a.Bodies.Contains(other) || System.Array.Exists(m.Body, b => b + d == t || b + d == other)) return null;
                Vector2 feet = up ? room.MiddleOfTile(t) - new Vector2(0f, a.Len) : new Vector2(t.x * Tile + Tile / 2f, t.y * Tile + a.FeetRad);
                if (!(Mathf.Abs(feet.x - aimAt.x) <= range && aimAt.y <= feet.y + a.Len + Tile && aimAt.y >= feet.y - drop)) return null;
                float fire = a.Trips[k].Ticks + a.Draw + W("aimTicks"), s = m.Drift * (1f + W("arriveSigma") * Mathf.Max(0f, fire - m.Stunned));
                var parts = Drifts.Select(o => Hits(room, a.Field, feet, a.Len, m.C, aimAt.x, a.P, a.Kit, m.Blow, shift + o * s, m.Moved)).Where(x => x != null).Select(x => x.Value).ToArray();
                return parts.Length == 0 ? ((float, HeadShield.Result[])?)null : ((float)parts.Length / Drifts.Length, parts);
            }
            return a.Trips.Keys.Where(k => a.Graph.Out.ContainsKey(k) && CatRoute.Stops(a.Graph, k)).Select(k => (k, g: Good(k))).Where(x => x.g != null).Select(x => (x.k, x.g.Value.Item1, x.g.Value.Item2)).ToList();
        }

        private static readonly Vector2[] Drifts = { Vector2.zero, Vector2.right, Vector2.left, Vector2.up, Vector2.down };

        internal static HashSet<string> AimSpots(Cat cat, Player p, Creature target)
        {
            Plan q = PlanOf(cat.Clan, p.room);
            return q.Spots.TryGetValue(cat, out var by) && by.TryGetValue(target, out var k) && k.Count > 0 ? k : null;
        }

        private static float Aversion(Cat cat) => 1f / Mathf.Lerp(W("nerveLow"), W("nerveHigh"), 0.4f * cat.Body.personality.aggression + 0.3f * cat.Body.personality.bravery + 0.3f * cat.Body.personality.dominance - 0.3f * cat.Body.personality.nervous);

        internal static float Stay(Clan clan, Room room) => PlanOf(clan, room).Stay;

        internal static List<PhysicalObject> Known(Clan clan, Room room)
        {
            var l = new List<PhysicalObject>();
            foreach (AbstractWorldEntity e in room.abstractRoom.entities)
                if (e is AbstractPhysicalObject a && a.realizedObject is PhysicalObject o && o.room == room && !o.slatedForDeletetion && o.grabbedBy.Count == 0
                    && (o is global::Weapon || (o is Creature c ? c.dead : o is IPlayerEdible))) l.Add(o);
            foreach (PhysicalObject o in ClanFavor.Gifts(clan, room)) if (o != null && o.room == room && !o.slatedForDeletetion && !l.Contains(o)) l.Add(o);
            return l;
        }

        internal static IntVector2? ExitTo(Room room, AbstractRoom next)
        {
            foreach (var (door, to) in CatRoute.Exits(room)) if (to == next.index) return door;
            return null;
        }
    }
}
