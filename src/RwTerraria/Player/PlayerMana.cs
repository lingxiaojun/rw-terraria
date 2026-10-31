using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    /// <summary>泰拉魔力，按泰拉帧推进：施法后等待一段时间再回复（魔力越少越久），站定时等待与回复都加倍；生效上限封顶 400。</summary>
    internal sealed class PlayerMana
    {
        private static readonly ConditionalWeakTable<Player, PlayerMana> Table = new ConditionalWeakTable<Player, PlayerMana>();

        internal static PlayerMana For(Player p) => Table.GetValue(p, x => new PlayerMana(x));

        private readonly Player _p;
        internal int Mana = BaseMax, ManaMax = BaseMax;
        private float _regenDelay, _frameAcc;
        private int _regenCount;

        internal const int ManaCrystal = 109;
        private static System.Collections.Generic.Dictionary<string, object> Bal => ContentDb.Obj(ContentDb.Game, "balance");
        internal static int CrystalStep => ContentDb.Int(Bal, "manaCrystalStep", 20);
        internal static int BaseMax => ContentDb.Int(Bal, "manaBaseMax", 20);
        internal static int CrystalCap => ContentDb.Int(Bal, "manaCrystalCap", 200);

        private PlayerMana(Player p)
        {
            _p = p;
            Mana = ManaMax = Saves.CharacterStore.Current.MaxMana;
        }

        internal bool CanUseCrystal => ManaMax < CrystalCap;

        internal void UseCrystal()
        {
            ManaMax = Mathf.Min(CrystalCap, ManaMax + CrystalStep);
            Mana = Mathf.Min(ManaMax2, Mana + CrystalStep);
            Saves.CharacterStore.Current.MaxMana = ManaMax;
            AutoTest.Runner.Trace($"mana crystal used: max mana {ManaMax}, mana {Mana}");
        }

        internal int ManaMax2 => PlayerStats.Of(_p).ManaMax2(ManaMax);

        internal int Cost(ItemDef d) => PlayerStats.Of(_p).ManaUse(d);

        internal bool Pay(ItemDef d)
        {
            int cost = Cost(d);
            if (d == null || d.Mana <= 0) return true;
            if (PlayerStats.Of(_p).Flag("silence")) return false;
            if (Mana < cost && PlayerStats.Of(_p).ManaFlower) Consumables.QuickMana(_p);
            if (Mana < cost) return false;
            Mana -= cost;
            if (!(PlayerStats.Of(_p).SpaceGun && PlayerStats.IsSpaceGun(d.Type))) _regenDelay = (int)_maxRegenDelay;
            return true;
        }

        internal void ApplyRegenDelay(ItemDef d)
        {
            if (!(PlayerStats.Of(_p).SpaceGun && PlayerStats.IsSpaceGun(d.Type))) _regenDelay = (int)_maxRegenDelay;
        }

        internal bool Spend(int amount)
        {
            if (Mana < amount) return false;
            Mana -= amount;
            _regenDelay = (int)_maxRegenDelay;
            return true;
        }

        internal void Restore(int amount) => Mana = Mathf.Min(ManaMax2, Mana + amount);

        internal bool Full => Mana >= ManaMax2;

        private float _maxRegenDelay = 31.5f;

        private void SnapshotRegenDelay()
        {
            int max = Mathf.Max(1, ManaMax2);
            _maxRegenDelay = ((1f - (float)Mana / max) * 60f * 4f + 45f) * 0.7f;
        }

        internal void Tick(bool standingStill)
        {
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f) Frame(standingStill);
        }

        private void Frame(bool still)
        {
            PlayerStats st = PlayerStats.Of(_p);
            int max = ManaMax2;
            if (_regenDelay > 0f)
            {
                _regenDelay -= 1f + st.ManaRegenDelayBonus;
                if (still) _regenDelay -= 1f;
            }
            int regen = 0;
            if (_regenDelay <= 0f)
            {
                _regenDelay = 0f;
                regen = max / 3 + 1 + st.ManaRegenBonus;
                if (still) regen += max / 3;
                float fill = (float)Mana / Mathf.Max(1, max) * 0.8f + 0.2f;
                regen = (int)(regen * fill * 1.15);
            }
            _regenCount += regen;
            while (_regenCount >= 120)
            {
                _regenCount -= 120;
                if (Mana < max && ++Mana >= max) MaxManaEffect();
            }
            if (Mana > max) Mana = max;
            SnapshotRegenDelay();
        }

        private void MaxManaEffect()
        {
            if (_p.room == null) return;
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.MaxMana);
            ItemUser u = ItemUser.For(_p);
            TileFeedback fx = TileFeedback.For(_p.room);
            for (int i = 0; i < 5; i++)
            {
                TerraDust d = fx.NewDustDirect(u.TopLeft, (int)TerraScale.PlayerW, (int)TerraScale.PlayerH, 45, 0f, 0f, 255, default, Random.Range(20, 26) * 0.1f);
                d.NoLight = true;
                d.NoGravity = true;
                d.Velocity *= 0.5f;
            }
        }
    }
}
