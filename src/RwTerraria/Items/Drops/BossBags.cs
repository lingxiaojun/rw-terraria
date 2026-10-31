using System.Collections.Generic;
using RwTerraria.Bosses;

namespace RwTerraria.Items
{
    internal static class BossBags
    {
        internal static DropEntry Find(int item)
        {
            if (item <= 0) return null;
            foreach (BossDef d in BossDirector.Defs)
                if (d.Drops != null && d.Drops.Bag == item) return d.Drops;
            return null;
        }

        internal static bool IsBag(int item) => Find(item) != null;

        /// <summary>owner 为开袋者的背包（BagUnlessOwned 的规则按它判断），可为 null。</summary>
        internal static List<ItemStack> Open(int item, PlayerInventory owner = null)
        {
            DropEntry e = Find(item);
            return e == null ? new List<ItemStack>() : CreatureDrops.BagContents(e, owner);
        }
    }
}
