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

    // 生物行为：叠在雨世界生物之上的钩子；没有行为类的生物用共享的默认实例（只有通用攻击映射）。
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

        internal virtual void OnHurt(int damage, bool crit) { }

        internal virtual void OnDeath() { }

        internal virtual CreatureAttack OnGrab(Creature attacker, Player p) => CreatureAttack.Of(attacker, "grab", p);

        internal virtual CreatureAttack OnShock(Creature attacker, Player p) => CreatureAttack.Of(attacker, "shock", p);

        internal virtual CreatureAttack OnContact(Creature attacker, Player p, Creature.DamageType type, float rwDamage, int dir) => new CreatureAttack
        {
            Key = "hit",
            Source = $"{type.value} {Monsters.Of(attacker)} (rw {rwDamage:0.##})",
            Damage = Combat.DamageTable.ForCreature(attacker, "hit"),
            Dir = dir,
            Contact = attacker,
        };

        /// <summary>不经抓取与 Violence 来源的雨世界攻击（獠牙、飞镖、蜘蛛群等），key 为伤害键；contact 为假时不触发荆棘。</summary>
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

        /// <summary>rwDamage 为雨世界 0~1 的伤害比例。</summary>
        internal virtual CreatureAttack OnExplosion(Creature thrower, Player p, PhysicalObject source, Creature.DamageType type, float rwDamage, int dir) => new CreatureAttack
        {
            Key = "explosion",
            Source = $"{type.value} {(source is Creature c ? Monsters.Of(c) : source?.abstractPhysicalObject.type.value ?? "Explosion")} (rw {rwDamage:0.##})",
            Damage = Combat.DamageTable.Explode(source, thrower, rwDamage),
            Dir = dir,
        };
    }
}
