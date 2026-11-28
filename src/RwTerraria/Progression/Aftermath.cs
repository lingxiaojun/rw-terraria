using System.Collections.Generic;
using RwTerraria.Bosses;
using RwTerraria.Core;
using RwTerraria.Saves;

namespace RwTerraria.Progression
{
    // 裂缝闭合后入侵结束：不再涌入泰拉事物（各产出处查 Closed），从残留裂口回泰拉即结档。
    internal static class Aftermath
    {
        private const string Boss = "moon_lord";

        internal static bool Closed(RainWorldGame game) => BossDirector.Defeated(game, Boss);

        internal static void End(RainWorldGame game)
        {
            if (game.manager.upcomingProcess != null) return;
            int kills = 0;
            foreach (string k in SaveFlags.Keys(game))
                if (k.StartsWith("story:kills:") && int.TryParse(SaveFlags.Value(game, k), out int c)) kills += c;
            WorldInfo w = TerraSession.World;
            // totTime 只记睡过的轮次，死掉的记在 deathTime，这一轮到轮末才记，三者相加才是全部时长（秒）
            StoryGameSession story = game.GetStorySession;
            int seconds = story.saveState.totTime + story.saveState.deathPersistentSaveData.deathTime + story.playerSessionRecords[0].time / 40;
            w.Ended = new Dictionary<string, object>
            {
                ["cycles"] = Stages.Cycle(game),
                ["deaths"] = Stages.Data(game).deaths,
                ["minutes"] = seconds / 60,
                ["kills"] = kills,
                ["bosses"] = SaveFlags.WithPrefix(game, "boss:").Count,
            };
            CharacterStore.Capture(game);
            CharacterData who = CharacterStore.Current;
            TmlExport.Write(who, Items.InventorySave.Decode(who.Inventory ?? ""), Stages.Data(game), w);
            try
            {
                WorldStore.Write(w);
                CharacterStore.Delete(who);
            }
            catch (System.Exception e) { Log.Error("aftermath: left for TmlExport.Settle: " + e); }
            TmlExport.Install();
            UI.TerraMenu.ShowEnding(w, who);
            game.manager.RequestMainProcessSwitch(ProcessManager.ProcessID.MainMenu);
            Log.Info($"aftermath: world '{w.Name}' ended at cycle {Stages.Cycle(game)}");
        }
    }
}
