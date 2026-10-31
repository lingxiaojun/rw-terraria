using RwTerraria.Core;

namespace RwTerraria.Combat
{
    /// <summary>怪与生物的显示名查找。</summary>
    internal static class CreatureNames
    {
        internal static string Of(Creature c) => c == null ? null : Get(Creatures.Monsters.Of(c));

        internal static bool Known(string id) =>
            !string.IsNullOrEmpty(id) && (Lang.Has("monster." + id) || ContentDb.Layers.MonsterIds().Contains(id) || ExtEnumBase.TryParse(typeof(CreatureTemplate.Type), id, false, out _));

        internal static string Get(string type)
        {
            if (string.IsNullOrEmpty(type)) return type;
            if (Lang.Has("monster." + type)) return Lang.Get("monster." + type);
            if (Lang.Has("death.name." + type)) return Lang.Get("death.name." + type);
            return Lang.RainWorld("creaturetype-" + type) ?? type;
        }
    }
}
