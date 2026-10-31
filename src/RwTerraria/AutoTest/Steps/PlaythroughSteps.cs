using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RwTerraria.Progression;
using RwTerraria.Saves;

namespace RwTerraria.AutoTest
{
    // 跨周期通关测试用：冬眠到下一周期、门放行、磁盘 sav、五块卵石的监视者。
    internal static class PlaythroughSteps
    {
        private static bool _pressContinue;
        private static int _screenFrames;

        // 睡眠 / 梦境画面按钮可点后再等 60 帧按“继续”（雨世界自己的 CONTINUE 信号，与玩家点按钮同路径）
        private static void PressContinue(RainWorld rw)
        {
            ProcessManager m = rw.processManager;
            if (!_pressContinue || m == null || m.upcomingProcess != null) { _screenFrames = 0; return; }
            if (m.currentMainLoop is Menu.KarmaLadderScreen k && !k.ButtonsGreyedOut && ++_screenFrames > 60) { _screenFrames = 0; k.Singal(null, "CONTINUE"); }
            else if (m.currentMainLoop is Menu.DreamScreen d && ++_screenFrames > 60) { _screenFrames = 0; d.Singal(null, "CONTINUE"); }
        }

        private static string Decode(string s) => s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&");

        private static List<string> Entries(string s, string prefix, string sep, string end)
        {
            var r = new List<string>();
            Match m = Regex.Match(s, Regex.Escape(prefix) + "(.*?)" + Regex.Escape(end));
            if (m.Success) foreach (string e in Regex.Split(m.Groups[1].Value, Regex.Escape(sep))) if (e.Length > 0) r.Add(e);
            return r;
        }

        internal static void Register()
        {
            On.RainWorld.Update += (orig, rw) => { orig(rw); PressContinue(rw); };

            // sleep [malnourished timeout]：在当前房间照冬眠结算（RainWorldGame.Win），替玩家在睡眠 / 梦境画面按继续，等下一周期开局；
            // 结档（Aftermath 把下一进程改成主菜单）时不继续、当 tick 完成，紧跟的断言照常执行。需 "saves": true
            Steps.Register("sleep", a =>
            {
                RainWorldGame game = Runner.Game;
                bool starving = a.Bool("malnourished");
                Runner.Write($"sleep: cycle {Stages.Cycle(game)} in {Runner.Room.abstractRoom.name}, malnourished {starving}");
                game.Win(starving, false);
                if (game.manager.upcomingProcess == ProcessManager.ProcessID.MainMenu) { Runner.Write("sleep: world ended, going to the main menu"); return () => true; }
                _pressContinue = true;
                int left = a.Int("timeout", 2400);
                return () =>
                {
                    if (Runner.Game != game && Runner.Player?.room != null)
                    {
                        _pressContinue = false;
                        Runner.Write($"sleep: cycle {Stages.Cycle(Runner.Game)} began in {Runner.Room.abstractRoom.name}, karma {Stages.Data(Runner.Game).karma + 1}/{Stages.Data(Runner.Game).karmaCap + 1}");
                        return true;
                    }
                    if (--left > 0) return false;
                    _pressContinue = false;
                    Runner.Fail("sleep: next cycle did not start");
                    return true;
                };
            });

            // gateMeet expect：当前门房间按此刻业力，[左往右, 右往左] 能否放行（1 放行、0 挡住）；走雨世界 RegionGate.MeetRequirement
            Steps.Register("gateMeet", a =>
            {
                RegionGate g = null;
                foreach (UpdatableAndDeletable u in Runner.Room.updateList) if (u is RegionGate rg) g = rg;
                if (g == null) { Runner.Fail("gateMeet: no gate in the room"); return () => true; }
                bool dir = g.letThroughDir;
                var meet = new int[2];
                for (int side = 0; side < 2; side++) { g.letThroughDir = side == 0; meet[side] = g.MeetRequirement ? 1 : 0; }
                g.letThroughDir = dir;
                Runner.Write($"gateMeet {Runner.Room.abstractRoom.name}: needs {g.karmaRequirements[0]?.value}/{g.karmaRequirements[1]?.value}, karma {Stages.Data(Runner.Game).karma + 1}, pass {meet[0]}/{meet[1]}");
                if (a.Has("expect") && (meet[0] != a.Tile("expect").x || meet[1] != a.Tile("expect").y)) Runner.Fail($"gateMeet: pass {meet[0]}/{meet[1]}, expected {a.Tile("expect").x}/{a.Tile("expect").y}");
                return () => true;
            });

            // savFile [cap karma cycle den has lacks values]：读磁盘上当前世界 sav 的存档段并断言；cap / karma 为 1 起
            // （游玩中 sav 的业力比内存少 1：雨世界开局即按“中途退出算死亡”预写一次）；has / lacks 为存档键，values 为键值
            Steps.Register("savFile", a =>
            {
                string path = Path.Combine(TerraSession.World.Dir, WorldInfo.SaveFile);
                string s = File.Exists(path) ? Decode(File.ReadAllText(path)) : "";
                int at = s.IndexOf("SAVE STATE<progDivB>");
                if (at < 0) { Runner.Fail("savFile: no save state on disk"); return () => true; }
                s = s.Substring(at);
                int Num(string pat, int add) { Match m = Regex.Match(s, pat); return m.Success ? int.Parse(m.Groups[1].Value) + add : -99; }
                int cap = Num("KARMACAP<dpB>(\\d+)", 1), karma = Num("(?<![A-Z])KARMA<dpB>(-?\\d+)", 1), cycle = Num("CYCLENUM<svB>(\\d+)", 0);
                string den = Regex.Match(s, "DENPOS<svB>([^<]*)").Groups[1].Value;
                var keys = new HashSet<string>(Entries(s, "RWTWORLD<svB>", "<svC>", "<svA>"));
                keys.UnionWith(Entries(s, "RWTERRARIA<dpB>", "<dpC>", "<dpA>"));
                var values = new Dictionary<string, string>();
                foreach (string e in Entries(s, "RWTWORLDVAL<svB>", "<svC>", "<svA>").Concat(Entries(s, "RWTERRARIAVAL<dpB>", "<dpC>", "<dpA>")))
                {
                    int i = e.IndexOf('=');
                    if (i <= 0) continue;
                    keys.Add(e.Substring(0, i));
                    if (!values.ContainsKey(e.Substring(0, i))) values[e.Substring(0, i)] = e.Substring(i + 1);
                }
                Runner.Write($"savFile: karma {karma}/{cap}, cycle {cycle}, den {den}, {keys.Count} key(s)");
                if (a.Has("cap") && cap != a.Int("cap", 0)) Runner.Fail($"savFile: cap {cap}, expected {a.Int("cap", 0)}");
                if (a.Has("karma") && karma != a.Int("karma", 0)) Runner.Fail($"savFile: karma {karma}, expected {a.Int("karma", 0)}");
                if (a.Has("cycle") && cycle != a.Int("cycle", 0)) Runner.Fail($"savFile: cycle {cycle}, expected {a.Int("cycle", 0)}");
                if (a.Has("den") && den != a.Str("den", "")) Runner.Fail($"savFile: den {den}, expected {a.Str("den", "")}");
                foreach (string k in a.Strs("has")) if (!keys.Contains(k)) Runner.Fail($"savFile: missing {k}");
                foreach (string k in a.Strs("lacks")) if (keys.Contains(k)) Runner.Fail($"savFile: unexpected {k}");
                if (a.Obj("values") is Dictionary<string, object> want)
                    foreach (var kv in want)
                        if (!values.TryGetValue(kv.Key, out string v) || v != System.Convert.ToString(kv.Value)) Runner.Fail($"savFile: {kv.Key}={v}, expected {kv.Value}");
                return () => true;
            });

            // fpOverseer [present]：世界里有没有五块卵石的跟随监视者（活的、主人为 0）
            Steps.Register("fpOverseer", a =>
            {
                int n = 0;
                foreach (AbstractRoom r in Runner.Game.world.abstractRooms)
                    if (r != null)
                        foreach (AbstractCreature c in r.creatures)
                            if (c.creatureTemplate.type == CreatureTemplate.Type.Overseer && c.abstractAI is OverseerAbstractAI ai && ai.ownerIterator == 0 && c.state.alive && !c.slatedForDeletion) n++;
                Runner.Write($"fpOverseer: {n} in the world, follower {(FpOverseers.Follower?.room?.abstractRoom.name ?? "none")}");
                if (a.Has("present") && a.Bool("present") != n > 0) Runner.Fail($"fpOverseer: {n}, expected present {a.Bool("present")}");
                return () => true;
            });
        }
    }
}
