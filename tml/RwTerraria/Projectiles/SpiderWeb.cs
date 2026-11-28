using RwTerraria.Buffs;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    public class SpiderWeb : ModProjectile
    {
        public override string Texture => "Terraria/Images/Projectile_472";

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 8;
            Projectile.friendly = true;
            Projectile.extraUpdates = 1;
            Projectile.timeLeft = 90;
        }

        public override void AI() => Projectile.rotation = Projectile.velocity.ToRotation();

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            NPC root = target.realLife >= 0 ? Main.npc[target.realLife] : target;
            if (root.boss)
            {
                target.AddBuff(BuffID.Slow, 120);
                return;
            }
            DebuffNPC g = target.GetGlobalNPC<DebuffNPC>();
            if (Main.GameUpdateCount < g.WebImmuneUntil) return;
            target.AddBuff(BuffID.Webbed, 60);
            g.WebImmuneUntil = Main.GameUpdateCount + 240;
        }
    }
}
