using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 游戏根目录存在 rwterraria-autotest.json 时，在独立会话里逐 tick 执行测试步骤，跑完退出。
    internal static class Runner
    {
        internal const string ConfigFile = "rwterraria-autotest.json";
        private static string DefaultOutputDir => Path.Combine(Application.persistentDataPath, "rwterraria-test-output");

        internal static RainWorldGame Game { get; private set; }
        internal static Player Player => PlayerSys.TerraPlayers.Local(Game);
        internal static Room Room => Player?.room;
        internal static string OutputDir { get; private set; }
        internal static int StepIndex { get; private set; }
        internal static Action PerFrame;
        internal static bool Playing;
        internal static readonly List<Func<bool>> Background = new List<Func<bool>>();
        internal static readonly AutoTestController Controller = new AutoTestController();

        private static bool _saves;
        private static string _fromWorld, _fromCharacter;
        private static float _speed = 3f;

        internal static bool OwnsSession { get; private set; }

        private static string _name;
        private static string _room;
        private static bool _vanilla, _single;
        private static List<string> _mods = new List<string>();
        private static bool? _expectMsc;
        private static readonly string[] BuiltInGameplayMods = { "rwremix", "jollycoop", "moreslugcats", "expedition", "watcher" };
        private static List<StepArgs> _steps;
        private static Func<bool> _current;
        private static bool _started, _failed, _skipMerged, _reapplied, _menuRequested;
        private static int _tick, _quitIn = -1;
        private static string _paused;
        private static Menu.PauseMenu _continuedMenu;

        private static bool _gamePaused;
        private static StreamWriter _log;
        private static long _bepStart;
        private static float _startedAt, _timeoutSec;
        private static string BepLog => Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log");

        internal static void Enable()
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "+rwt_config");
            string path = at >= 0 && at + 1 < args.Length ? args[at + 1] : Path.Combine(Path.GetDirectoryName(Application.dataPath), ConfigFile);
            if (!File.Exists(path)) return;
            try
            {
                var root = (Dictionary<string, object>)Json.Deserialize(File.ReadAllText(path));
                LoadConfig(root);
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

            On.ModManager.RefreshModsLists += (orig, rw) =>
            {
                if (_vanilla && rw.options.enabledMods.RemoveAll(id => Array.IndexOf(BuiltInGameplayMods, id) >= 0) > 0) _skipMerged = true;
                if (_single) rw.options.enabledMods.Remove("jollycoop");
                foreach (string id in _mods.Union(Requirements()))
                    if (!rw.options.enabledMods.Contains(id)) rw.options.enabledMods.Add(id);
                orig(rw);
            };
            // Rain Meadow 的音效只登记在 mergedmods 里。
            On.AssetManager.ResolveFilePath_string_bool_bool += (orig, path, skipMerged, skipConsole) =>
                orig(path, skipMerged || _skipMerged && !path.StartsWith("soundeffects", StringComparison.OrdinalIgnoreCase), skipConsole);
            On.Options.OnLoadFinished += (orig, self) =>
            {
                if (_vanilla) self.jollyColorMode = Options.JollyColorMode.DEFAULT;
                orig(self);
            };

            On.ProcessManager.RequestMainProcessSwitch_ProcessID_float += ProcessManager_RequestMainProcessSwitch;
            // 直接赋值 upcomingProcess 会绕过请求钩子，只能在真正切换时记下。
            On.ProcessManager.PreSwitchMainProcess += (orig, self, id) =>
            {
                if (id == ProcessManager.ProcessID.MainMenu)
                {
                    Write($"switching to main menu from {self.currentMainLoop?.ID}, {(_menuRequested ? "requested" : "upcomingProcess assigned directly")}");
                    _menuRequested = false;
                }
                orig(self, id);
            };
            On.RainWorld.Update += (orig, self) =>
            {
                orig(self);
                PerFrame?.Invoke();
                if (_quitIn >= 0 && _quitIn-- == 0) Finish();
                else if (_quitIn < 0 && !Playing && Time.realtimeSinceStartup - _startedAt > _timeoutSec) { Fail($"timeout after {_timeoutSec:0} s"); Quit("timeout"); }
                if (self.processManager?.currentMainLoop is Menu.InitializationScreen init) PressReapply(init);
            };
            On.RainWorldGame.Update += RainWorldGame_Update;
            // 房间专属脚本（开场教程等）会让测试不可复现。
            On.RoomSpecificScript.AddRoomSpecificScript += (orig, room) => { };
        }

        private static void LoadConfig(Dictionary<string, object> config)
        {
            var root = new StepArgs(config);
            _name = root.Str("name", "unnamed");
            _room = root.Str("room", "SU_C04");
            _saves = root.Bool("saves");
            _fromWorld = root.Str("fromWorld", null);
            _fromCharacter = root.Str("fromCharacter", null);
            _speed = Mathf.Clamp(root.Float("speed", 3f), 0.1f, 10f);
            Progression.WorldOptions.Pending = Progression.WorldOptions.Parse(root.Str("difficulty", null));
            _vanilla = root.Has("vanilla") ? root.Bool("vanilla") : true;
            // 启用列表本已删干净时，盘上仍可能留着 DLC 合并过的房间设置。
            _skipMerged = _vanilla;
            _single = root.Bool("single");
            _mods = root.List("mods").ConvertAll(x => Convert.ToString(x));
            _expectMsc = root.Has("expectMsc") ? (bool?)root.Bool("expectMsc") : null;
            Creatures.Phenomena.Enabled = false;
            if (root.Obj("online") is Dictionary<string, object> online)
            {
                OnlineStart.Role = new StepArgs(online).Str("role", "host");
                OnlineStart.SyncDir = new StepArgs(online).Str("sync", "");
            }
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
            Write($"test '{_name}' room {_room}, {_steps.Count} steps, speed {_speed}");
        }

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
            Application.Quit();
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
            Saves.TerraSession.RootName = OnlineStart.Active ? "rwterraria_autotest_" + OnlineStart.Role : "rwterraria_autotest";
            string root = Saves.TerraSession.Root;
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (OnlineStart.Active) return;
            Saves.WorldInfo w;
            Saves.CharacterData c;
            if (_fromWorld != null)
            {
                string real = Path.Combine(Application.persistentDataPath, Saves.TerraSession.DefaultRootName);
                Directory.CreateDirectory(Saves.WorldStore.Dir);
                Directory.CreateDirectory(Saves.CharacterStore.Dir);
                foreach (string f in Directory.GetFiles(Path.Combine(real, "worlds", _fromWorld)))
                    File.Copy(f, Path.Combine(Directory.CreateDirectory(Path.Combine(Saves.WorldStore.Dir, _fromWorld)).FullName, Path.GetFileName(f)), true);
                File.Copy(Path.Combine(real, "players", _fromCharacter + ".json"), Path.Combine(Saves.CharacterStore.Dir, _fromCharacter + ".json"), true);
                w = Saves.WorldStore.Read(_fromWorld);
                c = Saves.CharacterStore.Read(Path.Combine(Saves.CharacterStore.Dir, _fromCharacter + ".json"));
            }
            else
            {
                w = Saves.WorldStore.Create(_name, Progression.WorldOptions.Pending, "test");
                c = Saves.CharacterData.New("测试");
                Saves.CharacterStore.Write(c);
            }
            OwnsSession = true;
            Saves.TerraSession.Begin(c, w);
        }

        internal static string Name => _name;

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

        internal static void Trace(TraceText msg) => Trace(msg.ToString());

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
            if (!_started && id == ProcessManager.ProcessID.IntroRoll)
            {
                // 到主菜单再开局资源才载完（Rain Meadow 构造游戏时就要取音效）。
                _started = true;
                On.RainWorld.Update += StartWhenLoaded;
            }
            if (id == ProcessManager.ProcessID.MainMenu)
            {
                _menuRequested = true;
                Write($"main menu requested from {self.currentMainLoop?.ID}, upcoming {self.upcomingProcess?.ToString() ?? "none"}");
            }
            orig(self, id, fade);
        }

        private static IEnumerable<string> Requirements()
        {
            string info = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(typeof(Runner).Assembly.Location)), "modinfo.json");
            if (!File.Exists(info)) yield break;
            var m = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(info), "\"requirements\"\\s*:\\s*\\[([^\\]]*)\\]");
            foreach (System.Text.RegularExpressions.Match id in System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "\"([^\"]+)\"")) yield return id.Groups[1].Value;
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
            if (m.currentMainLoop is Menu.IntroRoll intro && !intro.continueToMenu && m.upcomingProcess == null && intro.time > 1f
                && m.soundLoader.assetBundlesLoaded && rw.platformInitialized && rw.OptionsReady && rw.progression.progressionLoaded)
                intro.GoToMenu();
            if (OnlineStart.Active)
            {
                if (rw.progression.progressionLoaded && OnlineStart.Tick(m)) On.RainWorld.Update -= StartWhenLoaded;
                return;
            }
            if (!(m.currentMainLoop is Menu.MainMenu) || m.upcomingProcess != null) return;
            if (!rw.progression.progressionLoaded) return;
            On.RainWorld.Update -= StartWhenLoaded;
            Write("main menu reached");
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

        private static void RainWorldGame_Update(On.RainWorldGame.orig_Update orig, RainWorldGame self)
        {
            orig(self);
            if (!self.IsStorySession) return;
            Game = self;
            _tick++;
            if (_quitIn >= 0) return;
            if (Playing)
            {
                if (Player != null) Background.RemoveAll(b => b());
                return;
            }

            if (self.GamePaused != _gamePaused) Write($"game {(self.GamePaused ? "paused" : "resumed")} (focused={Application.isFocused})");
            _gamePaused = self.GamePaused;
            if (self.pauseMenu != null && self.pauseMenu != _continuedMenu)
            {
                Write("vanilla pause menu opened during test: continue");
                _continuedMenu = self.pauseMenu;
                self.pauseMenu.Singal(null, "CONTINUE");
            }
            if (UI.PauseMenu.Visible)
            {
                Write("pause menu opened during test: continue");
                UI.PauseMenu.Close();
            }
            Player player = Player;
            string paused = player == null ? "no player" : player.room == null ? "player not in a room" : self.manager.FadeDelayInProgress ? $"fade delay (upcoming process {self.manager.upcomingProcess?.ToString() ?? "none"})" : null;
            if (paused != _paused && paused != null) Write("steps paused: " + paused);
            _paused = paused;
            if (paused != null) return;
            // 直接启动 exe 时 Steam 接口没初始化，会弹“Rain Meadow failed to start”，开着时游戏收不到点击、也不切进程，随时关掉
            if (self.manager.dialog != null)
            {
                Write($"closing dialog {self.manager.dialog.GetType().Name}");
                self.manager.dialogStack.Clear();
                self.manager.StopSideProcess(self.manager.dialog);
            }
            player.controller = Controller;
            Background.RemoveAll(b => b());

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

        // 延迟退出，让挂起的截图落盘。
        internal static void Quit(string reason)
        {
            if (_quitIn >= 0) return;
            _quitIn = 20;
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

    // 不在测试时插值串不拼、洞里的表达式也不求值：Trace 散在每帧路径上。
    [System.Runtime.CompilerServices.InterpolatedStringHandler]
    internal struct TraceText
    {
        private readonly System.Text.StringBuilder _b;

        public TraceText(int literalLength, int formattedCount, out bool on)
        {
            on = Runner.Game != null;
            _b = on ? new System.Text.StringBuilder(literalLength + formattedCount * 8) : null;
        }

        public void AppendLiteral(string s) => _b.Append(s);
        public void AppendFormatted<T>(T v) => _b.Append(v);
        public void AppendFormatted<T>(T v, string format) => _b.Append(v is IFormattable f ? f.ToString(format, null) : v?.ToString());
        public override string ToString() => _b?.ToString();
    }
}

namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    internal sealed class InterpolatedStringHandlerAttribute : Attribute { }
}
