using Microsoft.Xna.Framework;
using RwTerraria.Buffs;
using RwTerraria.Projectiles;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    public class KelpWhip() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = ModContent.ProjectileType<KelpWhipProj>();
        }
    }

    public class PoisonNeedle() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = ModContent.ProjectileType<PoisonNeedleProj>();
        }
    }

    public class SpiderEgg() : RwItem
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = ModContent.ProjectileType<SpiderEggProj>();
        }
    }

    public abstract class MinionStaff<TBuff>() : RwItem where TBuff : ModBuff
    {
        protected abstract int MinionType { get; }

        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.shoot = MinionType;
            Item.buffType = ModContent.BuffType<TBuff>();
        }

        public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position, Vector2 velocity, int type, int damage, float knockback)
        {
            player.AddBuff(Item.buffType, 2);
            Spawn(player, source, Main.MouseWorld, damage, knockback);
            return false;
        }

        protected abstract void Spawn(Player player, IEntitySource source, Vector2 at, int damage, float knockBack);

        protected static Projectile Minion(Player player, IEntitySource source, Vector2 at, int type, int damage, float knockBack, float ai0 = 0f)
        {
            Projectile p = Projectile.NewProjectileDirect(source, at, Vector2.Zero, type, damage, knockBack, player.whoAmI, ai0);
            p.originalDamage = damage;
            return p;
        }
    }

    public class SpiderSwarmStaff() : MinionStaff<SpiderSwarmBuff>
    {
        protected override int MinionType => ModContent.ProjectileType<SwarmSpider>();

        protected override void Spawn(Player player, IEntitySource source, Vector2 at, int damage, float knockBack)
        {
            for (int k = 0; k < 3; k++) Minion(player, source, at, Item.shoot, damage, knockBack);
        }
    }

    public class CentiwingStaff() : MinionStaff<CentiwingBuff>
    {
        protected override int MinionType => ModContent.ProjectileType<CentiwingHead>();

        protected override void Spawn(Player player, IEntitySource source, Vector2 at, int damage, float knockBack)
        {
            int[] types = { ModContent.ProjectileType<CentiwingHead>(), ModContent.ProjectileType<CentiwingBody>(), ModContent.ProjectileType<CentiwingBody2>(), ModContent.ProjectileType<CentiwingTail>() };
            Projectile tail = null;
            bool head = false;
            foreach (Projectile o in Main.ActiveProjectiles)
                if (o.owner == player.whoAmI)
                {
                    head |= o.type == types[0];
                    if (o.type == types[3]) tail = o;
                }
            if (!head || tail == null)
            {
                Projectile prev = null;
                foreach (int t in types) prev = Minion(player, source, at, t, damage, knockBack, prev?.projUUID ?? 0f);
                return;
            }
            Projectile a = Minion(player, source, tail.Center, types[1], damage, knockBack, tail.ai[0]);
            Projectile b = Minion(player, source, tail.Center, types[2], damage, knockBack, a.projUUID);
            tail.ai[0] = b.projUUID;
            tail.netUpdate = true;
        }
    }

    public abstract class MinionBuff(int id) : RwBuff(id, 0)
    {
        public override string Texture => $"RwTerraria/Assets/buff_{Id}";

        protected abstract int Minion { get; }

        protected virtual int Counted => Minion;

        public override void SetStaticDefaults()
        {
            Main.buffNoSave[Type] = true;
            Main.buffNoTimeDisplay[Type] = true;
        }

        public override void Update(Player player, ref int buffIndex)
        {
            if (player.ownedProjectileCounts[Minion] > 0) player.buffTime[buffIndex] = 18000;
            else
            {
                player.DelBuff(buffIndex);
                buffIndex--;
            }
        }

        protected override string IconText(Player player) => player.ownedProjectileCounts[Counted] is int n and > 0 ? "x" + n : null;
    }

    public class SpiderSwarmBuff() : MinionBuff(100122)
    {
        protected override int Minion => ModContent.ProjectileType<SwarmSpider>();
    }

    public class CentiwingBuff() : MinionBuff(100103)
    {
        protected override int Minion => ModContent.ProjectileType<CentiwingHead>();

        protected override int Counted => ModContent.ProjectileType<CentiwingBody>();
    }
}
