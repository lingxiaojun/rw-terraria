namespace RwTerraria.Creatures
{
    internal static class CreaturesModule
    {
        internal static void Enable()
        {
            CreatureBehaviors.Enable();
            TerraTemplate.Enable();
            Phenomena.Enable();
            PlacedBreak.Enable();
            Moves.PlacedSmash.Enable();
            ScavengerThrows.Enable();
        }
    }
}
