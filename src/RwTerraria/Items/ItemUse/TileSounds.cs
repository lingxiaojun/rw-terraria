using RwTerraria.Audio;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>挖、放方块与墙的声音；at 为格左上角（泰拉 i * 16, j * 16）的房间坐标。</summary>
    internal static class TileSounds
    {
        internal static void KillTile(Room room, Vector2 at, int type, bool fail)
        {
            if (type == 51) Play(room, at, TerraSoundID.Grass);
            else if (Tink(type)) Play(room, at, TerraSoundID.Tink);
            else if (type == 314) Item(room, at, 52);
            else if (type >= 330 && type <= 333) Play(room, at, TerraSoundID.Coins);
            else if (type != 138) Play(room, at, TerraSoundID.Dig);
            if (!fail && type == 13) Play(room, at, TerraSoundID.Shatter);
        }

        internal static void KillWall(Room room, Vector2 at) => Play(room, at, TerraSoundID.Dig);

        internal static void PlaceTile(Room room, Vector2 at, int type)
        {
            if (type == 314) Item(room, at, 52);
            else if (type >= 330 && type <= 333) Play(room, at, TerraSoundID.Coins);
            else Play(room, at, TerraSoundID.Dig);
        }

        internal static void PlaceWall(Room room, Vector2 at) => Play(room, at, TerraSoundID.Dig);

        private static bool Tink(int type)
        {
            switch (type)
            {
                case 1: case 6: case 7: case 8: case 9: case 22: case 37: case 38: case 41: case 56: case 58: case 63: case 64: case 65: case 66:
                case 67: case 68: case 107: case 108: case 111: case 221: case 222: case 223: case 226:
                    return true;
                default: return false;
            }
        }

        private static void Item(Room room, Vector2 at, int n) => TerraSound.Play(TerraSoundID.ItemN(n), room, at);

        private static void Play(Room room, Vector2 at, int type, int style = 1) => TerraSound.Play(type, room, at, style);
    }
}
