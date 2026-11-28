using RwTerraria.Core;

namespace RwTerraria.Creatures
{
    internal static class MonsterSprites
    {
        internal static string Element(string monster, string name)
        {
            if (string.IsNullOrEmpty(monster)) return null;
            string path = ContentLayers.MonsterDir(monster) + "/sprites/" + name + ".png";
            return Textures.Exists(path) ? Textures.Element(path) : null;
        }
    }
}
