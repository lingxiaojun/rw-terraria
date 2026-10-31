using RwTerraria.PlayerSys;

namespace RwTerraria.Items
{
    internal static class DemonHeart
    {
        internal static bool Used => Saves.CharacterStore.Current.ExtraAccessory;

        internal static void Use(Player p)
        {
            Saves.CharacterStore.Current.ExtraAccessory = true;
            PlayerStats.Invalidate(p);
        }
    }
}
