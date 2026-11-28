using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // 自己判定碰撞的命中（下砸、扑刺、爆炸）按原版流程结算，让附魔与各模组的命中钩子照常生效。
    public static class RwHit
    {
        public static void Item(Player p, Item item, NPC n, int damage, float kb, int dir, bool crit)
        {
            if (p.whoAmI != Main.myPlayer) return;
            NPC.HitModifiers m = n.GetIncomingStrikeModifiers(item.DamageType, dir);
            if (p.parryDamageBuff && item.CountsAsClass(DamageClass.Melee))
            {
                m.ScalingBonusDamage += 4f;
                p.parryDamageBuff = false;
                p.ClearBuff(BuffID.ParryDamageBuff);
            }
            p.StatusToNPC(item.type, n.whoAmI);
            if (n.life > 5) p.OnHit(n.Center.X, n.Center.Y, n);
            m.ArmorPenetration += p.GetWeaponArmorPenetration(item);
            CombinedHooks.ModifyPlayerHitNPCWithItem(p, item, n, ref m);
            NPC.HitInfo hit = m.ToHitInfo(damage, crit, kb, true, p.luck);
            int dealt = n.StrikeNPC(hit);
            CombinedHooks.OnPlayerHitNPCWithItem(p, item, n, in hit, dealt);
            if (Main.netMode != NetmodeID.SinglePlayer) NetMessage.SendStrikeNPC(n, in hit);
        }

        public static void Proj(Projectile pr, NPC n, int damage, float kb, int dir)
        {
            if (pr.owner != Main.myPlayer) return;
            NPC.HitModifiers m = n.GetIncomingStrikeModifiers(pr.DamageType, dir);
            CombinedHooks.ModifyHitNPCWithProj(pr, n, ref m);
            NPC.HitInfo hit = m.ToHitInfo(damage, false, kb, false, Main.player[pr.owner].luck);
            int dealt = n.StrikeNPC(hit);
            CombinedHooks.OnHitNPCWithProj(pr, n, in hit, dealt);
            if (Main.netMode != NetmodeID.SinglePlayer) NetMessage.SendStrikeNPC(n, in hit);
        }
    }
}
