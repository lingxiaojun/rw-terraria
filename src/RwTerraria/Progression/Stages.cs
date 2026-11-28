using System;
using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // 进程分两段：五块卵石给业力前为 1、之后为 2，只决定哪些 NPC 能入住。
    internal static class Stages
    {
        private static Dictionary<string, object> Cfg => ContentDb.Game;
        private static readonly Dictionary<string, object> NoRegion = new Dictionary<string, object>();

        private const string PostFp = "postFp";
        private const int VanillaMaxCap = 9;

        internal static int BossRespawnCycles => ContentDb.Int(Cfg, "bossRespawnCycles", 3);
        internal static int[] RefreshCycles
        {
            get
            {
                int[] r = ContentDb.Ints(Cfg, "refreshCycles");
                if (r.Length != 2) return new[] { 1, 2 };
                int lo = Math.Max(1, r[0]);
                return new[] { lo, Math.Max(lo, r[1]) };
            }
        }

        internal static void Enable()
        {
            On.SaveState.AddCreatureToRespawn += (orig, self, critter) =>
            {
                orig(self, critter);
                self.respawnCreatures.AddRange(self.waitRespawnCreatures);
                self.waitRespawnCreatures.Clear();
            };
        }

        internal static Dictionary<string, object> Region(string code)
        {
            Dictionary<string, object> d = ContentDb.Layers.Region(code);
            return d != null && Exists(d) ? d : NoRegion;
        }

        internal static bool RegionExists(string code) => Exists(ContentDb.Layers.Region(code));

        private static bool Exists(Dictionary<string, object> region) => ModManager.MSC || ContentDb.Str(region, "requires") != "msc";

        internal static DeathPersistentSaveData Data(RainWorldGame game) =>
            game != null && game.session is StoryGameSession s ? s.saveState.deathPersistentSaveData : null;

        internal static int Cycle(RainWorldGame game = null) =>
            (game ?? CurrentGame)?.session is StoryGameSession s ? s.saveState.cycleNumber : 0;

        internal static RainWorldGame CurrentGame => Custom.rainWorld?.processManager?.currentMainLoop as RainWorldGame;

        internal static int Tier(RainWorldGame game = null) => SaveFlags.Value(Data(game ?? CurrentGame), PostFp) != null ? 2 : 1;

        internal static void EnterPostFp(RainWorldGame game)
        {
            DeathPersistentSaveData d = Data(game);
            if (d == null) return;
            d.karmaCap = VanillaMaxCap;
            d.karma = VanillaMaxCap;
            SaveFlags.SetValue(game, PostFp, Cycle(game).ToString());
            foreach (RoomCamera cam in game.cameras)
                if (cam.hud?.karmaMeter != null)
                {
                    cam.hud.karmaMeter.UpdateGraphic();
                    cam.hud.karmaMeter.forceVisibleCounter = Math.Max(cam.hud.karmaMeter.forceVisibleCounter, 200);
                }
            Log.Info("stages: post-FP, karma cap full");
        }

    }
}
