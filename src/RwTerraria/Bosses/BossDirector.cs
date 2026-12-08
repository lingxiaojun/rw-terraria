using System;
using System.Collections.Generic;
using System.Reflection;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Bosses
{
    // 推进 Boss 的触发、生命周期与进度结算。
    internal static partial class BossDirector
    {
        private static List<BossDef> _defs;
        private static Dictionary<string, Type> _behaviors;
        private static readonly List<Boss> Bosses = new List<Boss>();
        private static RainWorldGame _game;
        private static World _world;
        // 除闭合外的不可用原因同一世界里不变，可缓存。
        private static readonly Dictionary<BossDef, string> UnavailableIn = new Dictionary<BossDef, string>();
        private static World _unavailableWorld;

        internal static IEnumerable<BossDef> Defs => LoadDefs();

        internal static void Enable()
        {
            CreatureHealth.OnPlayerStrike += (p, c, dealt) =>
            {
                foreach (Boss b in Bosses)
                    if (b.Body == c && b.State == BossState.Present && !b.Provoked) { b.Provoked = true; b.Note("provoked"); }
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                try { Tick(self); }
                catch (Exception e) { Log.Error("boss director: " + e); }
            };
            On.SaveState.SessionEnded += (orig, self, game, survived, malnourished) =>
            {
                foreach (Boss b in Bosses)
                {
                    if (Active(b)) Reset(b, "session ended");
                    if (b.State == BossState.Present) Leave(b, "session ended");
                }
                orig(self, game, survived, malnourished);
            };
            BossArena.Enable();
            MoonLord.Rift.Enable();
            MoonLord.RiftLoop.Enable();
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
                if ((b.State == BossState.Emerging || b.State == BossState.Fight || b.State == BossState.Present && b.Guarded) && b.Room?.abstractRoom == r) return b;
            return null;
        }

        internal static bool Holding(AbstractRoom r)
        {
            if (r != null) foreach (Boss b in Bosses) if (b.Holding && b.Def.Room == r.name) return true;
            return false;
        }

        internal static bool Settled(Room room) => room.game != _game || room.world == _world && !Holding(room.abstractRoom);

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

        internal static Boss Get(string id)
        {
            foreach (Boss b in Bosses) if (b.Def.Id == id) return b;
            return null;
        }

        internal static BossDef Def(string id) => LoadDefs().Find(d => d.Id == id);

        internal static string Unavailable(RainWorldGame game, BossDef def, bool inspectRoom = false)
        {
            if (def == null) return "disabled";
            if (MonsterDefs.Get(def.Id, def.Region)?.Body is Creatures.MonsterBody body && !body.Available) return "bodyMissing";
            if (game?.overWorld == null) return "checking";
            if (!WorldSys.WorldMapData.HasRegion(game, def.Region)) return "regionMissing";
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

        internal static bool SoloArena(string room)
        {
            foreach (Boss b in Bosses) if (b.Def.Solo && b.Def.Room == room) return true;
            return false;
        }

        internal static bool IsBody(Creature c)
        {
            foreach (Boss b in Bosses)
                if (b.Body == c) return true;
            return false;
        }

        internal static Boss Showing { get; private set; }

        internal static bool Defeated(RainWorldGame game, string id) => SaveFlags.Has(game, "boss:" + id);

        private static readonly HashSet<string> Held = new HashSet<string>();

        internal static bool Restart(RainWorldGame game, string id, bool fight = true)
        {
            Boss b = Get(id);
            if (b == null || (fight && Unavailable(game, b.Def, true) != null)) return false;
            if (Active(b)) Reset(b, "tester restart");
            SaveFlags.Clear(game, "boss:" + id);
            SaveFlags.SetValue(game, "bossCycle:" + id, null);
            b.State = BossState.Idle;
            if (fight) Held.Remove(id);
            else Held.Add(id);
            if (fight) b.TesterRestart(game);
            return true;
        }

        private static bool Down(RainWorldGame game, BossDef d)
        {
            if (d.NoRespawn && Defeated(game, d.Id)) return true;
            return int.TryParse(SaveFlags.Value(game, "bossCycle:" + d.Id), out int at) && Stages.Cycle(game) < at + d.RespawnCycles;
        }

        private static void Tick(RainWorldGame game)
        {
            if (!game.IsStorySession) return;
            if (game != _game)
            {
                _game = game;
                Held.Clear();
                Bosses.Clear();
                foreach (BossDef d in LoadDefs()) Bosses.Add(Create(d));
            }
            if (game.world != null && game.world != _world)
            {
                _world = game.world;
                foreach (Boss b in Bosses) BossArena.ClaimDen(game.world, b.Def);
            }
            Player player = PlayerSys.TerraPlayers.Local(game);
            Showing = null;
            TickScattering(game);
            if (player == null || game.world?.region == null) return;
            string region = game.world.region.name;
            if (game.world != _unavailableWorld) { _unavailableWorld = game.world; UnavailableIn.Clear(); }
            foreach (Boss b in Bosses) b.Holding = false;
            foreach (Boss b in Bosses)
            {
                if (!UnavailableIn.TryGetValue(b.Def, out string why))
                {
                    why = Unavailable(game, b.Def);
                    if (why != "checking") UnavailableIn[b.Def] = why;
                }
                if (why != null || Held.Contains(b.Def.Id)) continue;
                if (!Authority(game, b)) { Disown(b); continue; }
                if (!b.Def.InRegion(region))
                {
                    if (Active(b)) Reset(b, "player left the region");
                    if (b.State == BossState.Present) Leave(b, "player left the region");
                    continue;
                }
                Player focus = Focus(game, b);
                bool down = Down(game, b.Def);
                if (b.State == BossState.Defeated)
                {
                    if (down) { b.DownUpdate(focus); continue; }
                    b.State = BossState.Idle;
                    Log.Info($"boss {b.Def.Id}: respawned (cycle {Stages.Cycle(game)})");
                }
                else if (b.State == BossState.Idle && down) { b.State = BossState.Defeated; continue; }
                if (b.Def.Resident && (b.State == BossState.Idle || b.State == BossState.Present)) StepResident(b, focus ?? player);
                else Step(b, focus);
                if ((b.State == BossState.Fight || b.State == BossState.Retreat || Standoff(b, player)) && player.room == b.Room) Showing = b;
            }
            if (Showing == null) MirrorShowing(game);
        }

        // 联机时每个 Boss 只由负责它场地的机器（Meadow 房间控制者）推进。
        private static bool Authority(RainWorldGame game, Boss b)
        {
            if (!Online.OnlineModule.InLobby) return true;
            Room r = game.world?.GetAbstractRoom(b.Def.Room)?.realizedRoom;
            return r != null && Online.OnlineModule.OwnsRoom(r);
        }

        private static void Disown(Boss b)
        {
            b.Holding = false;
            if (b.State == BossState.Idle || b.State == BossState.Defeated) return;
            BossArena.Lock(b, false);
            b.Note($"handed over ({b.State})");
            b.Body = null;
            b.Minions.Clear();
            b.Guarded = false;
            b.State = BossState.Idle;
            b.Room = null;
        }

        private static bool Adopt(Boss b, Room room)
        {
            if (!Online.OnlineModule.InLobby) return false;
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is Creature c) || c.dead || Online.OnlineModule.BossIdOf(c) != b.Def.Id || !b.Adopt(room, c)) continue;
                b.Room = room;
                Setup(b, c, CreatureHealth.For(c).Life);
                b.Phase = 0;
                AdvancePhase(b);
                BossArena.Lock(b, true);
                b.State = BossState.Fight;
                b.Note($"adopted, life {b.Health?.Life}");
                return true;
            }
            return false;
        }

        // 替身等本体会随掌管的人离开，接着打时血量沿用本机最后看到的
        private static bool Resume(Boss b, Room room)
        {
            if (!Online.OnlineModule.InLobby || b.MirroredRoom != room || UnityEngine.Time.realtimeSinceStartup - b.MirroredAt > 10f || !room.readyForAI) return false;
            int? life = b.Body != null ? CreatureHealth.For(b.Body).Life : (int?)null;
            b.Resuming = true;
            Creature body;
            try { body = b.Spawn(room); }
            finally { b.Resuming = false; }
            b.MirroredRoom = null;
            if (body == null) return false;
            b.Room = room;
            b.Phase = 0;
            Setup(b, body, life);
            AdvancePhase(b);
            BossArena.Lock(b, true);
            b.State = BossState.Fight;
            b.Note($"resumed, life {b.Health?.Life}");
            return true;
        }

        private static Player Focus(RainWorldGame game, Boss b)
        {
            string room = b.Def.Room;
            return PlayerSys.TerraPlayers.Prefer(game, p => room != null && !p.dead && p.room?.abstractRoom.name == room);
        }

        private static Boss BodyOf(Creature c)
        {
            if (c != null) foreach (Boss b in Bosses) if (b.Body == c) return b;
            return null;
        }

        internal static string BossIdOf(Creature c) => BodyOf(c)?.Def.Id;

        internal static float[] PartsOf(Creature c) => BodyOf(c)?.Parts;

        internal static void PartHit(Creature body, int part)
        {
            Boss b = BodyOf(body);
            if (b != null && b.State == BossState.Fight) b.PartHit(part);
        }

        internal static void RemoteEvent(string id, string kind, UnityEngine.Vector2 at, UnityEngine.Vector2 look, Creature target) => Get(id)?.RemoteEvent(kind, at, look, target);

        private static WorldSys.FineGrid _mirrorLocked;

        private static void MirrorShowing(RainWorldGame game)
        {
            Showing = null;
            Room room = PlayerSys.TerraPlayers.Local(game)?.room;
            Boss found = null;
            if (room != null && Online.OnlineModule.InLobby)
                foreach (AbstractCreature ac in room.abstractRoom.creatures)
                {
                    if (!(ac.realizedCreature is Creature c) || c.dead || !(Online.OnlineModule.BossIdOf(c) is string id) || !(Get(id) is Boss b) || Authority(game, b)) continue;
                    b.Body = c;
                    found = b;
                    break;
                }
            Showing = found;
            if (found != null) { found.MirroredAt = UnityEngine.Time.realtimeSinceStartup; found.MirroredRoom = room; }
            found?.Mirror(room);
            WorldSys.FineGrid g = found != null ? WorldSys.FineGrid.For(room) : null;
            if (_mirrorLocked != null && _mirrorLocked != g) { _mirrorLocked.Locked = false; _mirrorLocked.LockAllowedTiles = new int[0]; _mirrorLocked = null; }
            if (g != null && !g.Locked) { g.Locked = true; g.LockAllowedTiles = found.Def.AllowPlace; _mirrorLocked = g; }
        }

        private static void Step(Boss b, Player player)
        {
            Room room = player.room;
            bool inside = room != null && !player.inShortcut && room.abstractRoom.name == b.Def.Room;
            bool gone = player.dead || PlayerSys.EchoPowers.Lingering(player);
            bool left = (!inside && !player.inShortcut) || gone;
            bool fallen = player.dead || inside && PlayerSys.EchoPowers.Lingering(player);
            switch (b.State)
            {
                case BossState.Idle:
                    if (!inside) { b.Room = null; return; }
                    if (gone) return;
                    b.Room = room;
                    if (Adopt(b, room) || Resume(b, room)) return;
                    if (b.Def.Trigger == "enter") b.Trigger();
                    else b.IdleUpdate(player);
                    break;
                case BossState.Triggered:
                    if (left) { Reset(b, "player left"); return; }
                    Begin(b, player);
                    break;
                case BossState.Emerging:
                    if (left || b.Body == null || b.Body.slatedForDeletetion) { Reset(b, gone ? "player died" : "player left"); return; }
                    BossArena.Guard(b);
                    if (b.Body.inShortcut || b.Body.room != b.Room || b.Body.mainBodyChunk.pos.y > b.Room.PixelHeight - 40f) return;
                    StartFight(b, $"emerged at {b.Room.GetTilePosition(b.Body.mainBodyChunk.pos)}");
                    break;
                case BossState.Fight:
                    if (b.Body == null || b.Body.dead || (b.Health?.Life ?? 0) <= 0 || b.Conceded) { Win(b, player); return; }
                    if (b.Withdrawn)
                    {
                        BossArena.Lock(b, false);
                        b.Body = null;
                        b.State = BossState.Idle;
                        return;
                    }
                    if (!left && b.Body.inShortcut && !b.Body.slatedForDeletetion) return;
                    if (fallen && !b.Body.slatedForDeletetion && b.Body.room == b.Room)
                    {
                        BossArena.Lock(b, false);
                        b.BeginRetreat();
                        b.State = BossState.Retreat;
                        b.Note($"retreating, life {b.Health?.Life}");
                        return;
                    }
                    if (left || b.Body.slatedForDeletetion || b.Body.room != b.Room) { Reset(b, gone ? "player died" : "player left"); return; }
                    BossArena.Guard(b);
                    AbstractCreatureAI ai = b.Body.abstractCreature.abstractAI;
                    if (ai != null && ai.WantToMigrate) ai.migrationDestination = b.Body.abstractCreature.pos;
                    if (b.Def.Resident && Friendly(b, player)) { Calm(b); return; }
                    AdvancePhase(b);
                    b.FightUpdate(player);
                    break;
                case BossState.Retreat:
                    if (!gone && inside && b.Body != null && !b.Body.slatedForDeletetion && !b.Body.inShortcut && b.Body.room == b.Room)
                    {
                        b.Rejoin();
                        BossArena.Lock(b, true);
                        b.State = BossState.Fight;
                        b.Note($"player is back, fight resumes at life {b.Health?.Life}");
                        return;
                    }
                    if (!fallen) { Reset(b, "player left"); return; }
                    if (!b.Retreat()) return;
                    Scatter(b);
                    Reset(b, "went home", true);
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
            // 玩家可能经传送先到，目标房间的 AI 地图还没载完。
            if (b.Room == null || !b.Room.readyForAI) return;
            if (Unavailable(b.Room.game, b.Def) != null) { Reset(b, "unavailable"); return; }
            BossArena.ClearRoom(b.Room, b);
            Creature body = b.Spawn(b.Room);
            if (body == null) { b.State = BossState.Idle; return; }
            b.Phase = 0;
            Setup(b, body, null);
            BossArena.Lock(b, true);
            AdvancePhase(b);
            if (body.inShortcut) b.State = BossState.Emerging;
            else StartFight(b, "spawned");
        }

        private static void Setup(Boss b, Creature body, int? life)
        {
            b.Body = body;
            body.abstractCreature.saveCreature = false;
            // 替身等不经 Monsters.Create 生成的本体也算这只怪。
            Creatures.Monsters.Assign(body.abstractCreature, b.Def.Id);
            if (body is Lizard l && l.AI != null) Creatures.LizardBody.NoRetreat(l.AI);
            MonsterDef m = b.Def.MonsterDef;
            if (m == null) Log.Error($"boss {b.Def.Id}: monster.json unreadable, using defaults");
            CreatureHealth.Stats st = m?.Stats ?? MonsterDefs.DefaultStats;
            CreatureHealth h = CreatureHealth.For(body);
            float lifeScale = WorldOptions.Scale("life", 1f, body.room?.game);
            h.SetMax((int)Math.Round(st.Life * lifeScale));
            if (life.HasValue) h.Life = Math.Max(1, Math.Min(h.LifeMax, life.Value));
            h.Defense = st.Defense;
            h.KnockBackResist = st.KnockBackResist * WorldOptions.Scale("knockback", 1f, body.room?.game);
            h.Boss = true;
            h.DpsCap = (int)Math.Round(b.Def.DpsCap * lifeScale);
            h.Drops = b.Def.Drops;
            h.SetBuffImmune(m?.BuffImmune, m?.BuffImmuneAll ?? false);
            h.Damage = m != null ? new Dictionary<string, int>(m.Damage) : null;
            if (b.Behavior != null) Creatures.CreatureBehaviors.Attach(body, b.Behavior);
        }

        private static void StartFight(Boss b, string how)
        {
            b.State = BossState.Fight;
            if (b.Def.Solo) Online.OnlineModule.SummonTo(b.Def.Region, b.Def.Room);
            b.Note($"fight ({how}), {b.Body.Template.type} life {b.Health?.Life}");
        }

        private static bool Active(Boss b) => b.State == BossState.Triggered || b.State == BossState.Emerging || b.State == BossState.Fight || b.State == BossState.Retreat;

        private static void Reset(Boss b, string why, bool home = false)
        {
            Remember(b);
            if (home) b.Rest();
            else b.Despawn();
            RemoveMinions(b);
            BossArena.Lock(b, false);
            b.State = BossState.Idle;
            b.Note($"reset ({why})");
            b.Room = null;
        }

        private static void Win(Boss b, Player player)
        {
            CreatureHealth h = b.Health;
            b.Note($"body down: life {h?.Life}, dead {b.Body?.dead}, at {(b.Body != null && b.Room != null ? b.Room.GetTilePosition(b.Body.mainBodyChunk.pos).ToString() : "-")}, killed by {b.Body?.killTag?.creatureTemplate.type.value ?? "-"}");
            if (b.Body != null && h != null && h.Life > 0) Items.CreatureDrops.OnKilled(b.Body);
            b.Minions.Clear();
            BossArena.Lock(b, false);
            b.State = BossState.Defeated;
            RainWorldGame game = b.Room?.game ?? player.abstractCreature.world.game;
            bool first = !Defeated(game, b.Def.Id);
            using (b.Def.Milestone ? SaveFlags.Milestone() : null)
            {
                SaveFlags.Set(game, "boss:" + b.Def.Id);
                SaveFlags.SetValue(game, "bossCycle:" + b.Def.Id, Stages.Cycle(game).ToString());
                SaveFlags.SetValue(game, MemKey(b), null);
                if (first) StoryActions.Run(b.Def.OnDefeat, new ActionContext { Game = game, Player = player, Source = "boss " + b.Def.Id });
            }
            if (b.Def.Milestone) game.rainWorld.progression.SaveDeathPersistentDataOfCurrentState(false, false);
            Log.Info($"boss {b.Def.Id}: defeated{(first ? "" : " again")} at cycle {Stages.Cycle(game)}, tier now {Stages.Tier(game)}");
            DropKinFavor(b, player, game);
            b.Defeated();
            Creatures.CreatureBehaviors.Detach(b.Body);
            b.Body = null;
        }

        private static readonly List<AbstractCreature> Scattering = new List<AbstractCreature>();

        private static void Scatter(Boss b)
        {
            foreach (AbstractCreature ac in b.Minions) Dismiss(ac);
            b.Minions.Clear();
        }

        internal static void Dismiss(AbstractCreature ac)
        {
            if (!ac.slatedForDeletion && !Scattering.Contains(ac)) Scattering.Add(ac);
        }

        private static void TickScattering(RainWorldGame game)
        {
            for (int i = Scattering.Count - 1; i >= 0; i--)
            {
                AbstractCreature ac = Scattering[i];
                Creature c = ac.realizedCreature;
                Room room = c?.room;
                if (!ac.slatedForDeletion && ac.world == game.world && room != null)
                {
                    int exit = Array.FindIndex(room.abstractRoom.nodes, n => n.type == AbstractRoomNode.Type.Exit);
                    if (exit >= 0 && !c.dead) ac.abstractAI?.SetDestination(new WorldCoordinate(room.abstractRoom.index, -1, -1, exit));
                    if (Boss.InView(c)) continue;
                }
                if (!ac.slatedForDeletion)
                {
                    c?.Destroy();
                    ac.Room?.RemoveEntity(ac);
                    ac.Destroy();
                }
                Scattering.RemoveAt(i);
            }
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
            if (n > 0) b.Note($"removed {n} minions");
        }
    }
}
