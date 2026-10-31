using System.Linq;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.UI;

namespace RwTerraria.AutoTest
{
    // 存档、剧情标记、死亡与消息行的测试步骤
    internal static class DeathSteps
    {
        internal static void Register()
        {
            // saveGame：写成在当前避难所冬眠的存档，不推进周期；需 "saves": true
            Steps.Register("saveGame", a =>
            {
                Player p = Runner.Player;
                RainWorldGame game = p.room.game;
                SaveState save = game.GetStorySession.saveState;
                WorldSys.WorldRefresh.SaveAll(game, save);
                save.denPosition = p.room.abstractRoom.name;
                bool ok = game.rainWorld.progression.SaveWorldStateAndProgression(false);
                Runner.Write($"saveGame: den {save.denPosition}, written {ok}");
                // written false：联机客户端的世界存档在房主那里，预期不写盘
                bool expect = !a.Has("written") || a.Bool("written");
                if (ok != expect) Runner.Fail(expect ? "saveGame: progression did not write (test needs \"saves\": true)" : "saveGame: progression wrote, expected not to");
                return () => true;
            });

            // storyFlag flag [set] [milestone] [expect] [count] [boss] [stamp]：设或清剧情标记（milestone 时按里程碑写）并/或断言它在不在；count 改设同名计数；boss 改记该 Boss 已击败；stamp 改记该时间戳为本周期；
            // expectCount 断言同名计数，since + expectSince 断言时间戳 since 之后过了几个周期（-1 为没记过）
            Steps.Register("storyFlag", a =>
            {
                string flag = a.Str("flag", "");
                // boss：记该 Boss 已击败（不经战斗）
                if (a.Has("boss")) { SaveFlags.Set(Runner.Game, "boss:" + a.Str("boss", "")); return () => true; }
                // count：把同名计数设为 n
                if (a.Has("count")) { Story.SetCount(flag, a.Int("count", 0), Runner.Game); return () => true; }
                if (a.Has("stamp")) { Story.Stamp(a.Str("stamp", ""), Runner.Game); return () => true; }
                if (a.Has("since"))
                {
                    int since = Story.CyclesSince(a.Str("since", ""), Runner.Game);
                    Runner.Write($"storyFlag: {a.Str("since", "")} {since} cycles ago");
                    if (since != a.Int("expectSince", 0)) Runner.Fail($"storyFlag: {a.Str("since", "")} is {since} cycles ago");
                    return () => true;
                }
                if (a.Has("expectCount"))
                {
                    int n = Story.Count(flag, Runner.Game);
                    Runner.Write($"storyFlag: {flag} = #{n}");
                    if (n != a.Int("expectCount", 0)) Runner.Fail($"storyFlag: {flag} is #{n}, expected #{a.Int("expectCount", 0)}");
                    return () => true;
                }
                if (a.Has("set")) using (a.Bool("milestone") ? SaveFlags.Milestone() : null) Story.Set(flag, a.Bool("set"), Runner.Game);
                bool has = Story.Get(flag, Runner.Game);
                Runner.Write($"storyFlag: {flag} {has}");
                if (a.Has("expect") && a.Bool("expect") != has) Runner.Fail($"storyFlag: {flag} is {has}, expected {a.Bool("expect")}");
                return () => true;
            });

            // storyState line [to] [expect]：把剧情线切到 to，并/或断言当前状态
            Steps.Register("storyState", a =>
            {
                string line = a.Str("line", "");
                if (a.Has("to")) Story.SetState(line, a.Str("to", ""), Runner.Game);
                int i = Story.Index(line, Runner.Game);
                string now = i < 0 ? "" : Story.Order(line)[i];
                Runner.Write($"storyState: {line} = '{now}'");
                if (a.Has("expect") && a.Str("expect", "") != now) Runner.Fail($"storyState: {line} is '{now}', expected '{a.Str("expect", "")}'");
                return () => true;
            });

            // awaitTalk who branch [ticks] [end]：等迭代器（fp / fp-overseer / moon）开始说该分支；end 时再等它说完
            Steps.Register("awaitTalk", a =>
            {
                string who = a.Str("who", "fp"), branch = a.Str("branch", "");
                int left = a.Int("ticks", 1200);
                bool began = false;
                return () =>
                {
                    if (!began && Progression.IteratorModule.Talking == who && Progression.IteratorModule.Branch == branch) { began = true; Runner.Write($"awaitTalk: {who}/{branch} began"); }
                    if (began && (!a.Bool("end") || Progression.IteratorModule.Talking != who)) return true;
                    if (--left > 0) return false;
                    Runner.Fail($"awaitTalk: {who}/{branch} {(began ? "did not end" : $"did not begin (talking {Progression.IteratorModule.Talking}/{Progression.IteratorModule.Branch})")}");
                    return true;
                };
            });

            // waitDeath：等泰拉死亡流程开始（timeout tick 内）
            Steps.Register("waitDeath", a =>
            {
                int t = 0, timeout = a.Int("timeout", 600);
                return () =>
                {
                    TerraDeath.State s = TerraDeath.Current;
                    if (s != null && s.Game == Runner.Game)
                    {
                        Runner.Write($"waitDeath: dead after {t} ticks, message '{s.Message}', burst {DeathBurst.Active}");
                        if (a.Has("contains") && !(s.Message ?? "").Contains(a.Str("contains", ""))) Runner.Fail($"waitDeath: message lacks '{a.Str("contains", "")}'");
                        return true;
                    }
                    if (++t > timeout) { Runner.Fail("waitDeath: player did not die"); return true; }
                    return false;
                };
            });

            // awaitRespawn：等倒计时后的新游戏进程开始；room 给了断言出生房间
            Steps.Register("awaitRespawn", a =>
            {
                RainWorldGame from = Runner.Game;
                int t = 0, timeout = a.Int("timeout", 600);
                return () =>
                {
                    t++;
                    if (Runner.Game == from)
                    {
                        if (t > timeout) { Runner.Fail("awaitRespawn: game did not restart"); return true; }
                        return false;
                    }
                    Player p = Runner.Player;
                    DeathPersistentSaveData d = Stages.Data(Runner.Game);
                    Runner.Write($"awaitRespawn: new game after {t} ticks in {p.room.abstractRoom.name}, karma {d.karma + 1}/{d.karmaCap + 1}, deaths {d.deaths}, death active {TerraDeath.Current != null}");
                    if (a.Has("room") && p.room.abstractRoom.name != a.Str("room", "")) Runner.Fail($"awaitRespawn: in {p.room.abstractRoom.name}, expected {a.Str("room", "")}");
                    return true;
                };
            });

            // chat：显示中的消息行有包含 contains 的（expect=false 时没有）
            Steps.Register("chat", a =>
            {
                string want = a.Str("contains", "");
                var shown = TerraChat.Lines.TakeWhile(l => l.Left > 0f).Take(TerraChat.ShowCount).Select(l => l.Text).ToList();
                bool found = shown.Any(l => l.Contains(want));
                Runner.Write($"chat: [{string.Join(" | ", shown.ToArray())}]");
                if (found != (!a.Has("expect") || a.Bool("expect"))) Runner.Fail($"chat: '{want}' found {found}");
                return () => true;
            });

        }
    }
}
