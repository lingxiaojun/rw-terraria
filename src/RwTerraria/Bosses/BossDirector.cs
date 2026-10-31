using System;
using System.Collections.Generic;
using System.Reflection;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Bosses
{
    // 推进 Boss 的触发、生命周期与进度结算；场地规则交给 BossArena，各 Boss 实现自己的战斗流程。
    internal static class BossDirector
    {
        private static List<BossDef> _defs;
        private static Dictionary<string, Type> _behaviors;
        private static readonly List<Boss> Bosses = new List<Boss>();
        private static RainWorldGame _game;
        private static World _world;

        internal static IEnumerable<BossDef> Defs => LoadDefs();

        internal static void Enable()
        {
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                try { Tick(self); }
                catch (Exception e) { Log.Error("boss director: " + e); }
            };
            // 存档前销毁战斗中的本体
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                foreach (Boss b in Bosses)
                    if (Active(b)) Reset(b, "session ended");
                orig(self, game, survived, malnourished);
            };
            BossArena.Enable();
            // 随从再生成的（如幻影龙的各节）也算随从
            Creatures.TerraCreature.NpcSpawned += (parent, child) =>
            {
                foreach (Boss b in Bosses)
                    if (b.Body == parent || b.Minions.Contains(parent.abstractCreature)) b.Minions.Add(child);
            };
        }

        internal static Boss Arena(AbstractRoom r)
        {
            if (r == null) return null;
            foreach (Boss b in Bosses)
                if (!b.Def.Roam && (b.State == BossState.Emerging || b.State == BossState.Fight) && b.Room?.abstractRoom == r) return b;
            return null;
        }

        /// <summary>Boss 的随从（召出、孵出的生物）：战斗中可留在 Boss 房，不掉落。</summary>
        internal static bool IsMinion(AbstractCreature ac)
        {
            foreach (Boss b in Bosses)
                if (b.Minions.Contains(ac)) return true;
            return false;
        }

        private static List<BossDef> LoadDefs()
        {
            if (_defs != null) return _defs;
            _defs = new List<BossDef>();
            foreach (string id in ContentDb.Layers.BossIds())
            {
                Dictionary<string, object> d = ContentDb.Layers.Boss(id);
                if (d != null) _defs.Add(BossDef.Parse(id, d));
            }
            Log.Info($"bosses: {_defs.Count} defined");
            return _defs;
        }

        private static Boss Create(BossDef def)
        {
            if (_behaviors == null)
            {
                _behaviors = new Dictionary<string, Type>();
                foreach (Type t in Core.ModTypes.All)
                    if (t.GetCustomAttribute<BossBehaviorAttribute>() is BossBehaviorAttribute a) _behaviors[a.Id] = t;
            }
            Boss b = _behaviors.TryGetValue(def.Id, out Type type) ? (Boss)Activator.CreateInstance(type, true) : new CreatureBoss();
            b.Init(def);
            return b;
        }

        internal static Boss Get(string id) => Bosses.Find(b => b.Def.Id == id);

        internal static BossDef Def(string id) => LoadDefs().Find(d => d.Id == id);

        internal static string Unavailable(RainWorldGame game, BossDef def, bool inspectRoom = false)
        {
            if (def == null || def.Disabled) return "disabled";
            if (Aftermath.Closed(game)) return "closed";
            if (MonsterDefs.Get(def.Monster, def.Roam ? game?.world?.region?.name : def.Region)?.Body is Creatures.MonsterBody body && !body.Available) return "bodyMissing";
            if (game?.overWorld == null) return "checking";
            if (def.Roam)
                return def.Regions.Length > 0 && !Array.Exists(def.Regions, r => game.overWorld.GetRegion(r) != null) ? "regionMissing" : null;
            if (game.overWorld.GetRegion(def.Region) == null) return "regionMissing";
            return inspectRoom || game.world?.region?.name == def.Region
                ? WorldSys.WorldMapData.LocationError(game, def.Region, def.Room) : null;
        }

        internal static bool Fire(string name)
        {
            bool any = false;
            foreach (Boss b in Bosses)
            {
                BossDef d = b.Def;
                if (Unavailable(Stages.CurrentGame, d) != null || !(d.Trigger == name || (d.Trigger == "custom" && d.Id == name))) continue;
                if (b.State != BossState.Idle || b.Room == null) { Log.Info($"boss {d.Id}: trigger '{name}' ignored ({b.State}, room {b.Room?.abstractRoom.name ?? "none"})"); continue; }
                b.Trigger();
                any = true;
            }
            return any;
        }

        internal static bool IsBody(Creature c)
        {
            foreach (Boss b in Bosses)
                if (b.Body == c) return true;
            return false;
        }

        internal static Boss Showing { get; private set; }

        internal static bool Defeated(RainWorldGame game, string id) => SaveFlags.Has(game, "boss:" + id);

        internal static bool Waiting(RainWorldGame game, string id)
        {
            BossDef d = Def(id);
            if (Unavailable(game, d) != null || Held.Contains(id) || Down(game, d)) return false;
            Boss b = Get(id);
            return b == null || b.State == BossState.Idle;
        }

        private static readonly HashSet<string> Held = new HashSet<string>();

        internal static bool Paused(string id) => Held.Contains(id);

        internal static bool Restart(RainWorldGame game, string id, bool fight = true)
        {
            Boss b = Get(id);
            if (b == null || (fight && Unavailable(game, b.Def, true) != null)) return false;
            if (Active(b)) Reset(b, "tester restart");
            SaveFlags.Clear(game, "boss:" + id);
            b.State = BossState.Idle;
            if (fight) Held.Remove(id);
            else Held.Add(id);
            if (fight) b.TesterRestart(game);
            return true;
        }

        private static bool Down(RainWorldGame game, BossDef d)
        {
            if (!Defeated(game, d.Id)) return false;
            if (d.NoRespawn) return true;
            return int.TryParse(SaveFlags.Value(game, "bossCycle:" + d.Id), out int at) && Stages.Cycle(game) < at + d.RespawnCycles;
        }

        private static void Tick(RainWorldGame game)
        {
            if (!game.IsStorySession) return;
            if (game != _game)
            {
                _game = game;
                Bosses.Clear();
                foreach (BossDef d in LoadDefs()) Bosses.Add(Create(d));
            }
            // 联机时 Boss 的生成与战斗流程只由房主推进，其他人按同步来的本体显示血条
            if (!Online.OnlineModule.IsHost) { MirrorShowing(game); return; }
            if (game.world != null && game.world != _world)
            {
                _world = game.world;
                foreach (Boss b in Bosses) BossArena.ClaimDen(game.world, b.Def);
            }
            Player player = PlayerSys.TerraPlayers.Local(game);
            Showing = null;
            if (player == null || game.world?.region == null) return;
            string region = game.world.region.name;
            foreach (Boss b in Bosses)
            {
                if (Unavailable(game, b.Def) != null || Held.Contains(b.Def.Id)) continue;
                // 战斗中换了区域同离开房间；游荡型不写 region 为任意区域
                if (!b.Def.InRegion(region))
                {
                    if (Active(b)) Reset(b, "player left the region");
                    continue;
                }
                Player focus = Focus(game, b);
                if (b.Def.Roam)
                {
                    if (b.State == BossState.Defeated) b.State = BossState.Idle;
                    StepRoam(b, focus);
                    if (b.State == BossState.Fight && b.Body != null && player.room == b.Room) Showing = b;
                    continue;
                }
                bool down = Down(game, b.Def);
                if (b.State == BossState.Defeated)
                {
                    if (down) continue;
                    b.State = BossState.Idle;
                    Log.Info($"boss {b.Def.Id}: respawned (cycle {Stages.Cycle(game)})");
                }
                else if (b.State == BossState.Idle && down) { b.State = BossState.Defeated; continue; }
                Step(b, focus);
                if (b.State == BossState.Fight && player.room == b.Room) Showing = b;
            }
        }

        private static Player Focus(RainWorldGame game, Boss b)
        {
            string room = b.Def.Roam ? b.Room?.abstractRoom.name : b.Def.Room;
            return PlayerSys.TerraPlayers.Prefer(game, p => room != null && !p.dead && p.room?.abstractRoom.name == room);
        }

        internal static string BossIdOf(Creature c) => c == null ? null : Bosses.Find(b => b.Body == c)?.Def.Id;

        private static void MirrorShowing(RainWorldGame game)
        {
            Showing = null;
            Room room = PlayerSys.TerraPlayers.Local(game)?.room;
            if (room == null) return;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && !c.dead && Online.OnlineModule.BossIdOf(c) is string id && Get(id) is Boss b)
                {
                    b.Body = c;
                    Showing = b;
                    return;
                }
        }

        private static void Step(Boss b, Player player)
        {
            Room room = player.room;
            bool inside = room != null && !player.inShortcut && room.abstractRoom.name == b.Def.Room;
            // 进出管道途中不算离开；玩家死亡同离开
            bool left = (!inside && !player.inShortcut) || player.dead;
            switch (b.State)
            {
                case BossState.Idle:
                    if (!inside) { b.Room = null; return; }
                    if (player.dead) return;
                    b.Room = room;
                    if (b.Def.Trigger == "enter") b.Trigger();
                    else b.IdleUpdate(player);
                    break;
                case BossState.Triggered:
                    if (left) { Reset(b, "player left"); return; }
                    Begin(b, player);
                    break;
                case BossState.Emerging:
                    if (left || b.Body == null || b.Body.slatedForDeletetion) { Reset(b, player.dead ? "player died" : "player left"); return; }
                    BossArena.Guard(b);
                    if (b.Body.inShortcut || b.Body.room != b.Room) return;
                    StartFight(b, $"emerged at {b.Room.GetTilePosition(b.Body.mainBodyChunk.pos)}");
                    break;
                case BossState.Fight:
                    if (b.Body == null || b.Body.dead || (b.Health?.Life ?? 0) <= 0) { Win(b, player); return; }
                    // 在房内管道里：room 为空，钻出来前不推进
                    if (!left && b.Body.inShortcut && !b.Body.slatedForDeletetion) return;
                    if (left || b.Body.slatedForDeletetion || b.Body.room != b.Room) { Reset(b, player.dead ? "player died" : "player left"); return; }
                    BossArena.Guard(b);
                    // 雨世界 AI 仍会随机想去别的房间
                    AbstractCreatureAI ai = b.Body.abstractCreature.abstractAI;
                    if (ai != null && ai.WantToMigrate) ai.migrationDestination = b.Body.abstractCreature.pos;
                    AdvancePhase(b);
                    b.FightUpdate(player);
                    break;
            }
        }

        private static void AdvancePhase(Boss b)
        {
            CreatureHealth h = b.Health;
            if (h == null) return;
            float frac = (float)h.Life / h.LifeMax;
            while (b.Phase < b.Def.Phases.Count - 1 && frac <= ContentDb.Float(b.Def.Phases[b.Phase], "untilLife", 0f))
            {
                b.Phase++;
                Log.Info($"boss {b.Def.Id}: phase {b.Phase} ({ContentDb.Str(b.Def.Phases[b.Phase], "name", "")}), life {h.Life}/{h.LifeMax}");
            }
            bool last = b.Phase >= b.Def.Phases.Count - 1;
            h.LifeFloor = b.Def.PhaseFloor && !last ? (int)Math.Floor(ContentDb.Float(b.Def.Phases[b.Phase], "untilLife", 0f) * h.LifeMax) : 0;
        }

        private static void Begin(Boss b, Player player)
        {
            // 玩家可能经传送先到，目标房间的 AI 地图还没载完
            if (b.Room == null || !b.Room.readyForAI) return;
            if (Unavailable(b.Room.game, b.Def) != null) { Reset(b, "unavailable"); return; }
            if (!b.Def.Roam) BossArena.ClearRoom(b.Room, b);
            Creature body = b.Def.Roam ? b.SpawnRoaming(b.Room, player) : b.Spawn(b.Room);
            if (body == null) { b.State = BossState.Idle; return; }
            b.Phase = 0;
            b.Away = 0;
            Setup(b, body, null);
            if (!b.Def.Roam) BossArena.Lock(b, true);
            AdvancePhase(b);
            if (body.inShortcut) b.State = BossState.Emerging;
            else StartFight(b, "spawned");
        }

        private static void Setup(Boss b, Creature body, int? life)
        {
            b.Body = body;
            body.abstractCreature.saveCreature = false;
            // 替身等不经 Monsters.Create 生成的本体也算这只怪
            Creatures.Monsters.Assign(body.abstractCreature, b.Def.Monster);
            MonsterDef m = b.Def.MonsterDef;
            if (m == null) Log.Error($"boss {b.Def.Id}: no monster '{b.Def.Monster}', using defaults");
            CreatureHealth.Stats st = m?.Stats ?? MonsterDefs.DefaultStats;
            CreatureHealth h = CreatureHealth.For(body);
            int grow = MonsterDefs.GrowthLevels(m, Stages.Tier(body.abstractCreature.world?.game));
            float lifeScale = MonsterDefs.DifficultyScale(m, "life", true, body.room?.game) * (1f + (m?.GrowthLife ?? 0f) * grow);
            h.SetMax((int)Math.Round(st.Life * lifeScale));
            if (life.HasValue) h.Life = Math.Max(1, Math.Min(h.LifeMax, life.Value));
            h.Defense = st.Defense + (int)Math.Round((m?.GrowthDefense ?? 0f) * grow);
            h.KnockBackResist = st.KnockBackResist * WorldOptions.Scale("knockback", 1f, body.room?.game);
            h.Boss = true;
            h.DpsCap = (int)Math.Round(b.Def.DpsCap * lifeScale);
            h.Drops = b.Def.Drops;
            h.SetBuffImmune(m?.BuffImmune, m?.BuffImmuneAll ?? false);
            h.Damage = m != null ? new Dictionary<string, int>(m.Damage) : null;
            if (b.Behavior != null) Creatures.CreatureBehaviors.Attach(body, b.Behavior);
        }

        private static void StepRoam(Boss b, Player player)
        {
            Room room = player.room;
            bool moving = room == null || player.inShortcut;
            switch (b.State)
            {
                case BossState.Idle:
                    b.Room = null;
                    return;
                case BossState.Triggered:
                    if (player.dead || moving || EndsRoam(room)) { Reset(b, "summon cancelled"); return; }
                    b.Room = room;
                    Begin(b, player);
                    return;
                case BossState.Fight:
                    if (b.Body != null && (b.Body.dead || (b.Health?.Life ?? 0) <= 0)) { Win(b, player); return; }
                    if (player.dead) { Reset(b, "player died"); return; }
                    if (!moving && EndsRoam(room)) { Reset(b, $"player entered {room.abstractRoom.name}"); return; }
                    // 本体所在房间被抽象化时随之销毁，凭 Carry 再追
                    if (b.Body != null && b.Body.slatedForDeletetion) b.Body = null;
                    if (b.Body != null) b.Carry = TerraCarry.Of(b.Body) ?? b.Carry;
                    if (!moving)
                    {
                        if (room == b.Room && b.Body != null) b.Away = 0;
                        else if (++b.Away >= Boss.Ticks(b.Def.Follow) || (room == b.Room && b.Body == null)) Relocate(b, player);
                    }
                    if (b.Body == null) return;
                    AdvancePhase(b);
                    b.FightUpdate(player);
                    return;
            }
        }

        private static void Relocate(Boss b, Player player)
        {
            string from = b.Room?.abstractRoom.name;
            if (b.Body != null) b.Despawn();
            b.Room = player.room;
            b.Away = 0;
            Creature body = b.Follow(b.Room, player, b.Carry);
            if (body == null) { Reset(b, "cannot follow"); return; }
            Setup(b, body, b.Carry?.Life);
            if (body is Creatures.TerraCreature n) n.Ai.Arrive(n);
            b.Note($"followed from {from} into {b.Room.abstractRoom.name}, life {b.Health?.Life}");
        }

        internal static bool EndsRoam(Room room)
        {
            AbstractRoom ar = room?.abstractRoom;
            if (ar == null || ar.shelter || ar.gate) return true;
            foreach (Boss b in Bosses)
                if (!b.Def.Roam && b.Def.Room == ar.name && Active(b)) return true;
            return false;
        }

        internal static bool IsSummonItem(int item) => item > 0 && LoadDefs().Exists(d => !d.Disabled && d.SummonItem == item);

        private static Boss SummonedBy(int item) => Bosses.Find(x => !x.Def.Disabled && x.Def.SummonItem == item);

        internal static bool CanSummon(Player p, int item)
        {
            Boss b = SummonedBy(item);
            if (b == null || p?.room == null || p.inShortcut || p.dead || Held.Contains(b.Def.Id) || Active(b) || Unavailable(p.room.game, b.Def) != null) return false;
            if (!b.Def.Roam) return p.room.abstractRoom.name == b.Def.Room && SummonAllowed(b.Def, p.room.game);
            if (EndsRoam(p.room)) return false;
            return b.Def.InRegion(p.room.world?.region?.name);
        }

        private static bool SummonAllowed(BossDef d, RainWorldGame game) => !ContentDb.Has(d.Raw, "summonWhen") || Conditions.Check(d.Raw["summonWhen"], game);

        internal static string SummonRefusal(Player p, int item)
        {
            Boss b = SummonedBy(item);
            if (b == null || p?.room == null || Active(b)) return null;
            string unavailable = Unavailable(p.room.game, b.Def);
            if (unavailable != null) return "availability." + unavailable;
            if (b.Def.Roam) return EndsRoam(p.room) ? "msg.summon.refused" : null;
            if (p.room.abstractRoom.name != b.Def.Room) return ContentDb.Str(b.Def.Raw, "summonHint", "msg.summon.refused");
            return SummonAllowed(b.Def, p.room.game) ? null : ContentDb.Str(b.Def.Raw, "summonHintWhen", "msg.summon.refused");
        }

        internal static bool Summon(Player p, int item)
        {
            if (!CanSummon(p, item)) return false;
            Boss b = SummonedBy(item);
            Summon(b, p, "summoned by item " + item);
            string text = ContentDb.Str(b.Def.Raw, "summonText", null);
            if (text != null) UI.TerraChat.Add(VanillaDataSys.TerraLang.Get(text), new UnityEngine.Color32(50, 255, 130, 255));
            return true;
        }

        internal static bool SummonNow(string id, Player p)
        {
            Boss b = Get(id);
            if (b == null || !b.Def.Roam || p?.room == null || p.dead || p.inShortcut || Active(b)
                || Unavailable(p.room.game, b.Def) != null || !b.Def.InRegion(p.room.world.region?.name) || EndsRoam(p.room)) return false;
            Held.Remove(id);
            Summon(b, p, "summoned by tester");
            return true;
        }

        private static void Summon(Boss b, Player p, string how)
        {
            b.Room = p.room;
            b.State = BossState.Triggered;
            Log.Info($"boss {b.Def.Id}: {how} in {p.room.abstractRoom.name}");
        }

        private static void StartFight(Boss b, string how)
        {
            b.State = BossState.Fight;
            if (b.Announced) Announce("Announcement.HasAwoken", b);
            b.Note($"fight ({how}), {b.Body.Template.type} life {b.Health?.Life}");
        }

        private static bool Active(Boss b) => b.State == BossState.Triggered || b.State == BossState.Emerging || b.State == BossState.Fight;

        private static void Reset(Boss b, string why)
        {
            b.Despawn();
            RemoveMinions(b);
            if (!b.Def.Roam) BossArena.Lock(b, false);
            b.State = BossState.Idle;
            Log.Info($"boss {b.Def.Id}: reset ({why})");
            b.Room = null;
        }

        private static void Win(Boss b, Player player)
        {
            CreatureHealth h = b.Health;
            b.Note($"body down: life {h?.Life}, dead {b.Body?.dead}, at {(b.Body != null && b.Room != null ? b.Room.GetTilePosition(b.Body.mainBodyChunk.pos).ToString() : "-")}, killed by {b.Body?.killTag?.creatureTemplate.type.value ?? "-"}");
            // 非泰拉伤害致死时补发掉落
            if (b.Body != null && h != null && h.Life > 0) Items.CreatureDrops.OnKilled(b.Body);
            // 打败时随从留在原地（它们本就不存档）
            b.Minions.Clear();
            b.Carry = null;
            if (!b.Def.Roam) BossArena.Lock(b, false);
            b.State = BossState.Defeated;
            if (b.Announced) Announce("Announcement.HasBeenDefeated_Single", b);
            RainWorldGame game = b.Room?.game ?? player.abstractCreature.world.game;
            bool first = !Defeated(game, b.Def.Id);
            using (b.Def.Milestone ? SaveFlags.Milestone() : null)
            {
                SaveFlags.Set(game, "boss:" + b.Def.Id);
                SaveFlags.SetValue(game, "bossCycle:" + b.Def.Id, Stages.Cycle(game).ToString());
                if (first && b.Def.Main && b.Def.CapAfter > 0) Stages.RaiseCap(game, b.Def.CapAfter);
                if (first) StoryActions.Run(b.Def.OnDefeat, new ActionContext { Game = game, Player = player, Source = "boss " + b.Def.Id });
            }
            if (b.Def.Milestone) game.rainWorld.progression.SaveDeathPersistentDataOfCurrentState(false, false);
            Log.Info($"boss {b.Def.Id}: defeated{(first ? "" : " again")} at cycle {Stages.Cycle(game)}, tier now {Stages.Tier(game)}");
            b.Defeated();
            Creatures.CreatureBehaviors.Detach(b.Body);
            b.Body = null;
        }

        private static void RemoveMinions(Boss b)
        {
            int n = 0;
            foreach (AbstractCreature ac in b.Minions)
            {
                if (ac.slatedForDeletion) continue;
                ac.realizedCreature?.Destroy();
                ac.Room?.RemoveEntity(ac);
                ac.Destroy();
                n++;
            }
            b.Minions.Clear();
            b.Carry = null;
            if (n > 0) b.Note($"removed {n} minions");
        }

        private static void Announce(string key, Boss b) =>
            UI.TerraChat.Add(VanillaDataSys.TerraLang.Get(key).Replace("{0}", b.Def.Name), new UnityEngine.Color32(175, 75, 255, 255));
    }
}
