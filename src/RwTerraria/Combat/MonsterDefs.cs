using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Creatures;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Combat
{
    /// <summary>一只怪的数据。</summary>
    internal sealed class MonsterDef
    {
        internal string Id;
        /// <summary>null = 没有身体来源（由 Boss 自己生成本体）。</summary>
        internal MonsterBody Body;
        internal readonly List<SpawnRule> Spawn = new List<SpawnRule>();
        internal readonly List<AppearRule> Appear = new List<AppearRule>();
        internal CreatureHealth.Stats Stats;
        internal readonly Dictionary<string, int> Damage = new Dictionary<string, int>();
        internal int LifeHi;
        internal readonly Dictionary<string, int> DamageHi = new Dictionary<string, int>();
        internal DropEntry Drops;
        internal bool Critter;
        internal int Stage;
        internal int GrowthFrom;
        internal float GrowthLife, GrowthDamage, GrowthDefense;
        /// <summary>雨世界 SoundID 名；null 用默认。</summary>
        internal string HitSound, DeathSound;
        internal int BloodDust = 5;
        internal int BloodAlpha = -1;
        internal Color32? BloodColor;
        internal int[] BuffImmune;
        internal bool BuffImmuneAll;
        internal Dictionary<string, object> Difficulty;
        internal Dictionary<string, object> Raw;
    }

    internal static class MonsterDefs
    {
        internal static readonly CreatureHealth.Stats DefaultStats = new CreatureHealth.Stats(50);

        private static readonly Dictionary<string, MonsterDef> Cache = new Dictionary<string, MonsterDef>();
        private static bool _checked;

        /// <summary>base 定义叠加阶段与区域覆盖；tier 为 0 时取当前阶段。没有数据为 null。</summary>
        internal static MonsterDef Get(string id, string region = null, int tier = 0)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!_checked) Check();
            if (tier <= 0) tier = Progression.Stages.Tier();
            string key = id + "@" + tier + ":" + region;
            if (!Cache.TryGetValue(key, out MonsterDef d))
            {
                Dictionary<string, object> raw = ContentDb.Layers.Monster(id, tier, region);
                Cache[key] = d = raw == null ? null : Parse(id, raw);
            }
            return d;
        }

        internal static MonsterDef Of(AbstractCreature ac) =>
            ac == null ? null : Get(Monsters.Of(ac), ac.world?.region?.name, Progression.Stages.Tier(ac.world?.game));

        internal static MonsterDef Of(Creature c) => c == null ? null : Of(c.abstractCreature);

        private static void Check()
        {
            _checked = true;
            List<string> ids = ContentDb.Layers.MonsterIds();
            foreach (string id in ids)
            {
                Dictionary<string, object> raw = ContentDb.Layers.Monster(id, ContentDb.Layers.MaxStage, null);
                if (raw == null) continue;
                if (ContentDb.Int(raw, "stage", 0) <= 0) Log.Warn($"monster {id}: no stage, it will not grow");
                MonsterBody body = MonsterBody.Parse(ContentDb.Obj(raw, "body"));
                body?.Check(id);
                foreach (object o in ContentDb.List(raw, "spawn"))
                    if (o is Dictionary<string, object> r && ContentDb.Str(r, "replaces") != body?.From)
                        Log.Warn($"monster {id}: spawn rule replaces '{ContentDb.Str(r, "replaces")}' but body is from '{body?.From}'");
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
                Stats = new CreatureHealth.Stats(Math.Max(1, ContentDb.Has(d, "life") && d["life"] is List<object> ll ? Convert.ToInt32(ll[0]) : ContentDb.Int(d, "life", DefaultStats.Life)), ContentDb.Int(d, "defense", DefaultStats.Defense), ContentDb.Float(d, "knockbackResist", DefaultStats.KnockBackResist)),
                Drops = DropTable.Parse(ContentDb.Obj(d, "drops")),
                Critter = ContentDb.Bool(d, "critter"),
                HitSound = ContentDb.Str(d, "hitSound"),
                DeathSound = ContentDb.Str(d, "deathSound"),
                BloodDust = ContentDb.Int(d, "blood", 5),
                Difficulty = ContentDb.Obj(d, "difficulty"),
                Stage = ContentDb.Int(d, "stage", 0),
            };
            Dictionary<string, object> g = ContentDb.Obj(d, "growth");
            def.GrowthFrom = Math.Max(def.Stage, ContentDb.Int(g, "from", def.Stage));
            def.GrowthLife = ContentDb.Float(g, "life", Progression.Stages.GrowthDefault("life"));
            def.GrowthDamage = ContentDb.Float(g, "damage", Progression.Stages.GrowthDefault("damage"));
            def.GrowthDefense = ContentDb.Float(g, "defense", Progression.Stages.GrowthDefault("defense"));
            foreach (object o in ContentDb.List(d, "spawn"))
                if (o is Dictionary<string, object> r) def.Spawn.Add(SpawnRule.Parse(r));
            foreach (object o in ContentDb.List(d, "appear"))
                if (o is Dictionary<string, object> r) def.Appear.Add(AppearRule.Parse(r));
            ParseBuffImmune(d, out def.BuffImmune, out def.BuffImmuneAll);
            def.BloodAlpha = ContentDb.Int(d, "bloodAlpha", -1);
            int[] bc = ContentDb.Ints(d, "bloodColor");
            if (bc.Length >= 3) def.BloodColor = new Color32((byte)bc[0], (byte)bc[1], (byte)bc[2], (byte)(bc.Length > 3 ? bc[3] : 255));
            Range(d, "life", out int lo, out int hi);
            if (hi > 0) { def.Stats.Life = lo; def.LifeHi = hi; }
            Dictionary<string, object> dmg = ContentDb.Obj(d, "damage");
            if (dmg != null)
                foreach (string k in dmg.Keys)
                {
                    Range(dmg, k, out lo, out hi);
                    def.Damage[k] = lo;
                    if (hi > lo) def.DamageHi[k] = hi;
                }
            return def;
        }

        internal static float DifficultyScale(MonsterDef m, string stat, bool boss, RainWorldGame game)
        {
            Dictionary<string, object> t = m?.Difficulty;
            if (boss && t == null) return Progression.WorldOptions.Scale(stat == "life" ? "bossLife" : "bossDamage", 1f, game);
            float s = Progression.WorldOptions.Scale(stat, 1f, game);
            if (t == null) return s;
            Progression.Difficulty d = Progression.WorldOptions.Of(game).Difficulty;
            if (d >= Progression.Difficulty.Expert) s *= ContentDb.Float(ContentDb.Obj(t, "expert"), stat, 1f);
            if (d >= Progression.Difficulty.Master) s *= ContentDb.Float(ContentDb.Obj(t, "master"), stat, 1f);
            return s;
        }

        internal static int GrowthLevels(MonsterDef m, int tier)
        {
            if (m == null || m.Stage <= 0 || m.Critter || tier <= m.GrowthFrom) return 0;
            bool harmless = true;
            foreach (int v in m.Damage.Values) if (v > 0) { harmless = false; break; }
            return harmless ? 0 : Progression.Stages.GrowthStep(tier) - Progression.Stages.GrowthStep(m.GrowthFrom);
        }

        internal static float DamageGrowth(Creature c)
        {
            MonsterDef m = Of(c);
            return m == null ? 1f : 1f + m.GrowthDamage * GrowthLevels(m, Progression.Stages.Tier(c.abstractCreature.world?.game));
        }

        internal static void ParseBuffImmune(Dictionary<string, object> d, out int[] list, out bool all)
        {
            all = ContentDb.Str(d, "buffImmune") == "all";
            list = all ? new int[0] : ContentDb.Ints(d, "buffImmune");
        }

        private static void Range(Dictionary<string, object> d, string key, out int lo, out int hi)
        {
            lo = hi = 0;
            if (!ContentDb.Has(d, key)) return;
            if (d[key] is List<object>)
            {
                int[] r = ContentDb.Ints(d, key);
                lo = r[0]; hi = r.Length > 1 ? r[1] : r[0];
            }
            else lo = hi = ContentDb.Int(d, key, 0);
        }
    }
}
