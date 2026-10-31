
namespace RwTerraria.Progression
{
    internal static class ProgressionModule
    {
        internal static void Enable()
        {
            Stages.Enable();
            Gates.Enable();
            WorldOptions.Enable();
            Lineages.Enable();
            Echoes.Enable();
            VoidSeaSys.Enable();
            Aftermath.Enable();
            DepthsFilter.Enable();
            StoryActions.Enable();
            OverseerGuide.Enable();
        }
    }
}
