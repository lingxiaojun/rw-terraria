
namespace RwTerraria.Progression
{
    internal static class ProgressionModule
    {
        internal static void Enable()
        {
            Stages.Enable();
            Gates.Enable();
            WorldOptions.Enable();
            VoidSeaSys.Enable();
            DepthsFilter.Enable();
            StoryActions.Enable();
            OverseerGuide.Enable();
        }
    }
}
