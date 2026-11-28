using System;
using System.Collections.Generic;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Projectiles;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>玩家对生物的一击：近战、弹幕、直接伤害共用一条结算流程。</summary>
    internal static class PlayerHits
    {
        internal sealed class Hit
        {
            internal Player Player;
            internal Creature Target;
            internal CreatureHealth Health;
            internal ItemDef Item;
            internal Proj Proj;
            internal Rect ItemRect;
            internal int Damage;
            internal int Rolled;
            internal float KnockBack;
            internal int Direction;
            internal bool Crit;
            internal int Dealt;
            internal HeadShield.Result Shield;
            internal string What;
        }

        internal static int Melee(Player p, Creature c, ItemDef item, int originalDamage, float knockBack, int dir, Rect itemRect)
        {
            CreatureHealth h = CreatureHealth.For(c);
            if (h.DontTakeDamage || h.Dead || LongLegs.StrikeTentacle(c, originalDamage) || Deflected(p, c, h)) return 0;
            if (Creatures.SpiderBehavior.KnockOff(p, c, dir)) return 0;
            PlayerStats st = PlayerStats.Of(p);
            var hit = new Hit { Player = p, Target = c, Health = h, Item = item, ItemRect = itemRect, KnockBack = knockBack, Direction = dir, What = item.NameKey };
            int damage = ItemUser.For(p).ApplyRapidAttackBonus(originalDamage, item.Type, true);
            hit.Crit = UnityEngine.Random.Range(1, 101) <= st.WeaponCrit(item);
            damage = Opening(p, damage, item.Melee);
            hit.Damage = damage;
            hit.Rolled = CreatureHealth.DamageVar(damage, st.Luck);
            int final = hit.Rolled + h.CheckArmorPenetration(ArmorPenetration(st, item.Melee));
            CentiArmor.OnStrike(p, c);
            Vector2 body = PlayerBody.For(p).Center;
            float shell = CentiShells.Hit(c, ProjectileHost.For(p).ToRoom(Geom.ClosestPointInRect(itemRect, body)), p.mainBodyChunk.pos, Raw(final, hit.Crit));
            hit.Shield = item.Melee ? HeadShield.CheckSwing(c, itemRect, body) : HeadShield.Result.None;
            Shielded(hit, itemRect.center, h.TerraRect().center - body);
            hit.Dealt = h.Strike(final, hit.KnockBack, dir, hit.Crit, p, HeadShield.Mult(hit.Shield) * shell, hit.Shield == HeadShield.Result.Shield || shell < 1f);
            Finish(hit);
            return hit.Dealt;
        }

        internal static int Projectile(Proj proj, Creature c, int damage, float knockBack, int dir, bool crit)
        {
            CreatureHealth h = CreatureHealth.For(c);
            if (h.DontTakeDamage || h.Dead || LongLegs.StrikeTentacle(c, damage)) return 0;
            Player p = proj.Host.Player;
            if (Deflected(p, c, h))
            {
                proj.Deflected = true;
                return 0;
            }
            if (Creatures.SpiderBehavior.KnockOff(p, c, dir)) return 0;
            PlayerStats st = PlayerStats.Of(p);
            var hit = new Hit { Player = p, Target = c, Health = h, Item = proj.Item, Proj = proj, Damage = damage, Crit = crit, KnockBack = knockBack, Direction = dir, What = "proj " + proj.Type };
            hit.Rolled = CreatureHealth.DamageVar(damage, st.Luck);
            BeforeStrike(hit);
            if (!proj.Summoned) hit.Rolled = Opening(p, hit.Rolled, proj.Melee);
            StatusNpc(proj, h);
            int ap = ArmorPenetration(st, proj.Melee) + proj.ArmorPenetration;
            int final = hit.Rolled + h.CheckArmorPenetration(ap);
            if (!proj.Summoned) CentiArmor.OnStrike(p, c);
            Vector2 travel = proj.Velocity.sqrMagnitude > 0.01f ? proj.Velocity : proj.Host.CreatureCenter(c) - proj.OwnerBody.Center;
            float shell = !ShieldApplies(proj) ? 1f : CentiShells.Hit(c, proj.Host.ToRoom(proj.Center), proj.Host.ToRoom(proj.Center - travel), Raw(final, hit.Crit));
            if (ShieldApplies(proj))
            {
                hit.Shield = HeadShield.Check(c, proj.Center, travel);
                Shielded(hit, proj.Center, travel);
            }
            bool blocked = hit.Shield == HeadShield.Result.Shield || shell < 1f;
            proj.Deflected = blocked;
            hit.Dealt = h.Strike(final, hit.KnockBack, hit.Direction, hit.Crit, p, HeadShield.Mult(hit.Shield) * shell, blocked);
            Finish(hit);
            return hit.Dealt;
        }

        /// <summary>at 为房间坐标的命中点，用来判蜈蚣甲壳；召唤物不判，传 null。</summary>
        internal static int Direct(Player p, Creature c, int damage, float knockBack, int dir, bool crit, string what, float mult = 1f, bool deflected = false, ItemDef weapon = null, Vector2? at = null)
        {
            CreatureHealth h = CreatureHealth.For(c);
            if (h.DontTakeDamage || h.Dead || LongLegs.StrikeTentacle(c, damage)) return 0;
            // 雨世界武器谁都能打，只有拾荒者按泰拉攻击格挡；冲撞、踩踏、荆棘同泰拉攻击
            if (PlayerSocial.RwStrike ? c is Scavenger && Deflected(p, c, h) : !Targeting.Hittable(c, p) || Deflected(p, c, h)) return 0;
            if (Creatures.SpiderBehavior.KnockOff(p, c, dir)) return 0;
            if (PlayerSocial.RwStrike || weapon != null) damage = Opening(p, damage, weapon?.Melee ?? false);
            var hit = new Hit { Player = p, Target = c, Health = h, Item = weapon, Damage = damage, Rolled = damage, Crit = crit, KnockBack = knockBack, Direction = dir, What = what };
            int final = damage + h.CheckArmorPenetration(ArmorPenetration(PlayerStats.Of(p), weapon?.Melee ?? false));
            if (PlayerSocial.RwStrike || weapon != null) CentiArmor.OnStrike(p, c);
            float shell = at.HasValue ? CentiShells.Hit(c, at.Value, p.mainBodyChunk.pos, Raw(final, crit)) : 1f;
            hit.Dealt = h.Strike(final, knockBack, dir, crit, p, mult * shell, deflected || shell < 1f);
            Finish(hit);
            return hit.Dealt;
        }

        /// <summary>格挡后的打击时刻与披膜伏击不叠加，先用打击时刻。</summary>
        private static int Opening(Player p, int damage, bool melee)
        {
            int struck = melee ? PlayerShield.StrikingMoment(p, damage) : damage;
            return struck != damage ? struck : PlayerConcealment.Ambush(p, damage);
        }

        private static bool Deflected(Player p, Creature c, CreatureHealth h)
        {
            if (!Targeting.Protected(c)) return false;
            h.Deflect();
            // 友好的拾荒者要瞄准才算出手；王座上的酋长打中就算挑战
            if (!PlayerSocial.RwStrike && !Targeting.Aimed(p, c) && !Bosses.LcKing.LcKingBoss.IsKing(c)) return true;
            h.Deflected = true;
            PlayerSocial.Warned(p, c);
            return true;
        }

        private static bool ShieldApplies(Proj p) => !p.Magic && !p.Summoned && p.Def.AiStyle != 16;

        private static int Raw(int final, bool crit) => crit ? final * 2 : final;

        private static void Shielded(Hit hit, Vector2 point, Vector2 dir)
        {
            if (hit.Shield == HeadShield.Result.None) return;
            if (hit.Shield == HeadShield.Result.Shield)
            {
                hit.Crit = false;
                hit.KnockBack *= HeadShield.ShieldKnockBack;
            }
            HeadShield.Feedback(hit.Target, hit.Shield, point, dir);
        }

        private static void Finish(Hit hit)
        {
            if (hit.Proj == null || !hit.Proj.NpcProj) CreatureHealth.PlayerStruck(hit.Player, hit.Target, hit.Dealt);
            CreatureHealth h = hit.Health;
            AutoTest.Runner.Trace($"hit {hit.Target.Template.type} with {hit.What}: {hit.Dealt}{(hit.Crit ? " crit" : "")} -> life {h.Life}/{h.LifeMax}{(hit.Target.dead ? " DEAD" : "")}");
        }

        internal static int ArmorPenetration(PlayerStats st, bool melee) => melee ? (int)st.Num("meleeArmorPenetration") : 0;

        private static void BeforeStrike(Hit hit)
        {
            Proj p = hit.Proj;
            Vector2 owner = p.OwnerBody.Center, target = p.Host.CreatureCenter(hit.Target);
            int fromProj = target.x < p.Center.x ? -1 : 1, fromOwner = target.x < owner.x ? -1 : 1;
            if (p.Type == 759) hit.Direction = fromOwner;
            if (p.Def.AiStyle == 16)
            {
                if (p.TimeLeft > 3) p.TimeLeft = 3;
                hit.Direction = fromProj;
            }
            float decay = DamageDecay(p.Type);
            if (decay < 1f) p.Damage = (int)(p.Damage * decay);
        }

        private static float DamageDecay(int type)
        {
            switch (type)
            {
                case 1028: return 0.4f;
                case 1031: case Items.RwItems.KelpWhip: return 0.7f;
                case 952: return 0.9f;
                default: return 1f;
            }
        }

        private static int R(int min, int max) => UnityEngine.Random.Range(min, max);

        internal static void StatusNpc(Proj pr, CreatureHealth h)
        {
            Player p = pr.Host.Player;
            switch (pr.Type)
            {
                case 954: if (R(0, 2) == 0) h.AddBuff(CreatureBuffs.OnFire, R(0, 3) == 0 ? R(60, 240) : R(60, 120), p); break;
                case 948: if (R(0, 6) == 0) h.AddBuff(CreatureBuffs.OnFire, 60 * R(2, 4), p); break;
                case Items.RwItems.KelpWhip: h.AddBuff(CreatureBuffs.Slow, 120, p); break;
            }
        }
    }
}
