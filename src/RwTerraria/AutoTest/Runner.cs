using System;
using System.Collections.Generic;
using System.IO;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 游戏根目录存在 rwterraria-autotest.json 时：在独立会话（不碰玩家存档）里进入目标房间，逐 tick 执行步骤；配置为 suite 列表时逐个跑完再退出。
    internal static class Runner
    {
        internal const string ConfigFile = "rwterraria-autotest.json";
        private static string DefaultOutputDir => Path.Combine(Application.persistentDataPath, "rwterraria-test-output");

        internal static RainWorldGame Game { get; private set; }
        internal static Player Player => PlayerSys.TerraPlayers.Local(Game);
        internal static Room Room => Player?.room;
        internal static string OutputDir { get; private set; }
        internal static int StepIndex { get; private set; }
        internal static readonly AutoTestController Controller = new AutoTestController();

        private static bool _saves;
        private static float _speed = 1f;
        private static Dictionary<string, object> _characterInline;
        private static List<string> _terraMenu;
        private static int _terraMenuTick, _terraMenuWait;
        private static Menu.MainMenu _terraMenuMenu;

        /// <summary>会话由测试在启动时建好（回主菜单不结束它）。</summary>
        internal static bool OwnsSession { get; private set; }

        private static string _name;
        private static string _room;
        private static IntVector2? _spawn;
        private static bool _roomScripts;
        private static bool _vanilla;
        private static bool? _expectMsc;
        private static readonly string[] BuiltInGameplayMods = { "rwremix", "jollycoop", "moreslugcats", "expedition", "watcher" };
        private static List<StepArgs> _steps;
        private static Func<bool> _current;
        private static bool _started, _failed, _skipMerged, _reapplied;
        private static int _tick, _quitIn = -1;
        private static string _paused;
        private static Menu.PauseMenu _continuedMenu;

        /// <summary>为真时不自动关掉本 mod 的设置菜单（测试菜单本身的步骤用）。</summary>
        internal static bool KeepPauseMenu;
        private static bool _gamePaused;
        private static StreamWriter _log;
        private static Dictionary<string, object> _options;
        private static List<Dictionary<string, object>> _queue;
        private static long _bepStart;
        private static float _startedAt, _timeoutSec;
        private static bool _pendingSetup;
        private static RainWorldGame _finished;
        private static string BepLog => Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log");

        internal static void Enable()
        {
            string path = ClaimConfig(Path.GetDirectoryName(Application.dataPath));
            if (!File.Exists(path)) return;
            try
            {
                var root = (Dictionary<string, object>)Json.Deserialize(File.ReadAllText(path));
                _queue = root.TryGetValue("suite", out object list)
                    ? ((List<object>)list).ConvertAll(o => (Dictionary<string, object>)o) : new List<Dictionary<string, object>> { root };
                LoadConfig(_queue[0]);
                _queue.RemoveAt(0);
            }
            catch (Exception e)
            {
                Log.Error($"AutoTest: bad config {path}: {e}");
                return;
            }

            Steps.RegisterAll();
            Application.runInBackground = true;
            Application.logMessageReceived += OnUnityLog;

            try
            {
                SetupSession();
            }
            catch (Exception e)
            {
                Log.Error($"AutoTest: session setup failed: {e}");
                return;
            }
            On.Options.Save += (orig, self) => { };
            On.Options.OnLoadFinished += (orig, self) => { self.windowed = true; orig(self); };
            On.PlayerProgression.SaveToDisk += (orig, self, a, b, c) => _saves && orig(self, a, b, c);
            On.PlayerProgression.SaveDeathPersistentDataOfCurrentState += (orig, self, a, b) => { if (_saves) orig(self, a, b); };
            On.MainLoopProcess.RawUpdate += (orig, self, dt) => orig(self, self is RainWorldGame g && g.GamePaused ? dt : dt * _speed);
            On.PlayerProgression.BackUpSave += (orig, self, a) => { };
            On.PlayerProgression.CreateCopyOfSaves_bool += (orig, self, a) => { };

            // vanilla（默认）：仅在内存中去掉内置玩法 mod 并用默认猫色
            On.ModManager.RefreshModsLists += (orig, rw) =>
            {
                if (_vanilla && rw.options.enabledMods.RemoveAll(id => Array.IndexOf(BuiltInGameplayMods, id) >= 0) > 0) _skipMerged = true;
                orig(rw);
            };
            // mergedmods 是按玩家实际启用的 mod（常含内置玩法 mod）合并出的区域、房间与音效表：内存里去掉内置 mod 后不读其中的区域与房间；
            // 音效表照读，多出的条目不影响玩法，Rain Meadow 的音效只登记在这里
            On.AssetManager.ResolveFilePath_string_bool_bool += (orig, path, skipMerged, skipConsole) =>
                orig(path, skipMerged || _skipMerged && !path.StartsWith("soundeffects", StringComparison.OrdinalIgnoreCase), skipConsole);
            On.Options.OnLoadFinished += (orig, self) =>
            {
                if (_vanilla) self.jollyColorMode = Options.JollyColorMode.DEFAULT;
                orig(self);
            };

            On.ProcessManager.RequestMainProcessSwitch_ProcessID_float += ProcessManager_RequestMainProcessSwitch;
            // 雨世界发现 mod 有更新时启动会停在“按继续应用”（测试不写设置，每次都可能出现）：替玩家按下
            On.RainWorld.Update += (orig, self) =>
            {
                orig(self);
                if (_quitIn >= 0 && _quitIn-- == 0) Finish();
                else if (_quitIn < 0 && Time.realtimeSinceStartup - _startedAt > _timeoutSec) { Fail($"timeout after {_timeoutSec:0} s"); Quit("timeout"); }
                if (self.processManager?.currentMainLoop is Menu.InitializationScreen init) PressReapply(init);
            };
            On.RainWorldGame.TryGetPlayerStartPos += RainWorldGame_TryGetPlayerStartPos;
            On.RainWorldGame.Update += RainWorldGame_Update;
            // 默认关闭房间专属脚本（开场教程等），保证测试可复现
            On.RoomSpecificScript.AddRoomSpecificScript += (orig, room) => { if (_roomScripts) orig(room); };
            if (_terraMenu != null)
            {
                On.Menu.MainMenu.Update += (orig, self) => { orig(self); DriveTerraMenu(self); };
                // 测试窗口常在前台，旁人敲的键会被无人看管的雨世界主菜单当成确认（曾因此进了选猫 / 设置界面）：主菜单不读真实按键
                On.RWInput.PlayerUIInput_int += (orig, n) => Custom.rainWorld.processManager?.currentMainLoop is Menu.MainMenu ? default : orig(n);
                On.RainWorld.Update += (orig, self) => { orig(self); WatchTerraMenu(self); };
            }
        }

        // 联机测试同时开多个实例，配置为 rwterraria-autotest-<序号>.json：每个实例按序号认领第一份没被占的（进程存活期间开着 .lock 占住）
        private static FileStream _claim;

        private static string ClaimConfig(string root)
        {
            for (int i = 0; File.Exists(Path.Combine(root, $"rwterraria-autotest-{i}.json")); i++)
            {
                try
                {
                    _claim = new FileStream(Path.Combine(root, $"rwterraria-autotest-{i}.lock"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
                    return Path.Combine(root, $"rwterraria-autotest-{i}.json");
                }
                catch (IOException) { }
            }
            return Path.Combine(root, ConfigFile);
        }

        private static void LoadConfig(Dictionary<string, object> config)
        {
            var root = new StepArgs(config);
            _name = root.Str("name", "unnamed");
            _room = root.Str("room", "SU_C04");
            _spawn = root.Has("spawn") ? root.Tile("spawn") : (IntVector2?)null;
            _roomScripts = root.Bool("roomScripts");
            _saves = root.Bool("saves");
            _vanilla = root.Has("vanilla") ? root.Bool("vanilla") : true;
            _expectMsc = root.Has("expectMsc") ? (bool?)root.Bool("expectMsc") : null;
            Creatures.Phenomena.Enabled = root.Bool("phenomena");
            if (root.Has("terraMenu"))
            {
                _terraMenu = new List<string>();
                foreach (object o in root.List("terraMenu")) _terraMenu.Add(Convert.ToString(o));
            }
            _options = root.Obj("options") ?? new Dictionary<string, object>();
            _speed = root.Float("speed", 3f);
            Lang.Override = root.Str("language", null);
            _characterInline = root.Obj("character");
            if (root.Has("online")) OnlineTest.Configure(new StepArgs(root.Obj("online")));
            Progression.WorldChoice c = Progression.WorldChoice.Default;
            if (_options.TryGetValue("difficulty", out object d)) Progression.WorldChoice.TryEnum(Convert.ToString(d), ref c.Difficulty);
            if (_options.TryGetValue("hardmode", out object h)) Progression.WorldChoice.TryEnum(Convert.ToString(h), ref c.HardmodeRoute);
            Progression.WorldOptions.Pending = c;
            _steps = new List<StepArgs>();
            foreach (object s in root.List("steps")) _steps.Add(new StepArgs(s as Dictionary<string, object>));

            OutputDir = Path.Combine(root.Str("outputDir", DefaultOutputDir), _name);
            if (Directory.Exists(OutputDir))
                foreach (string f in Directory.GetFiles(OutputDir)) File.Delete(f);
            Directory.CreateDirectory(OutputDir);
            _log = new StreamWriter(Path.Combine(OutputDir, "log.txt"), false) { AutoFlush = true };
            Core.TerraSettings.Load(Path.Combine(OutputDir, "settings.json"));
            _timeoutSec = root.Float("timeoutSec", 600f);
            _startedAt = Time.realtimeSinceStartup;
            FlushLogs();
            _bepStart = File.Exists(BepLog) ? new FileInfo(BepLog).Length : 0;
            Write($"test '{_name}' room {_room} spawn {(_spawn.HasValue ? _spawn.Value.ToString() : "default")}, speed {_speed}, {_steps.Count} steps");
        }

        // 场景结束：留下本段 BepInEx 日志与存档目录，有下一个就回主菜单开局，否则退出
        private static void Finish()
        {
            FlushLogs();
            try
            {
                using (var src = new FileStream(BepLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var dst = File.Create(Path.Combine(OutputDir, "bepinex.log")))
                {
                    src.Seek(Math.Min(_bepStart, src.Length), SeekOrigin.Begin);
                    src.CopyTo(dst);
                }
                if (_saves && Directory.Exists(Saves.TerraSession.Root)) CopyDir(Saves.TerraSession.Root, Path.Combine(OutputDir, "session"));
            }
            catch (Exception e) { Write("saving outputs failed: " + e.Message); }
            _log.Dispose();
            _log = null;
            if (_queue.Count == 0) { Application.Quit(); return; }
            StepIndex = 0;
            _current = null;
            _failed = _gamePaused = KeepPauseMenu = false;
            _tick = 0;
            _quitIn = -1;
            _paused = null;
            _continuedMenu = null;
            _finished = Game;
            Game = null;
            Core.TerraInput.HeldOverride = null;
            Core.TerraInput.MouseScreenOverride = null;
            _pendingSetup = true;
            LoadConfig(_queue[0]);
            _queue.RemoveAt(0);
            ProcessManager m = Custom.rainWorld.processManager;
            if (!(m.currentMainLoop is Menu.MainMenu)) m.RequestMainProcessSwitch(ProcessManager.ProcessID.MainMenu, 0f);
            On.RainWorld.Update += StartWhenLoaded;
        }

        private static void FlushLogs()
        {
            foreach (BepInEx.Logging.ILogListener l in BepInEx.Logging.Logger.Listeners)
                if (l is BepInEx.Logging.DiskLogListener d) d.LogWriter?.Flush();
        }

        private static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
        }

        private static void SetupSession()
        {
            Saves.TerraSession.RootName = "rwterraria_autotest" + (OnlineTest.Role != null ? "_" + OnlineTest.Role : "");
            string root = Saves.TerraSession.Root;
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (_terraMenu != null) return;
            const string id = "test";
            Saves.WorldInfo w = Saves.WorldStore.Create(_name, Progression.WorldOptions.Pending, id);
            Saves.CharacterData c = _characterInline != null
                ? Saves.CharacterData.FromJson(Json.Serialize(_characterInline)) : Saves.CharacterData.New("测试");
            Saves.CharacterStore.Write(c);
            if (OnlineTest.Role != null) return;
            OwnsSession = true;
            Saves.TerraSession.Begin(c, w);
        }

        internal static void Write(string msg)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] [t{_tick}] {msg}";
            _log?.WriteLine(line);
            Log.Info("AutoTest: " + msg);
        }


        internal static event Action<string> Traced;

        internal static void Trace(string msg)
        {
            if (Game == null) return;
            Write(msg);
            Traced?.Invoke(msg);
        }

        internal static void Fail(string msg)
        {
            _failed = true;
            Write("FAIL: " + msg);
        }

        private static void OnUnityLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Exception) return;
            _failed = true;
            Write($"UNITY EXCEPTION: {msg}\n{stack}");
        }

        private static void ProcessManager_RequestMainProcessSwitch(On.ProcessManager.orig_RequestMainProcessSwitch_ProcessID_float orig, ProcessManager self, ProcessManager.ProcessID id, float fade)
        {
            if (_terraMenu != null && !_started && id == ProcessManager.ProcessID.IntroRoll)
            {
                _started = true;
                Write("skipping to main menu");
                id = ProcessManager.ProcessID.MainMenu;
                fade = 0f;
            }
            else if (_terraMenu != null && id == ProcessManager.ProcessID.SlideShow)
            {
                Core.TerraInput.MouseScreenOverride = null;
                self.menuSetup.startGameCondition = ProcessManager.MenuSetup.StoryGameInitCondition.RegionSelect;
                self.menuSetup.regionSelectRoom = _room;
                Write($"new world started from the terraria menu, going to {_room}");
                id = ProcessManager.ProcessID.Game;
                fade = 0f;
            }
            else if (!_started && id == ProcessManager.ProcessID.IntroRoll)
            {
                // 片头照常播，到主菜单再开局：此时音效等资源已同正常游玩时一样载完（Rain Meadow 在游戏构造时就要取音效）
                _started = true;
                On.RainWorld.Update += StartWhenLoaded;
            }
            orig(self, id, fade);
        }

        private static void PressReapply(Menu.Menu m)
        {
            if (_reapplied) return;
            foreach (Menu.Page page in m.pages)
                foreach (Menu.MenuObject o in page.subObjects)
                    if (o is Menu.SimpleButton b && b.signalText == "REAPPLY")
                    {
                        _reapplied = true;
                        Write("reapplying mods at startup");
                        m.Singal(b, b.signalText);
                        return;
                    }
        }

        private static void StartWhenLoaded(On.RainWorld.orig_Update orig, RainWorld rw)
        {
            orig(rw);
            ProcessManager m = rw.processManager;
            // 片头（Rain Meadow 的要按键或等 2 分钟）在资源载完后替玩家按下
            if (m.currentMainLoop is Menu.IntroRoll intro && !intro.continueToMenu && m.upcomingProcess == null && intro.time > 1f
                && m.soundLoader.assetBundlesLoaded && rw.platformInitialized && rw.OptionsReady && rw.progression.progressionLoaded)
                intro.GoToMenu();
            if (!(m.currentMainLoop is Menu.MainMenu) || m.upcomingProcess != null) return;
            if (_pendingSetup)
            {
                _pendingSetup = false;
                Saves.TerraSession.End();
                SetupSession();
                rw.progression.Destroy();
                rw.progression = new PlayerProgression(rw, tryLoad: true, saveAfterLoad: false);
            }
            if (!rw.progression.progressionLoaded) return;
            On.RainWorld.Update -= StartWhenLoaded;
            Write("main menu reached");
            if (OnlineTest.Role != null) { OnlineTest.Begin(); return; }
            var name = SlugcatStats.Name.White;
            m.arenaSitting = null;
            rw.inGameSlugCat = name;
            rw.progression.currentSaveState = null;
            rw.progression.miscProgressionData.currentlySelectedSinglePlayerSlugcat = name;
            m.menuSetup.startGameCondition = ProcessManager.MenuSetup.StoryGameInitCondition.RegionSelect;
            m.menuSetup.regionSelectRoom = _room;
            Write($"skipping menus, starting story session in {_room}; active mods [{string.Join(", ", ModManager.ActiveMods.ConvertAll(x => x.id).ToArray())}]");
            m.RequestMainProcessSwitch(ProcessManager.ProcessID.Game, 0f);
        }

        private static float _lastDrive = -1f, _lastWatch;

        // 菜单动作没做完而驱动停了 5 秒：把现场写进测试日志（每 5 秒一次）
        private static void WatchTerraMenu(RainWorld rw)
        {
            if (_terraMenu.Count == 0 || _lastDrive < 0f || Time.realtimeSinceStartup - _lastDrive < 5f || Time.realtimeSinceStartup - _lastWatch < 5f) return;
            _lastWatch = Time.realtimeSinceStartup;
            MainLoopProcess cur = rw.processManager?.currentMainLoop;
            Write($"terraMenu: driver idle {Time.realtimeSinceStartup - _lastDrive:0.0}s, next '{_terraMenu[0]}', process {cur?.ID}, focused {Application.isFocused}, frame {Time.frameCount}, {UI.TerraMenu.Describe(cur as Menu.Menu)}");
        }

        private static void DriveTerraMenu(Menu.MainMenu menu)
        {
            _lastDrive = Time.realtimeSinceStartup;
            if (_terraMenuMenu == null) _terraMenuMenu = menu;
            if (_terraMenu.Count > 0 && _terraMenu[0] == "@menu")
            {
                if (menu == _terraMenuMenu) return;
                _terraMenu.RemoveAt(0);
                _terraMenuMenu = menu;
                _terraMenuTick = 0;
                Write("terraMenu: back in the main menu");
            }
            _terraMenuTick += 2;
            if (_terraMenuTick == 2400) { Fail("terraMenu: game did not start"); Quit("timeout"); }
            if (_terraMenuTick < 40 || _terraMenuTick % 15 != 0 || _terraMenu.Count == 0) return;
            string act = _terraMenu[0];
            _terraMenu.RemoveAt(0);
            if (act == "open") { UI.TerraMenu.Open(menu); _terraMenu.Insert(0, "click:single"); Write("terraMenu: open"); }
            else if (act == "dialog")
            {
                // 开一个雨世界对话框盖在泰拉菜单上；已开着则关掉
                if (menu.manager.dialog != null) menu.manager.StopSideProcess(menu.manager.dialog);
                else menu.manager.ShowDialog(new Menu.DialogNotify("autotest dialog", new Vector2(480f, 180f), menu.manager, null));
                Write($"terraMenu: dialog {(menu.manager.dialog != null ? "shown" : "closed")}");
            }
            else if (act == "release") { Core.TerraInput.MouseScreenOverride = null; Write("terraMenu: release mouse"); }
            else if (act.StartsWith("type:")) { UI.MenuInput.SimulatedText = act.Substring(5); Write($"terraMenu: type '{act.Substring(5)}'"); }
            else if (act.StartsWith("shot:"))
            {
                string file = Path.Combine(OutputDir, $"menu_{act.Substring(5)}.png");
                ScreenCapture.CaptureScreenshot(file);
                Write($"screenshot -> {file}");
            }
            else if (act.StartsWith("click:"))
            {
                string id = act.Substring(6);
                Rect? r = UI.TerraMenu.RectOf(id);
                if (!r.HasValue && ++_terraMenuWait < 8) { _terraMenu.Insert(0, act); return; }
                _terraMenuWait = 0;
                if (!r.HasValue) { Fail($"terraMenu: no button '{id}' ({UI.TerraMenu.Describe(menu)})"); Quit("aborted"); return; }
                Core.TerraInput.MouseScreenOverride = new Vector2(r.Value.center.x, UI.Ui.H - r.Value.center.y);
                UI.MenuInput.SimulatedMouseDown = true;
                Write($"terraMenu: click {id}");
            }
            else Fail($"terraMenu: unknown action '{act}'");
        }

        private static bool RainWorldGame_TryGetPlayerStartPos(On.RainWorldGame.orig_TryGetPlayerStartPos orig, string room, out IntVector2 pos)
        {
            if (_spawn.HasValue && room == _room)
            {
                pos = _spawn.Value;
                return true;
            }
            return orig(room, out pos);
        }

        private static void RainWorldGame_Update(On.RainWorldGame.orig_Update orig, RainWorldGame self)
        {
            orig(self);
            // 换下一个场景时旧的一局在淡出期间还会更新，到新一局开局前不跑步骤
            if (!self.IsStorySession || _pendingSetup || self == _finished) return;
            Game = self;
            _tick++;
            if (_quitIn >= 0) return;

            // 游戏暂停（暂停菜单、窗口失焦）时世界不更新而步骤照跑，记下来便于解释偶发失败
            if (self.GamePaused != _gamePaused) Write($"game {(self.GamePaused ? "paused" : "resumed")} (focused={Application.isFocused})");
            _gamePaused = self.GamePaused;
            // 暂停菜单冻结世界而步骤照跑，测试中一律继续
            if (self.pauseMenu != null && self.pauseMenu != _continuedMenu)
            {
                Write("vanilla pause menu opened during test: continue");
                _continuedMenu = self.pauseMenu;
                self.pauseMenu.Singal(null, "CONTINUE");
            }
            if (UI.PauseMenu.Visible && !KeepPauseMenu)
            {
                Write("pause menu opened during test: continue");
                UI.PauseMenu.Close();
            }
            Player player = Player;
            string paused = player == null ? "no player" : player.room == null ? "player not in a room" : self.manager.FadeDelayInProgress ? $"fade delay (upcoming process {self.manager.upcomingProcess?.ToString() ?? "none"})" : null;
            if (paused != _paused && paused != null) Write("steps paused: " + paused);
            _paused = paused;
            if (paused != null) return;
            player.controller = Controller;

            try
            {
                while (_current == null || _current())
                {
                    if (StepIndex >= _steps.Count)
                    {
                        Quit("all steps done");
                        return;
                    }
                    if (StepIndex == 0)
                    {
                        Write($"in game: {self.StoryCharacter} in {player.room.abstractRoom.name} at {player.room.GetTilePosition(player.mainBodyChunk.pos)} (vanilla={_vanilla}, remix={ModManager.MMF}, jolly={ModManager.CoopAvailable}, msc={ModManager.MSC}, jollyColor={Custom.rainWorld.options.jollyColorMode})");
                        if (_expectMsc.HasValue && ModManager.MSC != _expectMsc.Value)
                            throw new InvalidOperationException($"expected MSC={_expectMsc.Value}, actual={ModManager.MSC}");
                    }
                    StepArgs step = _steps[StepIndex++];
                    Write($"step {StepIndex}: {step}");
                    _current = Steps.Create(step);
                }
            }
            catch (Exception e)
            {
                _failed = true;
                Write($"EXCEPTION in step {StepIndex}: {e}");
                Quit("aborted");
            }
        }

        // 延迟若干 tick 再退出，让挂起的截图落盘
        internal static void Quit(string reason)
        {
            if (_quitIn >= 0) return;
            _quitIn = 20;
            // 存档里出现未登记的键：它引用的东西改名或删除时迁移不会处理
            try
            {
                if (Game != null && Saves.TerraSession.Active)
                    foreach (string k in Saves.SaveKeys.Unregistered(Progression.SaveFlags.Keys(Game)))
                        Fail($"save key '{k}' is not registered in Saves/SaveKeys.cs");
            }
            catch (Exception e) { Write("save key check failed: " + e.Message); }
            Write($"RESULT: {(_failed ? "FAIL" : "PASS")} ({reason})");
        }
    }
}
