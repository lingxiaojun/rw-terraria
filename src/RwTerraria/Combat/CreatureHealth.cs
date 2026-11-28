using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>生物的泰拉血量层，玩家的泰拉伤害只走这里；普通雨世界生物的生死仍以原版血量为准。</summary>
    internal sealed class CreatureHealth
    {
        internal struct Stats
        {
            internal int Life, Defense;
            internal float KnockBackResist;
            internal Stats(int life, int defense = 0, float kbResist = 1f) { Life = life; Defense = defense; KnockBackResist = kbResist; }
        }

        internal static bool IsCritter(Creature c) => MonsterDefs.Of(c)?.Critter ?? false;

        private static readonly GameTable<AbstractCreature, CreatureHealth> All = new GameTable<AbstractCreature, CreatureHealth>();

        internal static event Action<Player, Creature, int> OnPlayerStrike;

        internal static void PlayerStruck(Player p, Creature c, int dealt) => OnPlayerStrike?.Invoke(p, c, dealt);

        internal static CreatureHealth For(Creature c) => All.GetValue(c.abstractCreature, x => new CreatureHealth(x));

        internal static CreatureHealth For(AbstractCreature ac) => All.GetValue(ac, x => new CreatureHealth(x));

        internal static bool TryGet(Creature c, out CreatureHealth h) => All.TryGetValue(c.abstractCreature, out h);

        internal static bool TryGet(AbstractCreature ac, out CreatureHealth h) => All.TryGetValue(ac, out h);

        internal readonly AbstractCreature Abstract;
        internal Creature Owner => Abstract.realizedCreature;
        internal int Life, LifeMax, Defense;
        internal float KnockBackResist;
        internal DropEntry Drops;
        internal Dictionary<string, int> Damage;
        internal bool Boss;
        internal bool DontTakeDamage { get; set; }
        internal int LifeFloor;
        internal int DpsCap;
        internal bool Struck;
        internal bool Parry;
        internal bool Deflected;

        internal void Deflect()
        {
            Creature c = Owner;
            if (c?.room == null) return;
            c.room.PlaySound(SoundID.Lizard_Head_Shield_Deflect, c.mainBodyChunk);
            for (int i = 0; i < 8; i++)
                c.room.AddObject(new Spark(c.mainBodyChunk.pos, RWCustom.Custom.RNV() * UnityEngine.Random.Range(3f, 9f), Color.white, null, 10, 40));
        }
        internal int Immune
        {
            get => _immune;
            set { _immune = value; if (value > 0) Track(); }
        }
        internal readonly CreatureBuffs Buffs;
        internal readonly HashSet<int> BuffImmune = new HashSet<int>();
        internal bool ImmuneToAllBuffs;
        internal AbstractCreature LastAttacker, PartyBy;
        private int _hurt, _partyHurt;
        internal Audio.TerraSoundStyle TerraHitSound, TerraDeathSound;
        private readonly bool _terraBody;
        internal int BloodDust = 5;

        private int _immune;
        private static readonly Color DeflectedText = new Color32(170, 170, 170, 255);
        private readonly Queue<KeyValuePair<int, int>> _recent = new Queue<KeyValuePair<int, int>>();

        private int Capped(int dmg)
        {
            if (!Vanilla) dmg = Math.Min(dmg, Math.Max(0, Life - LifeFloor));
            if (DpsCap <= 0 || dmg <= 0) return dmg;
            int now = Abstract.world?.game?.clock ?? 0, sum = 0;
            while (_recent.Count > 0 && now - _recent.Peek().Key >= 40) _recent.Dequeue();
            foreach (KeyValuePair<int, int> r in _recent) sum += r.Value;
            dmg = Math.Min(dmg, Math.Max(0, DpsCap - sum));
            if (dmg > 0) _recent.Enqueue(new KeyValuePair<int, int>(now, dmg));
            return dmg;
        }

        private CreatureHealth(AbstractCreature ac)
        {
            Abstract = ac;
            Buffs = new CreatureBuffs(this);
            MonsterDef def = MonsterDefs.Of(ac);
            Stats st = StatsOf(def, ac, false);
            Life = LifeMax = Math.Max(1, st.Life);
            Defense = st.Defense;
            KnockBackResist = st.KnockBackResist;
            Drops = def?.Drops ?? DropTable.Default;
            if (def?.Body?.Terra != null)
            {
                _terraBody = true;
                VanillaDataSys.VanillaNpc npc = VanillaDataSys.VanillaNpc.Get(def.Body.Terra.Npc);
                TerraHitSound = npc?.HitSound;
                TerraDeathSound = npc?.DeathSound;
            }
            if (def == null) return;
            BloodDust = def.BloodDust;
            DontTakeDamage = def.Invulnerable;
            SetBuffImmune(def.BuffImmune, def.BuffImmuneAll);
            Damage = new Dictionary<string, int>(def.Damage);
        }

        /// <summary>原版蜈蚣类伤害乘 Lerp(1.3, 0.075, √体型)（水蜈蚣体型减半），据此取等效韧性；血量与击退抗性再乘世界难度倍率。</summary>
        private static Stats StatsOf(MonsterDef def, AbstractCreature ac, bool boss)
        {
            Stats st = def?.Stats ?? MonsterDefs.DefaultStats;
            if (def != null && def.Toughness > 0f && ac.creatureTemplate.TopAncestor().type == CreatureTemplate.Type.Centipede)
            {
                float size = Centipede.GenerateSize(ac);
                if (ac.creatureTemplate.type == DLCSharedEnums.CreatureTemplateType.AquaCenti) size /= 2f;
                float tough = def.Toughness / Mathf.Lerp(1.3f, 0.075f, Mathf.Sqrt(Mathf.Clamp01(size)));
                if (!ContentDb.Has(def.Raw, "life")) st.Life = MonsterDefs.FormulaLife(tough);
                if (!ContentDb.Has(def.Raw, "defense")) st.Defense = MonsterDefs.FormulaDefense(tough);
            }
            RainWorldGame game = ac.world?.game;
            st.Life = Math.Max(1, (int)Math.Round(st.Life * Progression.WorldOptions.Scale("life", 1f, game)));
            st.KnockBackResist *= Progression.WorldOptions.Scale("knockback", 1f, game);
            return st;
        }

        internal void RefreshStage()
        {
            if (Dead) return;
            MonsterDef def = MonsterDefs.Of(Abstract);
            Stats st = StatsOf(def, Abstract, Boss);
            int oldMax = Math.Max(1, LifeMax);
            LifeMax = Math.Max(1, st.Life);
            float ratio = (float)LifeMax / oldMax;
            Life = Mathf.Clamp(Mathf.RoundToInt(Life * ratio), 1, LifeMax);
            LifeFloor = Mathf.RoundToInt(LifeFloor * ratio);
            DpsCap = Mathf.RoundToInt(DpsCap * ratio);
            Defense = st.Defense;
            KnockBackResist = st.KnockBackResist;
            Drops = def?.Drops ?? DropTable.Default;
            Damage = def == null ? null : new Dictionary<string, int>(def.Damage);
            SetBuffImmune(def?.BuffImmune, def?.BuffImmuneAll ?? false);
        }

        internal void SetBuffImmune(IEnumerable<int> types, bool all)
        {
            BuffImmune.Clear();
            ImmuneToAllBuffs = all;
            if (types != null) foreach (int t in types) BuffImmune.Add(t);
        }

        internal bool IsImmune(int buff) => ImmuneToAllBuffs || BuffImmune.Contains(buff);

        internal bool Dead => Abstract.state == null || Abstract.state.dead || Life <= 0 && !Vanilla;

        /// <summary>死亡效果、击杀计数与掉落在原版 Die 时结算（CreatureFights 的 Die 钩子）。</summary>
        internal bool ByHook => Owner != null && CreatureFights.Covered(Owner) && !Boss;

        internal bool Vanilla => ByHook && Owner.State is HealthState;

        internal void SetMax(int life) => Life = LifeMax = Math.Max(1, life);

        internal bool AddBuff(int type, int time, Player by = null)
        {
            if (Dead) return false;
            if (!Online.OnlineModule.IsMine(Abstract)) { Online.OnlineModule.SendBuff(Abstract, type, time); return true; }
            if (!Buffs.Add(type, time)) return false;
            if (by != null) LastAttacker = by.abstractCreature;
            Track();
            return true;
        }

        internal int Strike(int damage, float knockBack, int hitDirection, bool crit, Player by = null, float mult = 1f, bool deflected = false)
        {
            Creature c = Owner;
            if (c == null || c.dead || DontTakeDamage || Dead || Parry) return 0;
            if (!Online.OnlineModule.IsMine(Abstract))
            {
                Online.OnlineModule.SendStrike(Abstract, damage, knockBack, hitDirection, crit, mult, deflected);
                int shown = Math.Max(1, (int)((crit ? 2.0 : 1.0) * Math.Max(1.0, damage - Defense * 0.5) * mult));
                if (damage != 9999 && LifeMax > 1 && !IsCritter(c)) Text(shown, crit, false, deflected);
                HitEffect(c, hitDirection, shown);
                return shown;
            }
            Struck = true;
            if (by != null) LastAttacker = by.abstractCreature;
            if (by != null && ByHook) c.SetKillTag(by.abstractCreature);
            if (c is Creatures.TerraCreature tc) tc.JustHit = true;
            if (IsCritter(c))
            {
                Life = 0;
                CountKill(c);
                Kill();
                return damage;
            }
            double dmg = damage - Defense * 0.5;
            if (dmg < 1.0) dmg = 1.0;
            if (crit) dmg *= 2.0;
            if (mult != 1f) dmg = Math.Max(1.0, dmg * mult);
            int dealt = Capped((int)dmg);
            if (dealt <= 0) return 0;
            if (damage != 9999 && LifeMax > 1) Text(dealt, crit, false, deflected);
            Lose(dealt);
            ApplyKnockback(knockBack, hitDirection, crit, dealt);
            HitEffect(c, hitDirection, dealt);
            CheckDeath();
            return dealt;
        }

        internal void HurtByDebuff(int amount, bool shown = true)
        {
            if (Dead || amount <= 0) return;
            amount = Capped(amount);
            if (amount <= 0) return;
            Lose(amount);
            Creature c = Owner;
            if (shown && c != null && c.room != null && !c.inShortcut) Text(amount, false, true);
            CheckDeath();
        }

        internal void Credit(AbstractCreature by, int amount)
        {
            _hurt += amount;
            if (PlayerSys.Followers.Side(by?.realizedCreature) == null) return;
            _partyHurt += amount;
            PartyBy = by;
        }

        /// <summary>玩家和朋友打掉的血占比；还没记账的余血算在 killer 头上（原版一击致死不经过记账）。</summary>
        internal float PartyShare(AbstractCreature killer)
        {
            int left = Math.Max(0, Life), hurt = _hurt + left;
            int party = _partyHurt + (PlayerSys.Followers.Side(killer?.realizedCreature) != null ? left : 0);
            return hurt > 0 ? (float)party / hurt : 0f;
        }

        private void Lose(int amount)
        {
            Credit(LastAttacker, amount);
            Life -= amount;
            if (!Vanilla) return;
            ((HealthState)Owner.State).health -= (float)amount / LifeMax;
            if (Life < 0) Life = 0;
        }

        /// <summary>原版血量为准的照原版判死：Violence 的速死判定（蜥蜴不走它），其余负血留给原版每帧按概率判死。</summary>
        private void CheckDeath()
        {
            if (!Vanilla)
            {
                if (Life <= 0) Kill();
                return;
            }
            float hp = ((HealthState)Owner.State).health;
            if (hp < 0f && Owner.Template.quickDeath && !(Owner is Lizard) && (UnityEngine.Random.value < -hp || hp < -1f || UnityEngine.Random.value < 0.33f)) Kill();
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
            if (IsCritter(c))
            {
                c.Die();
                c.Destroy();
                c.abstractCreature.Destroy();
                return;
            }
            bool hook = ByHook;
            c.Die();
            if (!hook) Died(c);
        }

        internal void Died(Creature c)
        {
            Life = 0;
            Room room = c.room ?? Abstract.Room?.realizedRoom;
            if (room != null && !c.inShortcut)
            {
                PlayStruckSound(c, room, true);
                DeathEffect(c, room);
            }
            if (!PlayerCredit || CritterItems.FromItem(Abstract)) return;
            CountKill(c);
            CreatureDrops.OnKilled(c);
        }

        /// <summary>最后一击来自猫或别的生物时不算玩家击杀；环境致死（无攻击者）照算。原版生死的看原版 killTag。</summary>
        private bool PlayerCredit
        {
            get
            {
                AbstractCreature by = ByHook ? Owner.killTag : LastAttacker;
                return !(Owner is Player) && (by == null || by.creatureTemplate.type == CreatureTemplate.Type.Slugcat);
            }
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

        internal static Color? TextTint;

        private void Text(int amount, bool crit, bool dot, bool deflected = false)
        {
            Creature c = Owner;
            Room room = c?.room;
            if (room == null) return;
            Rect r = TerraRect();
            var t = new Vector2(r.x + r.width * 0.5f + UnityEngine.Random.Range(-(int)(r.width * 0.5f), (int)(r.width * 0.5f) + 1),
                r.y + r.height * 0.25f + UnityEngine.Random.Range(-(int)(r.height * 0.5f), (int)(r.height * 0.5f) + 1));
            Vector2 at = TerraScale.ToRoom(t, RoomH(room));
            room.AddObject(dot ? DamageNumber.Dot(at, amount) : deflected ? new DamageNumber(at, amount.ToString(), DeflectedText)
                : TextTint is Color tint ? new DamageNumber(at, amount.ToString(), tint) : new DamageNumber(at, amount, crit));
        }

        private void PlayStruckSound(Creature c, Room room, bool death)
        {
            if (!_terraBody) { room.PlaySound(death ? SoundID.Spear_Stick_In_Creature : SoundID.Spear_Hit_Small_Creature, c.mainBodyChunk); return; }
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

        private static int BloodAlpha(Creature c) => c is Creatures.TerraCreature t ? t.Spec.Alpha : 0;
        private static Color BloodColor(Creature c) => c is Creatures.TerraCreature t && t.Spec.HasColor ? (Color)t.Color : default;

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
            if (kb > 8f) kb = 8f + (kb - 8f) * 0.9f;
            if (kb > 10f) kb = 10f + (kb - 10f) * 0.8f;
            if (kb > 12f) kb = 12f + (kb - 12f) * 0.7f;
            if (kb > 14f) kb = 14f + (kb - 14f) * 0.6f;
            if (kb > 16f) kb = 16f;
            if (crit) kb *= 1.4f;
            bool flyer = c is Creatures.TerraCreature t ? t.Spec.NoGravity : c.Template.canFly;
            bool expert = Progression.WorldOptions.Of(Abstract.world?.game) != Progression.Difficulty.Classic;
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
                if (h.Abstract.slatedForDeletion || h.Dead || (h._immune <= 0 && !h.Buffs.Any && !(c != null && Projectiles.PoisonNeedle.Any(c))))
                {
                    if (h.Dead || h.Abstract.slatedForDeletion) h.Buffs.Clear();
                    h._tracked = false;
                    Ticking.Remove(h);
                }
            }
        }
    }
}
