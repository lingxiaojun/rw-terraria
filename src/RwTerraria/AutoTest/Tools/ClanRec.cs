using System;
using System.IO;
using System.Linq;
using RwTerraria.Tribes;

namespace RwTerraria.AutoTest
{
    // 部族录像：放一族猫出发，逐拍截屏并记状态（trace.csv，与模拟器 Hook/Rows 同格式）和耗时（ticks.csv）；镜头直接改 SBCameraScroll 取景点（设跟随对象会被改回玩家）。
    internal static class ClanRec
    {
        private static Clan _clan;
        private static string _dir;
        private static int _left, _frame, _rainAt;
        private static double _cats, _worst; private static string _worstWho = "-"; private static double[] _sections;

        private static double[] Sections() => new[] { CatHunt.AssignMs, Peril.SnapMs, Clans.UpdateMs, CatNav.Lanes.ScanMs, Clans.LifeMs, CatBrain.ThinkMs, CatBrain.PressMs, CatRoute.DriveMs, CatBrain.SettleMs, CatHunt.RescueMs };
        private static string _ledger;
        private static bool _mine, _eyes;
        private static MonoMod.RuntimeDetour.Hook _frameHook;

        private static float? _zoom0;
        private static UnityEngine.Vector2 _aim, _goal;
        private static Room _aimRoom;
        private static readonly System.Collections.Generic.HashSet<Player> _shot = new System.Collections.Generic.HashSet<Player>();
        private static readonly System.Collections.Generic.HashSet<Cat> _met = new System.Collections.Generic.HashSet<Cat>();

        private static UnityEngine.Vector2 Half(Room room) => room.game.cameras[0].sSize * (0.5f / SBCameraScroll.RoomCameraMod.camera_zoom);

        private static void Aim(Player lead)
        {
            UnityEngine.Vector2 at = lead.mainBodyChunk.pos, half = Half(lead.room);
            bool Near(Player p)
            {
                UnityEngine.Vector2 d = p.mainBodyChunk.pos - at; float k = _shot.Contains(p) ? 0.8f : 0.7f;
                return UnityEngine.Mathf.Abs(d.x) < k * half.x && UnityEngine.Mathf.Abs(d.y) < k * half.y;
            }
            var cats = _clan.Cats.Select(c => c.Living ? c.Body?.realizedCreature as Player : null)
                .Where(p => p != null && p != lead && !p.dead && p.room == lead.room && !p.inShortcut && !p.grabbedBy.Exists(g => !(g.grabber is Player)) && Near(p)).ToList();
            _shot.Clear(); _shot.UnionWith(cats); cats.Add(lead);
            UnityEngine.Vector2 lo = at, hi = at;
            foreach (Player p in cats) { lo = UnityEngine.Vector2.Min(lo, p.mainBodyChunk.pos); hi = UnityEngine.Vector2.Max(hi, p.mainBodyChunk.pos); }
            if (lead.room != _aimRoom)
            {
                RoomCamera cam = lead.room.game.cameras[0];
                SetZoom(cam, UnityEngine.Mathf.Clamp(UnityEngine.Mathf.Max(cam.sSize.x / lead.room.PixelWidth, cam.sSize.y / lead.room.PixelHeight), 0.75f, 1f));
                _aimRoom = lead.room; _aim = _goal = (lo + hi) / 2f; return;
            }
            UnityEngine.Vector2 box = half * 0.6f;
            for (int i = 0; i < 2; i++) _goal[i] = hi[i] - lo[i] > 2f * box[i] ? (lo[i] + hi[i]) / 2f : UnityEngine.Mathf.Clamp(_goal[i], hi[i] - box[i], lo[i] + box[i]);
            _aim += (_goal - _aim) * (1f - UnityEngine.Mathf.Exp(-1f / (40f * 1.5f)));
        }

        private static void Frame(Action<RoomCamera> orig, RoomCamera cam)
        {
            if (_left <= 0 || _eyes) { orig(cam); return; }
            if (!(_clan?.Life.Head?.Body?.realizedCreature is Player lead) || lead.room != cam.room || lead.inShortcut) return;
            if (lead.room != _aimRoom) Aim(lead);
            UnityEngine.Vector2 at = lead.mainBodyChunk.pos, half = Half(lead.room) * 0.85f;
            var fields = SBCameraScroll.RoomCameraMod.GetFields(cam);
            fields.last_on_screen_position = fields.on_screen_position;
            fields.on_screen_position = at + new UnityEngine.Vector2(UnityEngine.Mathf.Clamp(_aim.x - at.x, -half.x, half.x), UnityEngine.Mathf.Clamp(_aim.y - at.y, -half.y, half.y)) - 0.5f * cam.sSize;
        }

        private const int Tail = 200, StuckTicks = 2400;
        private static readonly System.Collections.Generic.Dictionary<Cat, (UnityEngine.Vector2 at, long since)> _still = new System.Collections.Generic.Dictionary<Cat, (UnityEngine.Vector2, long)>();

        private static bool Abed(Cat c) => c.Body?.Room is AbstractRoom r && c.Clan.Life.Sleeps(c, r)
            && (!(c.Body.realizedCreature is Player p) || p.room != null && CatRoute.Bed(c, p.room) is RWCustom.IntVector2 bed && CatRoute.Goal(p)?.Contains(bed) == true && CatRoute.Arrived(p));

        // 到了睡位、死了，或在避难所外原地不动满 StuckTicks 拍（卡死），都算尘埃落定
        private static bool Settled(long now) => _clan.Cats.All(c => !c.Living || Abed(c) || _still.TryGetValue(c, out var s) && now - s.since >= StuckTicks);

        private static void Track(long now)
        {
            foreach (Cat c in _clan.Cats)
            {
                if (!c.Living || Abed(c) || !(c.Body?.realizedCreature is Player p) || p.room == null) { _still.Remove(c); continue; }
                UnityEngine.Vector2 at = p.mainBodyChunk.pos;
                if (!_still.TryGetValue(c, out var s) || (s.at - at).magnitude > 20f) _still[c] = (at, now);
            }
        }

        private static void SetZoom(RoomCamera cam, float zoom)
        {
            SBCameraScroll.RoomCameraMod.camera_zoom = zoom;
            SBCameraScroll.RoomCameraMod.Apply_Camera_Zoom(cam);
        }

        private static readonly System.Collections.Generic.Dictionary<(Type, string), System.Reflection.FieldInfo> _fields = new System.Collections.Generic.Dictionary<(Type, string), System.Reflection.FieldInfo>();
        private static object Field(object o, string name)
        {
            if (o == null) return null;
            var k = (o.GetType(), name);
            System.Reflection.FieldInfo f;
            lock (_fields) if (!_fields.TryGetValue(k, out f)) _fields[k] = f = k.Item1.GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return f?.GetValue(o);
        }
        private static ArtificialIntelligence Ai(Creature c) => c.abstractCreature.abstractAI?.RealAI as ArtificialIntelligence;
        private static string Behavior(Creature c) => Field(Ai(c), "behavior")?.ToString() ?? "";
        private static AbstractCreature Focus(Creature c) => (Field(Ai(c), "focusCreature") as Tracker.CreatureRepresentation)?.representedCreature ?? Prey(c);
        private static string State(Creature c) => c == null ? "" : $"{Behavior(c)}/{Field(c, "animation")} 盯{Who(Focus(c))} 叼{Who(Tribes.CatFoe.Holding(c))}";
        private static string Rel(Creature c, AbstractCreature t) => c != null && t?.realizedCreature is Creature o && o != c && o.room == c.room && c.room != null
            ? $" 距{UnityEngine.Vector2.Distance(c.mainBodyChunk.pos, o.mainBodyChunk.pos) / 20f:0.0} 差{(o.mainBodyChunk.pos.x - c.mainBodyChunk.pos.x) / 20f:0.0};{(o.mainBodyChunk.pos.y - c.mainBodyChunk.pos.y) / 20f:0.0} 速{o.mainBodyChunk.vel.magnitude / 20f:0.00}" : "";
        private static (Creature by, string via) Source(Creature hurt, BodyChunk src)
        {
            if (src?.owner is Creature c) return (c, "");
            if (src?.owner is Weapon w) return (w.thrownBy, w.GetType().Name);
            if (src == null && hurt.room?.updateList.OfType<LizardSpit>().FirstOrDefault(x => x.stickChunk?.owner == hurt) is LizardSpit sp) return (sp.lizard, "LizardSpit");
            return (null, src?.owner?.GetType().Name ?? "无源");
        }
        private static string Hurt(Creature self, string what, (Creature by, string via) s) => $"{Who(self)} {what} 来自{Who(s.by)} 经{s.via} 态{State(s.by)}{Rel(s.by, self.abstractCreature)}";
        private static readonly System.Collections.Generic.Dictionary<Creature, (object, object, AbstractCreature, Creature, bool)> _state = new System.Collections.Generic.Dictionary<Creature, (object, object, AbstractCreature, Creature, bool)>();

        private static AbstractCreature Prey(Creature c) => (c.abstractCreature.abstractAI?.RealAI as ArtificialIntelligence)?.preyTracker?.MostAttractivePrey?.representedCreature;
        private static AbstractCreature Threat(Creature c) => (c.abstractCreature.abstractAI?.RealAI as ArtificialIntelligence)?.threatTracker?.mostThreateningCreature?.representedCreature;

        // 意图 1 怕/2 会咬；够到拍数：无 = 够不到，算中 = 路线还没算好
        private static string Foes(Player p) => p.room == null ? "" : string.Join(" ", p.room.abstractRoom.creatures.Select(a => a.realizedCreature).Where(x => x != null && !(x is Player) && x.room == p.room && !x.dead && Tribes.CatHunt.Intent(x) > 0)
            .Select(x => $"{Who(x)}:{Tribes.CatHunt.Intent(x)}:{(Tribes.CatFoe.ArriveTrace(x, p.room.GetTilePosition(p.mainBodyChunk.pos)) is float t ? (t == float.MaxValue ? "无" : t.ToString("0")) : "算中")}"));

        internal const string Head = "clock,who,room,x,y,behavior,grasp,node,door,head,stomach,phase,anchor,goal,stake,bed,carry,sleep,grabbed,stun,risk,unseen,lost,plan,nav,mindCarry,press,roomCap,shelter,foes,hungry,job,stamina,pose,fetch,options,worm,gdist\n";

        private static string Who(PhysicalObject o) => o is Creature c ? Who(c) : o?.abstractPhysicalObject.type.value ?? "";
        private static string Who(Creature c) => c == null ? "" : c is Player q ? $"{q.SlugCatClass.value}{q.abstractCreature.ID.number % 1000}" : Who(c.abstractCreature);
        private static string Who(AbstractCreature c) => c == null ? "" : c.realizedCreature is Player q ? Who(q) : $"{(c.creatureTemplate.type == MoreSlugcats.MoreSlugcatsEnums.CreatureTemplateType.SlugNPC ? Clans.CatOf(c)?.Class ?? "SlugNPC" : c.creatureTemplate.type.value)}{c.ID.number % 1000}";
        private static string Csv(object o) => o?.ToString().Replace(',', ';') ?? "";

        internal static void Hook(Func<Clan> clan, Action<string> write)
        {
            Clans.Tracing = true;
            bool Near(AbstractRoom r) => r != null && clan()?.Cats.Any(c => c.Body?.Room == r) == true;
            string Throw(Player q, Creature t) => $"{Who(q)} 投 向{Who(t)} 距{(t == null ? "-" : (UnityEngine.Vector2.Distance(q.mainBodyChunk.pos, t.mainBodyChunk.pos) / 20f).ToString("0.0"))}格";
            CatBrain.Threw += (q, t) => { if (clan() != null) write($"{q.room.game.clock},事件,{Throw(q, t)} {$"在{CatRoute.Start(q)?.node} {(Clans.CatOf(q.abstractCreature) is Cat qc ? CatHunt.Expected(qc, q.room) + " " + qc.Mind.ShotWhy + " " + qc.Mind.ThrowCheck : "")}".Replace(',', ';')}\n"); };
            CatBrain.Landed += (q, t, hit, got) => { if (clan() != null && q.room != null) write($"{q.room.game.clock},事件,{Who(q)} 投 向{Who(t)} {(hit == null ? "落空" : $"命中{Who(hit)} 节{got.chunk} 扣{got.harm:0.00} 晕{got.stun} {CatBrain.Hurt.Replace(',', ';')}")}\n"); };
            On.Creature.Violence += (orig, self, src, dir, ch, app, type, dmg, stun) =>
            {
                if (clan() != null && (self is Player || Near(self.room?.abstractRoom))) write($"{self.abstractCreature.world.game.clock},事件,{Hurt(self, "受击", Source(self, src))} 晕{stun:0}\n");
                orig(self, src, dir, ch, app, type, dmg, stun);
            };
            On.Creature.Grab += (orig, self, obj, used, chunk, share, dom, over, pac) =>
            {
                bool got = orig(self, obj, used, chunk, share, dom, over, pac);
                if (got && clan() != null && obj is Player q && !(self is Player)) write($"{q.abstractCreature.world.game.clock},事件,{Hurt(q, "被叼", (self, ""))}\n");
                return got;
            };
            On.Creature.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (clan() == null || self is Player || self.room == null || !Near(self.room.abstractRoom)) return;
                AbstractCreature focus = Focus(self);
                var st = (Field(Ai(self), "behavior"), Field(self, "animation"), focus, Tribes.CatFoe.Holding(self), self.dead);
                if (_state.TryGetValue(self, out var was) && Equals(was, st)) return;
                _state[self] = st;
                write($"{self.room.game.clock},事件,{Who(self)} 态 {(self.dead ? "死" : State(self))}{Rel(self, focus)}\n");
            };
            On.Creature.Die += (orig, self) =>
            {
                if (clan() != null && !self.dead && (self is Player || Near(self.room?.abstractRoom)))
                {
                    var t = self.abstractCreature.pos.Tile; Room room = self.room;
                    bool worm = room != null && room.updateList.OfType<WormGrass.Worm>().Any(w => w.attachedChunk?.owner == self);
                    write($"{self.abstractCreature.world.game.clock},死亡,{Who(self)},{self.abstractCreature.Room?.name},{t.x},{t.y},杀{Who(self.killTag)} 叼{(self.grabbedBy.Count > 0 ? Who(self.grabbedBy[0].grabber) : "")} 淹{((self as Player)?.drown ?? 0f):0.00} 雨{room?.roomRain?.intensity ?? 0f:0.00} 虫{(worm ? 1 : 0)} 掉{(self.mainBodyChunk.pos.y < 0f ? 1 : 0)} 巢{(self.abstractCreature.InDen ? 1 : 0)}\n");
                }
                orig(self);
            };
            On.AbstractCreature.Die += (orig, self) =>
            {
                if (clan() != null && self.realizedCreature == null && self.state.alive && Near(self.Room))
                    write($"{self.world.game.clock},死亡,{Who(self)},{self.Room?.name},{self.pos.Tile.x},{self.pos.Tile.y},离屏 巢{(self.InDen ? 1 : 0)}\n");
                orig(self);
            };
            var reach = typeof(ClanLife).GetMethod(nameof(ClanLife.CannotReach), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Keep = new MonoMod.RuntimeDetour.Hook(reach, new Action<Action<ClanLife, AbstractRoom, AbstractRoom, long>, ClanLife, AbstractRoom, AbstractRoom, long>((orig, self, here, next, version) =>
            {
                if (clan()?.Life == self) write($"{here?.world.game.clock},不可达,{here?.name},{next?.name}\n");
                orig(self, here, next, version);
            }));
            var drive = typeof(CatRoute).GetMethod(nameof(CatRoute.Drive), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            KeepDrive = new MonoMod.RuntimeDetour.Hook(drive, new Func<Func<MoreSlugcats.SlugNPCAI, Cat, bool>, MoreSlugcats.SlugNPCAI, Cat, bool>((orig, ai, cat) =>
            {
                bool r = orig(ai, cat);
                if (clan() != null) Drove[ai.cat] = (ai.cat.abstractCreature.world.game.clock, r);
                return r;
            }));
        }
        private static IDisposable Keep, KeepDrive;
        private static readonly System.Collections.Generic.Dictionary<Player, (long clock, bool drove)> Drove = new System.Collections.Generic.Dictionary<Player, (long, bool)>();

        private static string Press(Player p, Cat c, long clock) => c.Mind.Goal + (
            Drove.TryGetValue(p, out var d) && clock - d.clock <= 1 ? (d.drove ? "驾1" : "驾0")
            : c.Mind.Melee != CatMelee.Kind.None ? "近战" : p.input[0].pckp ? "拾" : p.onBack != null ? "被背" : p.inShortcut ? "管" : "未调") + Bite(p);

        private static string Bite(Player p) => p.grasps.Any(g => g?.grabbed is IPlayerEdible e && e.Edible)
            ? $" 吃门(键{p.input[0].x}/{p.input[0].y}{(p.input[0].jmp ? " 跳" : "")}{(p.input[0].thrw ? " 投" : "")} 挪{(p.mainBodyChunk.pos - p.mainBodyChunk.lastPos).magnitude:0.0} 拾欲{p.wantToPickUp} 吃数{p.eatCounter})"
            : p.grasps.Select(g => g?.grabbed as Creature).FirstOrDefault(c => c != null) is Creature m
            ? $" 吃肉门({(p.CanEatMeat(m) ? "能" : "不能")} 肉点{m.Template.meatPoints} 剩{m.State.meatLeft}{(m.dead ? " 死" : " 活")} 吃肉数{p.eatMeat} 肚{p.FoodInStomach}/{p.MaxFoodInStomach})" : "";

        private static string Pose(Player p)
        {
            if (p.room == null) return "";
            string s = $"{p.bodyMode}/{p.animation}{(p.canJump > 0 ? " 着地" : "")}";
            if (p.inShortcut || CatRoute.At(p) != null) return s;
            bool Solid(BodyChunk c) => p.room.GetTile(c.pos).Solid;
            var near = p.room.physicalObjects.SelectMany(l => l).Where(o => o != p && o.room == p.room && System.Array.Exists(o.bodyChunks, c => (c.pos - p.mainBodyChunk.pos).magnitude < 40f)).Select(o => o.GetType().Name).Distinct();
            return s + $" 不在节点(实心{(Solid(p.bodyChunks[0]) ? 1 : 0)}/{(Solid(p.bodyChunks[1]) ? 1 : 0)} 贴着{string.Join("+", near)})";
        }

        private static string Fetch(Player p)
        {
            if (!(p.AI?.grabTarget is PhysicalObject o) || p.room == null) return "";
            RWCustom.IntVector2 t = p.room.GetTilePosition(o.firstChunk.pos);
            var spots = CatRoute.GrabSpots(p, o);
            RWCustom.IntVector2? at = CatRoute.At(p);
            float gap = o.bodyChunks.Min(c => UnityEngine.Vector2.Distance(p.bodyChunks[0].pos, c.pos) - c.rad);
            return $"{o.GetType().Name}@{t.x};{t.y}({p.room.GetTile(t).Terrain}{(o.room != p.room ? " 不在本房" : "")}) 点{spots.Count}[{string.Join(" ", spots.Take(3).Select(Tribes.CatNav.Nm))}]{(at is RWCustom.IntVector2 n && spots.Contains(n) ? " 在点上" : "")} 差{gap:0} 拿{(p.CanIPickThisUp(o) ? 1 : 0)} 抓{(p.NPCGrabCheck(o) ? 1 : 0)} 够{(CatRoute.CanGrab(p, o) ? 1 : 0)}{(o.grabbedBy.Count > 0 ? " 被抓着" : "")}";
        }

        private static string Worm(Player p)
        {
            if (p.room == null) return "";
            int tracked = 0, bit = 0;
            foreach (UpdatableAndDeletable o in p.room.updateList)
                if (o is WormGrass g)
                    foreach (WormGrass.WormGrassPatch pt in g.patches) { if (pt.trackedCreatures.Exists(t => t.creature == p)) tracked++; bit += pt.worms.Count(w => w.attachedChunk?.owner == p); }
            float d = Tribes.Peril.Grass(p), share = CatRoute.Graph(p) is Tribes.CatNav.NavGraph ng ? Tribes.CatNav.GrassAt(ng, p.bodyChunks[0].pos, p.bodyChunks[1].pos) : 0f;
            return d == 0f && tracked == 0 && bit == 0 && share == 0f ? "" : $"剂{d:0.00} 跟{tracked} 咬{bit} 份{share:0}";
        }

        private static string Gdist(Player p)
        {
            if (p.room == null || !(CatRoute.Goal(p) is System.Collections.Generic.HashSet<RWCustom.IntVector2> goal) || goal.Count == 0) return "";
            RWCustom.IntVector2 at = p.room.GetTilePosition(p.mainBodyChunk.pos);
            return goal.Min(n => RWCustom.Custom.ManhattanDistance(at, Tribes.CatNav.T(n))).ToString();
        }

        internal static string Rows(Clan clan, RainWorldGame game)
        {
            var sb = new System.Text.StringBuilder();
            ClanLife life = clan.Life;
            string phase = $"{life.Now}/{life.Step}", anchor = life.Anchor?.name, stake = life.Stake.ToString("0.000");
            foreach (Cat c in clan.Cats)
            {
                if (!c.Living || c.Body == null) continue;
                var at = c.Body.pos.Tile; Player p = c.Body.realizedCreature as Player;
                string head = (c == life.Head ? "领" : "") + (c == life.Van ? "先" : ""), common = $"{c.Mind.Door?.ToString().Replace(",", "")}{(c.Mind.Door != null && !c.Mind.DoorOpen ? "等" : "")},{head},{c.Stomach},{phase},{anchor},{life.Goal?.name},{stake},{life.Bed?.name}{(c.Body?.realizedCreature is Player bp && bp.room != null && CatRoute.Bed(c, bp.room) is RWCustom.IntVector2 bed ? " 位" + Tribes.CatNav.Nm(bed).Replace(",", ";") : "")}";
                if (p == null) { sb.Append($"{game.clock},{Who(c.Body)},{c.Body.Room?.name},{at.x},{at.y},离屏,,,{common},,,,,,{c.Mind.Due - game.clock},,,,{Who(c.Mind.Carry)},,,,,,,\n"); continue; }
                if (_met.Add(c) && p.abstractCreature.personality is var ps) sb.Append($"{game.clock},事件,{Who(p)} 性格 同情{ps.sympathy:0.00} 攻击{ps.aggression:0.00} 胆{ps.bravery:0.00} 精力{ps.energy:0.00} 紧张{ps.nervous:0.00} 支配{ps.dominance:0.00}\n");
                string carry = p.slugOnBack?.slugcat is Player s ? "背" + Who(s) : p.onBack is Player b ? "被" + Who(b) : "" + (p.isSlugpup && c.Mind.BearWhy != null ? " 谁背[" + c.Mind.BearWhy + "]" : "");
                var q = p.room == null ? null : CatHunt.Brief(clan, p.room);
                string plan = q is var (at0, fight, leave, blind, stay) ? $"{at0} {(fight ? "打" : "撤")}{(leave ? " 走" : "")}{(blind ? " 盲" : "")} 留{stay:0.00} 的{Who(CatHunt.Assigned(c, p.room))} {CatHunt.WhyTrace(c, p.room)}" : "";
                sb.Append($"{game.clock},{Who(p)},{p.room?.abstractRoom.name},{at.x},{at.y},{p.AI?.behaviorType},{p.grasps[0]?.grabbed?.GetType().Name}/{p.grasps[1]?.grabbed?.GetType().Name}/{(p.spearOnBack?.HasASpear == true ? "Spear" : p.slugOnBack?.HasASlug == true ? "Slugpup" : "")},{Csv(CatRoute.At(p) is RWCustom.IntVector2 node ? Tribes.CatNav.Nm(node) : null)},{common},{carry},{(Abed(c) ? 1 : 0)},{(p.grabbedBy.Count > 0 ? Who(p.grabbedBy[0].grabber) : "")},{p.stun},{(p.room == null ? -1 : Math.Min(9f, CatHunt.Shelter(p, c))):0.00},,{(CatRoute.Unreachable(p) ? 1 : 0)},{Csv(plan)},{Csv(CatRoute.Dbg(p))},{Who(c.Mind.Carry)},{Press(p, c, game.clock)},{(p.room == null ? "" : ClanRooms.Capacity(p.room.abstractRoom).ToString())},{Csv(CatHunt.ShelterTrace(p, c))},{Csv(Foes(p))},{(c.Hungry ? 1 : 0)},{Who(p.room == null ? null : Tribes.CatHunt.JobTrace(c, p.room))},{p.aerobicLevel:0.00}{(p.exhausted ? "累" : "")}{(p.gourmandExhausted ? "瘫" : "")}{(p.lungsExhausted ? "喘" : "")},{Csv(Pose(p))},{Csv(Fetch(p))},{Csv(c.Mind.Options)},{Worm(p)},{Gdist(p)}\n");
            }
            if (life.Ledger != _ledger) { _ledger = life.Ledger; sb.Append($"{game.clock},账,{anchor},{Csv(_ledger)}\n"); }
            if (game.clock % 200 == 0)
                foreach (Room r in game.world.abstractRooms.Where(r => clan.Cats.Any(c => c.Body?.Room == r)).Select(r => r.realizedRoom).Where(r => r != null))
                    foreach (PhysicalObject o in r.updateList.OfType<PhysicalObject>().Where(o => o is IPlayerEdible e && e.Edible && e.FoodPoints > 0 && !(o is Creature)))
                        sb.Append($"{game.clock},食,{o.GetType().Name}{o.abstractPhysicalObject.ID.number % 1000},{r.abstractRoom.name},{r.GetTilePosition(o.firstChunk.pos).x},{r.GetTilePosition(o.firstChunk.pos).y},{(o.grabbedBy.Count > 0 ? "被拿" : "")}\n");
            foreach (var x in game.world.abstractRooms.Where(r => clan.Cats.Any(c => c.Body?.Room == r)).SelectMany(r => r.creatures).Where(x => x.realizedCreature != null && !(x.realizedCreature is Player)))
                sb.Append($"{game.clock},怪,{Who(x.realizedCreature)},{x.Room.name},{x.pos.Tile.x},{x.pos.Tile.y},{(x.realizedCreature.dead ? "死" : "活")},{Behavior(x.realizedCreature)},{x.realizedCreature.stun},{Who(Tribes.CatFoe.Holding(x.realizedCreature))},{Who(Prey(x.realizedCreature))},{Who(Threat(x.realizedCreature))}\n");
            return sb.ToString();
        }

        private static AbstractRoom Den() => _clan.Cats.Where(c => c.Living && c.Body != null && !c.Body.Room.offScreenDen).GroupBy(c => c.Body.Room).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;

        private static void Trace(string line) => File.AppendAllText(Path.Combine(Runner.OutputDir, "trace.csv"), line);

        internal static void Register()
        {
            On.RoomCamera.MoveCamera_Room_int += (orig, self, r, at) => { if (_left <= 0 || _mine || _eyes) orig(self, r, at); };
            On.RoomCamera.MoveCamera_int += (orig, self, at) => { if (_left <= 0 || _mine || _eyes) orig(self, at); };
            Hook(() => _left > 0 ? _clan : null, Trace);
            _frameHook = new MonoMod.RuntimeDetour.Hook(typeof(SBCameraScroll.RoomCameraMod).GetMethod(nameof(SBCameraScroll.RoomCameraMod.UpdateOnScreenPosition)), new Action<Action<RoomCamera>, RoomCamera>(Frame));
            On.Player.Update += (orig, self, eu) =>
            {
                if (!self.isNPC) { orig(self, eu); return; }
                var sw = System.Diagnostics.Stopwatch.StartNew(); orig(self, eu); double t = sw.Elapsed.TotalMilliseconds; _cats += t;
                if (t > _worst) { _worst = t; _worstWho = self.abstractCreature.ID.number.ToString(); }
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                _cats = 0; _worst = 0; _worstWho = "-"; int gc = System.GC.CollectionCount(0);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                orig(self);
                double ms = sw.Elapsed.TotalMilliseconds;
                if (_left <= 0 && _zoom0 is float zoom0) { _zoom0 = null; SetZoom(self.cameras[0], zoom0); }
                if (_left <= 0 || self.GamePaused || _clan == null) return;
                if (_rainAt > 0 && --_rainAt == 0) { self.world.rainCycle.timer = self.world.rainCycle.cycleLength + 10; _rainAt = -1; }
                RoomCamera cam = self.cameras[0];
                if (!_eyes && _clan.Life.Head?.Body is AbstractCreature la && la.realizedCreature is Creature lc && lc.room != null)
                {
                    if (lc is Player lp && lp.room == cam.room && !lp.inShortcut) Aim(lp);
                    if (lc.room != cam.room && lc.room.CameraViewingPoint(lc.mainBodyChunk.pos) is int at && at >= 0) { _mine = true; cam.MoveCamera(lc.room, at); _mine = false; }
                }
                if (self.clock % 2 == 0) Trace(Rows(_clan, self));
                Track(self.clock);
                if (!_eyes && _rainAt == 0 && _left > Tail && Settled(self.clock))
                {
                    int stuck = _clan.Cats.Count(c => c.Living && !Abed(c));
                    Runner.Write($"clanRec: clan {(!_clan.Cats.Any(c => c.Living) ? "all dead" : stuck > 0 ? $"settled, {stuck} stuck for {StuckTicks} ticks" : "all in their berths")}, stopping in {Tail} ticks");
                    _left = Tail;
                }
                _left--;
                // 各段为与上一行之间的增量
                double[] now = Sections(); string parts = string.Join(",", now.Select((v, i) => (v - _sections[i]).ToString("0.00"))); _sections = now;
                File.AppendAllText(Path.Combine(_dir, "ticks.csv"), $"{_frame},{self.clock},{ms:0.00},{_cats:0.00},{System.GC.CollectionCount(0) - gc},{parts},{_worst:0.00},{_worstWho},{cam.room?.abstractRoom.name}:{cam.currentCameraPosition}\n");
                UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(_dir, $"f{_frame++:0000}.png"));
            };

            Steps.Register("clan", a =>
            {
                Room room = Runner.Room;
                Roster roster = Roster.Of(room.game);
                _still.Clear();
                _clan = new Clan { Id = 900 + roster.Clans.Count, Region = room.world.name, Room = room.abstractRoom.name };
                var cats = a.Strs("cats"); var tiles = a.List("tiles");
                for (int i = 0; i < cats.Count; i++)
                {
                    var cat = new Cat { Clan = _clan, Seed = 100000000 + i * 7919 + a.Int("seed", 1), Class = cats[i], Adult = cats[i] != MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Slugpup.value, Food = a.Int("food", 4) };
                    _clan.Cats.Add(cat);
                    var t = (System.Collections.Generic.List<object>)tiles[i];
                    Clans.Spawn(room.world, room.abstractRoom, cat, new RWCustom.IntVector2(System.Convert.ToInt32(t[0]), System.Convert.ToInt32(t[1])));
                }
                roster.Clans.Add(_clan);
                AbstractRoom goal = a.Has("goal") ? room.world.GetAbstractRoom(a.Str("goal", "")) : room.abstractRoom;
                _clan.Life.Probe(room.abstractRoom, goal);
                if (a.Has("goal") || a.Has("stay")) _clan.Life.ForcedGoal = goal;
                _clan.Life.ForcedCamp = a.Bool("camp");
                return () => true;
            });
            Steps.Register("navReady", a =>
            {
                int left = a.Int("ticks", 6000);
                return () => --left <= 0 || _clan.Cats.All(c => !(c.Body?.realizedCreature is Player p) || p.room == null || CatRoute.Near(p, CatRoute.Here(p)) != null);
            });
            Steps.Register("clanRec", a =>
            {
                _dir = Path.Combine(Runner.OutputDir, "frames");
                Directory.CreateDirectory(_dir);
                foreach (string f in Directory.GetFiles(_dir, "*.png")) File.Delete(f);
                File.WriteAllText(Path.Combine(_dir, "ticks.csv"), "frame,clock,ms,cats,gc,plan,snap,clans,lanes,life,think,press,drive,settle,rescue,worst,worstId,cam\n");
                _sections = Sections();
                File.WriteAllText(Path.Combine(Runner.OutputDir, "trace.csv"), Head);
                _left = a.Int("ticks", 400);
                _aimRoom = null;
                _zoom0 = SBCameraScroll.RoomCameraMod.camera_zoom;
                _frame = 0;
                _eyes = a.Bool("eyes");
                _rainAt = a.Int("rainAt", 0);
                return a.Bool("background") ? (Func<bool>)(() => true) : () => _left <= 0;
            });
            // 用开局区域里自然放下的部族
            Steps.Register("clanFind", a =>
            {
                _still.Clear();
                _clan = Clans.Present(Runner.Room.game).FirstOrDefault(c => c.Cats.Any(x => x.Living && x.Body != null));
                if (_clan == null) Runner.Fail("clanFind: no clan in region");
                else Runner.Write($"clanFind: clan {_clan.Id} in {Den()?.name}");
                return () => true;
            });
            // 传进猫最多的房；pipe 则先传到邻房，在通往那房的管道口直接钻进去
            Steps.Register("clanVisit", a =>
            {
                bool pipe = a.Bool("pipe"); AbstractRoom goal = null, via = null; int stage = 0, t = 0;
                bool Fail(string why) { Runner.Fail($"clanVisit {goal?.name} via {via?.name}: {why}"); return true; }
                return () =>
                {
                    Player p = Runner.Player;
                    if (stage == 0)
                    {
                        goal = Den();
                        via = !pipe ? goal : goal?.connections.Where(i => i >= 0).Select(i => goal.world.GetAbstractRoom(i)).FirstOrDefault(r => r != null && !r.shelter && !r.gate && !r.offScreenDen && !_clan.Cats.Any(c => c.Body?.Room == r));
                        if (via == null) return Fail("no room");
                        string err = WorldSys.RoomWarp.Start(p, via.name, r => Developer.DeveloperTravel.Landing(r, null));
                        if (err == null) { stage = 1; t = 0; }
                        else if (++t > 1200) return Fail(err);
                        return false;
                    }
                    bool there = p?.room?.abstractRoom == (stage == 1 ? via : goal) && !p.inShortcut && !WorldSys.RoomWarp.Busy;
                    if (!there) return ++t > 6000 && Fail("never arrived");
                    Runner.Write($"clanVisit: in {p.room.abstractRoom.name} after {t} ticks, cats there {_clan.Cats.Count(c => c.Body?.Room == p.room.abstractRoom)}");
                    if (stage == 2 || !pipe) return true;
                    RWCustom.IntVector2 at = p.room.ShortcutLeadingToNode(via.ExitIndex(goal.index)).StartTile;
                    p.SuperHardSetPosition(p.room.MiddleOfTile(at));
                    PlayerSys.PipeInteract.Enter(p, at);
                    stage = 2; t = 0;
                    return false;
                };
            });
        }
    }
}
