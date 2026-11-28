using RwTerraria.Projectiles;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 雨世界模组的绳钩（菌体钩两种、王秃鹫鱼叉钩）。
    public abstract class RopeHookItem() : RwItem
    {
        protected abstract int Proj { get; }

        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = Proj;
        }

        public override bool CanUseItem(Player player)
        {
            Projectile first = null;
            int count = 0;
            foreach (Projectile h in Main.ActiveProjectiles)
            {
                if (h.owner != player.whoAmI || h.aiStyle != ProjAIStyleID.Hook) continue;
                if (h.type != Item.shoot || h.ai[0] == 1f) { h.Kill(); continue; }
                if (h.ai[0] == 0f) return false;
                count++;
                if (first == null || h.timeLeft < first.timeLeft) first = h;
            }
            if (count < RopeSpec.Of(Item.shoot).MaxLatched) return true;
            RopeSpec.RetractOne(first);
            return false;
        }
    }

    public class BlueRotHook() : RopeHookItem
    {
        protected override int Proj => ModContent.ProjectileType<BlueRotHookProj>();
    }

    public class YellowRotHook() : RopeHookItem
    {
        protected override int Proj => ModContent.ProjectileType<YellowRotHookProj>();
    }

    public class KingTuskHook() : RopeHookItem
    {
        protected override int Proj => ModContent.ProjectileType<KingTuskHookProj>();
    }
}
