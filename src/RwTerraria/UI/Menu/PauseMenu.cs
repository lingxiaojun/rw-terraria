using RwTerraria.Audio;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.UI
{
    // 泰拉式设置菜单，接管雨世界 PauseMenu 的所有入口。
    internal static class PauseMenu
    {
        internal enum Page { Main, Settings, ConfirmQuit }

        internal static Page Current { get; private set; }
        internal static TerraAction? Rebinding { get; private set; }
        internal static bool IsOpen => _game != null;
        internal static bool Visible => _game != null && !_quitting;
        internal static RainWorldGame Game => _game;

        private static RainWorldGame _game;
        private static bool _ownsPause, _quitting, _lastKey, _focusLost, _openSound, _fromInventory;
        private static float[,] _mic;
        private static float _fade, _lastFade;

        internal static void Enable()
        {
            On.RainWorldGame.Update += (orig, self) =>
            {
                BeforeUpdate(self);
                orig(self);
                if (self.pauseMenu != null && Available(self) && !_quitting)
                {
                    self.ContinuePaused();
                    if (!IsOpen) Open(self, false);
                }
            };
            On.RainWorldGame.GrafUpdate += (orig, self, timeStacker) =>
            {
                orig(self, timeStacker);
                if (self != _game || _quitting) return;
                float f = Mathf.Lerp(_lastFade, _fade, timeStacker);
                foreach (RoomCamera cam in self.cameras) cam.virtualMicrophone.DrawUpdate(timeStacker, 1f - 0.3f * f);
            };
            // 手柄断开时雨世界先开暂停菜单再弹重连框
            On.RainWorldGame.ShowPauseMenu += (orig, self) =>
            {
                if (!Available(self)) { orig(self); return; }
                if (!IsOpen && !self.GamePaused && CanPause(self)) Open(self, false);
            };
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                if (self == _game) Reset();
                orig(self);
            };
            Application.focusChanged += focused => { if (!focused) _focusLost = true; };
        }

        private static bool Available(RainWorldGame game) =>
            TerraHud.Current != null && game.cameras.Length > 0 && TerraHud.Current.hud == game.cameras[0].hud;

        private static bool CanPause(RainWorldGame game)
        {
            HUD.HUD hud = game.cameras[0].hud;
            if (game.creditsRoll != null || game.pauseMenu != null) return false;
            if (hud != null && !game.IsArenaSession && ((hud.map != null && hud.map.fade >= 0.1f) || hud.textPrompt.gameOverMode)) return false;
            return true;
        }

        // 改键页只认 Esc 关菜单，免得新绑的键同时关掉它。
        private static bool CloseKey()
        {
            if (TerraInput.RawKey(KeyCode.Escape)) return true;
            if (Current == Page.Settings) return false;
            foreach (KeyCode k in TerraInput.Bindings[TerraAction.Inventory])
                if (!TerraInput.IsMouse(k) && TerraInput.RawKey(k)) return true;
            return false;
        }

        private static void BeforeUpdate(RainWorldGame game)
        {
            bool focusLost = _focusLost;
            _focusLost = false;
            if (game == _game)
            {
                // 这一帧暂停后在播的声音会被压住，开菜单声挪到下一帧播
                if (_openSound) { _openSound = false; Play(TerraSoundID.MenuOpen); }
                bool key = CloseKey(), edge = key && !_lastKey;
                _lastKey = key;
                if (_quitting) return;
                _lastFade = _fade;
                _fade = Mathf.Min(1f, _fade + 0.0625f);
                SetVolumes(1f - _fade * 0.5f);
                if (edge) Escape();
                return;
            }
            _lastKey = true;
            if (IsOpen || !Available(game)) return;
            // Esc 归物品栏，菜单不从 Esc 打开
            game.lastPauseButton = true;
            if (game.GamePaused || !game.processActive) return;
            if (focusLost && TerraSettings.PauseOnFocusLoss && CanPause(game)) Open(game, false);
        }

        internal static void OpenFromInventory(RainWorldGame game)
        {
            if (IsOpen || game.GamePaused || !Available(game) || !CanPause(game)) return;
            UI.TerraHud.Current?.CloseInventory(true);
            if (NpcUi.Talk != null) NpcUi.Close(UI.TerraHud.Current?.Player, false);
            Open(game, true);
            _fromInventory = true;
        }

        internal static void Open(RainWorldGame game, bool sound)
        {
            _game = game;
            Current = Page.Main;
            Rebinding = null;
            _ownsPause = !game.paused;
            game.paused = true;
            _fade = _lastFade = 0f;
            int groups = game.cameras[0].virtualMicrophone.volumeGroups.Length;
            _mic = new float[game.cameras.Length, groups];
            for (int i = 0; i < game.cameras.Length; i++)
                for (int k = 0; k < groups; k++) _mic[i, k] = game.cameras[i].virtualMicrophone.volumeGroups[k];
            SetRumblePaused(true);
            TerraInput.Suspended = true;
            TerraInput.UiCapturesMouse = true;
            _openSound = sound;
            Log.Info("pause menu opened");
        }

        internal static void Close()
        {
            if (!IsOpen || _quitting) return;
            RainWorldGame game = _game;
            SetVolumes(1f);
            SetRumblePaused(false);
            if (_ownsPause) game.paused = false;
            // 雨世界暂停检测按沿触发：标记已按下，免得仍按着的 Esc 立刻打开雨世界菜单
            game.lastPauseButton = true;
            if (_fromInventory) UI.TerraHud.Current?.OpenInventory(true);
            Reset();
            Play(TerraSoundID.MenuClose);
            Log.Info("pause menu closed");
        }

        private static void Reset()
        {
            _game = null;
            _quitting = _openSound = _fromInventory = false;
            Rebinding = null;
            TerraInput.Suspended = false;
        }

        private static void Escape()
        {
            if (Rebinding.HasValue)
            {
                Rebinding = null;
                Play(TerraSoundID.MenuTick);
            }
            else Close();
        }

        internal static void ShowPage(Page page)
        {
            Rebinding = null;
            Current = page;
        }

        internal static string QuitWarning
        {
            get
            {
                RainWorldGame g = _game;
                if (g == null || !g.IsStorySession || Saves.Suspend.Possible(g)) return null;
                if (g.clock > 200 && (g.GetStorySession.RedIsOutOfCycles || (ModManager.Expedition && g.rainWorld.ExpeditionMode && g.GetStorySession.saveState.deathPersistentSaveData.karma == 0)))
                    return Lang.Get("menu.pause.warnPermadeath");
                if (g.clock > 1200 && g.GetStorySession.saveState.cycleNumber > 0) return Lang.Get("menu.pause.warnDeath");
                return Lang.Get("menu.pause.warnRevert");
            }
        }

        internal static void QuitClicked()
        {
            if (QuitWarning != null && Current != Page.ConfirmQuit)
            {
                ShowPage(Page.ConfirmQuit);
                Play(TerraSoundID.MenuOpen);
                return;
            }
            Quit();
        }

        private static void Quit()
        {
            RainWorldGame game = _game;
            if (game.manager.upcomingProcess != null) return;
            Play(TerraSoundID.MenuClose);
            SetVolumes(1f);
            SetRumblePaused(false);
            _quitting = true;
            Rebinding = null;
            Log.Info($"pause menu: quit to main menu (clock {game.clock})");
            Saves.Suspend.Write(game);
            game.ExitToMenu();
        }

        internal static void StartRebind(TerraAction a)
        {
            Rebinding = a;
            Play(TerraSoundID.MenuTick);
        }

        internal static void FinishRebind(KeyCode key)
        {
            if (!Rebinding.HasValue) return;
            KeyCode[] old = TerraInput.Bindings[Rebinding.Value];
            if (TerraInput.Holder(key, Rebinding.Value) is TerraAction other)
            {
                TerraInput.Bindings[other] = old;
                Log.Info($"rebind: {other} takes {string.Join("+", old)} in exchange");
            }
            TerraInput.Bindings[Rebinding.Value] = new[] { key };
            Log.Info($"rebind {Rebinding.Value} -> {key}");
            Rebinding = null;
            TerraSettings.Save();
            Play(TerraSoundID.MenuTick);
        }

        internal static void ResetBindings()
        {
            Rebinding = null;
            TerraSettings.ResetBindings();
            TerraSettings.Save();
            Play(TerraSoundID.MenuTick);
        }

        internal static void ToggleFocusPause()
        {
            TerraSettings.PauseOnFocusLoss = !TerraSettings.PauseOnFocusLoss;
            TerraSettings.Save();
            Play(TerraSoundID.MenuTick);
        }

        internal static void Play(int type) => TerraSound.PlayUi(type);

        private static void SetVolumes(float factor)
        {
            if (_game == null || _mic == null) return;
            for (int i = 0; i < _game.cameras.Length; i++)
            {
                float[] groups = _game.cameras[i].virtualMicrophone.volumeGroups;
                for (int k = 0; k < groups.Length && k < _mic.GetLength(1); k++)
                    groups[k] = k == 1 ? _mic[i, k] : _mic[i, k] * factor;
            }
        }

        private static void SetRumblePaused(bool paused)
        {
            for (int i = 0; i < 4; i++)
            {
                PlayerHandler h = _game.rainWorld.GetPlayerHandler(i);
                if (h != null) h.ControllerHandler.SetRumblePaused(paused);
            }
        }
    }
}
