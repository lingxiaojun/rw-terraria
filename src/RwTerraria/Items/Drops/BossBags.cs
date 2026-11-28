using System.Collections.Generic;
using RwTerraria.Bosses;

namespace RwTerraria.Items
{
    // 宝藏袋：右键开袋得 Boss 掉落表按专家掷出的东西。
    internal static class BossBags
    {
        internal static DropEntry Find(int item)
        {
            if (item <= 0) return null;
            foreach (BossDef d in BossDirector.Defs)
                if (d.Drops.Bag == item) return d.Drops;
            return null;
        }

        internal static bool IsBag(int item) => Find(item) != null;

        internal static List<ItemStack> Open(int item)
        {
            DropEntry e = Find(item);
            return e == null ? new List<ItemStack>() : CreatureDrops.BagContents(e);
        }
    }
}
