using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal static class Tombstones
    {
        internal static readonly int[] Normal = { 321, 1173, 1174, 1175, 1176, 1177 };
        internal static readonly int[] Golden = { 3229, 3230, 3231, 3232, 3233 };

        internal static int Last = Normal[0];

        internal static int Pick(long coins)
        {
            int[] from = coins > 100000 ? Golden : Normal;
            return from[Random.Range(0, from.Length)];
        }

        internal static int Pick(Player p) => Pick(p == null ? 0 : Npcs.Coins.Total(Items.PlayerInventory.For(p)));

        internal static Texture2D Sprite(int item) => Textures.Load("Images/Item_" + item);
    }
}
