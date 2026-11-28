using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 酋长面具的生成与识别；原版只在开着 MSC 时把图标数据记成酋长款。
    internal static class ChiefMask
    {
        internal static VultureMask Spawn(Room room, Vector2 at)
        {
            var mask = new VultureMask.AbstractVultureMask(room.world, null, room.GetWorldCoordinate(at), room.game.GetNewID(), 8875, false, true, "");
            room.abstractRoom.AddEntity(mask);
            mask.RealizeInRoom();
            return mask.realizedObject as VultureMask;
        }

        internal static bool Is(ItemStack s) => s?.Type == RwItems.VultureMask && RwItems.IconData(s.Data) == 2;

        internal static bool Worn(Player p) => Is(PlayerInventory.For(p).Armor[0]);

    }
}
