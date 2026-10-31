using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal sealed class Hurt
    {
        internal string Source;
        internal int Damage, Dir;
        internal bool Vary = true, IgnoreImmune;
        internal float KnockbackScale = 1f;
        internal Creature Attacker;
        internal bool Dodgeable = true;
        internal bool Retaliate = true;
    }

    internal struct HitInfo
    {
        internal Player Player;
        internal string Source;
        internal int Damage;
        internal bool Dot;
    }

    // 泰拉的血量、受伤与生命回复。
    internal sealed class PlayerHealth
    {
        private static Dictionary<string, object> Bal => ContentDb.Obj(ContentDb.Game, "balance");
        private static Vector2 Knockback => new Vector2(ContentDb.Float(Bal, "knockbackX", 4.5f), ContentDb.Float(Bal, "knockbackY", 3.5f)) * (TerraScale.Px * TerraScale.FramesPerTick);
        private static int ImmuneTicks => ContentDb.Int(Bal, "immuneTicks", 27);
        private static int ImmuneTicksLight => ContentDb.Int(Bal, "immuneTicksLight", 13);
        private static int ImmuneTicksLong => ContentDb.Int(Bal, "immuneTicksLong", 53);
        private static int BreathCooldown => ContentDb.Int(Bal, "breathCooldown", 7);    // 泰拉帧
        private static int DotInterval => ContentDb.Int(Bal, "dotInterval", 10);

        private static readonly ConditionalWeakTable<Player, PlayerHealth> Table = new ConditionalWeakTable<Player, PlayerHealth>();

        internal static event Action<HitInfo> OnHit;

        internal static PlayerHealth For(Player p) => Table.GetValue(p, x => new PlayerHealth(x));

        internal int Life = 100, MaxLife = 100;
        internal int LifeMax2 => MaxLife;
        internal int Breath = 200, BreathMax = 200;
        internal int Immune;
        internal bool Invulnerable;
        internal float LifeSteal = 99999f;
        internal bool ImmuneNoBlink;
        private int _immuneStrikes, _sinceImmuneGet;
        internal bool Dead => Life <= 0;

        private readonly Player _player;
        private int _knockbackDir;
        private float _knockbackScale = 1f;
        private bool _killPending;
        private float _breathFrames, _rainAcc, _swarmAcc, _voidAcc;
        private int _dotTimer;
        private float _regenTime, _regenFrameAcc;
        private int _regenCount;

        private PlayerHealth(Player p)
        {
            _player = p;
            Life = MaxLife = Saves.CharacterStore.Current.MaxLife;
        }

        internal bool Hit(string source, int baseDamage, int dir) => Hit(new Hurt { Source = source, Damage = baseDamage, Dir = dir });

        internal bool Hit(string source, int baseDamage, int dir, bool vary, bool ignoreImmune) => Hit(source, baseDamage, dir, vary, ignoreImmune, 1f);

        internal Hurt LastHurt { get; private set; }

        internal bool Hit(string source, int baseDamage, int dir, bool vary, bool ignoreImmune, float kbScale) =>
            Hit(new Hurt { Source = source, Damage = baseDamage, Dir = dir, Vary = vary, IgnoreImmune = ignoreImmune, KnockbackScale = kbScale });

        internal bool Hit(Hurt hurt)
        {
            if (!Online.OnlineModule.IsMine(_player.abstractPhysicalObject)) return false;
            if (Invulnerable || Dead || (Immune > 0 && !hurt.IgnoreImmune)) return false;
            int rolled = hurt.Vary ? CreatureHealth.DamageVar(hurt.Damage, -PlayerStats.Of(_player).Luck) : hurt.Damage;
            LastHurt = hurt;
            PlayerCombat.For(_player).PlateRest = 0;
            AutoTest.Runner.Trace($"player hurt by {hurt.Source}: base {hurt.Damage}, rolled {rolled}");
            PlayerStats st = PlayerStats.Of(_player);
            PlayerBuffs buffs = PlayerBuffs.For(_player);
            if (hurt.Attacker != null && PlayerShield.TryParryContact(_player, this, hurt.Attacker, rolled, hurt.Dir)) return false;
            if (hurt.Dodgeable && PlayerCombat.TryDodge(_player, this)) return false;
            float defFactor = Progression.WorldOptions.Scale("defense", 0.5f, _player.abstractCreature.world?.game);
            double taken = rolled - (double)st.Defense * defFactor;
            if (taken < 1.0) taken = 1.0;
            buffs.Remove(10);
            if (st.Flag("magicCuffs"))
            {
                PlayerMana.For(_player).Restore(rolled);
                Items.DamageNumber.OnPlayer(_player, rolled.ToString(), Items.DamageNumber.HealMana);
            }
            float endurance = st.Endurance;
            if (endurance > 0f) taken = (int)((1.0 - endurance) * taken);
            if (taken < 1.0) taken = 1.0;
            int dmg = (int)taken;
            Immune = dmg == 1 ? (st.LongInvince ? ImmuneTicks : ImmuneTicksLight) : (st.LongInvince ? ImmuneTicksLong : ImmuneTicks);
            ImmuneNoBlink = false;
            _regenTime = 0f;
            _player.cantBeGrabbedCounter = Math.Max(_player.cantBeGrabbedCounter, Immune);
            if (hurt.Retaliate) PlayerCombat.Retaliate(_player);
            if (hurt.Dir != 0 && !st.NoKnockback)
            {
                _knockbackDir = hurt.Dir;
                _knockbackScale = hurt.KnockbackScale;
            }
            Apply(hurt.Source, dmg, false);
            HurtEffect(dmg, hurt.Dir);
            return true;
        }

        private void HurtEffect(int dmg, int dir)
        {
            Room room = _player.room;
            if (room == null) return;
            PlayHurtSound();
            if (Dead) return;
            Items.ItemUser u = Items.ItemUser.For(_player);
            Items.TileFeedback fx = Items.TileFeedback.For(room);
            double n = (double)dmg / Mathf.Max(1, LifeMax2) * 100.0;
            int type = PlayerStats.Of(_player).Flag("stoned") ? 1 : EquipVisuals.HurtDust(_player);
            Rect body = u.Body;
            for (int i = 0; i < n; i++) fx.NewDustDirect(body.position, (int)body.width, (int)body.height, type, 2f * dir, -2f);
        }

        private void PlayHurtSound()
        {
            PlayerStats st = PlayerStats.Of(_player);
            if (st.Flag("stoned")) { Audio.TerraSound.PlayUi(Audio.TerraSoundID.Dig); return; }
            if (st.Num("voiceOverride") == WhoopieVoice) { Audio.TerraSound.PlayUi(Audio.TerraSoundID.ItemN(16)); return; }
            if (st.Flag("wereWolf")) { Audio.TerraSound.PlayUi(Audio.TerraSoundID.NPCHit, 6); return; }
            if (EquipVisuals.HurtDust(_player) == 26) { Audio.TerraSound.PlayUi(Audio.TerraSoundID.NPCHit, 2); return; }
            Saves.CharacterStore.Current.Look.PlayVoice();
        }

        private const int WhoopieVoice = 19;

        internal int TakeKnockback(out float scale)
        {
            int d = _knockbackDir;
            scale = _knockbackScale;
            _knockbackDir = 0;
            _knockbackScale = 1f;
            return d;
        }

        private static readonly (string Field, int Loss, bool Slime)[] BadRegen =
        {
            ("poisoned", 4, false), ("venom", 30, false), ("onFire", 8, true), ("onFire3", 8, true), ("onFrostBurn", 16, true),
            ("onFrostBurn2", 16, true), ("onFire2", 24, true), ("burned", 60, true), ("suffocating", 40, false), ("electrified", 8, false),
        };

        internal static bool StandingStill(Player p)
        {
            Vector2 v = TerraVelocity(p);
            return Mathf.Abs(v.x) < 0.05f && Mathf.Abs(v.y) < 0.05f;
        }

        /// <summary>泰拉 px/帧，y 向下；移动层未接管时取雨世界身体速度。</summary>
        internal static Vector2 TerraVelocity(Player p)
        {
            PlayerSys.TerraBody body = PlayerSys.TerraBody.Of(p);
            if (body != null && TerraPlayerState.For(p).DrivenByTerraMovement) return body.Velocity;
            Vector2 v = p.mainBodyChunk.vel / (TerraScale.Px * TerraScale.FramesPerTick);
            return new Vector2(v.x, -v.y);
        }

        internal static bool Grappling(Player p) => Projectiles.Grapples.Latched(p, out _, out _);

        private void RegenFrame()
        {
            PlayerStats st = PlayerStats.Of(_player);
            int lifeRegen = st.LifeRegen;
            bool expert = st.Expert;
            bool slime = st.Flag("drippingSlime");
            string dotSource = null;
            foreach (var b in BadRegen)
            {
                if (!st.Flag(b.Field)) continue;
                if (lifeRegen > 0) lifeRegen = 0;
                _regenTime = 0f;
                lifeRegen -= b.Loss;
                if (b.Slime && slime) lifeRegen -= b.Loss;
                if (b.Field == "electrified" && (TerraInput.IsHeld(TerraAction.Left) || TerraInput.IsHeld(TerraAction.Right))) lifeRegen -= 32;
                dotSource = dotSource ?? b.Field;
            }
            if (Creatures.SpiderBehavior.SwarmPerSecond(_player) > 0f)
            {
                if (lifeRegen > 0) lifeRegen = 0;
                _regenTime = 0f;
            }
            bool tongued = st.Flag("tongued") && expert;
            if (tongued)
            {
                if (lifeRegen > 0) lifeRegen = 0;
                _regenTime = 0f;
                lifeRegen -= 100;
                dotSource = dotSource ?? "tongued";
            }
            if (st.Honey && lifeRegen < 0)
            {
                lifeRegen += 4;
                if (lifeRegen > 0) lifeRegen = 0;
            }
            _regenTime += 1f;
            if (st.Honey)
            {
                _regenTime += 2f;
                lifeRegen += 2;
            }
            bool campfire = PlayerBuffs.For(_player).Has(CozyFireBuff);
            if (campfire) lifeRegen++;
            if (PlayerBuffs.For(_player).Has(HeartLampBuff)) lifeRegen += 2;
            if (st.Flag("bleed")) _regenTime = 0f;
            float natural = 0f;
            foreach (float t in RegenSteps) if (_regenTime >= t) natural += 1f;
            if (_regenTime >= 3600f)
            {
                natural += 1f;
                _regenTime = 3600f;
            }
            bool moving = TerraVelocity(_player).x != 0f && !Grappling(_player);
            natural *= moving ? 0.5f : 1.25f;
            if (campfire) natural *= 1.1f;
            if (expert && !st.WellFed) natural /= 2f;
            if (st.Flag("rabid")) natural /= 2f;
            natural *= LifeMax2 / 400f * 0.85f + 0.15f;
            lifeRegen += (int)Math.Round(natural);
            _regenCount += lifeRegen;
            if (st.Flag("palladiumRegen")) _regenCount += 4;
            while (_regenCount >= 120)
            {
                _regenCount -= 120;
                if (Life < LifeMax2) Life++;
            }
            string src = "Debuff " + (dotSource ?? "lifeRegen");
            if (st.Flag("burned") || st.Flag("suffocating") || tongued)
            {
                while (_regenCount <= -600 && !Dead)
                {
                    _regenCount += 600;
                    DamageOverTime(src, 5);
                }
                return;
            }
            while (_regenCount <= -120 && !Dead)
            {
                int n = Math.Min(_regenCount / -120, 4);
                _regenCount += 120 * n;
                DamageOverTime(src, n);
            }
        }

        private static readonly float[] RegenSteps = { 300f, 600f, 900f, 1200f, 1500f, 1800f, 2400f, 3000f };
        private const int CozyFireBuff = 87, HeartLampBuff = 89;

        internal void DamageOverTime(string source, int dmg)
        {
            if (!Dead && dmg > 0) Apply(source, dmg, true);
        }

        internal void Heal(int n)
        {
            if (!Dead) Life = Math.Min(LifeMax2, Life + n);
        }

        internal void SetLife(int life)
        {
            Life = Mathf.Clamp(life, 0, LifeMax2);
            if (Dead) _killPending = true;
        }

        /// <summary>雨世界致死放行时：血量清零并发出命中事件，死亡由调用方执行。</summary>
        internal void Kill(string source)
        {
            if (Dead) return;
            Apply(source, Life, true);
            _killPending = false;
        }

        private void Apply(string source, int dmg, bool dot)
        {
            if (Invulnerable) return;
            Life = Math.Max(0, Life - dmg);
            OnHit?.Invoke(new HitInfo { Player = _player, Source = source, Damage = dmg, Dot = dot });
            Items.DamageNumber.OnPlayer(_player, dmg.ToString(), dot ? Items.DamageNumber.LifeRegen : Items.DamageNumber.DamagedFriendly, dot);
            if (Dead) _killPending = true;
        }

        internal void GiveImmuneTimeForCollisionAttack(int frames)
        {
            int ticks = Mathf.CeilToInt(frames / TerraScale.FramesPerTick);
            _immuneStrikes = _sinceImmuneGet <= Mathf.CeilToInt(20 / TerraScale.FramesPerTick) ? _immuneStrikes + 1 : 1;
            _sinceImmuneGet = 0;
            if (_immuneStrikes < 3 && (Immune <= 0 || Immune <= ticks))
            {
                Immune = ticks;
                ImmuneNoBlink = true;
            }
        }

        internal void PreUpdate()
        {
            if (Immune > 0) Immune--;
            if (_sinceImmuneGet < 1000) _sinceImmuneGet++;
            if (_killPending)
            {
                _killPending = false;
                if (Online.OnlineModule.InLobby) TerraDeath.Down(_player);
                else _player.Die();
                return;
            }
            if (Dead) return;
            for (int i = _player.grabbedBy.Count - 1; i >= 0; i--)
                if (!RwHolds.KeepsGrasp(_player.grabbedBy[i].grabber)) _player.grabbedBy[i].Release();
            var sticks = _player.abstractCreature.stuckObjects;
            for (int i = sticks.Count - 1; i >= 0; i--)
                if (sticks[i] is AbstractPhysicalObject.AbstractSpearStick && sticks[i].A.realizedObject is Spear s && s.mode == Weapon.Mode.StuckInCreature)
                    s.ChangeMode(Weapon.Mode.Free);
            _player.playerState.permanentDamageTracking = 0.0;
            if (_knockbackDir != 0 && !TerraPlayerState.For(_player).DrivenByTerraMovement)
            {
                foreach (BodyChunk c in _player.bodyChunks) c.vel = new Vector2(Knockback.x * _knockbackDir, Knockback.y) * _knockbackScale;
                _knockbackDir = 0;
                _knockbackScale = 1f;
            }
        }

        private const int BreathingReedItem = 186;

        private bool BreathingReed
        {
            get
            {
                TerraPlayerState s = TerraPlayerState.For(_player);
                return s.DrivenByTerraMovement && PlayerInventory.For(_player).Held?.Type == BreathingReedItem && s.ItemAnimation == 0 && !(PlayerMount.For(_player).Def?.DontHoldItems ?? false);
            }
        }

        private bool Drowning()
        {
            if (Progression.VoidSeaSys.IsVoidSea(_player.room)) return false;
            bool drown = _player.firstChunk.submersion > 0.9f;
            if (drown && BreathingReed && ReedTipInAir()) drown = false;
            PlayerStats st = PlayerStats.Of(_player);
            if (st.Flag("gills") || st.Flag("accMerman")) drown = false;
            return drown;
        }

        private bool ReedTipInAir()
        {
            TerraPlayerState s = TerraPlayerState.For(_player);
            WorldSys.FineGrid g = WorldSys.FineGrid.For(_player.room);
            float up = s.GravDir < 0 ? -1f : 1f;
            float y = s.Feet.y + (up > 0f ? s.HitboxH : 0f) + 44f * TerraScale.Px * up;
            int sx = Mathf.FloorToInt((s.Feet.x + 6f * s.Direction * TerraScale.Px) / 10f), sy = Mathf.FloorToInt(y / 10f);
            if (g.Solid(sx, sy)) return false;
            return !_player.room.PointSubmerged(new Vector2(sx * 10f + 5f, sy * 10f + 5f));
        }

        internal void PostUpdate()
        {
            if (Dead || _player.room == null) return;
            if (Life > LifeMax2) Life = LifeMax2;
            for (_regenFrameAcc += TerraScale.FramesPerTick; _regenFrameAcc >= 1f; _regenFrameAcc -= 1f)
            {
                RegenFrame();
                bool expert = PlayerStats.Of(_player).Expert;
                float cap = expert ? 70f : 80f;
                if (LifeSteal < cap) LifeSteal += expert ? 0.5f : 0.6f;
                if (LifeSteal > cap) LifeSteal = cap;
            }
            _rainAcc += DamageTable.RainPerSecond * _player.rainDeath * _player.rainDeath / 40f;
            _swarmAcc += Creatures.SpiderBehavior.SwarmPerSecond(_player) / 40f;
            float voidRate = Progression.VoidSeaSys.LifeLossPerSecond(_player);
            _voidAcc = voidRate > 0f ? _voidAcc + voidRate * LifeMax2 / 40f : 0f;
            if (++_dotTimer >= DotInterval)
            {
                _dotTimer = 0;
                int whole = (int)_rainAcc;
                _rainAcc -= whole;
                DamageOverTime("Rain", whole);
                whole = (int)_swarmAcc;
                _swarmAcc -= whole;
                DamageOverTime("swarm Spider", whole);
                whole = (int)_voidAcc;
                _voidAcc -= whole;
                DamageOverTime(Progression.VoidSeaSys.DeathSource, whole);
            }

            if (Drowning())
            {
                _breathFrames += TerraScale.FramesPerTick;
                int cd = BreathCooldown * (BreathingReed ? 2 : 1);
                while (_breathFrames >= cd)
                {
                    _breathFrames -= cd;
                    if (Breath > 0 && --Breath == 0) Audio.TerraSound.PlayUi(Audio.TerraSoundID.Drown);
                    if (Breath <= 0) DamageOverTime("Drown", DamageTable.Drown);
                }
            }
            else
            {
                _breathFrames = 0f;
                Breath = Math.Min(BreathMax, Breath + 4 + (_player.room.game.clock & 1)); // 出水每帧 +3
            }
        }
    }
}
