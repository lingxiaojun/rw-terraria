using RwTerraria.Audio;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>挖、放方块与墙的声音。</summary>
    internal static class TileSounds
    {
        internal static void KillTile(Room room, Vector2 at, int type)
        {
            if (type == 51) Play(room, at, TerraSoundID.Grass);
            else if (Tink(type)) Play(room, at, TerraSoundID.Tink);
            else if (type >= 330 && type <= 333) Play(room, at, TerraSoundID.Coins);
            else Play(room, at, TerraSoundID.Dig);
        }

        internal static void KillWall(Room room, Vector2 at) => Play(room, at, TerraSoundID.Dig);

        internal static void PlaceTile(Room room, Vector2 at, int type)
        {
            if (type >= 330 && type <= 333) Play(room, at, TerraSoundID.Coins);
            else Play(room, at, TerraSoundID.Dig);
        }

        internal static void PlaceWall(Room room, Vector2 at) => Play(room, at, TerraSoundID.Dig);

        private static bool Tink(int type)
        {
            switch (type)
            {
                case 1: case 6: case 7: case 8: case 9: case 37: case 38: case 41: case 63: case 64: case 65: case 66:
                case 67: case 68: case 226:
                    return true;
                default: return false;
            }
        }

        private static void Play(Room room, Vector2 at, int type, int style = 1) => TerraSound.Play(type, room, at, style);
    }
}
