using Microsoft.Xna.Framework;
using RwTerraria.Buffs;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 雨世界食物。
    public abstract class Food() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.UseSound = null;
            Item.buffType = BuffID.WellFed;
            Item.buffTime = 7200;
        }

        public override bool? UseItem(Player player)
        {
            Common.RwSound.Play("Slugcat_Bite_Dangle_Fruit", player.Center);
            return null;
        }
    }

    public class DangleFruit() : Food;

    public class EggBugEgg() : Food;

    public class JellyFish() : Food;

    public class SwollenWaterNut() : Food;

    public class SlimeMold() : Food;

    public class SLOracleSwarmer() : Food;

    public class SSOracleSwarmer() : Food;

    public class LillyPuck() : Food;

    public class GooieDuck() : Food
    {
        public override bool Carried => true;
    }

    public class DandelionPeach() : Food;

    public class GlowWeed() : Food
    {
        public override bool Carried => true;

        public override void HoldItem(Player player) => Lighting.AddLight(player.Center + new Vector2(9f * player.direction, 0f), new Vector3(0.8f, 1f, 0.4f) * 0.7f);
    }

    public class KarmaFlower() : Food
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.buffType = Item.buffTime = 0;
        }

        public override bool CanUseItem(Player player) => !player.GetModPlayer<Players.EchoPlayer>().Flower;

        // 不带增益的食物要返回 true，才会在这一下被吃掉
        public override bool? UseItem(Player player) => true;

        public override void OnConsumeItem(Player player)
        {
            Players.EchoPlayer e = player.GetModPlayer<Players.EchoPlayer>();
            e.Flower = true;
            Common.RwSound.Play("Slugcat_Eat_Karma_Flower", player.Center);
            if (e.KarmaCap > 0) e.ShowKarma(new Color(255, 220, 120));
        }
    }

    public class Mushroom() : Food
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.buffType = ModContent.BuffType<MushroomBuff>();
            Item.buffTime = MushroomBuff.Frames;
        }
    }
}
