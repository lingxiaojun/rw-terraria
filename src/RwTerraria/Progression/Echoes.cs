namespace RwTerraria.Progression
{
    // 泰拉人不与回响交互：回响不生成，金色预兆不出现（也就不会记下"已感应"）。
    internal static class Echoes
    {
        internal static void Enable()
        {
            On.GhostWorldPresence.SpawnGhost += (orig, id, karma, cap, met, red) => false;
            On.GhostHunch.Update += (orig, self, eu) => self.Destroy();
        }
    }
}
