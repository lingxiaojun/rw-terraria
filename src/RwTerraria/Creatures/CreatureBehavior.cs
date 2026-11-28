using System;
using System.Collections.Generic;

namespace RwTerraria.Creatures
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class CreatureBehaviorAttribute : Attribute
    {
        internal readonly string Monster;
        internal CreatureBehaviorAttribute(string monster) => Monster = monster;
    }

    // 生物行为：叠在雨世界生物之上的钩子。
    internal class CreatureBehavior
    {
        internal Creature Body { get; private set; }

        internal Dictionary<string, object> Data => Combat.MonsterDefs.Of(Body)?.Raw ?? new Dictionary<string, object>();

        internal void Bind(Creature c) => Body = c;

        /// <summary>为真时跳过雨世界行动与咬合（接入蜥蜴），身体只受重力与行为给的速度。</summary>
        internal virtual bool SuspendAI => false;

        internal virtual void PreUpdate() { }

        internal virtual void PostUpdate() { }

        internal virtual void AfterAI() { }

        internal virtual CreatureAttack OnGrab(Creature attacker, Player p) => CreatureAttack.Of(attacker, "grab", p);

        /// <summary>小蜈蚣和比目标轻的蜈蚣只眩晕，海蜈蚣按 default，其余即死的按 high 档；写了 shock 键的用它。</summary>
        internal virtual CreatureAttack OnShock(Creature attacker, Player p)
        {
            if (!(attacker is Centipede c)) return CreatureAttack.Of(attacker, "shock", p);
            if (Combat.CreatureHealth.For(c).Damage?.ContainsKey("shock") == true) return CreatureAttack.Of(attacker, "shock", p);
            if (c.AquaCenti) return CreatureAttack.Of(attacker, "default", p);
            if (c.Small || p.TotalMass >= c.TotalMass) return null;
            CreatureAttack a = CreatureAttack.Of(attacker, "shock", p);
            a.Damage = Combat.MonsterDefs.TierDamage("high");
            return a;
        }

        internal virtual CreatureAttack OnContact(Creature attacker, Player p, Creature.DamageType type, float rwDamage, int dir) => new CreatureAttack
        {
            Key = "hit",
            Source = $"{type.value} {Monsters.Of(attacker)} (rw {rwDamage:0.##})",
            Damage = Combat.DamageTable.ForCreature(attacker, "hit"),
            Dir = dir,
            Contact = attacker,
        };

        internal virtual CreatureAttack OnAttack(Creature attacker, Player p, string key, bool contact)
        {
            CreatureAttack a = CreatureAttack.Of(attacker, key, p);
            if (!contact) a.Contact = null;
            return a;
        }

        internal virtual CreatureAttack OnThrown(Creature thrower, Player p, Weapon w, Creature.DamageType type, float rwDamage, int dir)
        {
            AbstractPhysicalObject.AbstractObjectType t = w.abstractPhysicalObject.type;
            return new CreatureAttack
            {
                Key = "throw",
                Source = $"{type.value} {t.value} (rw {rwDamage:0.##})",
                Damage = Combat.DamageTable.ForThrown(thrower, t),
                Dir = dir,
            };
        }
    }
}
