using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;

namespace RwTerraria.Creatures
{
    // 行为登记与接入：所属的怪有 [CreatureBehavior] 类时每只生物首次被查询时建一个实例；Attach 可换成别的实例（如 Boss 的）。
    internal static class CreatureBehaviors
    {
        internal static readonly CreatureBehavior Default = new CreatureBehavior();

        private static readonly ConditionalWeakTable<Creature, CreatureBehavior> Attached = new ConditionalWeakTable<Creature, CreatureBehavior>();
        private static Dictionary<string, Type> _types;

        internal static void Enable()
        {
            On.Creature.Update += (orig, self, eu) =>
            {
                // 联机时只在控制该生物的游戏里跑行为，别处跟随同步来的状态
                CreatureBehavior b = Online.OnlineModule.IsMine(self.abstractPhysicalObject) ? Get(self) : null;
                b?.PreUpdate();
                orig(self, eu);
                b?.PostUpdate();
            };
            On.Creature.Die += (orig, self) =>
            {
                bool was = self.dead;
                orig(self);
                if (!was && self.dead) Get(self)?.OnDeath();
            };
            CreatureHealth.OnStruck += (c, dmg, crit) => Get(c)?.OnHurt(dmg, crit);
            LizardBody.Enable();
            SpiderBody.Enable();
            CentipedeBody.Enable();
        }

        internal static CreatureBehavior Get(Creature c)
        {
            if (c == null) return null;
            if (Attached.TryGetValue(c, out CreatureBehavior b)) return b;
            if (!Types().TryGetValue(Monsters.Of(c), out Type t)) return null;
            b = (CreatureBehavior)Activator.CreateInstance(t, true);
            Attach(c, b);
            return b;
        }

        internal static CreatureBehavior For(Creature c) => Get(c) ?? Default;

        internal static void Attach(Creature c, CreatureBehavior b)
        {
            Attached.Remove(c);
            Attached.Add(c, b);
            b.Bind(c);
        }

        internal static void Detach(Creature c)
        {
            if (c == null || !Attached.TryGetValue(c, out CreatureBehavior b)) return;
            Attached.Remove(c);
            b.Bind(null);
        }

        private static Dictionary<string, Type> Types()
        {
            if (_types != null) return _types;
            _types = new Dictionary<string, Type>();
            foreach (Type t in Core.ModTypes.All)
                if (t.GetCustomAttribute<CreatureBehaviorAttribute>() is CreatureBehaviorAttribute a)
                {
                    if (!ContentDb.Layers.MonsterIds().Contains(a.Monster) && !ExtEnumBase.TryParse(typeof(CreatureTemplate.Type), a.Monster, false, out _))
                        Log.Warn($"creature behavior {t.Name}: unknown monster '{a.Monster}'");
                    _types[a.Monster] = t;
                }
            return _types;
        }
    }
}
