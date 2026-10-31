namespace RwTerraria.Saves
{
    // 从菜单进入会话：换成该世界存档的 PlayerProgression（异步加载），载入完后以生存者开局：有存档读档，否则新游戏（直接进 Game，不播开场动画）；
    // 回主菜单或联机房间菜单时（旧进程已关闭后）结束会话、摘掉玩法钩子并换回雨世界存档槽。
    internal static class GameLauncher
    {
        private static ProcessManager _waiting;
        private static SaveState _fallbackSave, _reportedFallback;
        private static string _fallbackFrom, _fallbackTo;

        internal static void Enable()
        {
            On.SaveState.GetSaveStateDenToUse += (orig, save) =>
            {
                string room = orig(save);
                if (TerraSession.Active && room != save.denPosition && save != _reportedFallback)
                {
                    _fallbackSave = save; _fallbackFrom = save.denPosition; _fallbackTo = room;
                }
                return room;
            };
            On.RainWorldGame.Update += (orig, game) =>
            {
                orig(game);
                if (!TerraSession.Active || _fallbackSave == null || game.GetStorySession?.saveState != _fallbackSave
                    || PlayerSys.TerraPlayers.Local(game)?.room == null) return;
                UI.TerraChat.Add(Core.Lang.Get("msg.shelter.fallback", "from", _fallbackFrom, "to", _fallbackTo), UnityEngine.Color.yellow);
                _reportedFallback = _fallbackSave; _fallbackSave = null;
            };
            On.ProcessManager.PreSwitchMainProcess += (orig, self, id) =>
            {
                orig(self, id);
                if ((id == ProcessManager.ProcessID.MainMenu || id.value == Online.OnlineModule.LobbyMenuName) && TerraSession.Active && !AutoTest.Runner.OwnsSession)
                {
                    TerraSession.End();
                    SwapProgression(self.rainWorld);
                    Core.Log.Info("session ended, back to the vanilla save slot");
                }
            };
        }

        internal static void Start(ProcessManager m, CharacterData c, WorldInfo w)
        {
            BackupIfOlder(w);
            TerraSession.Begin(c, w);
            SwapProgression(m.rainWorld);
            _waiting = m;
        }

        internal static void BackupIfOlder(WorldInfo w)
        {
            if (!w.HasSave || SaveVersion.Compare(w.Oldest, SaveVersion.Stamp) >= 0) return;
            string to = System.IO.Path.Combine(System.IO.Path.Combine(w.Dir, "backups"), $"{w.Oldest}-{System.DateTime.Now:yyyyMMdd-HHmmss}");
            foreach (string f in new[] { WorldInfo.SaveFile, WorldInfo.MetaFile })
                FileUtil.Backup(System.IO.Path.Combine(w.Dir, f), System.IO.Path.Combine(to, f));
            Core.Log.Info($"world {w.Id}: backed up {w.Oldest} save to {to}");
        }

        internal static void Update()
        {
            ProcessManager m = _waiting;
            if (m == null || !m.rainWorld.progression.progressionLoaded) return;
            _waiting = null;
            Launch(m);
        }

        private static void SwapProgression(RainWorld rw)
        {
            rw.progression.Destroy();
            rw.progression = new PlayerProgression(rw, tryLoad: true, saveAfterLoad: false);
        }

        private static void Launch(ProcessManager m)
        {
            RainWorld rw = m.rainWorld;
            SlugcatStats.Name name = SlugcatStats.Name.White;
            m.arenaSitting = null;
            rw.inGameSlugCat = name;
            rw.progression.currentSaveState = null;
            rw.progression.miscProgressionData.currentlySelectedSinglePlayerSlugcat = name;
            Online.OnlineModule.PrepareLaunch(m);
            if (rw.progression.IsThereASavedGame(name) || !Online.OnlineModule.IsHost)
            {
                m.menuSetup.startGameCondition = ProcessManager.MenuSetup.StoryGameInitCondition.Load;
                m.RequestMainProcessSwitch(ProcessManager.ProcessID.Game);
            }
            else
            {
                rw.progression.WipeSaveState(name);
                m.menuSetup.startGameCondition = ProcessManager.MenuSetup.StoryGameInitCondition.New;
                m.RequestMainProcessSwitch(ProcessManager.ProcessID.Game);
            }
            Core.Log.Info($"session: launching '{TerraSession.World.Name}' ({m.menuSetup.startGameCondition})");
        }
    }
}
