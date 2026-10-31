using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal static class PlayerSound
    {
        internal static void At(Player p, int type, int style = 1)
        {
            if (p.room != null) TerraSound.Play(type, p.room, Pos(p, false), style);
        }

        internal static void At(Player p, TerraSoundStyle s)
        {
            if (p.room != null) TerraSound.Play(s, p.room, Pos(p, false));
        }

        internal static void AtCenter(Player p, int type, int style = 1)
        {
            if (p.room != null) TerraSound.Play(type, p.room, Pos(p, true), style);
        }

        internal static void AtCenter(Player p, TerraSoundStyle s)
        {
            if (p.room != null) TerraSound.Play(s, p.room, Pos(p, true));
        }

        private static Vector2 Pos(Player p, bool center)
        {
            ItemUser u = ItemUser.For(p);
            return TerraScale.ToRoom(center ? u.Center : u.TopLeft, u.RoomH);
        }
    }
}
