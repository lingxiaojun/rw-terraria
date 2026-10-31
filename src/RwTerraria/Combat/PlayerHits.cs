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
        internal enum Kind { Melee, Projectile, Direct }

        internal sealed class Hit
        {
            internal Kind Kind;
            internal Player Player;
            internal Creature Target;
            internal CreatureHealth Health;
            /// <summary>近战为挥动的物品；弹幕为发射它的物品，可为 null。</summary>
            internal ItemDef Item;
            internal Proj Proj;
            internal Rect ItemRect;
            internal int Damage;
            internal int Rolled;
            internal float KnockBack;
            internal int Direction;
            internal bool Crit;
            internal int Dealt;
            internal bool Killed;
            internal HeadShield.Result Shield;
            internal string What;
        }

        internal static readonly Dictionary<int, Action<Hit>> ItemProcs = new Dictionary<int, Action<Hit>>();

        internal static event Action<Hit> AfterHit;

        internal static int Melee(Player p, Creature c, ItemDef item, int originalDamage, float knockBack, int dir, Rect itemRect)
        {
            CreatureHealth h = CreatureHealth.For(c);
            if (h.DontTakeDamage || h.Dead || LongLegs.StrikeTentacle(c, originalDamage)) return 0;
            if (Creatures.SpiderBehavior.KnockOff(p, c, dir)) return 0;
            PlayerStats st = PlayerStats.Of(p);
            var hit = new Hit { Kind = Kind.Melee, Player = p, Target = c, Health = h, Item = item, ItemRect = itemRect, KnockBack = knockBack, Direction = dir, What = item.NameKey };
            int damage = ItemUser.For(p).ApplyRapidAttackBonus(originalDamage, item.Type, true);
            hit.Crit = UnityEngine.Random.Range(1, 101) <= st.WeaponCrit(item);
            if (item.Melee) damage = PlayerShield.StrikingMoment(p, damage);
            if (item.Type == 426 && h.Life >= h.LifeMax * 0.9f) damage = (int)(damage * 2.5f);
            hit.Damage = damage;
            hit.Rolled = CreatureHealth.DamageVar(damage, st.Luck);
            StatusToNpc(p, item.Type, h);
            if (h.Life > 5) PlayerCombat.OnHitCreature(p, c);
            int final = hit.Rolled + h.CheckArmorPenetration(ArmorPenetration(st));
            if (CentipedePlates.AbsorbSwing(c, itemRect, PlayerSys.PlayerBody.For(p).Center, final)) return 0;
            hit.Shield = item.Melee ? HeadShield.CheckSwing(c, itemRect, PlayerSys.PlayerBody.For(p).Center) : HeadShield.Result.None;
            Shielded(hit, itemRect.center, h.TerraRect().center - PlayerSys.PlayerBody.For(p).Center);
            hit.Dealt = h.Strike(final, hit.KnockBack, dir, hit.Crit, p, HeadShield.Mult(hit.Shield), hit.Shield == HeadShield.Result.Shield);
            hit.Killed = h.Dead;
            if (ItemProcs.TryGetValue(item.Type, out Action<Hit> proc)) proc(hit);
            Finish(hit);
            return hit.Dealt;
        }

        internal static int Projectile(Proj proj, Creature c, int damage, float knockBack, int dir, bool crit)
        {
            CreatureHealth h = CreatureHealth.For(c);
            if (h.DontTakeDamage || h.Dead || LongLegs.StrikeTentacle(c, damage)) return 0;
            Player p = proj.Host.Player;
            if (Creatures.SpiderBehavior.KnockOff(p, c, dir)) return 0;
            PlayerStats st = PlayerStats.Of(p);
            var hit = new Hit { Kind = Kind.Projectile, Player = p, Target = c, Health = h, Item = proj.Item, Proj = proj, Damage = damage, Crit = crit, KnockBack = knockBack, Direction = dir, What = "proj " + proj.Type };
            hit.Rolled = CreatureHealth.DamageVar(damage, st.Luck);
            BeforeStrike(hit);
            if (proj.Melee && PlayerShield.AppliesToProj(proj.Type)) hit.Rolled = PlayerShield.StrikingMoment(p, hit.Rolled);
            StatusNpc(proj, h);
            if (h.Life > 5 && OnHitEffectsFrom(proj.Type)) PlayerCombat.OnHitCreature(p, c);
            int ap = ArmorPenetration(st) + proj.ArmorPenetration;
            int final = hit.Rolled + h.CheckArmorPenetration(ap);
            if (CentipedePlates.AbsorbPoint(c, proj.Center, final))
            {
                proj.Deflected = true;
                return 0;
            }
            if (ShieldApplies(proj))
            {
                Vector2 travel = proj.Velocity.sqrMagnitude > 0.01f ? proj.Velocity : proj.Host.CreatureCenter(c) - proj.OwnerBody.Center;
                hit.Shield = HeadShield.Check(c, proj.Center, travel);
                Shielded(hit, proj.Center, travel);
                proj.Deflected = hit.Shield == HeadShield.Result.Shield;
            }
            hit.Dealt = h.Strike(final, hit.KnockBack, hit.Direction, hit.Crit, p, HeadShield.Mult(hit.Shield), hit.Shield == HeadShield.Result.Shield);
            hit.Killed = h.Dead;
            Finish(hit);
            return hit.Dealt;
        }

        internal static int Direct(Player p, Creature c, int damage, float knockBack, int dir, bool crit, string what, float mult = 1f, bool deflected = false)
        {
            CreatureHealth h = CreatureHealth.For(c);
            if (h.DontTakeDamage || h.Dead || LongLegs.StrikeTentacle(c, damage)) return 0;
            if (Creatures.SpiderBehavior.KnockOff(p, c, dir)) return 0;
            var hit = new Hit { Kind = Kind.Direct, Player = p, Target = c, Health = h, Damage = damage, Rolled = damage, Crit = crit, KnockBack = knockBack, Direction = dir, What = what };
            PlayerCombat.OnHitCreature(p, c);
            int final = damage + h.CheckArmorPenetration(ArmorPenetration(PlayerStats.Of(p)));
            hit.Dealt = h.Strike(final, knockBack, dir, crit, p, mult, deflected);
            hit.Killed = h.Dead;
            Finish(hit);
            return hit.Dealt;
        }

        private static bool ShieldApplies(Proj p) =>
            !p.Magic && !p.Def.Minion && !p.Def.Sentry && !p.Def.MinionShot && !p.Def.SentryShot && p.Def.AiStyle != 16;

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
            CreatureHealth.PlayerStruck(hit.Player, hit.Target, hit.Dealt);
            AfterHit?.Invoke(hit);
            CreatureHealth h = hit.Health;
            AutoTest.Runner.Trace($"hit {hit.Target.Template.type} with {hit.What}: {hit.Dealt}{(hit.Crit ? " crit" : "")} -> life {h.Life}/{h.LifeMax}{(hit.Target.dead ? " DEAD" : "")}");
        }

        internal static int ArmorPenetration(PlayerStats st) => (int)st.Num("armorPenetration");

        private static bool OnHitEffectsFrom(int type)
        {
            switch (type)
            {
                case 221: case 729: case 908: case 977: return false;
                default: return true;
            }
        }

        private static void BeforeStrike(Hit hit)
        {
            Proj p = hit.Proj;
            Vector2 owner = p.OwnerBody.Center, target = p.Host.CreatureCenter(hit.Target);
            int fromProj = target.x < p.Center.x ? -1 : 1, fromOwner = target.x < owner.x ? -1 : 1;
            switch (p.Type)
            {
                case 41:
                    if (p.TimeLeft > 1) p.TimeLeft = 1;
                    break;
                case 978:
                    hit.Direction = p.Owner.Direction;
                    break;
                case 908:
                    hit.Direction = fromProj;
                    break;
                case 22: case 759:
                    hit.Direction = fromOwner;
                    break;
            }
            switch (p.Def.AiStyle)
            {
                case 16:
                    if (p.TimeLeft > 3) p.TimeLeft = 3;
                    hit.Direction = fromProj;
                    break;
                case 188: case 189: case 190: case 191:
                    hit.Direction = fromOwner;
                    break;
            }
            float decay = DamageDecay(p.Type);
            if (decay < 1f) p.Damage = (int)(p.Damage * decay);
        }

        private static float DamageDecay(int type)
        {
            switch (type)
            {
                case 265: return 0.75f;
                case 866: return 0.8f;
                case 1104: case 1028: return 0.4f;
                case 841: return 0.5f;
                case 1029: case 914: return 0.6f;
                case 1031: case Items.RwItems.KelpWhip: return 0.7f;
                case 952: return 0.9f;
                case 913: return 0.66f;
                case 847: return 0.8f;
                case 848: return 0.95f;
                case 242: return 0.85f;
                case 5: return 0.9f;
                case 4: return 0.95f;
                default: return 1f;
            }
        }

        private static int R(int min, int max) => UnityEngine.Random.Range(min, max);

        internal static void StatusToNpc(Player p, int type, CreatureHealth h)
        {
            PlayerStats st = PlayerStats.Of(p);
            if (st.Flag("magmaStone"))
            {
                if (R(0, 4) == 0) h.AddBuff(323, 360, p);
                else if (R(0, 2) == 0) h.AddBuff(323, 240, p);
                else h.AddBuff(323, 120, p);
            }
            switch (type)
            {
                case 121: if (R(0, 2) == 0) h.AddBuff(24, 180, p); break;
                case 122: if (R(0, 10) == 0) h.AddBuff(24, 180, p); break;
                case 190: if (R(0, 4) == 0) h.AddBuff(20, 420, p); break;
                case 217: if (R(0, 5) == 0) h.AddBuff(24, 180, p); break;
                case 1123: h.AddBuff(31, 120, p); break;
            }
        }

        internal static void StatusNpc(Proj pr, CreatureHealth h)
        {
            Player p = pr.Host.Player;
            PlayerStats st = PlayerStats.Of(p);
            int type = pr.Type;
            if (type == 1104) h.AddBuff(137, 180, p);
            if (type == 383 && R(0, 3) == 0) h.AddBuff(31, 60 * (int)(R(10, 21) * 0.1), p);
            if (type == 23) h.AddBuff(30, 60 * R(8, 13), p);
            WhipDebuffs(type, h, p);
            if (type == 978) h.AddBuff(24, 180, p);
            if (type == 954 && R(0, 2) == 0) h.AddBuff(24, R(0, 3) == 0 ? R(60, 240) : R(60, 120), p);
            if (type == 545 && R(0, 3) == 0) h.AddBuff(24, R(60, 240), p);
            if (type == 46) h.AddBuff(153, R(240, 300), p);
            if (type == 379 || (type >= 390 && type <= 392)) h.AddBuff(70, 60 * R(2, 5), p);
            if (type == 374) h.AddBuff(20, 60 * R(4, 7), p);
            if (type == 376) h.AddBuff(24, 60 * R(3, 7), p);
            if (pr.Melee && st.Flag("magmaStone"))
            {
                if (R(0, 7) == 0) h.AddBuff(323, 360, p);
                else if (R(0, 3) == 0) h.AddBuff(323, 120, p);
                else h.AddBuff(323, 60, p);
            }
            if (type == 287) h.AddBuff(72, 120, p);
            if (type == 2 && R(0, 3) == 0) h.AddBuff(24, 180, p);
            switch (type)
            {
                case 15: if (R(0, 2) == 0) h.AddBuff(24, 300, p); break;
                case 19: if (R(0, 2) == 0) h.AddBuff(24, 360, p); break;
                case 33: if (R(0, 2) == 0) h.AddBuff(20, 420, p); break;
                case 976: if (R(0, 4) == 0) h.AddBuff(20, 420, p); break;
                case 34: if (R(0, 2) == 0) h.AddBuff(24, R(240, 480), p); break;
                case 948: if (R(0, 6) == 0) h.AddBuff(24, 60 * R(2, 4), p); break;
                case 35: if (R(0, 2) == 0) h.AddBuff(24, 300, p); break;
                case 267: h.AddBuff(20, R(0, 3) == 0 ? 3600 : 1800, p); break;
                case 482: h.AddBuff(39, 420, p); break;
            }
            switch (type)
            {
                case 265: h.AddBuff(20, 1800, p); break;
                case 1103: h.AddBuff(137, 180, p); break;
            }
        }

        private static void WhipDebuffs(int type, CreatureHealth h, Player p)
        {
            switch (type)
            {
                case 913: h.AddBuff(323, 240, p); break;
                case 914: if (R(0, 5) == 0) h.AddBuff(20, 180, p); break;
                case Items.RwItems.KelpWhip: h.AddBuff(CreatureBuffs.Slow, 120, p); break;
            }
        }
    }
}
