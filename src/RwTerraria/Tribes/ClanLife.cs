using System.Collections.Generic;
using System.Linq;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 部族层的日程：长期去向、族群所在和当前阶段，每拍由 Clans.Update 驱动，猫只读结果。
    internal sealed class ClanLife
    {
        internal enum Mode { Roam, Camp, Sleep }

        internal enum Phase { Settle, Depart, Scout, Retreat }

        internal Mode Now;
        internal Phase Step;
        internal AbstractRoom Goal, ForcedGoal;
        internal bool ForcedCamp;

        private readonly Clan _clan;
        private World _world;
        private AbstractRoom _at, _from, _door;
        private int _now, _rooms = -1;
        private readonly Dictionary<(AbstractRoom from, AbstractRoom next), long> _blocked = new Dictionary<(AbstractRoom, AbstractRoom), long>();
        private readonly Dictionary<(AbstractRoom here, AbstractRoom to), (long at, List<(AbstractRoom door, float value)> ranked)> _toward = new Dictionary<(AbstractRoom, AbstractRoom), (long, List<(AbstractRoom, float)>)>();
        private readonly Dictionary<(AbstractRoom from, AbstractRoom first), long> _routesAt = new Dictionary<(AbstractRoom, AbstractRoom), long>();
        private readonly Dictionary<(AbstractRoom from, AbstractRoom first), Dictionary<AbstractRoom, (float ticks, float danger, AbstractRoom first)>> _routes = new Dictionary<(AbstractRoom, AbstractRoom), Dictionary<AbstractRoom, (float, float, AbstractRoom)>>();
        private Dictionary<Cat, AbstractRoom> _beds; private List<(AbstractRoom room, int cap)> _bedsFor; private int _bedsLiving;
        private (List<(AbstractRoom room, int cap)> camps, float ticks, float spread)? _plan;
        private ClanMemory _memory;
        private List<(AbstractRoom room, int cap)> _camps = new List<(AbstractRoom, int)>();
        private long _enteredAt; private bool _passing;
        private float _stake, _hazard; private System.Func<float, float> _late;
        private (float v, long at) _seen;
        private readonly Dictionary<AbstractRoom, (float v, long at)> _exitSeen = new Dictionary<AbstractRoom, (float, long)>();
        private readonly Dictionary<AbstractRoom, float> _windowOf = new Dictionary<AbstractRoom, float>();
        private readonly Dictionary<(Cat, AbstractRoom), (float w, float h, float v, float window, Dictionary<Creature, float> by)> _lastCat = new Dictionary<(Cat, AbstractRoom), (float, float, float, float, Dictionary<Creature, float>)>();
        private bool _go; private CatHunt.Commit<bool> _goPick = new CatHunt.Commit<bool>();
        private Cat _van; private readonly CatHunt.Commit<Cat> _vanPick = new CatHunt.Commit<Cat>();
        private readonly CatHunt.Commit<AbstractRoom> _doorPick = new CatHunt.Commit<AbstractRoom>(), _goalPick = new CatHunt.Commit<AbstractRoom>();
        private long _hazardAt = -1, _rawAt = -1, _withoutAt = -1; private AbstractRoom _hazardFor;
        private readonly Dictionary<(AbstractRoom here, AbstractRoom next), (long at, float ticks, float loss, float kept)> _exits = new Dictionary<(AbstractRoom, AbstractRoom), (long, float, float, float)>();
        private readonly Dictionary<(Cat, AbstractRoom, Creature), (float h, float v)> _raw = new Dictionary<(Cat, AbstractRoom, Creature), (float, float)>();
        private readonly Dictionary<(AbstractRoom, AbstractRoom), (List<Creature> foes, List<(Cat c, Player p, float w, float h, float v, float[] by)> cats)> _parts = new Dictionary<(AbstractRoom, AbstractRoom), (List<Creature>, List<(Cat, Player, float, float, float, float[])>)>();
        private long _partsAt = -1;
        private readonly Dictionary<(Cat, AbstractRoom), Dictionary<Creature, float>> _split = new Dictionary<(Cat, AbstractRoom), Dictionary<Creature, float>>();
        private readonly Dictionary<Creature, (float gain, float stake, System.Func<float, float> late)> _without = new Dictionary<Creature, (float, float, System.Func<float, float>)>();
        private (float stay, List<(AbstractRoom n, float v, System.Func<float, float> late)> picks)? _withoutNow;
        private readonly Dictionary<AbstractRoom, float> _walked = new Dictionary<AbstractRoom, float>();

        internal static float L(string key) => ContentDb.Float(ContentDb.Obj(Roster.Cfg, "life"), key, 0f);

        internal ClanLife(Clan clan) { _clan = clan; }

        internal AbstractRoom Anchor => _van?.Body is AbstractCreature v && !Carried(v) ? v.Room
            : _at != null && _clan.Cats.Exists(c => c.Living && c.Body?.Room == _at) ? _at : _clan.Lead?.Body?.Room;

        internal Cat Van => _van;

        private static bool Carried(AbstractCreature b) => b.stuckObjects.Exists(s => s is AbstractPhysicalObject.CreatureGripStick && s.B == b && !(s.A is AbstractCreature by && Clans.CatOf(by) != null));
        internal Creature Leader => _clan.Lead?.Body?.realizedCreature;
        internal bool Leads(Cat cat) => cat == _clan.Lead;

        internal bool Coming(Cat c, AbstractRoom to)
        {
            if (c.Body == null) return false;
            if (!c.Adult && _clan.Cats.Find(k => k.Living && k.Body != null && k.Mind.Carry != null && k.Mind.Carry.abstractCreature == c.Body) is Cat bearer) return Coming(bearer, to);
            Player p = c.Body.realizedCreature is Player b ? b.onBack ?? b : null;
            if (p != null && p.room?.abstractRoom == to && !p.inShortcut) return false;
            if (p != null && p.inShortcut && CatRoute.PipeTicks(p, to) != null) return true;
            AbstractRoom from = c.Body.Room;
            if (from == to || Transit(from, to) == null) return false;
            if (p?.room == null) return p != null || NextFor(c) != null;
            if (!(ExitFor(c, p.room) is IntVector2 exit)) return false;
            float own = Mathf.Max(0f, c.Mind.Due - _world.game.clock);
            if (CatRoute.Heading(p, CatRoute.DoorKey(exit))) own = CatRoute.DoorTicks(p, exit) ?? own;
            else if (c.Mind.Carry is Player pup && CatRoute.Heading(p, "取" + pup.abstractCreature.ID) && CatHunt.CarryTicks(p, pup, exit) is float carry) own = carry;
            else return false;
            return !c.Mind.Come.Stalled(exit, own, p, true);
        }

        internal bool Leaving => Step == Phase.Depart || Step == Phase.Retreat;

        internal AbstractRoom Barrier => _world != null && ClanGate.With(_clan, _world.game) && _world.game.Players.FirstOrDefault()?.Room is AbstractRoom r && ClanRooms.Barred(r) ? r : null;

        internal float Stake => _stake;

        internal float Rally(float t) => -Delay(_late, _stake, t);
        internal static float Delay(System.Func<float, float> late, float cap, float t) => cap <= 0f || late == null || t <= 0f ? 0f : Mathf.Min(cap, Mathf.Max(0f, late(0f) - late(t)));
        internal System.Func<float, float> Delayed => _late;

        internal AbstractRoom Way => _door;


        internal void Tick(Clan clan)
        {
            _now++;
            AbstractRoom here = Anchor;
            if (here == null) return;
            if (_world != here.world) Reset(here.world);
            if (here != _at) Arrived(clan, here);

            if (Now == Mode.Roam && ForcedCamp) { Now = Mode.Camp; ChooseGoal(here); }
            if (Now == Mode.Camp && here == Goal && ClanRooms.Capacity(here) > 0) Now = Mode.Sleep;
            if (Now == Mode.Sleep && (here != Goal || ClanRooms.Capacity(here) <= 0 || Companion != null && Companion != Goal)) Now = Mode.Camp;
            bool rooms = _rooms != ClanRooms.Version;
            if (rooms) { Forget(); rooms = _rooms >= 0; _rooms = ClanRooms.Version; }
            if (_now % (int)CatHunt.W("planEvery") != 0 && !rooms) return;
            bool fighting = CatHunt.Fighting(clan);
            if (!fighting && Now == Mode.Roam && Late(here)) ChooseGoal(here);
            Book(here);
            Elect(here);
            if (fighting || Scouting) return;
            Decide();
            Elect(here);
            if (Step != Phase.Settle || Now == Mode.Sleep) return;
            var was = (Goal, Now);
            ChooseGoal(here);
            if (Goal != was.Goal || Now != was.Now) { Book(here); Decide(); }
        }

        internal ClanMemory Memory => _memory ?? (_memory = ClanMemory.Parse(_clan.MemoryText));

        private void Remember() => _clan.MemoryText = Memory.Save();

        private float Age(ClanMemory.Note n) => (Stages.Cycle(_world.game) - n.Cycle) * (float)_world.rainCycle.cycleLength + _world.rainCycle.timer - n.Tick;

        // 险从看见起每 threatHalf 拍减半（怪会走），所有险都按它淡化才比得齐
        private float Fresh(float age) => Mathf.Pow(0.5f, Mathf.Max(0f, age) / L("threatHalf"));

        private float Over(float rate, float a, float b) => b <= a ? 0f : rate * L("threatHalf") / Mathf.Log(2f) * (Fresh(a) - Fresh(b));

        private float Stretch(float end) => 1f + Over(1f, Peril.Ahead, end) / Peril.Ahead;

        private float Sat(float loss) { float all = Tally().weight; return all <= 0f ? 0f : all * (1f - Mathf.Exp(-loss / all)); }

        private long _tallyAt = -1; private (float weight, float exit) _tally;
        private (float weight, float exit) Tally()
        {
            long now = _world.game.clock;
            if (_tallyAt == now) return _tally;
            _tallyAt = now;
            var all = Memory.Rooms.Values.SelectMany(x => x.Exits.Values.Select(e => e * Fresh(Age(x)))).ToList();
            return _tally = (_clan.Cats.Where(c => c.Living).Sum(CatHunt.Weight), all.Count == 0 ? 0f : all.Average());
        }

        private float Danger(AbstractRoom r, float a, float b) => Sat(Over(Rate(r), a, b));

        private float Rate(AbstractRoom r) => Memory.Of(r) is ClanMemory.Note n ? n.Rate * Fresh(Age(n)) : 0f;

        private float Leave(AbstractRoom r, AbstractRoom n)
        {
            if (Memory.Of(r) is ClanMemory.Note m && m.Exits.TryGetValue(n.name, out float v)) return v * Fresh(Age(m));
            return Tally().exit;
        }

        private float Live(AbstractRoom r) => (_windowOf.TryGetValue(r, out float w) ? w : 0f) / Peril.Ahead;

        private (float v, long at) Peak((float v, long at) seen, float now, long clock) => seen.v * Fresh(clock - seen.at) > now ? seen : (now, clock);

        internal float Cross(AbstractRoom n) => Memory.Of(n) is ClanMemory.Note m && m.Cross >= 0f ? m.Cross : Walked(n) ?? Clans.HopTicks(n, -1, -1);

        private float? Walked(AbstractRoom n)
        {
            if (_walked.TryGetValue(n, out float t)) return t;
            if (!(n.realizedRoom is Room room) || !(Leader is Player p) || !(CatRoute.CrossTicks(room, p) is float v)) return null;
            return _walked[n] = v;
        }

        internal float? Transit(AbstractRoom from, AbstractRoom to) => _world == from.world && from != to && Routes(from).TryGetValue(to, out var r) ? r.ticks - Cross(to) : (float?)null;

        private Dictionary<AbstractRoom, (float ticks, float danger, AbstractRoom first)> Routes(AbstractRoom from, AbstractRoom first = null)
        {
            long now = _world.game.clock;
            // 险都按同一半衰期淡化：缓存整体乘淡化和重算一样
            if (_routes.TryGetValue((from, first), out var got))
            {
                if (_routesAt.TryGetValue((from, first), out long at) && at != now)
                {
                    float f = Fresh(now - at);
                    foreach (AbstractRoom k in got.Keys.ToList()) { var x = got[k]; got[k] = (x.ticks, x.danger * f, x.first); }
                    _routesAt[(from, first)] = now;
                }
                return got;
            }
            _routesAt[(from, first)] = now;
            var best = new Dictionary<AbstractRoom, (float ticks, float danger, AbstractRoom first)> { [from] = (0f, 0f, null) };
            var rooms = new List<AbstractRoom> { from };
            var open = new NavPlan.Heap();
            open.Push((0f, 0f, 0));
            while (open.Count > 0)
            {
                var (d, _, i) = open.Pop();
                AbstractRoom r = rooms[i];
                if (d > best[r].ticks || !ClanRooms.Through(r, from)) continue;
                foreach (AbstractRoom n in ClanRooms.Neighbors(r))
                {
                    if (r == from && (first != null && n != first || _blocked.ContainsKey((from, n))) || !ClanRooms.Passable(n, _clan)) continue;
                    float t = d + Cross(n);
                    if (best.TryGetValue(n, out var old) && old.ticks <= t) continue;
                    best[n] = (t, best[r].danger + (r == from ? 0f : Leave(r, n)) + Over(Rate(n), d, t), r == from ? n : best[r].first);
                    rooms.Add(n);
                    open.Push((t, 0f, rooms.Count - 1));
                }
            }
            return _routes[(from, first)] = best;
        }

        private Dictionary<AbstractRoom, (float value, float ticks, System.Func<float, float> late)> Worths(AbstractRoom here, AbstractRoom first = null, Creature gone = null)
        {
            AbstractRoom shared = Ally(here)?.room.abstractRoom;
            float power = _clan.Cats.Count(c => c.Living && c.Adult), share = shared == null ? 1f : power / (power + ClanFavor.Threat(_clan));
            float company = shared != null && ClanGate.With(_clan, _world.game) ? CatHunt.AdultWeight : 0f;
            var routes = Routes(here, first);
            var plan = CampPlan(here);
            AbstractRoom camp = plan.camps.Select(c => c.room).FirstOrDefault();
            float rain = _world.rainCycle.TimeUntilRain, margin = L("rainMargin") + plan.spread;
            float? stock = Stock(here);
            var back = camp != null ? Routes(camp) : null;
            float span = CatHunt.Span(_world.game);
            float Value(AbstractRoom r, (float ticks, float danger, AbstractRoom first) to, bool note)
            {
                ClanMemory.Note n = Memory.Of(r);
                float later = r == here ? 0f : Over(Rate(r), to.ticks, span), risk = r == here ? to.danger : Sat(to.danger + later);
                bool mem = n != null && n.Cycle == Stages.Cycle(_world.game) && n.Food >= 0f;
                float food = r == here && stock is float s ? s : Feast(mem ? n.Food : L("unseenFood"));
                if (note && gone == null && Clans.Tracing) Why[r] = $"食{food:0.000}({(r == here && stock != null ? "本房实估" : mem ? $"记{n.Food:0.#}份" : "未见")}) 折{CatHunt.Far(to.ticks):0.00} 险{to.danger:0.00} 待{later:0.00} 率{Rate(r) * 1000f:0.00}‰{(n != null ? $" 隔{Age(n):0}拍" : "")}";
                return food * CatHunt.Far(to.ticks) - risk;
            }
            var ret = shared != null && shared != here && Routes(shared).TryGetValue(here, out var h) ? (h.ticks, h.danger) : (0f, 0f);
            bool late = Late(here);
            var worth = new Dictionary<AbstractRoom, (float value, float ticks, System.Func<float, float> late)>();
            foreach (var kv in routes)
            {
                AbstractRoom r = kv.Key;
                var to = r == here ? (0f, Hazard(here, gone), (AbstractRoom)null) : kv.Value;
                if (to.Item3 != null) { var door = Exit(here, to.Item3, gone); to.Item1 += door.ticks; to.Item2 += door.loss; }
                float At(float delay, bool note)
                {
                    float t = to.Item1 + delay;
                    float own = r == camp ? L("campValue") * CatHunt.Far(t) - to.Item2
                        : r != here && (!ClanRooms.Roamable(r) || back != null && (!back.TryGetValue(r, out var home) || t + home.ticks + margin >= rain)) ? float.MinValue : Value(r, (t, to.Item2, to.Item3), note);
                    float v = r != shared ? own : company * CatHunt.Far(t) + (r == here ? Mathf.Max(own, Value(r, (t, to.Item2 * share, to.Item3), note))
                        : Value(r, (t + ret.Item1, (to.Item2 + ret.Item2) * share, to.Item3), note));
                    if (late && r != camp && v > float.MinValue && back != null) v -= back.TryGetValue(r, out var home2) ? Miss(t + home2.ticks) : Miss(Never);
                    return v;
                }
                worth[r] = (At(0f, true), to.Item1, d => At(d, false));
            }
            return worth;
        }

        private float? Stock(AbstractRoom here)
        {
            long now = _world.game.clock;
            if (_stockAt == now && _stockOf == here) return _stock;
            (float, IntVector2?)? Arrive(Cat c)
            {
                if (!(c.Body?.Room is AbstractRoom at)) return null;
                if (at == here) return (Cross(here), null);
                if (!Routes(at).TryGetValue(here, out var r)) return null;
                return (r.ticks, Toward(here, at, c) is AbstractRoom n && here.realizedRoom is Room hr ? CatHunt.ExitTo(hr, n) : null);
            }
            _stockAt = now; _stockOf = here;
            return _stock = here.realizedRoom is Room room ? CatHunt.Stock(_clan, room, Arrive) : null;
        }
        private long _stockAt = -1; private AbstractRoom _stockOf; private float? _stock;

        private float Feast(float pips)
        {
            var cats = _clan.Cats.Where(c => c.Living).ToList();
            var s = cats.Select(c => (float)c.Stomach).ToArray();
            float v = 0f;
            for (; pips > 0f; pips--)
            {
                int best = -1; float top = 0f;
                for (int i = 0; i < cats.Count; i++) { float u = CatHunt.Weight(cats[i]) * CatHunt.Pip(cats[i], s[i]); if (u > top) { top = u; best = i; } }
                if (best < 0) break;
                v += Mathf.Min(1f, pips) * top; s[best]++;
            }
            return v;
        }

        private (float ticks, float loss) Exit(AbstractRoom here, AbstractRoom next, Creature gone = null)
        {
            long now = _world.game.clock;
            if (gone != null)
            {
                Exit(here, next);
                var e = _exits[(here, next)];
                return (e.ticks, Mathf.Max(Together(Parts(here, next), gone), e.kept));
            }
            if (_exits.TryGetValue((here, next), out var got) && got.at == now) return (got.ticks, got.loss);
            var why = Clans.Tracing ? new System.Text.StringBuilder() : null;
            var parts = Parts(here, next);
            if (why != null) foreach (var x in parts.cats.Where(x => x.p?.room != null))
            {
                IntVector2? d = CatHunt.ExitTo(x.p.room, next);
                var trip = d is IntVector2 dt ? CatRoute.DoorTrip(x.p, dt) : null;
                why.Append($" {x.c.Class[0]}{(d == null ? "无门" : trip == null ? "到不了" : $"{trip.Value.trip.Ticks:0}拍 草{trip.Value.trip.WormNow / NavWorms.Lethal:0.00}")}{Show(x)}");
            }
            float sum = Together(parts);
            if (here == _at) _exitSeen[next] = Peak(_exitSeen.TryGetValue(next, out var seen) ? seen : (0f, now), sum, now);
            float kept = Memory.Of(here) is ClanMemory.Note m && m.Exits.ContainsKey(next.name) ? Leave(here, next) : 0f;
            if (why != null)
            {
                if (kept > sum) why.Append($" 记{kept:0.00}");
                ExitWhy[(here, next)] = why.ToString();
            }
            float ticks = Ticks(here, next);
            _exits[(here, next)] = (now, ticks, Mathf.Max(sum, kept), kept);
            return (ticks, Mathf.Max(sum, kept));
        }

        private static Creature Holder(Player p) => p.grabbedBy.Select(g => g.grabber).FirstOrDefault(g => !(g is Player) && CatFoe.Holds(g, p));

        internal float Saves(Cat c, Player p, Creature gone) => _world == null || p.room?.world != _world ? 0f : Less(c, p, gone);

        private float Less(Cat c, Player p, Creature gone)
        {
            if (Holder(p) is Creature by) return by == gone ? CatHunt.Weight(c) : 0f;
            return Mathf.Max(0f, Raw(c, p, null, null).v - Raw(c, p, null, gone).v);
        }

        private (float h, float v) Raw(Cat c, Player p, AbstractRoom next, Creature g)
        {
            long now = _world.game.clock;
            if (_rawAt != now) { _raw.Clear(); _rawAt = now; }
            if (_raw.TryGetValue((c, next, g), out var got)) return got;
            var cut = new CatHunt.Cut { Gone = g };
            return _raw[(c, next, g)] = next == null ? CatHunt.Sheltered(p, c, 0f, cut) : CatHunt.ExitLoss(c, p, CatHunt.ExitTo(p.room, next), cut);
        }

        private (List<Creature> foes, List<(Cat c, Player p, float w, float h, float v, float[] by)> cats) Parts(AbstractRoom here, AbstractRoom next)
        {
            long now = _world.game.clock;
            if (_partsAt != now) { _parts.Clear(); _partsAt = now; }
            if (_parts.TryGetValue((here, next), out var got)) return got;
            Room room = here.realizedRoom;
            var foes = room == null ? new List<Creature>() : room.abstractRoom.creatures.Select(a => a.realizedCreature).Where(x => x != null && x.room == room && !x.dead && CatHunt.Feared(_clan, x)).ToList();
            var cats = new List<(Cat c, Player p, float w, float h, float v, float[] by)>();
            float window = 0f;
            foreach (Cat c in _clan.Cats)
            {
                if (!(Feet(c, here) is Player p) || CatRoute.Trips(p).trips == null)
                {
                    // 沿用上次实测，免得它的险一拍变成 0
                    if (c.Living && c.Body?.Room == here && !(c.Body.realizedCreature is Player q && q.onBack != null) && _lastCat.TryGetValue((c, next), out var last))
                    {
                        cats.Add((c, c.Body.realizedCreature as Player, last.w, last.h, last.v, foes.Select(f => last.by.TryGetValue(f, out float b) ? b : 0f).ToArray()));
                        if (next == null) window += last.window;
                    }
                    continue;
                }
                var by = new float[foes.Count];
                if (Holder(p) is Creature holder)
                {
                    float wh = CatHunt.Weight(c);
                    int k = foes.IndexOf(holder);
                    if (k >= 0) by[k] = wh * CatHunt.Sure;
                    cats.Add((c, p, wh, wh * CatHunt.Sure, wh, by));
                    continue;
                }
                var (h, v) = next == null ? CatHunt.Sheltered(p, c) : CatHunt.ExitLoss(c, p, CatHunt.ExitTo(p.room, next));
                float raw = CatRoute.Start(p) == null ? 0f : Raw(c, p, next, null).h;
                if (raw <= 0f)
                {
                    if (_split.TryGetValue((c, next), out var was)) for (int i = 0; i < foes.Count; i++) by[i] = was.TryGetValue(foes[i], out float r) ? r * h : 0f;
                }
                else
                {
                    float sum = 0f;
                    for (int i = 0; i < foes.Count; i++) sum += by[i] = Mathf.Max(0f, raw - Raw(c, p, next, foes[i]).h) * h / raw;
                    if (sum > h) for (int i = 0; i < by.Length; i++) by[i] *= h / sum;
                    var share = _split[(c, next)] = new Dictionary<Creature, float>();
                    for (int i = 0; i < foes.Count; i++) if (h > 0f) share[foes[i]] = by[i] / h;
                }
                float w = CatHunt.Carried(p, c), stretch = Stretch(next == null ? CatHunt.Span(_world.game) : CatHunt.ExitTo(p.room, next) is IntVector2 d && CatRoute.DoorTrip(p, d) is var (_, dt) ? dt.Ticks : 0f);
                if (next == null) window += v;
                for (int i = 0; i < foes.Count; i++) by[i] *= stretch;
                float seen = v;
                if (w > 0f && h > 0f) { float was = Peril.Loss(h / w); h *= stretch; v = was <= 0f ? v : v * Peril.Loss(h / w) / was; }
                cats.Add((c, p, w, h, v, by));
                var kept = new Dictionary<Creature, float>();
                for (int i = 0; i < foes.Count; i++) kept[foes[i]] = by[i];
                _lastCat[(c, next)] = (w, h, v, seen, kept);
            }
            if (next == null) _windowOf[here] = window;
            return _parts[(here, next)] = (foes, cats);
        }

        private static string Show((Cat c, Player p, float w, float h, float v, float[] by) x) => $"损{x.v:0.00}(险{x.h:0.0} 怪{string.Join("/", x.by.Select(b => b.ToString("0.0")))})";

        // 一只怪最多抓走一只猫：各猫的份合成一场"先抓到谁"，不各自全算
        private static float Together((List<Creature> foes, List<(Cat c, Player p, float w, float h, float v, float[] by)> cats) parts, Creature gone = null)
        {
            var (foes, cats) = parts;
            int drop = gone == null ? -1 : foes.IndexOf(gone);
            var all = new double[foes.Count];
            foreach (var x in cats) for (int f = 0; f < foes.Count; f++) if (x.w > 0f) all[f] += x.by[f] / x.w;
            float sum = 0f;
            foreach (var x in cats)
            {
                if (x.w <= 0f || x.h <= 0f) continue;
                double h = x.h / x.w;
                for (int f = 0; f < foes.Count; f++)
                {
                    double a = x.by[f] / x.w;
                    if (a <= 0.0) continue;
                    h -= a;
                    if (f != drop) h -= System.Math.Log(1.0 - a / all[f] + a / all[f] * System.Math.Exp(-all[f]));
                }
                double was = 1.0 - System.Math.Exp(-x.h / x.w), now = 1.0 - System.Math.Exp(-System.Math.Max(0.0, h));
                sum += was <= 0.0 ? 0f : (float)(x.v * System.Math.Min(1.0, now / was));
            }
            return sum;
        }

        private float Hazard(AbstractRoom here, Creature gone = null)
        {
            // 记得的险托底：看不见不等于不在
            float floor = Danger(here, 0f, CatHunt.Span(_world.game));
            long clock = _world.game.clock;
            if (_hazardAt != clock || _hazardFor != here)
            {
                float sum = Together(Parts(here, null));
                _hazardAt = clock; _hazardFor = here;
                // 记淡化着的高点：躲出去那一刻族猫已不在房里，量不到
                if (here == _at) _seen = Peak(_seen, (_windowOf.TryGetValue(here, out float wv) ? wv : 0f) / Peril.Ahead, clock);
                _hazard = Mathf.Max(sum, floor);
            }
            if (gone == null) return _hazard;
            return Mathf.Max(Together(Parts(here, null), gone), floor);
        }

        private static Player Feet(Cat c, AbstractRoom here) =>
            c.Living && c.Body?.realizedCreature is Player p && p.onBack == null && !p.inShortcut && p.room?.abstractRoom == here ? p : null;

        private Player Ally(AbstractRoom here)
        {
            if (!(_world.game.Players.FirstOrDefault()?.realizedCreature is Player p) || p.dead || p.room == null || p.room.world != _world) return null;
            if (!ClanGate.With(_clan, _world.game) && p.room.abstractRoom != here) return null;
            if (Roster.Of(_world.game).Following is int f && f >= 0 && f != _clan.Id) return null;
            return ClanFavor.Tier(_clan, p) == ClanFavor.Stance.Allied ? p : null;
        }

        private void ChooseGoal(AbstractRoom here)
        {
            if (ForcedGoal != null) { Goal = ForcedGoal; return; }
            bool must = ForcedCamp || Now != Mode.Roam || Late(here);
            AbstractRoom with = Ally(here)?.room.abstractRoom, camp = CampPlan(here).camps.Select(c => c.room).FirstOrDefault();
            if (with != null && ClanRooms.Barred(with)) { Goal = here; return; }
            var worth = Worths(here);
            AbstractRoom pick = _goalPick.Pick(worth.Where(kv => !must || kv.Key == camp || kv.Key == with).Select(kv => (kv.Key, kv.Value.value)), Live(here)) ?? here;
            Roster roster = Roster.Of(_world.game);
            if (with != null && pick == with)
            {
                roster.Following = _clan.Id;
                if (must) Now = Mode.Camp;
            }
            else
            {
                if (roster.Following == _clan.Id) roster.Following = -1;
                if (must || pick == camp) { EnterCamp(here); return; }
            }
            Goal = pick;
        }

        private (List<(AbstractRoom room, int cap)> camps, float ticks, float spread) CampPlan(AbstractRoom here)
        {
            if (here == _at && _plan.HasValue) return _plan.Value;
            var routes = Routes(here);
            float rain = _world.rainCycle.TimeUntilRain - L("rainMargin");
            var camps = ClanRooms.Camps(routes.OrderBy(kv => kv.Value.ticks < rain ? 0 : 1).ThenBy(kv => kv.Value.ticks).Select(kv => kv.Key), _clan);
            float ticks = 0f, spread = 0f;
            if (camps.Count > 0)
            {
                var onward = Routes(camps[0].room);
                spread = camps.Select(c => onward.TryGetValue(c.room, out var r) ? r.ticks : 0f).Max();
                ticks = routes[camps[0].room].ticks + spread;
            }
            if (here == _at) _plan = (camps, ticks, spread);
            return (camps, ticks, spread);
        }

        private bool Late(AbstractRoom here)
        {
            var (camps, ticks, _) = CampPlan(here);
            return camps.Count > 0 && ticks + L(_clan.Cats.Exists(c => c.Hungry) ? "rainMargin" : "fedMargin") >= _world.rainCycle.TimeUntilRain;
        }

        private void EnterCamp(AbstractRoom here)
        {
            Now = Mode.Camp;
            _camps = CampPlan(here).camps;
            Goal = _camps.Count > 0 ? _camps[0].room : here;
        }

        private AbstractRoom Companion => _world != null && ClanGate.With(_clan, _world.game) ? _world.game.Players.FirstOrDefault()?.Room : null;

        internal AbstractRoom Bed(Cat cat)
        {
            if (Now != Mode.Sleep) { _beds = null; return Anchor; }
            if (Companion is AbstractRoom with) return with;
            if (_camps.Count < 2) return Anchor;
            int living = _clan.Cats.Count(c => c.Living);
            if (_beds == null || _bedsFor != _camps || _bedsLiving != living) { _beds = Split(); _bedsFor = _camps; _bedsLiving = living; }
            return _beds.TryGetValue(cat, out AbstractRoom r) ? r : Anchor;
        }

        private Dictionary<Cat, AbstractRoom> Split()
        {
            var living = _clan.Cats.Where(c => c.Living).ToList();
            var adults = living.Where(c => c.Adult).OrderByDescending(Leads).ToList();
            var groups = adults.Select(a => new List<Cat> { a }).DefaultIfEmpty(new List<Cat>()).ToList();
            float Gap(Cat a, Cat pup) => a.Body?.realizedCreature is Player q && pup.Body?.realizedCreature is Player r && q.room != null && q.room == r.room ? Vector2.Distance(q.mainBodyChunk.pos, r.mainBodyChunk.pos)
                : a.Body != null && a.Body.Room == pup.Body?.Room ? 1e6f : 1e7f;
            foreach (Cat pup in living.Where(c => !c.Adult))
                groups[adults.Count == 0 ? 0 : adults.IndexOf(adults.OrderBy(a => Gap(a, pup)).First())].Add(pup);
            bool chief = adults.Count > 0 && Leads(adults[0]);
            while (chief && adults.Count > 1 && groups[0].Count > _camps[0].cap && groups[0].Count > 1)
            {
                Cat pup = groups[0].Skip(1).OrderByDescending(x => Gap(adults[0], x)).First();
                groups[0].Remove(pup);
                groups[adults.IndexOf(adults.Skip(1).OrderBy(a => Gap(a, pup)).First())].Add(pup);
            }
            var left = _camps.Select(c => c.cap).ToList();
            var by = new Dictionary<Cat, AbstractRoom>();
            for (int k = 0; k < groups.Count; k++)
            {
                var g = groups[k];
                int at = chief && k == 0 ? 0 : left.FindIndex(c => c >= g.Count);
                if (at < 0) at = left.IndexOf(left.Max());
                left[at] -= g.Count;
                foreach (Cat c in g) by[c] = _camps[at].room;
            }
            return by;
        }

        internal List<AbstractRoom> Beds() => Companion is AbstractRoom with ? new List<AbstractRoom> { with }
            : (Now != Mode.Roam && _camps.Count > 0 ? _camps : Anchor is AbstractRoom a && _world != null ? CampPlan(a).camps : _camps)
            .Select(c => c.room).DefaultIfEmpty(Anchor).Where(r => r != null).ToList();

        internal bool Sees(Cat cat) => Anchor is AbstractRoom here && cat == _clan.Cats.FirstOrDefault(c => Feet(c, here) != null);

        internal void Saw(AbstractRoom room, float food)
        {
            if (room == _at && food >= 0f && Memory.Of(room) is ClanMemory.Note n) n.Food = food;
        }

        internal IntVector2? ExitFor(Cat cat, Room room) => NextFor(cat) is AbstractRoom next ? CatHunt.ExitTo(room, next) : null;

        private void Elect(AbstractRoom here)
        {
            if (!Leaving || _door == null) { _van = null; return; }
            if (_van?.Body?.realizedCreature is Player went && went.inShortcut) return;
            var all = new List<(Cat c, Player p, float t)>();
            bool unknown = false;
            foreach (Cat c in _clan.Cats)
                if (Feet(c, here) is Player p && p.grabbedBy.Count == 0 && CatHunt.ExitTo(p.room, _door) is IntVector2 d)
                {
                    if (CatRoute.DoorTicks(p, d) is float t) all.Add((c, p, t));
                    else unknown |= CatRoute.Reaches(p, d) == null;
                }
            if (_van == null && unknown) return;
            _van = _vanPick.Pick(all.OrderBy(x => x.t).Select(x => (x.c, Rally(x.t))), Live(here));
            var van = all.FirstOrDefault(x => x.c == _van);
            if (van.c != null && CatRoute.DoorPath(van.p, CatHunt.ExitTo(van.p.room, _door).Value) is HashSet<IntVector2> path)
            {
                var block = all.Where(x => x.c != _van && x.t < van.t && CatRoute.OnPath(path, x.p.room.GetTilePosition(x.p.mainBodyChunk.pos))).OrderBy(x => x.t).FirstOrDefault();
                if (block.c != null) { _van = block.c; _vanPick.Took(block.c); }
            }
        }

        internal bool Sleeps(Cat cat, AbstractRoom room) => Now == Mode.Sleep && Bed(cat) == room && !Leaving && ClanRooms.Capacity(room) > 0;

        internal bool Released(Cat cat, AbstractRoom here) =>
            cat == _van || Bed(cat) != Anchor || here != Anchor && Step != Phase.Scout;

        internal AbstractRoom NextFor(Cat cat)
        {
            AbstractRoom here = cat.Body?.Room, anchor = Anchor;
            if (here == null || anchor == null || anchor.world != here.world || _world != here.world) return null;
            AbstractRoom bed = Bed(cat);
            if (bed == anchor && here == anchor) return Leaving ? _door : null;
            return bed != anchor ? (bed == here ? null : Toward(here, bed, cat))
                : Leaving && _door == here ? null : (Leaving && _door != null ? Toward(here, _door, cat) : null) ?? Toward(here, anchor, cat);
        }

        internal void Unreached(Cat cat, AbstractRoom here, AbstractRoom next, long version)
        {
            if (cat == _van) { CannotReach(here, next, version); return; }
            cat.Mind.Blocked[next] = version;
        }

        internal Dictionary<(AbstractRoom from, AbstractRoom next), long> Blocked => _blocked;

        internal void CannotReach(AbstractRoom here, AbstractRoom next, long version)
        {
            _blocked[(here, next)] = version;
            if (next.gate && ClanGate.With(_clan, _world.game)) Roster.Of(_world.game).Following = -1;
            Forget();
            Book(here);
            Decide();
            if (Leaving) return;
            ChooseGoal(here);
            Book(here);
            Decide();
        }

        internal void Probe(AbstractRoom here, AbstractRoom goal)
        {
            Reset(here.world);
            Goal = goal;
            _at = here;
        }

        internal void NewChief() { _at = Anchor; _door = null; _stake = 0f; _go = false; Forget(); }

        private void Reset(World world)
        {
            _world = world;
            Now = Mode.Roam;
            Step = Phase.Settle;
            Goal = ForcedGoal = null;
            ForcedCamp = false;
            _at = _from = _door = null;
            _blocked.Clear();
            Forget();
            _camps.Clear();
            _walked.Clear();
        }

        internal void Forget()
        {
            _toward.Clear();
            _routes.Clear(); _routesAt.Clear();
            _plan = null;
        }

        private bool Scouting => Step == Phase.Scout && (_world.game.clock - _enteredAt < L("scoutTicks") || Anchor?.realizedRoom is Room r && CatHunt.Brief(_clan, r)?.blind == true);

        private void Book(AbstractRoom here)
        {
            var (door, value, stay, late) = Door(here);
            _door = door; _late = late;
            float gain = door == null ? float.MinValue : value - stay;
            _go = _goPick.Pick(door == null ? new[] { (false, 0f) } : new[] { (true, gain), (false, 0f) }, Live(here));
            _stake = door == null ? 0f : Mathf.Max(0f, gain);
        }

        private void Decide()
        {
            Phase step = _go ? (Leaving ? Step : _stake <= _hazard ? Phase.Retreat : Phase.Depart) : Leaving || Step == Phase.Scout ? Phase.Settle : Step;
            Step = step;
            if (step == Phase.Settle) _passing = false;
        }

        private (AbstractRoom door, float value, float stay, System.Func<float, float> late) Door(AbstractRoom here)
        {
            var ledger = Clans.Tracing ? new System.Text.StringBuilder() : null;
            var (stay, picks) = Choices(here, null, ledger);
            if (ledger != null)
            {
                if (here.realizedRoom is Room hr) ledger.Append(" 本房食物[" + CatHunt.FoodTrace(_clan, hr) + "]");
                Ledger = ledger.ToString();
            }
            AbstractRoom best = _doorPick.Pick(picks.Select(x => (x.n, x.v)), Live(here));
            var pick = picks.FirstOrDefault(x => x.n == best);
            if (ledger != null && best != null) Ledger += $" 推迟100/300拍{Delay(pick.late, pick.v - stay, 100f):0.000}/{Delay(pick.late, pick.v - stay, 300f):0.000}";
            return best == null ? (null, float.MinValue, stay, null) : (best, pick.v, stay, pick.late);
        }

        internal (float gain, float stake, System.Func<float, float> late) Without(Room room, Creature c)
        {
            AbstractRoom here = room.abstractRoom;
            if (_world != here.world) return (0f, _stake, _late);
            if (here != Anchor) return (Hazard(here) - Hazard(here, c), _stake, _late);
            if (_withoutAt != _world.game.clock) { _without.Clear(); _withoutNow = null; _withoutAt = _world.game.clock; }
            if (_without.TryGetValue(c, out var got)) return got;
            float Best((float stay, List<(AbstractRoom n, float v, System.Func<float, float> late)> picks) x) => Mathf.Max(x.stay, x.picks.Select(k => k.v).DefaultIfEmpty(float.MinValue).Max());
            var now = _withoutNow ?? (_withoutNow = Choices(here, null, null)).Value; var then = Choices(here, c, null);
            var door = then.picks.OrderByDescending(k => k.v).FirstOrDefault();
            return _without[c] = (Mathf.Max(0f, Best(then) - Best(now)), door.n == null || door.v == float.MinValue ? 0f : Mathf.Max(0f, door.v - then.stay), door.late);
        }

        private (float stay, List<(AbstractRoom n, float v, System.Func<float, float> late)> picks) Choices(AbstractRoom here, Creature gone, System.Text.StringBuilder ledger)
        {
            IEnumerable<AbstractRoom> doors = ClanRooms.Neighbors(here);
            var worths = doors.Select(n => (n, worth: Worths(here, n, gone), exit: Exit(here, n, gone))).ToList();
            float wait = CatHunt.W("horizon");
            bool Reach(Dictionary<AbstractRoom, (float value, float ticks, System.Func<float, float> late)> worth, out (float value, float ticks, System.Func<float, float> late) g)
            {
                g = default;
                return Goal != null && worth.TryGetValue(Goal, out g) && g.value > float.MinValue;
            }
            float Later(Dictionary<AbstractRoom, (float value, float ticks, System.Func<float, float> late)> worth, float exitLoss) => Reach(worth, out var g) ? g.value + exitLoss - Miss(g.ticks + wait) : -Miss(Never);
            bool aim = Goal != null && Goal != here && worths.Exists(x => Reach(x.worth, out _));
            float stay = Bound && Goal != here ? worths.Select(x => Later(x.worth, x.exit.loss)).DefaultIfEmpty(-Miss(Never)).Max() - Hazard(here, gone)
                : worths.Count > 0 && worths[0].worth.TryGetValue(here, out var h) ? h.value : -Hazard(here, gone);
            var picks = new List<(AbstractRoom n, float v, System.Func<float, float> late)>();
            float exposed = Hazard(here, gone) / Peril.Ahead;
            System.Func<float, float> Wait(System.Func<float, float> at) => at == null ? null : d => at(d) - exposed * d;
            ledger?.Append($"留{stay:0.000} 害{Hazard(here):0.00}{{{string.Join(" ", Parts(here, null).cats.Select(x => x.c.Class[0] + Show(x)))}}}");
            foreach (var (n, worth, exit) in worths)
            {
                float Go(AbstractRoom r, (float value, float ticks, System.Func<float, float> late) x, float d) => (d == 0f ? x.value : x.late(d)) - (r == Goal ? Miss(x.ticks + d) : 0f);
                var far = worth.Where(kv => kv.Key != here && (!(aim || Bound) || kv.Key == Goal)).OrderByDescending(kv => Go(kv.Key, kv.Value, 0f)).FirstOrDefault();
                float go = far.Key == null ? float.MinValue : Go(far.Key, far.Value, 0f), danger = Danger(n, exit.ticks, exit.ticks + Cross(n));
                bool has = worth.TryGetValue(n, out var w), reach = Reach(worth, out var g);
                float there = !has ? float.MinValue : n == Goal ? w.value - Miss(w.ticks) : !Bound ? w.value : Later(worth, exit.loss) - danger - exit.loss;
                System.Func<float, float> thereAt = !has ? null : n == Goal ? d => Go(n, w, d) : !Bound ? w.late : reach ? d => g.late(d) - Miss(g.ticks + wait + d) - danger : (System.Func<float, float>)(d => -Miss(Never) - danger - exit.loss);
                ledger?.Append($" {n.name}:去{go:0.000}/到{there:0.000} 险{danger:0.00} 门{exit.loss:0.00}{(Why.TryGetValue(n, out string why) ? "[" + why + "]" : "")}{(ExitWhy.TryGetValue((here, n), out string ew) ? "{" + ew.Trim() + "}" : "")}");
                picks.Add((n, Mathf.Max(go, there), Wait(go >= there ? far.Key == null ? null : (System.Func<float, float>)(d => Go(far.Key, far.Value, d)) : thereAt)));
            }
            return (stay, picks);
        }

        internal string Ledger { get; private set; }
        private readonly Dictionary<AbstractRoom, string> Why = new Dictionary<AbstractRoom, string>();
        private readonly Dictionary<(AbstractRoom, AbstractRoom), string> ExitWhy = new Dictionary<(AbstractRoom, AbstractRoom), string>();

        private bool Forced => ForcedGoal != null || ForcedCamp;

        private const float Never = 1e6f;

        private bool Bound => Forced || Now != Mode.Roam || Late(Anchor);

        private float Miss(float ticks)
        {
            if (!Bound) return 0f;
            float all = _clan.Cats.Where(c => c.Living).Sum(CatHunt.Weight);
            if (Forced) return all * Mathf.Min(ticks, Never) / CatHunt.W("reachHalf");
            float slack = _world.rainCycle.TimeUntilRain - L("rainMargin");
            float late = Mathf.Min(ticks, Never) - Mathf.Max(0f, slack);
            return all * (CatHunt.Disc(Mathf.Max(0f, -late)) - CatHunt.Disc(Mathf.Max(0f, slack)) + Mathf.Max(0f, late) / CatHunt.W("reachHalf"));
        }

        private float Ticks(AbstractRoom here, AbstractRoom next)
        {
            Player p = Leader is Player l && l.room?.abstractRoom == here ? l : _clan.Cats.Select(c => Feet(c, here)).FirstOrDefault(q => q != null);
            return next != null && p?.room != null && CatHunt.ExitTo(p.room, next) is IntVector2 d && CatRoute.DoorTicks(p, d) is float t ? t : 0f;
        }

        private AbstractRoom Toward(AbstractRoom here, AbstractRoom to, Cat cat)
        {
            if (to == null || to == here) return null;
            long now = _world.game.clock;
            if (!_toward.TryGetValue((here, to), out var got) || now - got.at >= CatHunt.W("planEvery"))
            {
                float worth = _clan.Cats.Where(c => Feet(c, here) != null).Sum(c => CatHunt.Weight(c));
                if (worth <= 0f) worth = CatHunt.AdultWeight;
                var ranked = new List<(AbstractRoom door, float value)>();
                foreach (AbstractRoom n in ClanRooms.Neighbors(here))
                {
                    if (!Routes(here, n).TryGetValue(to, out var route)) continue;
                    var exit = Exit(here, n);
                    ranked.Add((n, worth * CatHunt.Far(route.ticks + exit.ticks) - route.danger - exit.loss));
                }
                _toward[(here, to)] = got = (now, ranked.OrderByDescending(x => x.value).ToList());
            }
            var mine = cat.Mind.In == here ? cat.Mind.Blocked : null;
            return got.ranked.Select(x => x.door).FirstOrDefault(n => mine == null || !mine.ContainsKey(n));
        }

        private void Arrived(Clan clan, AbstractRoom here)
        {
            long clock = _world.game.clock;
            if (_at != null && Memory.Of(_at) is ClanMemory.Note left)
            {
                if (_passing) left.Cross = clock - _enteredAt;
                foreach (var kv in _exitSeen) left.Exits[kv.Key.name] = kv.Value.v * Fresh(clock - kv.Value.at);
                left.Rate = _seen.v * Fresh(clock - _seen.at);
                left.Cycle = Stages.Cycle(_world.game); left.Tick = _world.rainCycle.timer;
            }
            _from = _at;
            _at = here; _seen = (0f, clock); _exitSeen.Clear(); _split.Clear(); _lastCat.Clear();
            _door = null;
            // 过路房接着走，不重置去留的承诺
            bool passing = Step == Phase.Depart && here != Goal;
            if (!passing) { _go = false; _goPick = new CatHunt.Commit<bool>(); }
            _stake = 0f;
            _blocked.Clear();
            Forget();
            _enteredAt = clock;
            _passing = passing;
            Memory.Visit(here, Stages.Cycle(_world.game), _world.rainCycle.timer);
            Remember();
            Cat scout = _van ?? _clan.Lead;
            Step = Step != Phase.Retreat && _from != null && scout != null && CatHunt.HostileIn(here, clan) && clan.Cats.Exists(c => c != scout && c.Living && c.Body != null) ? Phase.Scout : passing ? Phase.Depart : Phase.Settle;
            _van = null;
        }
    }
}
