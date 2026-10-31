using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // 仰望皓月：总用有印记的行为（无印记时不说话）；moon.json 换掉称呼、写死给蛞蝓猫的句子与对话文件，清完腐化后的神经元另说一段
    internal static class MoonTalk
    {
        internal static DialogueScript Script => DialogueScript.Get("moon");

        private static Dictionary<string, object> _names, _lines;
        private static Dictionary<string, object> Names => _names ?? (_names = Section("names"));
        private static Dictionary<string, object> Lines => _lines ?? (_lines = Section("lines"));

        private static Dictionary<string, object> Section(string key) =>
            ContentDb.Obj(ContentDb.Read("base/dialogue/moon.json"), key) ?? new Dictionary<string, object>();

        private static SLOracleBehaviorHasMark _moon;
        private static Conversation _rotTalk;

        private static bool Active(Oracle o) =>
            o?.room != null && o.ID == Oracle.OracleID.SL && o.room.abstractRoom.name == "SL_AI" && o.room.game.IsStorySession && Script.Enabled;

        internal static void Enable()
        {
            DialogueScript.Vars["moonName"] = game => _moon?.ReplaceParts("<PlayerName>") ?? "";
            On.Oracle.ctor += (orig, self, apo, room) =>
            {
                orig(self, apo, room);
                if (Active(self) && self.oracleBehavior is SLOracleBehaviorNoMark)
                {
                    self.oracleBehavior = new SLOracleBehaviorHasMark(self);
                    Log.Info("iterator moon: using marked behavior");
                }
            };

            On.SLOracleBehaviorHasMark.NameForPlayer += (orig, self, capitalized) =>
            {
                if (!Active(self.oracle)) return orig(self, capitalized);
                SLOrcacleState st = self.State;
                string key = "traveler";
                if (UnityEngine.Random.value > 0.3f)
                {
                    if (st.GetOpinion == SLOrcacleState.PlayerOpinion.Likes) key = st.totalPearlsBrought <= 5 || self.DamagedMode ? "friend" : "archaeologist";
                    else if (st.GetOpinion == SLOrcacleState.PlayerOpinion.Dislikes) key = "tormentor";
                }
                string name = Lang.Text(Names.TryGetValue(key, out object t) ? t : key);
                if (capitalized && name.Length > 0) name = char.ToUpper(name[0]) + name.Substring(1);
                return self.DamagedMode && UnityEngine.Random.value < 0.5f ? "..." + name : name;
            };

            On.SLOracleBehaviorHasMark.Translate += (orig, self, s) =>
                Active(self.oracle) && Lines.TryGetValue(s, out object t) ? self.ReplaceParts(Lang.Text(t)) : orig(self, s);

            On.Conversation.LoadEventsFromFile_int_Name_bool_int += (orig, self, fileName, saveFile, oneRandomLine, randomSeed) =>
            {
                if (!(self is SLOracleBehaviorHasMark.MoonConversation mc && mc.myBehavior is SLOracleBehaviorHasMark m && Active(m.oracle) && Script.Find("file" + fileName) is DialogueBranch b))
                {
                    orig(self, fileName, saveFile, oneRandomLine, randomSeed);
                    return;
                }
                _moon = m;
                DialogueScript.Fill(self, b, new ActionContext { Game = m.oracle.room.game, Player = m.player, Source = "moon/" + b.Id }, null);
            };

            // 清完腐化后第一次送来五块卵石的神经元：她读出腐化没了，换掉这次的原话
            On.SLOracleBehaviorHasMark.ConvertingSSSwarmer += (orig, self) =>
            {
                orig(self);
                RainWorldGame game = self.oracle.room.game;
                if (!Active(self.oracle) || !Story.IsState("rot", "done", game) || Story.Get("moon_rot_seen", game)
                    || !self.State.SpeakingTerms || self.State.neuronsLeft < 4 || !(Script.Find("rot_cleared") is DialogueBranch b)) return;
                self.currentConversation?.Destroy();
                _moon = self;
                var conv = new SLOracleBehaviorHasMark.MoonConversation(Conversation.ID.None, self, SLOracleBehaviorHasMark.MiscItemType.NA);
                DialogueScript.Fill(conv, b, new ActionContext { Game = game, Player = self.player, Source = "moon/" + b.Id }, null);
                self.currentConversation = _rotTalk = conv;
                self.State.neuronGiveConversationCounter = System.Math.Max(1, self.State.neuronGiveConversationCounter);
                Story.Set("moon_rot_seen", true, game);
            };

            On.SLOracleBehaviorHasMark.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (!Active(self.oracle)) return;
                Conversation c = self.currentConversation;
                string id = c == null || c.slatedForDeletion || self.player?.room != self.oracle.room ? null : c == _rotTalk ? "rot_cleared" : c.id.value;
                if (id == null) IteratorModule.Ended("moon");
                else if (IteratorModule.Talking == null || IteratorModule.Talking == "moon" && IteratorModule.Branch != id) IteratorModule.Began("moon", id);
            };
            // 离开她的房间时只暂停对话，不算在说
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (IteratorModule.Talking == "moon" && PlayerSys.TerraPlayers.Local(self)?.room?.abstractRoom.name != "SL_AI") IteratorModule.Ended("moon");
            };
        }
    }
}
