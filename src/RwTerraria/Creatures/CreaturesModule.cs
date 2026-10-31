namespace RwTerraria.Creatures
{
    internal static class CreaturesModule
    {
        internal static void Enable()
        {
            MonsterSprites.Enable();
            CreatureBehaviors.Enable();
            TerraTemplate.Enable();
            Phenomena.Enable();
            PlacedBreak.Enable();
        }
    }
}
