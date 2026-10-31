using RwTerraria.Core;

namespace RwTerraria.Progression
{
    internal static class IteratorModule
    {
        internal static string Talking, Branch;

        internal static void Shown(string text)
        {
            Log.Info($"iterator {Talking}/{Branch}: \"{text}\"");
            AutoTest.Runner.Trace($"iterator {Talking}/{Branch}: \"{text}\"");
        }

        internal static void Began(string who, string branch)
        {
            Talking = who;
            Branch = branch;
            Log.Info($"iterator {who}: dialogue '{branch}'");
        }

        internal static void Ended(string who)
        {
            if (Talking != who) return;
            Log.Info($"iterator {who}: dialogue '{Branch}' ended");
            Talking = Branch = null;
        }

        internal static void Enable()
        {
            FpTalk.Enable();
            FpScenes.Enable();
            FpOverseers.Enable();
            MoonTalk.Enable();
            MoonNeurons.Enable();
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                Talking = Branch = null;
                orig(self);
            };
        }
    }
}
