using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Combat;
using RwTerraria.Core;

namespace RwTerraria.Creatures
{
    /// <summary>刷怪规则（monster.json 的 spawn 项）。</summary>
    internal sealed class SpawnRule
    {
        internal string Replaces;
        internal string[] Regions;
        internal float Chance;

        internal static SpawnRule Parse(Dictionary<string, object> d) => new SpawnRule
        {
            Replaces = ContentDb.Str(d, "replaces", ""),
            Regions = ContentDb.Strs(d, "regions"),
            Chance = ContentDb.Float(d, "chance", 0f),
        };

        internal bool Matches(string type, string region) =>
            Replaces == type && (Regions.Length == 0 || System.Array.IndexOf(Regions, region ?? "") >= 0);
    }

    // 一只生物属于哪只怪：指定过的用指定的，否则按 EntityID 确定性抽签选 spawn 规则命中的怪；结果记进生物状态的存档串，随存档与联机同步到别处。
    internal static class Monsters
    {
        private static readonly ConditionalWeakTable<AbstractCreature, string> Ids = new ConditionalWeakTable<AbstractCreature, string>();
        private static readonly Dictionary<int, Dictionary<string, List<KeyValuePair<string, SpawnRule>>>> Rules = new Dictionary<int, Dictionary<string, List<KeyValuePair<string, SpawnRule>>>>();

        private const string StateKey = "RWTMONSTER";

        internal static string Of(AbstractCreature ac)
        {
            if (ac == null) return null;
            if (Ids.TryGetValue(ac, out string id)) return id;
            if (ac.state?.unrecognizedSaveStrings == null || !ac.state.unrecognizedSaveStrings.TryGetValue(StateKey, out id))
                id = Roll(ac.creatureTemplate.type.value, ac.world?.region?.name, ac.ID, Progression.Stages.Tier(ac.world?.game));
            Assign(ac, id);
            return id;
        }

        internal static string Of(Creature c) => c == null ? null : Of(c.abstractCreature);

        /// <summary>在实体化之前调用，身体外观才生效。</summary>
        internal static void Assign(AbstractCreature ac, string id)
        {
            Ids.Remove(ac);
            Ids.Add(ac, id);
            if (ac.state?.unrecognizedSaveStrings != null) ac.state.unrecognizedSaveStrings[StateKey] = id;
        }

        internal static bool Is(AbstractCreature ac, string name) => ac.creatureTemplate.type.value == name || Of(ac) == name;

        internal static AbstractCreature Create(string id, World world, WorldCoordinate pos, EntityID entity)
        {
            MonsterBody body = MonsterDefs.Get(id, world?.region?.name, Progression.Stages.Tier(world?.game))?.Body;
            if (body != null && (!body.Available || body.Terra != null && Progression.Aftermath.Closed(world?.game))) return null;
            AbstractCreature ac = body?.NewAbstract(world, pos, entity);
            if (ac == null) { Log.Error($"monster {id}: no usable body"); return null; }
            Assign(ac, id);
            return ac;
        }

        internal static string Roll(string type, string region, EntityID entity, int tier)
        {
            if (TypeRules(tier).TryGetValue(type, out List<KeyValuePair<string, SpawnRule>> list))
            {
                float u = Draw(entity), sum = 0f;
                foreach (KeyValuePair<string, SpawnRule> kv in list)
                {
                    if (!kv.Value.Matches(type, region)) continue;
                    sum += kv.Value.Chance;
                    if (u < sum) return kv.Key;
                }
            }
            return type;
        }

        private static Dictionary<string, List<KeyValuePair<string, SpawnRule>>> TypeRules(int tier)
        {
            if (Rules.TryGetValue(tier, out var r)) return r;
            Rules[tier] = r = new Dictionary<string, List<KeyValuePair<string, SpawnRule>>>();
            foreach (string id in ContentDb.Layers.MonsterIds())
            {
                MonsterDef d = MonsterDefs.Get(id, null, tier);
                if (d == null) continue;
                foreach (SpawnRule s in d.Spawn)
                {
                    if (!r.TryGetValue(s.Replaces, out var l)) r[s.Replaces] = l = new List<KeyValuePair<string, SpawnRule>>();
                    l.Add(new KeyValuePair<string, SpawnRule>(id, s));
                }
            }
            return r;
        }

        internal static float Draw(EntityID e)
        {
            unchecked
            {
                uint h = (uint)e.spawner * 0x9E3779B1u ^ (uint)e.number * 0x85EBCA77u;
                h ^= h >> 16; h *= 0x7FEB352Du;
                h ^= h >> 15; h *= 0x846CA68Bu;
                h ^= h >> 16;
                return (h >> 8) / 16777216f;
            }
        }
    }
}
