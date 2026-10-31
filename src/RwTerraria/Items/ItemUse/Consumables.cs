using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>
    /// 泰拉药水与增益类消耗品：使用时回血回魔、加增益；治疗药水带耐药性冷却；快捷治疗 / 魔力 / 增益键。
    /// </summary>
    internal static class Consumables
    {
        internal const int DemonHeart = 3335;

        internal static bool Handles(ItemDef d) =>
            d != null && (d.Rw == null || d.Reskin > 0) && (d.HealLife > 0 || d.HealMana > 0 || (d.BuffType > 0 && !d.Summon && d.Shoot <= 0 && d.Mana <= 0) || d.EquipType == DemonHeart);

        internal static bool CanUse(Player p, ItemDef d)
        {
            if (d == null) return false;
            if (d.Potion && PlayerBuffs.For(p).PotionDelay > 0f) return false;
            if (d.EquipType == DemonHeart) return PlayerStats.Of(p).Expert && !Items.DemonHeart.Used;
            return true;
        }

        internal static void OnStart(Player p, ItemDef d)
        {
            if (d.Potion) ApplyPotionDelay(p, d);
        }

        internal static int Apply(Player p, ItemDef d)
        {
            if (d.HealLife > 0 || d.HealMana > 0) ApplyLifeAndOrMana(p, d);
            if (d.BuffType > 0) PlayerBuffs.For(p).Add(d.BuffType, d.BuffTime);
            if (d.EquipType == DemonHeart) Items.DemonHeart.Use(p);
            AutoTest.Runner.Trace($"consume {d.NameKey}: life {PlayerHealth.For(p).Life} mana {PlayerMana.For(p).Mana} buff {d.BuffType}");
            return d.UseTime;
        }

        private static void ApplyPotionDelay(Player p, ItemDef d)
        {
            int delay = EquipData.Constant("potionDelay", 3600);
            if (PlayerStats.Of(p).Flag("pStone")) delay = (int)(delay * 0.75f);
            PlayerBuffs b = PlayerBuffs.For(p);
            b.PotionDelay = delay;
            b.Add(PlayerBuffs.PotionSickness, delay);
        }

        private static void ApplyLifeAndOrMana(Player p, ItemDef d)
        {
            PlayerHealth h = PlayerHealth.For(p);
            h.Heal(d.HealLife);
            PlayerMana m = PlayerMana.For(p);
            m.Restore(d.HealMana);
            if (d.HealLife > 0) DamageNumber.OnPlayer(p, d.HealLife.ToString(), DamageNumber.HealLife);
            if (d.HealMana > 0)
            {
                PlayerBuffs.For(p).Add(PlayerBuffs.ManaSickness, EquipData.Constant("manaSickTime", 300));
                DamageNumber.OnPlayer(p, d.HealMana.ToString(), DamageNumber.HealMana);
            }
        }

        private static bool Busy(Player p) => PlayerHealth.For(p).Dead || p.room == null || PlayerInventory.For(p).Mouse != null || !PlayerStats.Of(p).CanUseItems || PlayerStats.Of(p).CCed;

        private static void Consume(PlayerInventory inv, int slot)
        {
            ItemStack s = inv.Slots[slot];
            if (s != null && --s.Stack <= 0) inv.Slots[slot] = null;
        }

        private static void Sound(Player p, Audio.TerraSoundStyle s)
        {
            if (s != null && p.room != null) Audio.TerraSound.Play(s, p.room, p.mainBodyChunk.pos);
        }

        internal static void QuickHeal(Player p)
        {
            PlayerHealth h = PlayerHealth.For(p);
            if (Busy(p) || h.Life >= h.LifeMax2 || PlayerBuffs.For(p).PotionDelay > 0f) return;
            PlayerInventory inv = PlayerInventory.For(p);
            int lack = h.LifeMax2 - h.Life, best = -1, bestDiff = -h.LifeMax2;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
            {
                ItemDef d = inv.Slots[i]?.Def;
                if (d == null || inv.Slots[i].Stack <= 0 || !d.Potion || d.HealLife <= 0) continue;
                int diff = d.HealLife - lack;
                if (bestDiff < 0 ? diff > bestDiff : diff < bestDiff && diff >= 0) { best = i; bestDiff = diff; }
            }
            if (best < 0) return;
            ItemDef use = inv.Slots[best].Def;
            if (!CanUse(p, use)) return;
            PlayerMount.TryEarlyDismount(p);
            Sound(p, use.UseSound);
            ApplyPotionDelay(p, use);
            ApplyLifeAndOrMana(p, use);
            if (use.BuffType > 0) PlayerBuffs.For(p).Add(use.BuffType, use.BuffTime == 0 ? 3600 : use.BuffTime);
            Consume(inv, best);
            AutoTest.Runner.Trace($"quick heal {use.NameKey}: life {h.Life}/{h.LifeMax2}");
        }

        internal static void QuickMana(Player p)
        {
            PlayerMana m = PlayerMana.For(p);
            if (Busy(p) || m.Full) return;
            PlayerInventory inv = PlayerInventory.For(p);
            float delay = PlayerBuffs.For(p).PotionDelay;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
            {
                ItemDef d = inv.Slots[i]?.Def;
                if (d == null || inv.Slots[i].Stack <= 0 || d.HealMana <= 0 || (delay > 0f && d.Potion)) continue;
                if (!CanUse(p, d)) return;
                PlayerMount.TryEarlyDismount(p);
                Sound(p, d.UseSound);
                if (d.Potion) ApplyPotionDelay(p, d);
                ApplyLifeAndOrMana(p, d);
                Consume(inv, i);
                AutoTest.Runner.Trace($"quick mana {d.NameKey}: mana {m.Mana}/{m.ManaMax2}");
                return;
            }
        }

        internal static void QuickBuff(Player p)
        {
            if (Busy(p)) return;
            PlayerBuffs buffs = PlayerBuffs.For(p);
            if (buffs.Active.Count >= PlayerBuffs.MaxBuffs) return;
            PlayerInventory inv = PlayerInventory.For(p);
            Audio.TerraSoundStyle sound = null;
            int food = PickFood(inv, buffs);
            if (food >= 0)
            {
                ItemDef d = inv.Slots[food].Def;
                PlayerMount.TryEarlyDismount(p);
                buffs.Add(d.BuffType, d.BuffTime == 0 ? 3600 : d.BuffTime);
                if (d.Consumable) Consume(inv, food);
                sound = d.UseSound;
            }
            for (int i = 0; i < PlayerInventory.TotalSlots && buffs.Active.Count < PlayerBuffs.MaxBuffs; i++)
            {
                ItemDef d = inv.Slots[i]?.Def;
                if (d == null || inv.Slots[i].Stack <= 0 || d.BuffType <= 0 || d.Summon || d.Rw != null) continue;
                if (!CanUse(p, d) || !WorthUsing(buffs, d.BuffType)) continue;
                if (d.Mana > 0)
                {
                    PlayerMana m = PlayerMana.For(p);
                    if (!m.Spend(PlayerStats.Of(p).ManaUse(d))) continue;
                }
                PlayerMount.TryEarlyDismount(p);
                buffs.Add(d.BuffType, d.BuffTime == 0 ? 3600 : d.BuffTime);
                if (d.Consumable) Consume(inv, i);
                sound = d.UseSound;
                AutoTest.Runner.Trace($"quick buff {d.NameKey} -> buff {d.BuffType}");
            }
            Sound(p, sound);
        }

        private static int FoodPriority(int buff) => buff == 26 ? 1 : buff == 206 ? 2 : buff == 207 ? 3 : 0;

        private static int PickFood(PlayerInventory inv, PlayerBuffs buffs)
        {
            int need = 0, best = -1;
            foreach (PlayerBuffs.Buff b in buffs.Active)
            {
                int pr = FoodPriority(b.Type);
                if (need <= pr) need = pr + 1;
            }
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
            {
                ItemDef d = inv.Slots[i]?.Def;
                if (d == null) continue;
                int pr = FoodPriority(d.BuffType);
                ItemDef cur = best >= 0 ? inv.Slots[best].Def : null;
                if (pr > 0 && pr >= need && (cur == null || cur.BuffTime < d.BuffTime || pr > need))
                {
                    best = i;
                    need = pr;
                }
            }
            return best;
        }

        private static bool WorthUsing(PlayerBuffs buffs, int type)
        {
            EquipData.BuffDef want = EquipData.Buff(type);
            foreach (PlayerBuffs.Buff b in buffs.Active)
            {
                if (b.Type == type) return false;
                EquipData.BuffDef have = EquipData.Buff(b.Type);
                if (want == null || have == null) continue;
                if (want.IsWellFed && have.IsWellFed) return false;
                if (want.MeleeBuff && have.MeleeBuff) return false;
                if (want.LightPet && have.LightPet || want.VanityPet && have.VanityPet) return false;
            }
            return true;
        }

        internal static void TickKeys(Player p)
        {
            if (TerraInput.Pressed(TerraAction.QuickHeal)) QuickHeal(p);
            if (TerraInput.Pressed(TerraAction.QuickMana)) QuickMana(p);
            if (TerraInput.Pressed(TerraAction.QuickBuff)) QuickBuff(p);
            if (TerraInput.Pressed(TerraAction.QuickMount)) PlayerMount.QuickMount(p);
        }
    }
}
