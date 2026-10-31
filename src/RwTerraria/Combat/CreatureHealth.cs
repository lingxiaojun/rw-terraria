using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>生物的泰拉血量层：玩家的泰拉伤害只走这里，归零时调雨世界 Die。</summary>
    internal sealed class CreatureHealth
    {
        internal struct Stats
        {
            internal int Life, Defense;
            internal float KnockBackResist;
            internal Stats(int life, int defense = 0, float kbResist = 1f) { Life = life; Defense = defense; KnockBackResist = kbResist; }
        }

        internal static bool IsCritter(Creature c) => MonsterDefs.Of(c)?.Critter ?? false;

        private static readonly ConditionalWeakTable<AbstractCreature, CreatureHealth> All = new ConditionalWeakTable<AbstractCreature, CreatureHealth>();

        internal static event Action<Creature, int, bool> OnStruck;

        internal static event Action<Player, Creature, int> OnPlayerStrike;

        internal static void PlayerStruck(Player p, Creature c, int dealt) => OnPlayerStrike?.Invoke(p, c, dealt);

        internal static CreatureHealth For(Creature c) => All.GetValue(c.abstractCreature, x => new CreatureHealth(x, c));

        internal static CreatureHealth For(AbstractCreature ac) => All.GetValue(ac, x => new CreatureHealth(x, x.realizedCreature));

        internal static bool TryGet(Creature c, out CreatureHealth h) => All.TryGetValue(c.abstractCreature, out h);

        internal static bool TryGet(AbstractCreature ac, out CreatureHealth h) => All.TryGetValue(ac, out h);

        internal readonly AbstractCreature Abstract;
        /// <summary>未实体化时为 null。</summary>
        internal Creature Owner => Abstract.realizedCreature;
        internal int Life, LifeMax, Defense;
        internal float KnockBackResist;
        internal DropEntry Drops;
        /// <summary>按攻击方式的伤害；null 或缺项走 DamageTable。</summary>
        internal Dictionary<string, int> Damage;
        internal bool Boss;
        internal bool DontTakeDamage { get; set; }
        internal int LifeFloor;
        internal int DpsCap;
        internal int Immune
        {
            get => _immune;
            set { _immune = value; if (value > 0) Track(); }
        }
        internal readonly CreatureBuffs Buffs;
        internal readonly HashSet<int> BuffImmune = new HashSet<int>();
        internal bool ImmuneToAllBuffs;
        internal AbstractCreature LastAttacker;
        internal CreatureHealth RealLife;
        internal bool IsBossPart => Boss || (RealLife?.Boss ?? false);
        internal SoundID HitSound, DeathSound;
        internal Audio.TerraSoundStyle TerraHitSound, TerraDeathSound;
        private readonly bool _terraBody;
        internal int BloodDust = 5;

        private int _immune;
        private static readonly Color DeflectedText = new Color32(170, 170, 170, 255);
        private readonly Queue<KeyValuePair<int, int>> _recent = new Queue<KeyValuePair<int, int>>();

        private int Capped(int dmg)
        {
            dmg = Math.Min(dmg, Math.Max(0, Life - LifeFloor));
            if (DpsCap <= 0 || dmg <= 0) return dmg;
            int now = Abstract.world?.game?.clock ?? 0, sum = 0;
            while (_recent.Count > 0 && now - _recent.Peek().Key >= 40) _recent.Dequeue();
            foreach (KeyValuePair<int, int> r in _recent) sum += r.Value;
            dmg = Math.Min(dmg, Math.Max(0, DpsCap - sum));
            if (dmg > 0) _recent.Enqueue(new KeyValuePair<int, int>(now, dmg));
            return dmg;
        }

        private CreatureHealth(AbstractCreature ac, Creature c)
        {
            Abstract = ac;
            Buffs = new CreatureBuffs(this);
            MonsterDef def = MonsterDefs.Of(ac);
            Stats st = def?.Stats ?? MonsterDefs.DefaultStats;
            float size = c is Centipede cp ? Mathf.Clamp01(cp.size) : 0.5f;
            if (def != null && def.LifeHi > st.Life) st.Life = Mathf.RoundToInt(Mathf.Lerp(st.Life, def.LifeHi, size));
            RainWorldGame game = ac.world?.game;
            int grow = MonsterDefs.GrowthLevels(def, Progression.Stages.Tier(game));
            float lifeGrow = 1f + (def?.GrowthLife ?? 0f) * grow;
            Life = LifeMax = Math.Max(1, (int)Math.Round(st.Life * lifeGrow * MonsterDefs.DifficultyScale(def, "life", false, game)));
            Defense = st.Defense + Mathf.RoundToInt((def?.GrowthDefense ?? 0f) * grow);
            KnockBackResist = st.KnockBackResist * Progression.WorldOptions.Scale("knockback", 1f, game);
            Drops = def?.Drops ?? DropTable.Default;
            HitSound = Sound(def?.HitSound, SoundID.Spear_Hit_Small_Creature);
            DeathSound = Sound(def?.DeathSound, SoundID.Spear_Stick_In_Creature);
            if (def?.Body?.Terra != null)
            {
                _terraBody = true;
                VanillaDataSys.VanillaNpc npc = VanillaDataSys.VanillaNpc.Get(def.Body.Terra.Npc);
                TerraHitSound = npc?.HitSound;
                TerraDeathSound = npc?.DeathSound;
            }
            if (def == null) return;
            BloodDust = def.BloodDust;
            SetBuffImmune(def.BuffImmune, def.BuffImmuneAll);
            Damage = new Dictionary<string, int>(def.Damage);
            foreach (KeyValuePair<string, int> hi in def.DamageHi)
                Damage[hi.Key] = Mathf.RoundToInt(Mathf.Lerp(def.Damage[hi.Key], hi.Value, size));
        }

        internal static SoundID Sound(string name, SoundID fallback) =>
            !string.IsNullOrEmpty(name) && ExtEnumBase.TryParse(typeof(SoundID), name, false, out ExtEnumBase s) ? (SoundID)s : fallback;

        internal void RefreshStage()
        {
            if (Dead) return;
            MonsterDef def = MonsterDefs.Of(Abstract);
            Stats st = def?.Stats ?? MonsterDefs.DefaultStats;
            float size = Owner is Centipede cp ? Mathf.Clamp01(cp.size) : 0.5f;
            if (def != null && def.LifeHi > st.Life) st.Life = Mathf.RoundToInt(Mathf.Lerp(st.Life, def.LifeHi, size));
            RainWorldGame game = Abstract.world?.game;
            int grow = MonsterDefs.GrowthLevels(def, Progression.Stages.Tier(game));
            int oldMax = Math.Max(1, LifeMax);
            LifeMax = Math.Max(1, (int)Math.Round(st.Life * (1f + (def?.GrowthLife ?? 0f) * grow) * MonsterDefs.DifficultyScale(def, "life", Boss, game)));
            float ratio = (float)LifeMax / oldMax;
            Life = Mathf.Clamp(Mathf.RoundToInt(Life * ratio), 1, LifeMax);
            LifeFloor = Mathf.RoundToInt(LifeFloor * ratio);
            DpsCap = Mathf.RoundToInt(DpsCap * ratio);
            Defense = st.Defense + Mathf.RoundToInt((def?.GrowthDefense ?? 0f) * grow);
            KnockBackResist = st.KnockBackResist * Progression.WorldOptions.Scale("knockback", 1f, game);
            Drops = def?.Drops ?? DropTable.Default;
            Damage = def == null ? null : new Dictionary<string, int>(def.Damage);
            if (def != null)
                foreach (KeyValuePair<string, int> hi in def.DamageHi) Damage[hi.Key] = Mathf.RoundToInt(Mathf.Lerp(def.Damage[hi.Key], hi.Value, size));
            SetBuffImmune(def?.BuffImmune, def?.BuffImmuneAll ?? false);
        }

        internal void SetBuffImmune(IEnumerable<int> types, bool all)
        {
            BuffImmune.Clear();
            ImmuneToAllBuffs = all;
            if (types != null) foreach (int t in types) BuffImmune.Add(t);
            if (BuffImmune.Contains(CreatureBuffs.Poisoned)) BuffImmune.Add(CreatureBuffs.Bleeding);
        }

        internal bool IsImmune(int buff) => ImmuneToAllBuffs || BuffImmune.Contains(buff);

        internal bool Dead => Life <= 0 || Abstract.state == null || Abstract.state.dead;

        internal void SetMax(int life) => Life = LifeMax = Math.Max(1, life);

        internal bool AddBuff(int type, int time, Player by = null)
        {
            if (Dead) return false;
            if (!Online.OnlineModule.IsMine(Abstract)) { Online.OnlineModule.SendBuff(Abstract, type, time); return true; }
            if (!Buffs.Add(type, time)) return false;
            if (by != null) LastAttacker = by.abstractCreature;
            Track();
            AutoTest.Runner.Trace($"debuff {type} on {Abstract.creatureTemplate.type} for {time} frames");
            return true;
        }

        internal bool HasBuff(int type) => Buffs.Has(type);

        internal int Strike(int damage, float knockBack, int hitDirection, bool crit, Player by = null, float mult = 1f, bool deflected = false)
        {
            Creature c = Owner;
            CreatureHealth pool = RealLife ?? this;
            if (c == null || c.dead || DontTakeDamage || Dead || pool.Dead) return 0;
            if (!Online.OnlineModule.IsMine(Abstract))
            {
                Online.OnlineModule.SendStrike(Abstract, damage, knockBack, hitDirection, crit, mult, deflected);
                int shown = Math.Max(1, (int)((crit ? 2.0 : 1.0) * Math.Max(1.0, damage - Defense * 0.5) * mult));
                if (damage != 9999 && pool.LifeMax > 1 && !IsCritter(c)) Text(shown, crit, false, deflected);
                HitEffect(c, hitDirection, shown);
                return shown;
            }
            if (by != null) LastAttacker = pool.LastAttacker = by.abstractCreature;
            if (c is Creatures.TerraCreature tc) tc.JustHit = true;
            if (IsCritter(c))
            {
                Life = 0;
                OnStruck?.Invoke(c, damage, crit);
                CountKill(c);
                Kill();
                return damage;
            }
            double dmg = damage - Defense * 0.5;
            if (dmg < 1.0) dmg = 1.0;
            if (crit) dmg *= 2.0;
            if (mult != 1f) dmg = Math.Max(1.0, dmg * mult);
            int dealt = pool.Capped((int)dmg);
            if (dealt <= 0) return 0;
            if (damage != 9999 && pool.LifeMax > 1) Text(dealt, crit, false, deflected);
            pool.Life -= dealt;
            OnStruck?.Invoke(pool.Owner ?? c, dealt, crit);
            if (pool.Life <= 0) CountKill(pool.Owner ?? c);
            ApplyKnockback(knockBack, hitDirection, crit, dealt);
            HitEffect(c, hitDirection, dealt);
            if (pool.Life <= 0) pool.Kill();
            return dealt;
        }

        internal void HurtByDebuff(int amount)
        {
            CreatureHealth pool = RealLife ?? this;
            if (Dead || pool.Dead || amount <= 0) return;
            amount = pool.Capped(amount);
            if (amount <= 0) return;
            pool.Life -= amount;
            if (pool != this && LastAttacker != null) pool.LastAttacker = LastAttacker;
            Creature c = Owner;
            if (c != null && c.room != null && !c.inShortcut) Text(amount, false, true);
            if (c != null) OnStruck?.Invoke(pool.Owner ?? c, amount, false);
            if (c != null && pool.Life <= 0) CountKill(pool.Owner ?? c);
            if (pool.Life <= 0) pool.Kill();
        }

        internal void Kill()
        {
            Life = 0;
            Creature c = Owner;
            if (c == null)
            {
                if (Abstract.state != null && !Abstract.state.dead) Abstract.Die();
                return;
            }
            if (c.dead) return;
            if (LastAttacker != null && LastAttacker.realizedCreature != null && LastAttacker != Abstract) c.SetKillTag(LastAttacker);
            Room room = c.room ?? Abstract.Room?.realizedRoom;
            if (IsCritter(c))
            {
                c.Die();
                c.Destroy();
                return;
            }
            if (room != null && !c.inShortcut)
            {
                PlayStruckSound(c, room, true);
                DeathEffect(c, room);
            }
            c.Die();
            CreatureDrops.OnKilled(c);
        }

        private static void CountKill(Creature c) => Progression.Story.Add("kills:" + Creatures.Monsters.Of(c));

        internal int CheckArmorPenetration(int armorPenetration, float percent = 0f)
        {
            armorPenetration += (int)(Defense * percent);
            if (armorPenetration <= 0 || Defense <= 0) return 0;
            return armorPenetration > Defense ? Defense / 2 : armorPenetration / 2;
        }

        internal static int Roll(int baseDamage, int critChance, out bool crit)
        {
            crit = UnityEngine.Random.Range(1, 101) <= critChance;
            return DamageVar(baseDamage);
        }

        internal static int DamageVar(float damage, float luck = 0f)
        {
            float v = VarRoll(damage);
            if (luck > 0f && UnityEngine.Random.value < luck) v = Math.Max(v, VarRoll(damage));
            else if (luck < 0f && UnityEngine.Random.value < -luck) v = Math.Min(v, VarRoll(damage));
            return (int)Math.Round(v);
        }

        private static float VarRoll(float damage) => damage * (1f + UnityEngine.Random.Range(-15, 16) * 0.01f);

        internal float RoomH(Room room) => FineGrid.For(room).Height * 10f;

        internal Rect TerraRect()
        {
            Creature c = Owner;
            if (c?.room == null) return new Rect();
            float roomH = RoomH(c.room);
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            foreach (BodyChunk ch in c.bodyChunks)
            {
                Vector2 t = TerraScale.ToTerra(ch.pos, roomH);
                float r = Creatures.MonsterBody.HitRadius(ch) / TerraScale.Px;
                x0 = Mathf.Min(x0, t.x - r); x1 = Mathf.Max(x1, t.x + r);
                y0 = Mathf.Min(y0, t.y - r); y1 = Mathf.Max(y1, t.y + r);
            }
            return new Rect(x0, y0, x1 - x0, y1 - y0);
        }

        private void Text(int amount, bool crit, bool dot, bool deflected = false)
        {
            Creature c = Owner;
            Room room = c?.room;
            if (room == null) return;
            Rect r = TerraRect();
            var t = new Vector2(r.x + r.width * 0.5f + UnityEngine.Random.Range(-(int)(r.width * 0.5f), (int)(r.width * 0.5f) + 1),
                r.y + r.height * 0.25f + UnityEngine.Random.Range(-(int)(r.height * 0.5f), (int)(r.height * 0.5f) + 1));
            Vector2 at = TerraScale.ToRoom(t, RoomH(room));
            room.AddObject(dot ? DamageNumber.Dot(at, amount) : deflected ? new DamageNumber(at, amount.ToString(), DeflectedText) : new DamageNumber(at, amount, crit));
        }

        private void PlayStruckSound(Creature c, Room room, bool death)
        {
            if (!_terraBody) { room.PlaySound(death ? DeathSound : HitSound, c.mainBodyChunk); return; }
            Rect r = TerraRect();
            Audio.TerraSound.Play(death ? TerraDeathSound : TerraHitSound, room, TerraScale.ToRoom(r.position, RoomH(room)));
        }

        private void HitEffect(Creature c, int dir, int dealt)
        {
            Room room = c.room;
            if (room == null || c.inShortcut) return;
            PlayStruckSound(c, room, false);
            if (c is Lizard l && Life > 0) l.voice?.MakeSound(LizardVoice.Emotion.PainImpact);
            if (Life <= 0 || BloodDust < 0) return;
            Rect r = TerraRect();
            TileFeedback fx = TileFeedback.For(room);
            for (int i = 0; i < (double)dealt / LifeMax * 100.0 && i < 60; i++)
                fx.NewDustDirect(r.position, (int)r.width, (int)r.height, BloodDust, dir, -1f, BloodAlpha(c), BloodColor(c));
        }

        private static int BloodAlpha(Creature c) => MonsterDefs.Of(c)?.BloodAlpha is int a && a >= 0 ? a : c is Creatures.TerraCreature t ? t.Spec.Alpha : 0;
        private static Color BloodColor(Creature c) => MonsterDefs.Of(c)?.BloodColor is Color32 k ? (Color)k : c is Creatures.TerraCreature t && t.Spec.HasColor ? (Color)t.Color : default;

        private void DeathEffect(Creature c, Room room)
        {
            if (BloodDust < 0) return;
            Rect r = TerraRect();
            TileFeedback fx = TileFeedback.For(room);
            int dir = c.mainBodyChunk.vel.x < 0f ? -1 : 1;
            for (int i = 0; i < 50; i++) fx.NewDustDirect(r.position, (int)r.width, (int)r.height, BloodDust, 2.5f * dir, -2.5f, BloodAlpha(c), BloodColor(c));
        }

        private void ApplyKnockback(float knockBack, int dir, bool crit, int dealt)
        {
            Creature c = Owner;
            if (knockBack <= 0f || KnockBackResist <= 0f || c == null) return;
            float kb = knockBack * KnockBackResist;
            if (Buffs.Fire2) kb *= 1.1f;
            if (kb > 8f) kb = 8f + (kb - 8f) * 0.9f;
            if (kb > 10f) kb = 10f + (kb - 10f) * 0.8f;
            if (kb > 12f) kb = 12f + (kb - 12f) * 0.7f;
            if (kb > 14f) kb = 14f + (kb - 14f) * 0.6f;
            if (kb > 16f) kb = 16f;
            if (crit) kb *= 1.4f;
            bool flyer = c is Creatures.TerraCreature t ? t.Spec.NoGravity : c.Template.canFly;
            bool expert = Progression.WorldOptions.Of(Abstract.world?.game).Difficulty != Progression.Difficulty.Classic;
            float k = TerraScale.Px * TerraScale.FramesPerTick;
            Vector2 cur = c.mainBodyChunk.vel / k;
            var v = new Vector2(cur.x, -cur.y);
            if (dealt * (expert ? 15 : 10) > LifeMax)
            {
                if (dir < 0 && v.x > -kb)
                {
                    if (v.x > 0f) v.x -= kb;
                    v.x -= kb;
                    if (v.x < -kb) v.x = -kb;
                }
                else if (dir > 0 && v.x < kb)
                {
                    if (v.x < 0f) v.x += kb;
                    v.x += kb;
                    if (v.x > kb) v.x = kb;
                }
                float up = flyer ? kb * -0.5f : kb * -0.75f;
                if (v.y > up)
                {
                    v.y += up;
                    if (v.y < up) v.y = up;
                }
            }
            else
            {
                v.y = -kb * (flyer ? 0.5f : 0.75f) * KnockBackResist;
                v.x = kb * dir * KnockBackResist;
            }
            var rw = new Vector2(v.x, -v.y) * k;
            foreach (BodyChunk ch in c.bodyChunks) ch.vel = rw;
        }

        private static readonly List<CreatureHealth> Ticking = new List<CreatureHealth>();
        private static readonly List<CreatureHealth> Snapshot = new List<CreatureHealth>();
        private static RainWorldGame _game;
        private static float _frameAcc;
        private bool _tracked;

        internal void Track()
        {
            if (_tracked) return;
            _tracked = true;
            Ticking.Add(this);
        }

        internal static void Tick(RainWorldGame game)
        {
            if (game != _game)
            {
                _game = game;
                foreach (CreatureHealth h in Ticking) h._tracked = false;
                Ticking.Clear();
                _frameAcc = 0f;
            }
            if (Ticking.Count == 0) return;
            Snapshot.Clear();
            Snapshot.AddRange(Ticking);
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
                foreach (CreatureHealth h in Snapshot)
                {
                    if (h._immune > 0) h._immune--;
                    if (!h.Dead) h.Buffs.Frame();
                }
            foreach (CreatureHealth h in Snapshot)
            {
                Creature c = h.Owner;
                if (c != null && !c.dead && c.room != null) h.Buffs.Physics(c);
                if (h.Abstract.slatedForDeletion || h.Dead || (h._immune <= 0 && !h.Buffs.Any && !(c != null && Projectiles.Blowgun.Any(c))))
                {
                    if (h.Dead || h.Abstract.slatedForDeletion) h.Buffs.Clear();
                    h._tracked = false;
                    Ticking.Remove(h);
                }
            }
        }
    }
}
