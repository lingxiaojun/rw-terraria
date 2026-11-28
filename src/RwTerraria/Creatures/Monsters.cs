using RwTerraria.Combat;
using RwTerraria.Core;

namespace RwTerraria.Creatures
{
    // 一只生物属于哪只怪：结果记进生物状态的存档串，随存档与联机同步。
    internal static class Monsters
    {
        private static readonly GameTable<AbstractCreature, string> Ids = new GameTable<AbstractCreature, string>();

        private const string StateKey = "RWTMONSTER";

        internal static string Of(AbstractCreature ac)
        {
            if (ac == null) return null;
            if (Ids.TryGetValue(ac, out string id)) return id;
            if (ac.state?.unrecognizedSaveStrings == null || !ac.state.unrecognizedSaveStrings.TryGetValue(StateKey, out id))
                id = ac.creatureTemplate.type.value;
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
            MonsterBody body = MonsterDefs.Get(id, world?.region?.name)?.Body;
            if (body != null && !body.Available) return null;
            AbstractCreature ac = body?.NewAbstract(world, pos, entity);
            if (ac == null) { Log.Error($"monster {id}: no usable body"); return null; }
            Assign(ac, id);
            return ac;
        }
    }
}
