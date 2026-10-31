namespace RwTerraria.Progression
{
    // 不生成黄色向导监视者（连同只挂在它身上的新手教程）；自然生成的黄色监视者照常。
    internal static class OverseerGuide
    {
        internal static void Enable()
        {
            On.WorldLoader.OverseerSpawnConditions += (orig, self, character) => false;
        }
    }
}
