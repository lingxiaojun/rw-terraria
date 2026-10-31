using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// 泰拉增益栏，时间按泰拉帧计。添加规则：免疫的不加；同类按 addCap 累加或取较长；
    /// 栏满时顶掉第一个非减益；吃饱类互斥，宠物、近战附魔同类只留一个；专家以上部分减益时间按难度延长。
    /// </summary>
    internal sealed class PlayerBuffs
    {
        internal const int MaxBuffs = 44, WellFedBuff = 26, PotionSickness = 21, ManaSickness = 94;

        internal sealed class Buff
        {
            internal int Type;
            internal float Time;
        }

        private static readonly ConditionalWeakTable<Player, PlayerBuffs> Table = new ConditionalWeakTable<Player, PlayerBuffs>();

        internal static PlayerBuffs For(Player p) => Table.GetValue(p, x => new PlayerBuffs(x));

        private readonly Player _p;

        private PlayerBuffs(Player p) => _p = p;

        internal readonly List<Buff> Active = new List<Buff>();

        internal float PotionDelay;

        internal bool Has(int type) => Find(type) != null;

        internal Buff Find(int type)
        {
            foreach (Buff b in Active) if (b.Type == type) return b;
            return null;
        }

        internal static bool IsDebuff(int type) => EquipData.Buff(type)?.Debuff ?? false;

        internal bool Add(int type, int frames)
        {
            if (type <= 0 || frames <= 0) return false;
            if (PlayerStats.Of(_p).BuffImmune.Contains(type)) return false;
            EquipData.BuffDef def = EquipData.Buff(type);
            if (def != null && def.IsFedState)
                Active.RemoveAll(b => EquipData.Buff(b.Type)?.IsFedState ?? false);
            if (def != null && def.ExtendedByDifficulty)
            {
                var d = Progression.WorldOptions.Of(_p.abstractCreature.world?.game).Difficulty;
                if (d != Progression.Difficulty.Classic) frames = (int)((d == Progression.Difficulty.Master ? 2.5f : 2f) * frames);
            }
            Buff have = Find(type);
            if (have != null)
            {
                if (def != null && def.AddCap > 0) have.Time = System.Math.Min(def.AddCap, have.Time + frames);
                else if (have.Time < frames) have.Time = frames;
                return true;
            }
            if (def != null && (def.LightPet || def.VanityPet))
                Active.RemoveAll(b => { var o = EquipData.Buff(b.Type); return o != null && (def.LightPet && o.LightPet || def.VanityPet && o.VanityPet); });
            if (def != null && def.MeleeBuff)
                Active.RemoveAll(b => b.Type != type && (EquipData.Buff(b.Type)?.MeleeBuff ?? false));
            if (Active.Count >= MaxBuffs)
            {
                int first = Active.FindIndex(b => !IsDebuff(b.Type));
                if (first < 0) return false;
                Active.RemoveAt(first);
            }
            Active.Add(new Buff { Type = type, Time = frames });
            return false;
        }

        internal void Remove(int type) => Active.RemoveAll(b => b.Type == type);

        internal bool TryRemove(int type)
        {
            if (IsDebuff(type)) return false;
            Remove(type);
            return true;
        }


        internal float WellFed => Find(WellFedBuff)?.Time ?? 0f;
        internal void AddWellFed(int frames) => Add(WellFedBuff, frames);

        /// <summary>每个游戏 tick 一次，玩家在管道里也走。</summary>
        internal void Tick()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                if ((EquipData.Buff(Active[i].Type)?.TimeLeftDoesNotDecrease ?? false) || MountDef.ForBuff(Active[i].Type) != null) continue;
                Active[i].Time -= TerraScale.FramesPerTick;
                if (Active[i].Time <= 0f) Active.RemoveAt(i);
            }
            if (PotionDelay > 0f) PotionDelay = System.Math.Max(0f, PotionDelay - TerraScale.FramesPerTick);
            Buff sick = Find(PotionSickness);
            if (sick != null) PotionDelay = sick.Time;
        }

        internal void ApplyEffects(PlayerStats s)
        {
            foreach (Buff b in Active)
            {
                if (!s.ApplyRuntimeBuff(b.Type)) s.Apply(EquipData.Buff(b.Type)?.Effects);
                if (b.Type == ManaSickness)
                    s.SetNum("manaSickReduction", EquipData.ConstantF("manaSickLessDmg", 0.25f) * (b.Time / EquipData.Constant("manaSickTime", 300)));
            }
        }

        internal void RemoveImmune(HashSet<int> immune)
        {
            if (immune.Count > 0) Active.RemoveAll(b => immune.Contains(b.Type));
        }
    }
}
