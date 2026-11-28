using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 药水与增益类消耗品；回忆药水换成归巢：回到上次冬眠的避难所或过夜的床边。
    internal static class Consumables
    {
        internal const int RecallPotion = 2350;

        internal static bool Handles(ItemDef d) =>
            d != null && (d.Rw == null || d.Reskin > 0 || d.BuffType >= RwItems.FirstId) && (d.Type == RecallPotion || d.HealLife > 0 || d.HealMana > 0 || (d.BuffType > 0 && !d.Summon && d.Shoot <= 0 && d.Mana <= 0));

        internal static bool CanUse(Player p, ItemDef d) => d != null && !(d.Potion && PlayerBuffs.For(p).PotionDelay > 0f);

        internal static void OnStart(Player p, ItemDef d)
        {
            if (d.Potion) ApplyPotionDelay(p);
        }

        internal static int Apply(Player p, ItemDef d)
        {
            if (d.Type == RecallPotion) GoHome(p);
            if (d.HealLife > 0 || d.HealMana > 0) ApplyLifeAndOrMana(p, d);
            if (d.BuffType > 0) PlayerBuffs.For(p).Add(d.BuffType, d.BuffTime);
            return d.UseTime;
        }

        private static void GoHome(Player p)
        {
            Vector2? bed = null;
            string room = BedSleep.Spot(p.room.game, out string bedRoom, out Vector2 at) ? bedRoom : p.room.game.GetStorySession?.saveState.denPosition;
            if (room == bedRoom) bed = at;
            if (room == null) return;
            string region = room.Split('_')[0];
            System.Func<Room, Vector2?> where = r => bed ?? Developer.DeveloperTravel.Landing(r, null);
            string error = WorldSys.Pylons.Travel(p, region, room, where);
            if (error != null) UI.TerraChat.Add(UI.FullMap.Refusal(error), new Color32(255, 240, 20, 255));
        }

        internal static int PotionDelayTime => EquipData.Constant("potionDelay", 3600);

        private static void ApplyPotionDelay(Player p)
        {
            int delay = PotionDelayTime;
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

        private static bool Busy(Player p) => PlayerHealth.For(p).Dead || p.room == null || !PlayerStats.Of(p).CanUseItems || PlayerStats.Of(p).CCed;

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
            TerraInput.Consume(TerraAction.QuickHeal);
            Sound(p, use.UseSound);
            ApplyPotionDelay(p);
            ApplyLifeAndOrMana(p, use);
            if (use.BuffType > 0) PlayerBuffs.For(p).Add(use.BuffType, use.BuffTime == 0 ? 3600 : use.BuffTime);
            Consume(inv, best);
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
                Sound(p, d.UseSound);
                if (d.Potion) ApplyPotionDelay(p);
                ApplyLifeAndOrMana(p, d);
                Consume(inv, i);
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
                buffs.Add(d.BuffType, d.BuffTime == 0 ? 3600 : d.BuffTime);
                if (d.Consumable) Consume(inv, food);
                sound = d.UseSound;
            }
            for (int i = 0; i < PlayerInventory.TotalSlots && buffs.Active.Count < PlayerBuffs.MaxBuffs; i++)
            {
                ItemDef d = inv.Slots[i]?.Def;
                if (d == null || inv.Slots[i].Stack <= 0 || d.BuffType <= 0 || d.Summon || !Handles(d)) continue;
                if (!CanUse(p, d) || !WorthUsing(buffs, d.BuffType)) continue;
                if (d.Mana > 0)
                {
                    PlayerMana m = PlayerMana.For(p);
                    if (!m.Spend(PlayerStats.Of(p).ManaUse(d))) continue;
                }
                buffs.Add(d.BuffType, d.BuffTime == 0 ? 3600 : d.BuffTime);
                if (d.Consumable) Consume(inv, i);
                sound = d.UseSound;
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
            if (TerraInput.IsHeld(TerraAction.QuickBuff)) QuickBuff(p);
            if (TerraInput.Pressed(TerraAction.QuickMount)) Riding.QuickMount(p);
        }
    }
}
