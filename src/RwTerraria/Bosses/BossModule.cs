using RwTerraria.AutoTest;

namespace RwTerraria.Bosses
{
    internal static class BossModule
    {
        internal static void Enable()
        {
            BossDirector.Enable();
            AttackTrace.Enable();
            HiVulture.VultureHost.Enable();
            VsVulture.VsVultureBoss.Enable();
            SpiderQueen.SpiderQueenBoss.Enable();
            SiCentiwing.SiCentiwingBoss.Enable();
            LcKing.LcKingBoss.Enable();
            Progression.StoryActions.Register("trigger", (a, c) => BossDirector.Fire(Core.ContentDb.Str(a, "trigger")));
        }
    }
}
