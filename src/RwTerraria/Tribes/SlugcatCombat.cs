using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // NPC 猫与雨世界生物、泰拉人和怪、玩家之间的伤害按原版和泰拉血量各走各的规则。
    internal static class SlugcatCombat
    {
        internal static void Enable()
        {
            On.Player.PermaDie += (orig, self) =>
            {
                orig(self);
                if (self.isNPC && Clans.CatOf(self.abstractCreature) != null && !self.dead) CreatureHealth.For(self).Kill();
            };
            On.Weapon.HitThisObject += (orig, self, obj) => orig(self, obj) || obj is Player pl && self.thrownBy is Player cat && Foe(cat, pl);
            On.Player.Collide += (orig, self, other, mine, theirs) =>
            {
                if (!(other is Player pl && Foe(self, pl))) { orig(self, other, mine, theirs); return; }
                Options o = RWCustom.Custom.rainWorld.options; bool ff = o.friendlyFire;
                o.friendlyFire = true;
                try { orig(self, other, mine, theirs); } finally { o.friendlyFire = ff; }
            };
        }

        internal static bool Foe(Player cat, Player pl) => cat.isNPC && !pl.isNPC && Clans.CatOf(cat.abstractCreature) is Cat k && ClanFavor.Hostile(k.Clan, pl);

        internal static bool Hurt(Player cat, CreatureAttack a)
        {
            CreatureHealth h = CreatureHealth.For(cat);
            if (h.Immune > 0 || h.Dead) return false;
            if (a.Contact != null) h.LastAttacker = a.Contact.abstractCreature;
            Clans.HurtBy = a.Source;
            int dealt;
            try { dealt = h.Strike(a.Damage, 0f, a.Dir, false); }
            finally { Clans.HurtBy = null; }
            h.Immune = Mathf.RoundToInt(PlayerHealth.ImmuneTicks * TerraScale.FramesPerTick);
            Explosion e = PlayerHooks.Blast;
            if (a.Key == "explosion" && e?.killTagHolder is Player by && Items.ThrownObject.AimedAt(e.sourceObject, cat) && Clans.CatOf(cat.abstractCreature) is Cat c) Clans.Wronged(c, by, Clans.Wrong.Struck);
            return true;
        }
    }
}
