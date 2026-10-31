using RwTerraria.Progression;

namespace RwTerraria.AutoTest
{
    internal static class WorldOptionSteps
    {
        internal static void Register()
        {
            // worldOptions [difficulty hardmode]：记录存档里的开局设置
            Steps.Register("worldOptions", a =>
            {
                RainWorldGame game = Runner.Game;
                string saved = SaveFlags.Value(game, "options");
                WorldChoice c = WorldOptions.Of(game);
                Runner.Write($"worldOptions: saved '{saved}' -> {c}");
                if (saved == null) Runner.Fail("worldOptions: no options in save");
                Check(a, "difficulty", c.Difficulty.ToString());
                Check(a, "hardmode", c.HardmodeRoute.ToString());
                return () => true;
            });

        }

        private static void Check(StepArgs a, string key, string actual)
        {
            if (a.Has(key) && !string.Equals(a.Str(key, ""), actual, System.StringComparison.OrdinalIgnoreCase))
                Runner.Fail($"worldOptions: {key} is {actual}, expected {a.Str(key, "")}");
        }
    }
}
