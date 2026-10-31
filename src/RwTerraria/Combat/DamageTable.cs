using System.Collections.Generic;
using RwTerraria.Core;
using ObjType = AbstractPhysicalObject.AbstractObjectType;

namespace RwTerraria.Combat
{
    /// <summary>玩家受到的非生物来源伤害的默认值。</summary>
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
        internal static int Explosion => ContentDb.Int(Balance, "explosion", 40);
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

        internal static int Explode(PhysicalObject source, Creature attacker, float rwDamage)
        {
            float @base;
            if (attacker is Player p) @base = Items.RwItems.BlastDamage(source) * PlayerSys.PlayerStats.Of(p).RangedDamage;
            else if (attacker != null) @base = ForCreature(attacker, "explosion") * Items.RwItems.BlastRatio(source);
            else @base = Explosion;
            return UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(@base * UnityEngine.Mathf.Clamp01(rwDamage)));
        }

        internal static float Rate(Creature c, string attack)
        {
            CreatureHealth h = CreatureHealth.For(c);
            Dictionary<string, int> d = h.Damage;
            int v;
            if (d == null || !(d.TryGetValue(attack, out v) || d.TryGetValue("default", out v))) return -1f;
            RainWorldGame game = c.abstractCreature.world?.game;
            MonsterDef m = MonsterDefs.Of(c);
            float grow = MonsterDefs.DamageGrowth(c);
            float diff = MonsterDefs.DifficultyScale(m, "damage", h.Boss, game);
            return v * grow * diff;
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
            if (Reported.Add(source)) Log.Warn($"DamageTable: no entry for '{source}', using default {Default} (scaled)");
            return Scaled(Default);
        }

        internal static int Scaled(int baseDamage)
        {
            RainWorldGame game = Progression.Stages.CurrentGame;
            int grow = Progression.Stages.GrowthStep(Progression.Stages.Tier(game)) - Progression.Stages.GrowthStep(1);
            float s = (1f + Progression.Stages.GrowthDefault("damage") * grow) * Progression.WorldOptions.Scale("damage", 1f, game);
            return UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(baseDamage * s));
        }
    }
}
