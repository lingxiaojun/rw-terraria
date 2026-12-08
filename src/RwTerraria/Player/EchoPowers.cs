using System.Collections.Generic;
using MonoMod.RuntimeDetour;
using RWCustom;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 回响能力：见过的回响加生命回复，并按个数依次解锁各项能力。
    internal static class EchoPowers
    {
        internal const int Stance = 100900, StanceCooldown = 100901, Transcendent = 100903,
            BlinkCooldown = 100904, OfferCooldown = 100905, StillTime = 100906, StillCooldown = 100907, Linger = 100908;
        private const int EarlyTicks = 40, MaxTrails = 12;
        private const string MetBy = "echo:";

        internal static readonly Color Gold = new Color(1f, 0.73f, 0.37f);

        private static Dictionary<string, object> Cfg => ContentDb.Obj(ContentDb.Game, "echoPowers");
        private static float Num(string key, float fallback) => ContentDb.Float(Cfg, key, fallback);
        private static int Frames(string key, float fallback) => Mathf.RoundToInt(Num(key, fallback) * 60f);
        private static bool Has(string key, int fallback) => Seen() >= ContentDb.Int(Cfg, key, fallback);
        internal static int Needs(string key, int fallback) => ContentDb.Int(Cfg, key, fallback);
        internal static float Speed => PlayerStats.BaseMaxRunSpeed * Num("stanceSpeed", 0.5f);
        internal static float Radius => Num("ascendRadius", 60f);

        /// <summary>Feet 为房间 px。</summary>
        internal struct Trail
        {
            internal Vector2 Feet, Vel;
            internal float Alpha;
            internal int Dir;
        }

        internal sealed class State
        {
            internal bool Active, Aiming, Holding, Lingering, GivingUp;
            internal string Fatal;
            internal float Charge, LastCharge;
            internal Vector2 Aim;
            internal EchoStanceFx Fx;
            /// <summary>Soul、Rim、Still 为残魂、描边、凝时的程度；StillLeft 为真实秒数。</summary>
            internal float Soul, LastSoul, Rim, LastRim, Still, StillLeft;
            internal int TrailWait, SoulTicks;
            internal UI.TerraChat.Line Hint;
            internal readonly List<Trail> Trails = new List<Trail>();
        }

        private static readonly GameTable<Player, State> Table = new GameTable<Player, State>();
        private static readonly GameTable<AbstractCreature, AbstractCreature> Parent = new GameTable<AbstractCreature, AbstractCreature>();
        private static readonly GameTable<AbstractCreature, object> Early = new GameTable<AbstractCreature, object>(), Voided = new GameTable<AbstractCreature, object>();

        private static RainWorldGame _reconciled;

        internal static State For(Player p) => Table.GetValue(p, x => new State());

        internal static State Peek(Player p) => p != null && Table.TryGetValue(p, out State s) ? s : null;

        internal static bool InStance(Player p) => Peek(p)?.Active ?? false;

        internal static bool Lingering(Player p) => Peek(p)?.Lingering ?? false;

        internal static bool Floating(Player p) => Peek(p) is State s && (s.Active || s.Lingering);

        /// <summary>凝时中本机玩家的移动与用物品按此倍数补回原速。</summary>
        internal static float TimeScale(Player p) => Peek(p) is State s ? 1f / WorldSpeed(s) : 1f;

        private static float WorldSpeed(State s) => Mathf.Lerp(1f, Num("stillSpeed", 0.1875f), s.Still);

        internal static void Enable()
        {
            On.SaveState.GhostEncounter += (orig, self, ghost, rainWorld) =>
            {
                if (Saves.TerraSession.Active) Record(self.deathPersistentSaveData, ghost.value);
                orig(self, ghost, rainWorld);
            };
            TerraCreature.NpcSpawned += (parent, child) =>
            {
                Parent.Add(child, parent.abstractCreature);
                if (!(Root(parent.abstractCreature).realizedCreature is TerraCreature root) || root.Age <= EarlyTicks) Early.Add(child, Early);
            };
            On.MainLoopProcess.RawUpdate += (orig, self, dt) =>
            {
                if (!(self is RainWorldGame g) || g.GamePaused || !(Peek(TerraPlayers.Local(g)) is State s)) { orig(self, dt); return; }
                s.StillLeft = Mathf.Max(0f, s.StillLeft - dt);
                s.Still = Mathf.MoveTowards(s.Still, s.StillLeft > 0f ? 1f : 0f, dt * 4f);
                orig(self, dt * WorldSpeed(s));
            };
            // 残魂换层时世界的声音和画面仍按 0 层
            GameplayHooks.Track(new Hook(typeof(RainWorldGame).GetProperty("ActiveRippleLayer").GetGetMethod(),
                (System.Func<System.Func<RainWorldGame, int>, RainWorldGame, int>)((orig, self) => self.Players.Count > 0 && Lingering(self.Players[0].realizedCreature as Player) ? 0 : orig(self))));
        }

        internal static int Seen() => Saves.CharacterStore.Current.Echoes.Count;

        // 角色只在冬眠时存盘，所以见回响时另在世界的死亡保留数据里记下是谁见的。
        private static void Record(DeathPersistentSaveData d, string ghost)
        {
            Saves.CharacterData c = Saves.CharacterStore.Current;
            if (Progression.SaveFlags.Value(d, MetBy + ghost) == null) Progression.SaveFlags.SetValue(d, MetBy + ghost, c.Id);
            c.Echoes.Add(ghost);
        }

        // 旧存档没记是谁见的，归第一个进来的角色。
        internal static void Reconcile(RainWorldGame game)
        {
            if (!(Progression.Stages.Data(game) is DeathPersistentSaveData d)) return;
            Saves.CharacterData c = Saves.CharacterStore.Current;
            foreach (KeyValuePair<GhostWorldPresence.GhostID, int> g in d.ghostsTalkedTo)
            {
                if (g.Value < 2) continue;
                string by = Progression.SaveFlags.Value(d, MetBy + g.Key.value);
                if (by == null) Progression.SaveFlags.SetValue(d, MetBy + g.Key.value, by = c.Id);
                if (by == c.Id) c.Echoes.Add(g.Key.value);
            }
        }

        internal static void SetSeen(int n)
        {
            HashSet<string> echoes = Saves.CharacterStore.Current.Echoes;
            echoes.Clear();
            foreach (string id in new[] { "CC", "SI", "LF", "SH", "UW", "SB", "LC" })
                if (echoes.Count < n) echoes.Add(id);
        }

        internal static bool CanAscend(RainWorldGame game) =>
            Has("ascendEchoes", 6) && Progression.Stages.Data(game) is DeathPersistentSaveData d && d.karma >= d.karmaCap && d.karmaCap >= 9;

        internal static void Tick(Player p)
        {
            TerraBody body = TerraBody.Of(p);
            if (body == null || p.room == null) return;
            RainWorldGame game = p.room.game;
            if (_reconciled != game) { _reconciled = game; Reconcile(game); }
            PlayerBuffs b = PlayerBuffs.For(p);
            State s = For(p);
            bool ascend = CanAscend(game), busy = PlayerStats.Of(p).CCed;
            if (ascend) b.Add(Transcendent, 3);

            if (s.Lingering) LingerTick(p, s, b);
            if (s.Active && (!b.Has(Stance) || !body.CanLevitate || busy)) End(p, s, b);
            if (!s.Lingering)
            {
                if (TerraInput.Pressed(TerraAction.EchoStance))
                {
                    if (s.Active) End(p, s, b);
                    else if (Has("stanceEchoes", 2) && !b.Has(StanceCooldown) && body.CanLevitate && !busy) Begin(p, s, b);
                }
                if (TerraInput.Pressed(TerraAction.EchoBlink) && Has("blinkEchoes", 1) && !b.Has(BlinkCooldown) && body.CanBlink && !busy) Blink(p, s, b, body);
                if (TerraInput.Pressed(TerraAction.EchoStill) && Has("stillEchoes", 4) && !b.Has(StillCooldown) && s.StillLeft <= 0f && !busy) Still(p, s, b);
                if (TerraInput.Pressed(TerraAction.QuickHeal) && Has("offerEchoes", 3) && b.Has(PlayerBuffs.PotionSickness) && !b.Has(OfferCooldown)) Offer(p, s, b);
            }

            if (s.Active && (s.Fx == null || s.Fx.slatedForDeletetion || s.Fx.room != p.room)) p.room.AddObject(s.Fx = new EchoStanceFx(p));
            s.Aiming = s.Active && ascend;
            TerraPlayerState.For(p).EchoEyes = s.Aiming;
            Look(p, s, b);
            Aim(p, s, game);
        }

        private static void Look(Player p, State s, PlayerBuffs b)
        {
            if (s.StillLeft > 0f)
            {
                if (b.Find(StillTime) is PlayerBuffs.Buff still) still.Time = s.StillLeft * 60f + 2f;
                else b.Add(StillTime, Mathf.CeilToInt(s.StillLeft * 60f) + 2);
            }
            else b.Remove(StillTime);
            s.LastSoul = s.Soul;
            s.Soul = Mathf.MoveTowards(s.Soul, s.Lingering ? 1f : 0f, 0.1f);
            s.LastRim = s.Rim;
            s.Rim = Mathf.MoveTowards(s.Rim, s.Aiming ? 1f : 0f, 0.07f);
            for (int i = s.Trails.Count - 1; i >= 0; i--)
            {
                Trail t = s.Trails[i];
                t.Feet += t.Vel;
                t.Alpha -= 0.035f;
                if (t.Alpha <= 0f) s.Trails.RemoveAt(i);
                else s.Trails[i] = t;
            }
            if ((s.Aiming || s.StillLeft > 0f) && --s.TrailWait <= 0)
            {
                s.TrailWait = 5;
                AddTrail(s, TerraPlayerState.For(p), Vector2.zero, new Vector2(0f, 1.4f), 0.2f);
            }
        }

        private static void AddTrail(State s, TerraPlayerState ps, Vector2 offset, Vector2 vel, float alpha)
        {
            if (s.Trails.Count >= MaxTrails) s.Trails.RemoveAt(0);
            s.Trails.Add(new Trail { Feet = ps.BodyFeet + offset, Vel = vel, Alpha = alpha, Dir = ps.Direction });
        }

        private static void Aim(Player p, State s, RainWorldGame game)
        {
            s.LastCharge = s.Charge;
            s.Aim = TerraInput.MouseRoom(game.cameras[0]);
            s.Holding = s.Aiming && !TerraInput.UiCapturesMouse && TerraInput.IsHeld(TerraAction.UseItem);
            if (!s.Holding) { s.Charge = 0f; return; }
            s.Charge += 1f / (Num("chargeSeconds", 1.5f) * 40f);
            if (s.Charge < 1f) return;
            s.Charge = 0f;
            Burst(p, s.Aim);
        }

        private static void Begin(Player p, State s, PlayerBuffs b)
        {
            s.Active = true;
            b.Add(Stance, Frames("stanceSeconds", 10f));
            Projectiles.Grapples.ReleaseAll(p);
            p.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, p.mainBodyChunk, false, 1f, 1f);
            p.room.AddObject(new ShockWave(p.bodyChunks[1].pos, 100f, 0.07f, 6));
        }

        private static void End(Player p, State s, PlayerBuffs b)
        {
            s.Active = s.Aiming = s.Holding = false;
            s.Charge = 0f;
            b.Remove(Stance);
            b.Add(StanceCooldown, Frames("stanceCooldown", 5f));
            p.room?.PlaySound(SoundID.HUD_Pause_Game, p.mainBodyChunk, false, 1f, 0.5f);
        }

        private static void Blink(Player p, State s, PlayerBuffs b, TerraBody body)
        {
            TerraPlayerState ps = TerraPlayerState.For(p);
            Vector2 from = p.mainBodyChunk.pos, to = TerraInput.MouseRoom(p.room.game.cameras[0]) - from;
            if (to.magnitude < 10f) return;
            Projectiles.Grapples.ReleaseAll(p);
            RwHolds.BreakFree(p);
            Vector2 moved = body.Blink(new Vector2(to.x, -to.y), Mathf.Min(Num("blinkTiles", 12f) * 20f, to.magnitude) / TerraScale.Px) * TerraScale.Px;
            moved.y = -moved.y;
            for (int i = 0; i < 5; i++) AddTrail(s, ps, moved * (i / 5f), new Vector2(0f, 0.5f), 0.15f + 0.05f * i);
            b.Add(BlinkCooldown, Frames("blinkCooldown", 4f));
            PlayerHealth h = PlayerHealth.For(p);
            h.Immune = Mathf.Max(h.Immune, Mathf.RoundToInt(Num("blinkImmune", 0.5f) * 40f));
            h.ImmuneNoBlink = true;
            foreach (Vector2 at in new[] { from, from + moved })
            {
                p.room.AddObject(new ShockWave(at, 70f, 0.06f, 5));
                p.room.AddObject(new EchoPulse(at, 3.5f, null, null));
            }
            p.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, from + moved, 0.5f, 1.7f);
        }

        private static void Offer(Player p, State s, PlayerBuffs b)
        {
            PlayerHealth h = PlayerHealth.For(p);
            if (!(Progression.Stages.Data(p.room.game) is DeathPersistentSaveData d) || d.karma < 1 || h.Dead) return;
            string before = HUD.KarmaMeter.KarmaSymbolSprite(true, new IntVector2(d.karma, d.karmaCap));
            SpendKarma(p.room.game, false);
            h.SetLife(h.LifeMax2);
            ClearDebuffs(b);
            b.Add(OfferCooldown, Frames("offerCooldown", 10f));
            p.room.AddObject(new EchoPulse(p.mainBodyChunk.pos, 6f, before, HUD.KarmaMeter.KarmaSymbolSprite(true, new IntVector2(d.karma, d.karmaCap))));
            p.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, p.mainBodyChunk, false, 0.8f, 1.3f);
        }

        // 联机时业力由房主同步给大家，客户端只扣本地会被盖回，所以同时请房主扣
        internal static void SpendKarma(RainWorldGame game, bool flowerFirst)
        {
            if (!(Progression.Stages.Data(game) is DeathPersistentSaveData d)) return;
            if (!Online.OnlineModule.IsHost) Online.OnlineModule.SpendKarma(flowerFirst);
            if (flowerFirst && d.reinforcedKarma) d.reinforcedKarma = false;
            else d.karma--;
            foreach (RoomCamera cam in game.cameras) cam.hud?.karmaMeter?.UpdateGraphic();
        }

        private static void Still(Player p, State s, PlayerBuffs b)
        {
            s.StillLeft = Num("stillSeconds", 5f);
            b.Add(StillCooldown, Frames("stillCooldown", 30f));
            p.room.AddObject(new EchoPulse(p.mainBodyChunk.pos, 9f, null, null));
            p.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, p.mainBodyChunk, false, 0.7f, 0.6f);
        }

        internal static void Revived(Player p)
        {
            PlayerBuffs b = PlayerBuffs.For(p);
            if (Peek(p) is State s && s.Active) End(p, s, b);
            ClearDebuffs(b);
        }

        private static void ClearDebuffs(PlayerBuffs b) =>
            b.Active.RemoveAll(x => PlayerBuffs.IsDebuff(x.Type) && x.Type < Stance && x.Type != PlayerBuffs.PotionSickness && x.Type != PlayerBuffs.ManaSickness);


        internal static bool TryLinger(Player p, string source)
        {
            if (TerraBody.Of(p) == null || p.room == null || !Has("reviveEchoes", 5)) return false;
            if (source == "Rain" || source == Progression.VoidSeaSys.DeathSource || p.mainBodyChunk.pos.y < 0f) return false;
            if (!(Progression.Stages.Data(p.room.game) is DeathPersistentSaveData d) || !d.reinforcedKarma && d.karma < 1) return false;
            State s = For(p);
            if (s.Lingering || s.GivingUp) return false;
            if (s.Active) End(p, s, PlayerBuffs.For(p));
            s.Lingering = true;
            s.Fatal = source;
            s.SoulTicks = 0;
            TerraBody.Of(p).Interrupt();
            if (Projectiles.ProjectileHost.TryGet(p, out Projectiles.ProjectileHost host)) host.OwnerDied();
            DeathBurst.Spawn(p);
            PlayerSound.At(p, Audio.TerraSoundID.PlayerKilled);
            s.Hint = UI.TerraChat.Add(Lang.Get("echo.soulHint", "revive", UI.PauseMenuView.KeysName(TerraInput.Bindings[TerraAction.UseItem]), "quit", UI.PauseMenuView.KeysName(TerraInput.Bindings[TerraAction.Inventory])), Gold);
            // 月亮领主的裂隙空间没有出口，残魂要像打赢时那样弹回岸边
            if (Bosses.MoonLord.RiftSpace.In(p.room) != null) Bosses.MoonLord.Rift.Return(p);
            return true;
        }

        private static void LingerTick(Player p, State s, PlayerBuffs b)
        {
            RwHolds.BreakFree(p);
            p.abstractCreature.rippleLayer = 1;
            p.abstractCreature.tentacleImmune = true;
            p.CollideWithObjects = false;
            p.cantBeGrabbedCounter = Mathf.Max(p.cantBeGrabbedCounter, 40);
            b.Add(Linger, 3);
            if (s.Hint != null) s.Hint.Left = UI.TerraChat.ShowFrames;
            PlayerHealth.For(p).Life = 1;
            if (p.room.world.rainCycle.TimeUntilRain <= 0) { GiveUp(p, s, "Rain"); return; }
            // 刚化作残魂的一阵不认操作：战斗中连点的左键、顺手按的物品栏键不该替玩家做决定
            if (++s.SoulTicks < Mathf.RoundToInt(Num("soulDelay", 1f) * 40f)) return;
            // 用来关全屏界面的那一下不算放弃
            if (TerraInput.PressedRaw(TerraAction.Inventory) && !UI.TerraHud.ModalOpen && UI.FullMap.ClosedByInventoryTick != TerraInput.Ticks) { GiveUp(p, s, s.Fatal); return; }
            // 只挡全屏界面：光标停在生物或小图标上不该挡住复活
            if (!TerraInput.Pressed(TerraAction.UseItem) || UI.TerraHud.ModalOpen || UI.PauseMenu.Visible || WorldSys.RoomWarp.Busy) return;
            TerraInput.Consume(TerraAction.UseItem);
            PlayerHealth h = PlayerHealth.For(p);
            EndSoul(p, s);
            SpendKarma(p.room.game, true);
            h.Revive(Mathf.Max(1, Mathf.RoundToInt(h.LifeMax2 * Num("reviveLife", 0.5f))), Mathf.RoundToInt(Num("reviveImmune", 3f) * 40f));
            foreach (AbstractCreature ac in p.room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && !c.dead && !(c is Player) && ac.abstractAI?.RealAI is ArtificialIntelligence ai && ai.VisualContact(p.mainBodyChunk)) CreatureFear.Hit(p, c, 1f);
            p.room.AddObject(new ShockWave(p.mainBodyChunk.pos, 160f, 0.12f, 9));
            p.room.AddObject(new EchoPulse(p.mainBodyChunk.pos, 12f, null, null));
            p.room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, p.mainBodyChunk, false, 1f, 0.8f);
        }

        // 联机队友的残魂：只同步标记与淡出，残魂的逐拍逻辑在他自己那边跑
        internal static void Remote(Player p, bool soul)
        {
            State s = For(p);
            s.Lingering = soul;
            p.abstractCreature.rippleLayer = soul ? 1 : 0;
            p.abstractCreature.tentacleImmune = soul;
            s.LastSoul = s.Soul;
            s.Soul = Mathf.MoveTowards(s.Soul, soul ? 1f : 0f, 0.1f);
        }

        internal static void Abandon(Player p)
        {
            if (Peek(p) is State s) EndSoul(p, s);
        }

        private static void EndSoul(Player p, State s)
        {
            s.Lingering = false;
            p.abstractCreature.rippleLayer = 0;
            p.abstractCreature.tentacleImmune = false;
            p.CollideWithObjects = true;
            if (s.Hint != null) s.Hint.Left = 0f;
            s.Hint = null;
        }

        private static void GiveUp(Player p, State s, string source)
        {
            PlayerHealth h = PlayerHealth.For(p);
            EndSoul(p, s);
            s.GivingUp = true;
            h.Kill(source);
            s.GivingUp = false;
            p.Die();
        }

        private static void Burst(Player p, Vector2 at)
        {
            Room room = p.room;
            float rad = Radius;
            int killed = 0;
            foreach (AbstractCreature ac in room.abstractRoom.creatures.ToArray())
            {
                Creature c = ac.realizedCreature;
                if (c == null || c.dead || c.room != room || c is Player || c is TempleGuard || c is Overseer || ContentDb.Bool(MonsterDefs.Of(c)?.Raw, "ascendImmune")) continue;
                bool hit = false;
                foreach (BodyChunk ch in c.bodyChunks)
                    if (Custom.DistLess(ch.pos, at, rad + ch.rad) && room.VisualContact(ch.pos, at)) { hit = true; ch.vel += Custom.RNV() * 36f; }
                CreatureHealth h = CreatureHealth.For(c);
                if (!hit || h.DontTakeDamage) continue;
                Void(ac);
                h.LastAttacker = p.abstractCreature;
                if (h.LifeFloor > 0 && h.Life > h.LifeFloor) h.Life = h.LifeFloor;
                else h.Kill();
                killed++;
            }
            room.PlaySound(killed > 0 ? SoundID.Firecracker_Bang : SoundID.Snail_Pop, at, 1f, killed > 0 ? 0.75f + Random.value : 1.5f + Random.value);
            if (killed > 0) room.PlaySound(SoundID.SS_AI_Give_The_Mark_Boom, at, 1f, 0.5f + Random.value * 0.5f);
            room.AddObject(new ShockWave(at, rad * 2.5f, 0.1f, 8));
            room.AddObject(new EchoPulse(at, rad / 6f, null, null));
            for (int i = 0; i < 20; i++) room.AddObject(new Spark(at, Custom.RNV() * (Random.value * 40f), Gold, null, 30, 120));
        }

        private static AbstractCreature Root(AbstractCreature ac)
        {
            for (int i = 0; i < 16 && Parent.TryGetValue(ac, out AbstractCreature up); i++) ac = up;
            return ac;
        }

        // 开场就在的部位被超度，整家都不再掉落；中途生出来的只作废它自己。
        private static void Void(AbstractCreature ac)
        {
            foreach (AbstractCreature x in new[] { ac, Early.TryGetValue(ac, out _) ? Root(ac) : ac })
                if (!Voided.TryGetValue(x, out _)) Voided.Add(x, Voided);
        }

        internal static bool NoDrops(AbstractCreature ac) => Voided.TryGetValue(ac, out _) || Voided.TryGetValue(Root(ac), out _);
    }

    internal sealed class EchoStanceFx : CosmeticSprite
    {
        private const int Halo = 0, Emblem = 1, ChargeLight = 2, FirstPip = 3, Pips = 10;
        private readonly Player _p;
        private readonly float _full;
        private LightSource _light;
        private float _fade, _lastFade, _left = 1f;

        internal EchoStanceFx(Player p)
        {
            _p = p;
            _full = PlayerBuffs.For(p).Find(EchoPowers.Stance)?.Time ?? 1f;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            bool on = EchoPowers.InStance(_p) && _p.room == room;
            _lastFade = _fade;
            _fade = Mathf.MoveTowards(_fade, on ? 1f : 0f, 0.1f);
            if (on) _left = Mathf.Clamp01((PlayerBuffs.For(_p).Find(EchoPowers.Stance)?.Time ?? 0f) / _full);
            if (_light == null && on)
            {
                _light = new LightSource(_p.mainBodyChunk.pos, false, Color.Lerp(EchoPowers.Gold, Color.white, 0.5f), this) { affectedByPaletteDarkness = 0f };
                room.AddObject(_light);
            }
            if (_light != null)
            {
                _light.setPos = _p.mainBodyChunk.pos;
                _light.setRad = 100f * _fade;
                _light.setAlpha = 0.35f * _fade;
            }
            if (!on && _fade <= 0f)
            {
                _light?.Destroy();
                Destroy();
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[FirstPip + Pips];
            sLeaser.sprites[Halo] = new FSprite("Futile_White") { shader = rCam.game.rainWorld.Shaders["FlatLight"] };
            sLeaser.sprites[Emblem] = new FSprite("guardEye");
            sLeaser.sprites[ChargeLight] = new FSprite("Futile_White") { shader = rCam.game.rainWorld.Shaders["FlatLight"] };
            for (int i = 0; i < Pips; i++) sLeaser.sprites[FirstPip + i] = new FSprite("WormEye");
            foreach (FSprite sp in sLeaser.sprites) sp.color = EchoPowers.Gold;
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            foreach (FSprite sp in sLeaser.sprites) rCam.ReturnFContainer("HUD2").AddChild(sp);
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            float fade = Mathf.Lerp(_lastFade, _fade, timeStacker);
            EchoPowers.State s = EchoPowers.For(_p);
            Vector2 body = Vector2.Lerp(_p.mainBodyChunk.lastPos, _p.mainBodyChunk.pos, timeStacker) - camPos;
            bool shown = fade > 0f && !_p.inShortcut && room == rCam.room;

            FSprite halo = sLeaser.sprites[Halo];
            halo.isVisible = shown;
            halo.SetPosition(body);
            halo.scale = 4f;
            halo.alpha = 0.1f * fade;

            Vector2 ring = body + new Vector2(0f, 46f);
            float lit = _left * Pips;
            for (int i = 0; i < Pips; i++)
            {
                FSprite pip = sLeaser.sprites[FirstPip + i];
                pip.isVisible = shown;
                pip.SetPosition(ring + Custom.DegToVec(i * 360f / Pips) * 15f);
                pip.scale = Mathf.Clamp01(lit - i);
                pip.alpha = fade;
            }

            float charge = Mathf.Lerp(s.LastCharge, s.Charge, timeStacker);
            Vector2 aim = s.Aim - camPos;
            FSprite emblem = sLeaser.sprites[Emblem];
            emblem.isVisible = shown && s.Aiming;
            emblem.SetPosition(aim);
            emblem.alpha = fade;
            FSprite light = sLeaser.sprites[ChargeLight];
            light.isVisible = shown && charge > 0f;
            light.SetPosition(aim);
            light.scale = Mathf.Lerp(50f, EchoPowers.Radius / 8f, Mathf.Pow(charge, 0.5f));
            light.alpha = Mathf.Pow(charge, 3f);
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }

    // 残魂只取贴图轮廓，由精灵上色。
    internal static class SoulSprite
    {
        internal const int FrameTicks = 5;
        private static string[] _frames;

        internal static string Frame(int tick)
        {
            if (_frames == null)
            {
                Texture2D src = Textures.Load("Images/Ghost");
                Color32[] px = src.GetPixels32();
                int w = src.width, h = src.height / 4;
                _frames = new string[4];
                for (int f = 0; f < 4; f++)
                {
                    var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                    var o = new Color32[w * h];
                    // 贴图行自下而上，第 0 帧在最上面
                    for (int i = 0; i < o.Length; i++) o[i] = new Color32(255, 255, 255, px[(3 - f) * h * w + i].a);
                    tex.SetPixels32(o);
                    tex.Apply(false, false);
                    Futile.atlasManager.LoadAtlasFromTexture(_frames[f] = "rwterraria_soul_" + f, tex, false);
                }
            }
            return _frames[tick / FrameTicks % 4];
        }
    }

    internal sealed class EchoPulse : CosmeticSprite
    {
        private const int Life = 32, Swap = 14;
        private readonly float _size;
        private readonly string _before, _after;
        private int _age;

        internal EchoPulse(Vector2 at, float size, string before, string after)
        {
            pos = lastPos = at;
            _size = size;
            _before = before;
            _after = after;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (++_age >= Life) Destroy();
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new[]
            {
                new FSprite("Futile_White") { shader = rCam.game.rainWorld.Shaders["FlatLight"], color = EchoPowers.Gold },
                new FSprite(_before ?? "pixel") { color = EchoPowers.Gold, isVisible = _before != null },
            };
            foreach (FSprite sp in sLeaser.sprites) rCam.ReturnFContainer("HUD2").AddChild(sp);
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            float t = Mathf.Clamp01((_age + timeStacker) / Life);
            FSprite light = sLeaser.sprites[0];
            light.SetPosition(pos - camPos);
            light.scale = _size * Mathf.Lerp(0.6f, 1.6f, Mathf.Sqrt(t));
            light.alpha = 0.7f * (1f - t) * (1f - t);
            if (_before != null)
            {
                FSprite glyph = sLeaser.sprites[1];
                bool swapped = _age >= Swap;
                glyph.element = Futile.atlasManager.GetElementWithName(swapped ? _after : _before);
                float k = swapped ? (float)(_age - Swap) / (Life - Swap) : (float)_age / Swap;
                glyph.SetPosition(pos - camPos + new Vector2(0f, swapped ? 52f : Mathf.Lerp(52f, 30f, k * k)));
                glyph.alpha = swapped ? 1f - k * k : 1f - k;
                glyph.scale = swapped ? 1f : Mathf.Lerp(1f, 0.6f, k);
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }
}
