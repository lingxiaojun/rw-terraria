using RwTerraria.Buffs;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 雨世界材料熬的药水。
    public abstract class Brew<TBuff>() : RwItem where TBuff : ModBuff
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.buffType = ModContent.BuffType<TBuff>();
        }
    }

    public class MushroomBrew() : Brew<MushroomBrewBuff>;

    public class WormGrassWard() : Brew<WormGrassWardBuff>;
}
