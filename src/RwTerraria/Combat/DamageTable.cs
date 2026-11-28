using System.Collections.Generic;
using RwTerraria.Core;
using ObjType = AbstractPhysicalObject.AbstractObjectType;

namespace RwTerraria.Combat
{
    /// <summary>伤害数值：非生物来源、生物攻击与爆炸的默认值和倍率。</summary>
    internal static class DamageTable
    {
        private static Dictionary<ObjType, int> _weapons;
        internal static Dictionary<ObjType, int> Weapons
        {
            get
            {
                if (_weapons != null) return _weapons;
                _weapons = new Dictionary<ObjType, int> { { ObjType.Spear, 25 }, { ObjType.Rock, 5 } };
                Dictionary<string, object> t = ContentDb.Obj(Balance, "thrown");
                foreach (ObjType k in new List<ObjType>(_weapons.Keys))
                    _weapons[k] = ContentDb.Int(t, k.ToString(), _weapons[k]);
                return _weapons;
            }
        }

        private static Dictionary<string, object> Balance => ContentDb.Obj(ContentDb.Game, "balance");

        internal static int Default => ContentDb.Int(Balance, "unknownDamage", 20);
        internal static int Fall => ContentDb.Int(Balance, "fall", 40);
        internal static int ZapCoil => ContentDb.Int(Balance, "zapCoil", 220);
        internal static float RainPerSecond => ContentDb.Float(Balance, "rainPerSecond", 35f);
        internal static int Drown => ContentDb.Int(Balance, "drown", 2);

        private static readonly HashSet<string> Reported = new HashSet<string>();

        internal static int ForCreature(Creature c, string attack)
        {
            float v = Rate(c, attack);
            return v < 0f ? Unknown(c.Template.type.value) : UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(v));
        }

        /// <summary>无来源的雨世界伤害（爆炸、通电）折成泰拉伤害。</summary>
        internal static int FromRw(float rwDamage) => UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(100f * rwDamage));

        internal static float Rate(Creature c, string attack)
        {
            CreatureHealth h = CreatureHealth.For(c);
            Dictionary<string, int> d = h.Damage;
            int v;
            if (d == null || !(d.TryGetValue(attack, out v) || d.TryGetValue("default", out v))) return -1f;
            return v * Progression.WorldOptions.Scale("damage", 1f, c.abstractCreature.world?.game);
        }

        internal static int ForThrown(Creature thrower, ObjType type)
        {
            CreatureHealth h = CreatureHealth.For(thrower);
            return h.Damage != null && h.Damage.Count > 0 ? ForCreature(thrower, "throw") : ForWeapon(type);
        }

        internal static int ForWeapon(ObjType type) =>
            Weapons.TryGetValue(type, out int v) ? v : Unknown(type.value);

        internal static int Unknown(string source)
        {
            if (Reported.Add(source)) Log.Warn($"DamageTable: no entry for '{source}', using default {Default} (scaled by difficulty)");
            return UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(Default * Progression.WorldOptions.Scale("damage", 1f)));
        }
    }
}
