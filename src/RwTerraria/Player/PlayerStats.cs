using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// 玩家泰拉属性，每 tick 首次读取时重算，顺序：重置 → 增益 → 装备 → 套装 → 收尾。
    /// 字段与泰拉同名同义（泰拉单位，帧）；常用字段有具名成员，其余按名字存取（Num / Flag）。
    /// </summary>
    internal sealed class PlayerStats
    {
        private static readonly ConditionalWeakTable<Player, PlayerStats> Table = new ConditionalWeakTable<Player, PlayerStats>();

        internal static PlayerStats Of(Player p)
        {
            PlayerStats s = Table.GetValue(p, x => new PlayerStats(x));
            if (s._tick != TerraInput.Ticks) s.Recompute();
            return s;
        }

        internal static void Invalidate(Player p) => Table.GetValue(p, x => new PlayerStats(x))._tick = int.MinValue;

        /// <summary>克苏鲁护盾在任何难度都生效。</summary>
        internal const int EocShield = 3097;
        internal const int AccessoryBase = 5;

        private readonly Player _p;
        private int _tick = int.MinValue;

        private PlayerStats(Player p) => _p = p;

        internal int Defense, LifeRegen;
        internal float Endurance;
        internal bool NoKnockback, LongInvince, NoFallDmg, FireWalk, LavaImmune, WellFed, Honey;

        internal int ManaMaxBonus, ManaRegenBonus;
        internal float ManaCost, ManaRegenDelayBonus;
        internal bool ManaFlower, SpaceGun;

        internal float MeleeDamage, RangedDamage, MagicDamage, MinionDamage;
        internal int MeleeCrit, RangedCrit, MagicCrit;
        /// <summary>收尾前为攻速加成，收尾后为近战用时倍率（1 / 攻速）。</summary>
        internal float MeleeSpeed;
        /// <summary>SummonerWeaponSpeedBonus 收尾后为鞭子用时倍率。</summary>
        internal float SummonerWeaponSpeedBonus, MinionKB, PickSpeed;
        internal int MaxMinions, MaxTurrets;
        internal bool AutoReuseGlove, KbGlove;

        internal const float BaseMaxRunSpeed = 3f, BaseRunAcceleration = 0.08f;
        internal float MoveSpeed, MaxRunSpeed, AccRunSpeed, RunAcceleration, RunSlowdown;
        internal float JumpSpeedBoost;
        internal int ExtraFall, SpikedBoots, DashType;
        internal bool JumpBoost, AccFlipper, ShadowArmor;
        internal bool JumpCloud, JumpFart, JumpSail, JumpGas;

        internal int WingsLogic, WingTimeMax, RocketBoots;
        internal bool AutoJump;

        internal int FishingSkill;
        internal bool AccFishingLine, AccTackleBox;

        internal readonly HashSet<int> BuffImmune = new HashSet<int>();
        internal readonly HashSet<int> NpcTypeNoAggro = new HashSet<int>();
        internal string SetBonus;

        private readonly Dictionary<string, float> _v = new Dictionary<string, float>();
        private readonly List<KeyValuePair<int, int>> _addBuffs = new List<KeyValuePair<int, int>>();
        private readonly List<int> _delBuffs = new List<int>();
        private bool _wolfAccLast;

        internal bool Merman;

        private sealed class Field
        {
            internal Func<PlayerStats, float> Get;
            internal Action<PlayerStats, float> Set;
        }

        private static readonly Dictionary<string, Field> Named = BuildNamed();

        private static Dictionary<string, Field> BuildNamed()
        {
            var d = new Dictionary<string, Field>();
            void F(string n, Func<PlayerStats, float> g, Action<PlayerStats, float> s) => d[n] = new Field { Get = g, Set = s };
            void B(string n, Func<PlayerStats, bool> g, Action<PlayerStats, bool> s) => d[n] = new Field { Get = x => g(x) ? 1f : 0f, Set = (x, v) => s(x, v != 0f) };
            void I(string n, Func<PlayerStats, int> g, Action<PlayerStats, int> s) => d[n] = new Field { Get = x => g(x), Set = (x, v) => s(x, Mathf.RoundToInt(v)) };
            I("statDefense", x => x.Defense, (x, v) => x.Defense = v);
            I("lifeRegen", x => x.LifeRegen, (x, v) => x.LifeRegen = v);
            I("statManaMax2", x => x.ManaMaxBonus, (x, v) => x.ManaMaxBonus = v);
            B("noKnockback", x => x.NoKnockback, (x, v) => x.NoKnockback = v);
            B("longInvince", x => x.LongInvince, (x, v) => x.LongInvince = v);
            B("noFallDmg", x => x.NoFallDmg, (x, v) => x.NoFallDmg = v);
            B("fireWalk", x => x.FireWalk, (x, v) => x.FireWalk = v);
            B("lavaImmune", x => x.LavaImmune, (x, v) => x.LavaImmune = v);
            B("wellFed", x => x.WellFed, (x, v) => x.WellFed = v);
            B("honey", x => x.Honey, (x, v) => x.Honey = v);
            I("manaRegenBonus", x => x.ManaRegenBonus, (x, v) => x.ManaRegenBonus = v);
            F("manaCost", x => x.ManaCost, (x, v) => x.ManaCost = v);
            F("manaRegenDelayBonus", x => x.ManaRegenDelayBonus, (x, v) => x.ManaRegenDelayBonus = v);
            B("manaFlower", x => x.ManaFlower, (x, v) => x.ManaFlower = v);
            B("spaceGun", x => x.SpaceGun, (x, v) => x.SpaceGun = v);
            F("meleeDamage", x => x.MeleeDamage, (x, v) => x.MeleeDamage = v);
            F("rangedDamage", x => x.RangedDamage, (x, v) => x.RangedDamage = v);
            F("magicDamage", x => x.MagicDamage, (x, v) => x.MagicDamage = v);
            F("minionDamage", x => x.MinionDamage, (x, v) => x.MinionDamage = v);
            I("meleeCrit", x => x.MeleeCrit, (x, v) => x.MeleeCrit = v);
            I("rangedCrit", x => x.RangedCrit, (x, v) => x.RangedCrit = v);
            I("magicCrit", x => x.MagicCrit, (x, v) => x.MagicCrit = v);
            F("meleeSpeed", x => x.MeleeSpeed, (x, v) => x.MeleeSpeed = v);
            F("minionKB", x => x.MinionKB, (x, v) => x.MinionKB = v);
            F("pickSpeed", x => x.PickSpeed, (x, v) => x.PickSpeed = v);
            I("maxMinions", x => x.MaxMinions, (x, v) => x.MaxMinions = v);
            B("autoReuseGlove", x => x.AutoReuseGlove, (x, v) => x.AutoReuseGlove = v);
            B("kbGlove", x => x.KbGlove, (x, v) => x.KbGlove = v);
            F("moveSpeed", x => x.MoveSpeed, (x, v) => x.MoveSpeed = v);
            F("accRunSpeed", x => x.AccRunSpeed, (x, v) => x.AccRunSpeed = v);
            F("jumpSpeedBoost", x => x.JumpSpeedBoost, (x, v) => x.JumpSpeedBoost = v);
            I("extraFall", x => x.ExtraFall, (x, v) => x.ExtraFall = v);
            I("spikedBoots", x => x.SpikedBoots, (x, v) => x.SpikedBoots = v);
            I("dashType", x => x.DashType, (x, v) => x.DashType = v);
            B("jumpBoost", x => x.JumpBoost, (x, v) => x.JumpBoost = v);
            B("accFlipper", x => x.AccFlipper, (x, v) => x.AccFlipper = v);
            B("shadowArmor", x => x.ShadowArmor, (x, v) => x.ShadowArmor = v);
            B("hasJumpOption_Cloud", x => x.JumpCloud, (x, v) => x.JumpCloud = v);
            B("hasJumpOption_Fart", x => x.JumpFart, (x, v) => x.JumpFart = v);
            B("hasJumpOption_Sail", x => x.JumpSail, (x, v) => x.JumpSail = v);
            I("wingTimeMax", x => x.WingTimeMax, (x, v) => x.WingTimeMax = v);
            I("rocketBoots", x => x.RocketBoots, (x, v) => x.RocketBoots = v);
            B("autoJump", x => x.AutoJump, (x, v) => x.AutoJump = v);
            I("fishingSkill", x => x.FishingSkill, (x, v) => x.FishingSkill = v);
            B("accFishingLine", x => x.AccFishingLine, (x, v) => x.AccFishingLine = v);
            B("accTackleBox", x => x.AccTackleBox, (x, v) => x.AccTackleBox = v);
            return d;
        }

        internal float Num(string field)
        {
            if (Named.TryGetValue(field, out Field f)) return f.Get(this);
            return _v.TryGetValue(field, out float v) ? v : EquipData.Default(field);
        }

        internal bool Flag(string field) => Num(field) != 0f;

        internal void SetNum(string field, float value)
        {
            if (Named.TryGetValue(field, out Field f)) f.Set(this, value);
            else _v[field] = value;
        }

        internal void SetFlag(string field, bool on) => SetNum(field, on ? 1f : 0f);

        internal void Apply(EquipData.Op[] ops)
        {
            if (ops == null) return;
            foreach (EquipData.Op op in ops)
                switch (op.Kind)
                {
                    case EquipData.OpKind.Set: SetNum(op.Field, op.Value); break;
                    case EquipData.OpKind.Add: SetNum(op.Field, Num(op.Field) + op.Value); break;
                    case EquipData.OpKind.Mul: SetNum(op.Field, Num(op.Field) * op.Value); break;
                    case EquipData.OpKind.ArrayOn: ArrayField(op.Field)?.Add(op.Index); break;
                    case EquipData.OpKind.ArrayOff: ArrayField(op.Field)?.Remove(op.Index); break;
                    case EquipData.OpKind.AddBuff: _addBuffs.Add(new KeyValuePair<int, int>(op.Index, (int)op.Value)); break;
                }
        }

        private HashSet<int> ArrayField(string field) => field == "buffImmune" ? BuffImmune : field == "npcTypeNoAggro" ? NpcTypeNoAggro : null;

        private void ResetEffects()
        {
            _v.Clear();
            _addBuffs.Clear();
            _delBuffs.Clear();
            _v["tileRangeX"] = 5f;
            _v["tileRangeY"] = 3f;
            _v["tileSpeed"] = _v["wallSpeed"] = 1f;
            _v["rangedMultDamage"] = 1f;
            Defense = LifeRegen = 0;
            Endurance = 0f;
            NoKnockback = LongInvince = NoFallDmg = FireWalk = LavaImmune = WellFed = Honey = false;
            ManaMaxBonus = ManaRegenBonus = 0;
            ManaCost = 1f;
            ManaRegenDelayBonus = 0f;
            ManaFlower = SpaceGun = false;
            MeleeDamage = RangedDamage = MagicDamage = MinionDamage = 1f;
            MeleeCrit = RangedCrit = MagicCrit = 4;
            MeleeSpeed = 1f;
            SummonerWeaponSpeedBonus = MinionKB = 0f;
            PickSpeed = 1f;
            MaxMinions = MaxTurrets = 1;
            AutoReuseGlove = KbGlove = false;
            MoveSpeed = 1f;
            MaxRunSpeed = BaseMaxRunSpeed;
            AccRunSpeed = MaxRunSpeed;
            RunAcceleration = BaseRunAcceleration;
            RunSlowdown = 0.2f;
            JumpSpeedBoost = 0f;
            ExtraFall = SpikedBoots = DashType = 0;
            JumpBoost = AccFlipper = ShadowArmor = false;
            JumpCloud = JumpFart = JumpSail = JumpGas = false;
            WingsLogic = WingTimeMax = RocketBoots = 0;
            AutoJump = false;
            FishingSkill = 0;
            AccFishingLine = AccTackleBox = false;
            BuffImmune.Clear();
            NpcTypeNoAggro.Clear();
            SetBonus = null;
        }

        /// <summary>冰冻、蛛网、石化，另加雨世界控制效果的眩晕：不能移动、使用物品、右键交互、钩爪、快捷治疗 / 魔力 / 增益与坐骑。</summary>
        internal bool CCed => Flag("frozen") || Flag("webbed") || Flag("stoned") || PlayerHold.For(_p).Stunned;

        internal bool CanUseItems => !Flag("cursed") && !Flag("noItems") && !(PlayerMount.For(_p).Def?.DontHoldItems ?? false);

        internal bool Expert => Progression.WorldOptions.Of(_p.abstractCreature.world?.game).Difficulty != Progression.Difficulty.Classic;

        internal bool Master => Progression.WorldOptions.Of(_p.abstractCreature.world?.game).Difficulty == Progression.Difficulty.Master;

        /// <summary>饰品栏下标 i 是否可用：第 6 格为恶魔之心栏，第 7 格为大师栏。</summary>
        internal static bool AccessorySlotUsable(Player p, int i)
        {
            if (i < AccessoryBase) return true;
            var o = Progression.WorldOptions.Of(p.abstractCreature.world?.game);
            if (i == AccessoryBase) return o.Difficulty != Progression.Difficulty.Classic && DemonHeart.Used;
            return i == AccessoryBase + 1 && o.Difficulty == Progression.Difficulty.Master;
        }

        private bool Grants(ItemDef d) => !d.ExpertOnly || Expert || d.EquipType == EocShield;

        private void Recompute()
        {
            _tick = TerraInput.Ticks;
            ResetEffects();
            PlayerInventory inv = PlayerInventory.For(_p);
            PlayerBuffs buffs = PlayerBuffs.For(_p);
            int heldCrit = inv.Held?.Def?.Crit ?? 0;
            MeleeCrit += heldCrit; RangedCrit += heldCrit; MagicCrit += heldCrit;
            buffs.ApplyEffects(this);
            UpdateEquips(inv);
            ArmorSet set = ArmorSet.Complete(inv.Armor[0]?.Type ?? 0, inv.Armor[1]?.Type ?? 0, inv.Armor[2]?.Type ?? 0);
            if (set != null)
            {
                SetBonus = set.TextKey;
                Apply(set.Effects);
            }
            if (Flag("shadowDodge") && !Flag("onHitDodge")) _delBuffs.Add(ShadowDodgeBuff);
            AfterEquips();
            Transformations();
            foreach (int b in _delBuffs) buffs.Remove(b);
            foreach (KeyValuePair<int, int> b in _addBuffs) buffs.Add(b.Key, b.Value);
            buffs.RemoveImmune(BuffImmune);
        }

        private void UpdateEquips(PlayerInventory inv)
        {
            for (int i = 0; i < inv.Armor.Length; i++)
            {
                ItemDef d = inv.Armor[i]?.Def;
                if (d == null || !Grants(d)) continue;
                if (i == 0 ? d.HeadSlot < 0 : i == 1 ? d.BodySlot < 0 : d.LegSlot < 0) continue;
                GrantArmorBenefits(d);
            }
            for (int i = 0; i < inv.Accessories.Length; i++)
            {
                ItemDef d = inv.Accessories[i]?.Def;
                if (d == null || !d.Accessory || !Grants(d) || !AccessorySlotUsable(_p, i)) continue;
                Prefixes.GrantBenefits(inv.Accessories[i].Prefix, this);
                GrantArmorBenefits(d);
            }
            for (int i = 0; i < inv.Accessories.Length; i++)
            {
                ItemDef d = inv.Accessories[i]?.Def;
                if (d == null || !AccessorySlotUsable(_p, i) || !Grants(d)) continue;
                ApplyEquipFunctional(d);
            }
            for (int i = 0; i < inv.Accessories.Length; i++)
            {
                ItemDef d = inv.Accessories[i]?.Def;
                if (d != null && d.WingSlot > 0 && AccessorySlotUsable(_p, i)) WingsLogic = d.WingSlot;
            }
            if (WingsLogic >= Items.RwItems.FirstId) WingTimeMax = EquipData.WingStats(WingsLogic).FlyTime;
            if (Wet && ShouldFloatInWater) AccFlipper = true;
            if (Flag("chiselSpeed")) PickSpeed -= 0.25f;
        }

        internal bool Wet => PlayerSys.TerraBody.Of(_p)?.Wet ?? false;

        internal bool ShouldFloatInWater => Flag("canFloatInWater") && !TerraInput.IsHeld(TerraAction.Down);

        private void Transformations()
        {
            MountDef mount = PlayerMount.For(_p).Def;
            Merman = Flag("accMerman") && Wet && !(mount?.Slime ?? false) && mount?.Type != MountDef.Rat;
            if (Merman)
            {
                AccFlipper = true;
                _addBuffs.Add(new KeyValuePair<int, int>(MerfolkBuff, 2));
            }
            if (Flag("wolfAcc") && !Merman && !Day && !Flag("wereWolf")) _addBuffs.Add(new KeyValuePair<int, int>(WerewolfBuff, 60));
            _wolfAccLast = Flag("wolfAcc");
        }

        private const int WerewolfBuff = 28, MerfolkBuff = 34, ShadowDodgeBuff = 59;

        /// <summary>依赖运行状态的增益现算；返回 false 时用导出的操作。</summary>
        internal bool ApplyRuntimeBuff(int type)
        {
            switch (type)
            {
                case WerewolfBuff:
                    if (!Day && _wolfAccLast && !Merman)
                    {
                        LifeRegen++;
                        SetFlag("wereWolf", true);
                        MeleeCrit += 2;
                        MeleeDamage += 0.051f;
                        MeleeSpeed += 0.051f;
                        Defense += 3;
                        MoveSpeed += 0.05f;
                    }
                    else _delBuffs.Add(type);
                    return true;
            }
            return false;
        }

        private void GrantArmorBenefits(ItemDef d)
        {
            EquipData.EquipDef e = EquipData.Equip(d.EquipType);
            if (e != null) Apply(e.Armor);
            else
            {
                Defense += d.Defense;
                LifeRegen += d.LifeRegen;
            }
        }

        private void ApplyEquipFunctional(ItemDef d)
        {
            switch (d.Type)
            {
                case RwItems.MimicMembrane:
                    SetFlag("mimicMembrane", true);
                    return;
                case RwItems.CompressedAirSac:
                    JumpGas = true;
                    return;
                case RwItems.DischargeRing:
                    SetFlag("dischargeRing", true);
                    return;
                case RwItems.VultureFeatherCape:
                    Endurance += 0.17f;
                    return;
                case RwItems.SpiderGland:
                    SetFlag("spiderGland", true);
                    return;
                case RwItems.CentiwingPlates:
                    SetFlag("centiPlates", true);
                    return;
            }
            Apply(EquipData.Equip(d.EquipType)?.Func);
        }

        internal bool Day
        {
            get
            {
                RainCycle rc = _p.abstractCreature.world?.rainCycle;
                return rc == null || rc.TimeUntilRain > 0;
            }
        }

        private void AfterEquips()
        {
            if (Flag("manaSick")) MagicDamage *= 1f - Num("manaSickReduction");
            bool shield = Combat.PlayerShield.For(_p).Raised;
            if (shield) Defense += Combat.PlayerShield.RaisedDefense;
            if (Defense < 0) Defense = 0;
            if (Flag("slowOgreSpit")) MoveSpeed /= 3f;
            else if (Flag("dazed")) MoveSpeed /= 3f;
            else if (Flag("slow")) MoveSpeed /= 2f;
            else if (Flag("chilled")) MoveSpeed *= 0.75f;
            if (shield) MoveSpeed /= 3f;
            if (PickSpeed < 0.3f) PickSpeed = 0.3f;
            SetNum("tileSpeed", 1f / Mathf.Min(3f, Num("tileSpeed")));
            SetNum("wallSpeed", 1f / Mathf.Min(3f, Num("wallSpeed")));
            SummonerWeaponSpeedBonus = AttackSpeedToUseTime(MeleeSpeed + SummonerWeaponSpeedBonus);
            MeleeSpeed = AttackSpeedToUseTime(MeleeSpeed);
            if (Flag("burned")) MoveSpeed *= 0.5f;
            RunAcceleration *= MoveSpeed;
            MaxRunSpeed *= MoveSpeed;
            if (Flag("brokenArmor")) Defense /= 2;
            if (Flag("witheredArmor")) Defense /= 2;
            if (Flag("witheredWeapon"))
            {
                MeleeDamage *= 0.5f;
                RangedDamage *= 0.5f;
                MagicDamage *= 0.5f;
                MinionDamage *= 0.5f;
                SetNum("rangedMultDamage", Num("rangedMultDamage") * 0.5f);
            }
            if (Flag("webbed")) MoveSpeed = 0f;
        }

        private static float AttackSpeedToUseTime(float speed)
        {
            if (speed > 3f) speed = 3f;
            return speed != 0f ? 1f / speed : speed;
        }

        internal void Jump(ref int height, ref float speed, bool boosts = true)
        {
            if (boosts) JumpBoosts(ref height, ref speed);
            if (Flag("sticky"))
            {
                height /= 10;
                speed /= 5f;
            }
            if (Flag("dazed"))
            {
                height /= 5;
                speed /= 2f;
            }
        }

        private void JumpBoosts(ref int height, ref float speed)
        {
            float boost = JumpSpeedBoost;
            if (JumpBoost)
            {
                height = Mathf.Max(height, 20);
                speed = Mathf.Max(speed, 6.51f);
            }
            if (Flag("wereWolf"))
            {
                height += 2;
                speed += 0.2f;
            }
            speed += boost;
        }

        internal int ManaMax2(int baseMax) => Mathf.Min(400, baseMax + ManaMaxBonus);

        internal float DamageMultiplier(ItemDef d) =>
            d == null ? 1f : d.Melee ? MeleeDamage : d.Ranged ? RangedMultiplier(d) : d.Magic ? MagicDamage : d.Summon ? MinionDamage : 1f;

        private float RangedMultiplier(ItemDef d)
        {
            if (Items.Ammo.IsArrow(d.UseAmmo) || Items.Ammo.IsArrow(d.Ammo))
            {
                float mult = Num("rangedMultDamage");
                return (RangedDamage / mult + Num("arrowDamageAdditiveStack")) * mult;
            }
            return RangedDamage;
        }

        internal float ItemScale(ItemDef d) => d == null ? 1f : d.Melee && Flag("meleeScaleGlove") ? d.Scale * 1.1f : d.Scale;

        internal int WeaponDamage(ItemDef d) => d == null || d.Damage <= 0 ? d?.Damage ?? 0 : (int)(d.Damage * DamageMultiplier(d) + 5E-06f);

        /// <summary>暴击率（%），已含手持物品暴击；非手持物品的提示需另加其自身、减去手持的。</summary>
        internal int WeaponCrit(ItemDef d) => d == null ? 0 : d.Melee ? MeleeCrit : d.Ranged ? RangedCrit : d.Magic ? MagicCrit : 0;

        internal float SwingKnockback(float kb) => kb * (1f + (KbGlove ? 1f : 0f));

        internal float WeaponKnockback(ItemDef d, float kb)
        {
            if (d == null) return kb;
            if (d.Summon) kb += MinionKB;
            if (d.Melee && KbGlove) kb *= 2f;
            return kb;
        }

        internal int ItemAnimation(ItemDef d)
        {
            if (d.Melee) return Mathf.Max(1, (int)(d.UseAnimation * MeleeSpeed));
            if (d.Summon && Projectiles.WhipTags.ScalesWithAttackSpeed(d.Type)) return Mathf.Max(1, (int)(d.UseAnimation * SummonerWeaponSpeedBonus * Num("whipUseTimeMultiplier")));
            if (d.CreateTile >= 0) return Mathf.Max(1, (int)(d.UseAnimation * TileSpeed));
            if (d.CreateWall >= 0) return Mathf.Max(1, (int)(d.UseAnimation * WallSpeed));
            bool extra = d.AutoReuse && d.ReuseDelay == 0 && d.UseTime <= d.UseAnimation && d.Shoot > 0 && d.UseStyle == 5;
            return d.UseAnimation + (extra ? 1 : 0);
        }

        internal int ToolTime(ItemDef d) => d.Pick > 0 ? Mathf.Max(1, (int)(d.UseTime * PickSpeed)) : d.UseTime;

        internal float TileSpeed => Num("tileSpeed");

        internal float WallSpeed => Num("wallSpeed");

        internal static int ScaledTime(int useTime, float mult) => useTime > 0 ? Mathf.Max(1, (int)(useTime * mult)) : (int)(useTime * mult);

        internal int TileRangeX => Mathf.Min(20, Mathf.RoundToInt(Num("tileRangeX")));

        internal int TileRangeY => Mathf.Min(20, Mathf.RoundToInt(Num("tileRangeY")));

        internal int BlockRange => Mathf.RoundToInt(Num("blockRange"));

        internal float Luck => Flag("hasLuck_LuckyHorseshoe") ? 0.05f : 0f;

        internal int ManaUse(ItemDef d)
        {
            if (d == null || d.Mana <= 0) return 0;
            if (SpaceGun && IsSpaceGun(d.Type)) return 0;
            return (int)(d.Mana * ManaCost);
        }

        internal static bool IsSpaceGun(int type) => type == 127 || type == 4347 || type == 514;
    }
}
