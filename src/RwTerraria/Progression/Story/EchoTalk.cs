using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // 回响：泰拉人没有印记也能听见，并按 echo.json 换掉个别句子。
    internal static class EchoTalk
    {
        private static Dictionary<string, object> _files;
        private static Dictionary<string, object> Files =>
            _files ?? (_files = ContentDb.Obj(ContentDb.Read("dialogue/echo.json"), "lines") ?? new Dictionary<string, object>());

        internal static void Enable()
        {
            On.Ghost.Update += (orig, self, eu) =>
            {
                DeathPersistentSaveData d = Saves.TerraSession.Active ? (self.room.game.session as StoryGameSession)?.saveState.deathPersistentSaveData : null;
                if (d == null || d.theMark) { orig(self, eu); return; }
                d.theMark = true;
                try { orig(self, eu); }
                finally { d.theMark = false; }
            };
            On.Conversation.LoadEventsFromFile_int_Name_bool_int += (orig, self, fileName, saveFile, oneRandomLine, randomSeed) =>
            {
                int from = self.events.Count;
                orig(self, fileName, saveFile, oneRandomLine, randomSeed);
                if (!(self is GhostConversation) || !Saves.TerraSession.Active || !(ContentDb.Obj(Files, fileName.ToString()) is Dictionary<string, object> lines)) return;
                int n = 0;
                for (int i = from; i < self.events.Count; i++)
                {
                    if (!(self.events[i] is Conversation.TextEvent t) || string.IsNullOrWhiteSpace(t.text)) continue;
                    n++;
                    if (lines.TryGetValue(n.ToString(), out object s)) t.text = Lang.Text(s);
                }
            };
        }
    }
}
