using RwTerraria.Items;
using RwTerraria.PlayerSys;

namespace RwTerraria.Projectiles
{
    internal static class Pets
    {
        internal static void ToggleSlot(Player p, int slot)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            inv.HideMisc[slot] = !inv.HideMisc[slot];
            int buff = inv.Misc[slot]?.Def?.BuffType ?? 0;
            if (inv.HideMisc[slot] && buff > 0) PlayerBuffs.For(p).Remove(buff);
        }

        internal static void HideSlotOf(PlayerInventory inv, int buff)
        {
            for (int slot = PlayerInventory.MiscPet; slot <= PlayerInventory.MiscLight; slot++)
                if (inv.Misc[slot]?.Def?.BuffType == buff) inv.HideMisc[slot] = true;
        }
    }
}
