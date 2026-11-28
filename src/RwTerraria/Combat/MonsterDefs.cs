using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Combat
{
    internal sealed class MonsterDef
    {
        internal string Id;
        /// <summary>null = 没有身体来源（由 Boss 自己生成本体）。</summary>
        internal MonsterBody Body;
        internal readonly List<AppearRule> Appear = new List<AppearRule>();
        internal CreatureHealth.Stats Stats;
        internal readonly Dictionary<string, int> Damage = new Dictionary<string, int>();
        /// <summary>雨世界身体的原版抗伤与杀伤（蜥蜴 biteDamage × biteDamageChance，其余按 lethality 档）。</summary>
        internal float Toughness, Lethality;
        internal DropEntry Drops;
        internal bool Critter;
        /// <summary>召唤物和追踪弹不主动追。</summary>
        internal bool Passive;
        internal bool Invulnerable;
        internal int BloodDust = 5;
        internal int[] BuffImmune;
        internal bool BuffImmuneAll;
        internal Dictionary<string, object> Raw;
    }

    internal static class MonsterDefs
    {
        internal static readonly CreatureHealth.Stats DefaultStats = new CreatureHealth.Stats(50);

        private static readonly Dictionary<(string, string), MonsterDef> Cache = new Dictionary<(string, string), MonsterDef>();
        private static bool _checked;

        internal static MonsterDef Get(string id, string region = null)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!_checked) Check();
            if (!Cache.TryGetValue((id, region), out MonsterDef d))
            {
                Dictionary<string, object> raw = ContentDb.Layers.Monster(id, region);
                Cache[(id, region)] = d = raw == null ? null : Parse(id, raw);
            }
            return d;
        }

        internal static MonsterDef Of(AbstractCreature ac) =>
            ac == null ? null : Get(Monsters.Of(ac), ac.world?.region?.name);

        internal static MonsterDef Of(Creature c) => c == null ? null : Of(c.abstractCreature);

        private static void Check()
        {
            _checked = true;
            List<string> ids = ContentDb.Layers.MonsterIds();
            foreach (string id in ids)
            {
                Dictionary<string, object> raw = ContentDb.Layers.Monster(id, null);
                if (raw == null) continue;
                MonsterBody.Parse(ContentDb.Obj(raw, "body"))?.Check(id);
            }
            Log.Info($"content: {ids.Count} monster defs from {ContentDb.Dir}");
        }

        internal static MonsterDef Parse(string id, Dictionary<string, object> d)
        {
            var def = new MonsterDef
            {
                Id = id,
                Raw = d,
                Body = MonsterBody.Parse(ContentDb.Obj(d, "body")),
                Stats = new CreatureHealth.Stats(Math.Max(1, ContentDb.Int(d, "life", DefaultStats.Life)), ContentDb.Int(d, "defense", DefaultStats.Defense), ContentDb.Float(d, "knockbackResist", DefaultStats.KnockBackResist)),
                Drops = DropTable.Parse(ContentDb.Obj(d, "drops")),
                Critter = ContentDb.Bool(d, "critter"),
                Passive = ContentDb.Bool(d, "passive"),
                Invulnerable = ContentDb.Bool(d, "invulnerable"),
                BloodDust = ContentDb.Int(d, "blood", 5),
            };
            foreach (object o in ContentDb.List(d, "appear"))
                if (o is Dictionary<string, object> r) def.Appear.Add(AppearRule.Parse(r));
            ParseBuffImmune(d, out def.BuffImmune, out def.BuffImmuneAll);
            Dictionary<string, object> dmg = ContentDb.Obj(d, "damage");
            if (dmg != null)
                foreach (string k in dmg.Keys) def.Damage[k] = ContentDb.Int(dmg, k, 0);
            if (def.Body?.Template != null) FromVanilla(def, d);
            return def;
        }

        private static void FromVanilla(MonsterDef def, Dictionary<string, object> d)
        {
            CreatureTemplate t = StaticWorld.GetCreatureTemplate(def.Body.Template);
            if (t == null) return;
            LizardBreedParams lz = t.breedParameters as LizardBreedParams;
            def.Toughness = t.baseDamageResistance;
            def.Lethality = lz != null ? lz.biteDamage * lz.biteDamageChance : Lethality(ContentDb.Str(d, "lethality", "mid"));
            if (ContentDb.Has(d, "life")) return;
            def.Stats.Life = FormulaLife(t.baseDamageResistance);
            if (!ContentDb.Has(d, "defense")) def.Stats.Defense = FormulaDefense(def.Toughness);
            int dmg;
            if (ContentDb.Has(d, "damage")) dmg = def.Damage.TryGetValue("default", out int v) ? v : 0;
            else
            {
                dmg = Damage(def.Lethality);
                def.Damage["default"] = dmg;
                Dictionary<string, object> ratio = ContentDb.Obj(d, "damageRatio");
                if (ratio != null)
                    foreach (string k in ratio.Keys) def.Damage[k] = Mathf.RoundToInt(dmg * ContentDb.Float(ratio, k, 1f));
            }
            if (def.Drops == null) def.Drops = new DropEntry(0);
            if (!ContentDb.Has(ContentDb.Obj(d, "drops"), "value"))
                def.Drops.Value = Mathf.RoundToInt(250f * Mathf.Pow(def.Stats.Life / LifeBase, 0.7f) * (dmg > 0 ? Mathf.Pow(dmg / 40f, 0.3f) : 1f));
        }

        private const float LifeBase = 150f;

        internal static int FormulaLife(float tough)
        {
            return Math.Max(1, Mathf.RoundToInt(LifeBase * Mathf.Pow(tough, 0.8f)));
        }

        internal static float TypeMult(Creature c, Creature.DamageType type)
        {
            float r = c.Template.damageRestistances[type.Index, 0];
            MonsterDef def = Of(c);
            if (r <= 0f || r == 1f || def == null || def.Toughness <= 0f) return 1f;
            return Mathf.Pow(r, -0.8f);
        }

        internal static int FormulaDefense(float tough) => Math.Min(20, Mathf.RoundToInt(10f * Mathf.Sqrt(tough)));

        private static int Damage(float lethality) => Mathf.RoundToInt(40f * Mathf.Sqrt(lethality / 0.5f));

        internal static int TierDamage(string tier) => Damage(Lethality(tier));

        private static float Lethality(string tier) => tier == "none" ? 0f : tier == "low" ? 0.33f : tier == "high" ? 4f : 1f;

        internal static void ParseBuffImmune(Dictionary<string, object> d, out int[] list, out bool all)
        {
            all = ContentDb.Str(d, "buffImmune") == "all";
            list = all ? new int[0] : ContentDb.Ints(d, "buffImmune");
        }
    }
}
