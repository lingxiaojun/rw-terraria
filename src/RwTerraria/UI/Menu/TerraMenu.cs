using System.Collections.Generic;
using Menu;
using RwTerraria.Core;
using RwTerraria.Saves;
using UnityEngine;

namespace RwTerraria.UI
{
    // 主菜单“TERRARIA”按钮：叠一层泰拉式选角色、选世界菜单，打开期间雨世界主菜单不更新。
    internal static class TerraMenu
    {
        internal static bool IsOpen => _menu != null;
        internal static bool Online { get; private set; }
        internal static TerraMenuView View { get; private set; }
        internal static NewGameView WorldView { get; private set; }
        internal static CharacterCreationView CharView { get; private set; }
        private static WorldInfo _endedWorld;
        private static CharacterData _endedChar;
        private static EndingScene _ending;

        private static Menu.Menu _menu;
        private static FContainer _layer, _cursorLayer, _hostHidden;
        private static TerraCursor _cursor;
        private static float _cursorAcc;
        private static List<FNode> _hostOrder;
        private static TextInput _worldName;
        private static Dialog _waiting;
        private static MonoMod.RuntimeDetour.Hook _cursorHook;

        internal static void Enable()
        {
            On.Menu.MainMenu.ctor += (orig, self, manager, showRegionSpecificBkg) =>
            {
                orig(self, manager, showRegionSpecificBkg);
                Log.Info($"main menu created #{self.GetHashCode()}");
                // 配方表要算几秒：进游戏前算好，免得第一次掉落或开合成时卡住（联机会因此掉线）
                if (!VanillaDataSys.VanillaData.Busy && VanillaDataSys.VanillaData.Problem == null) VanillaDataSys.Recipe.EnsureLoaded();
                TmlExport.Settle();
                TmlExport.Refresh();
                if (_endedWorld != null && _ending == null) _ending = new EndingScene(_endedWorld, _endedChar);
                Vector2 size = self.mainMenuButtons[0].size;
                var b = new SimpleButton(self, self.pages[0], "TERRARIA", "RWTERRARIA", Vector2.zero, size);
                self.AddMainMenuButton(b, () => Open(self), self.mainMenuButtons.Count - 1);
            };
            On.Menu.MainMenu.Update += (orig, self) =>
            {
                if (_ending != null) return;
                if (self != _menu) orig(self);
                Tick(self);
                if (_endedWorld != null && _waiting == null && !IsOpen && self.manager.upcomingProcess == null)
                {
                    Open(self);
                    _endedWorld = null;
                    _endedChar = null;
                }
            };
            On.Menu.Menu.GrafUpdate += (orig, self, timeStacker) =>
            {
                orig(self, timeStacker);
                if (_ending != null && self is MainMenu && !_ending.Draw(Mathf.Min(Time.unscaledDeltaTime, 0.1f), Input.GetMouseButtonDown(0) || Input.anyKeyDown)) _ending = null;
                if (self != _menu) return;
                // 雨世界对话框开着时本层停住，免得点击穿透。
                bool dialog = self.manager.dialog != null;
                if (!dialog)
                {
                    if (WorldView != null) WorldView.Draw();
                    else if (CharView != null) CharView.Draw();
                    else View?.Draw();
                }
                _cursorAcc += Mathf.Min(Time.unscaledDeltaTime, 0.1f) * 60f;
                for (; _cursorAcc >= 1f; _cursorAcc -= 1f) _cursor.Step();
                Vector2 f = TerraInput.MouseScreen;
                _cursor.Draw(new Vector2(f.x, Ui.H - f.y), !dialog);
            };
            _cursorHook = new MonoMod.RuntimeDetour.Hook(typeof(Menu.Menu).GetProperty("ShowCursor").GetGetMethod(),
                (System.Func<System.Func<Menu.Menu, bool>, Menu.Menu, bool>)((orig, self) => orig(self) && _ending == null && (self is Dialog || !IsOpen && TerraHud.Current == null)));
            On.Menu.Menu.ShutDownProcess += (orig, self) =>
            {
                if (self is MainMenu) Log.Info($"main menu shut down #{self.GetHashCode()}{(self == _menu ? " (terraria menu open)" : "")}");
                if (self == _menu) Close();
                orig(self);
            };
        }

        internal static void Tick(Menu.Menu m)
        {
            if (m == _menu) GameLauncher.Update();
            if (_waiting != null && !VanillaDataSys.VanillaData.Busy)
            {
                m.manager.StopSideProcess(_waiting);
                _waiting = null;
                Open(m);
            }
        }

        internal static void ShowEnding(WorldInfo w, CharacterData c)
        {
            _endedWorld = w;
            _endedChar = c;
        }

        internal static void Open(Menu.Menu m)
        {
            if (IsOpen || _waiting != null) return;
            if (VanillaDataSys.VanillaData.Busy)
            {
                _waiting = TextDialog(m, Lang.Get("menu.loadingData"), false);
                m.manager.ShowDialog(_waiting);
                return;
            }
            string problem = VanillaDataSys.VanillaData.Problem;
            if (problem != null)
            {
                Log.Warn($"terraria menu blocked: {problem} ({VanillaDataSys.VanillaData.LoadError})");
                Notify(m, Lang.Get("menu.problem." + problem, "log", VanillaDataSys.VanillaData.LogPath));
                return;
            }
            _menu = m;
            Online = RwTerraria.Online.OnlineModule.InLobby;
            HideHost(m);
            _layer = new FContainer();
            Futile.stage.AddChild(_layer);
            _cursorLayer = new FContainer();
            Futile.stage.AddChild(_cursorLayer);
            _cursor = new TerraCursor(_cursorLayer);
            try { View = new TerraMenuView(_layer); }
            catch (System.Exception e) { Log.Error("terraria menu: view failed: " + e); throw; }
            Play(SoundID.MENU_Switch_Page_In);
            Log.Info($"terraria menu opened on #{m.GetHashCode()}");
            if (CharacterStore.Restored.Count > 0)
            {
                Notify(m, Lang.Get("menu.restored.title") + "<LINE>" + string.Join("<LINE>", CharacterStore.Restored.ToArray()));
                CharacterStore.Restored.Clear();
            }
        }

        // 宿主菜单元素移进隐藏容器，免得透过半透明面板看到。
        private static void HideHost(Menu.Menu m)
        {
            var keep = new HashSet<FNode>();
            if (m.scene != null) KeepScene(m.scene, keep);
            _hostOrder = new List<FNode>();
            for (int i = 0; i < m.container.GetChildCount(); i++) _hostOrder.Add(m.container.GetChildAt(i));
            _hostHidden = new FContainer { isVisible = false };
            Futile.stage.AddChild(_hostHidden);
            foreach (FNode n in _hostOrder) if (!keep.Contains(n)) _hostHidden.AddChild(n);
        }

        private static void KeepScene(MenuObject o, HashSet<FNode> keep)
        {
            if (o is MenuIllustration i && i.sprite != null) keep.Add(i.sprite);
            foreach (MenuObject s in o.subObjects) KeepScene(s, keep);
        }

        private static void Notify(Menu.Menu m, string text) => m.manager.ShowDialog(TextDialog(m, text, true));

        internal static void ShowStats(WorldInfo w)
        {
            if (_menu == null) return;
            var d = w.Ended;
            Notify(_menu, Lang.Get("menu.ended.stats", "name", w.Name, "cycles", ContentDb.Int(d, "cycles", 0), "deaths", ContentDb.Int(d, "deaths", 0),
                "minutes", ContentDb.Int(d, "minutes", 0), "kills", ContentDb.Int(d, "kills", 0), "bosses", ContentDb.Int(d, "bosses", 0)));
        }

        private static DialogNotify TextDialog(Menu.Menu m, string text, bool ok)
        {
            text = Menu.Remix.MixedUI.LabelTest.WrapText(RWCustom.Custom.ReplaceLineDelimeters(text), false, 640f, true);
            Vector2 size = DialogBoxNotify.CalculateDialogBoxSize(text, false);
            return ok ? new DialogNotify(text, size, m.manager, null) : new DialogNotify(text, size, m.manager);
        }

        internal static string Describe(Menu.Menu current) =>
            $"open {IsOpen}, on #{_menu?.GetHashCode()}, current #{current?.GetHashCode()}, view {(View != null ? View.PageName : "null")}, world view {WorldView != null}, character view {CharView != null}";

        internal static Rect? RectOf(string id) => WorldView != null ? WorldView.RectOf(id) : CharView != null ? CharView.RectOf(id) : View?.RectOf(id);

        internal static void Close()
        {
            if (_menu == null) return;
            CloseSubView();
            foreach (FNode n in _hostOrder) if (n.container == _hostHidden || n.container == _menu.container) _menu.container.AddChild(n);
            _hostHidden.RemoveFromContainer();
            _layer.RemoveFromContainer();
            _cursorLayer.RemoveFromContainer();
            // 按键状态记成已按住，免得关闭本菜单的那次点击松开时点中底下的雨世界按钮。
            _menu.holdButton = true;
            _menu = null;
            View = null;
            TextInput.Release();
            MenuInput.SimulatedMouseDown = false;
        }

        internal static void Back()
        {
            Play(SoundID.MENU_Switch_Page_Out);
            if (Online) RwTerraria.Online.OnlineModule.LeaveLobby(_menu.manager);
            else Close();
        }

        internal static void Multiplayer()
        {
            Play(SoundID.MENU_Switch_Page_In);
            ProcessManager m = _menu.manager;
            Close();
            RwTerraria.Online.OnlineModule.OpenLobbyBrowser(m);
        }

        internal static void OpenWorldView()
        {
            NewGameView.Choice = Progression.Difficulty.Classic;
            _worldName = new TextInput { Text = "" };
            _layer.RemoveAllChildren();
            var c = new FContainer();
            _layer.AddChild(c);
            WorldView = new NewGameView(c, Lang.Get("menu.newWorld.title"), _worldName, () => { Play(SoundID.MENU_Button_Standard_Button_Pressed); CloseSubView(); }, CreateWorld, Play);
            Play(SoundID.MENU_Button_Standard_Button_Pressed);
        }

        internal static void OpenCharacterView()
        {
            _layer.RemoveAllChildren();
            var c = new FContainer();
            _layer.AddChild(c);
            CharView = new CharacterCreationView(c, () => { Play(SoundID.MENU_Switch_Page_Out); CloseSubView(); }, CreateCharacter, Play);
            Play(SoundID.MENU_Button_Standard_Button_Pressed);
        }

        private static void CloseSubView()
        {
            if (WorldView == null && CharView == null) return;
            WorldView = null;
            CharView = null;
            TextInput.Release();
            _layer.RemoveAllChildren();
            View = new TerraMenuView(_layer, View);
        }

        private static void CreateCharacter(string name, PlayerSys.TerraAppearance look)
        {
            CharacterData c = CharacterStore.Create(name, look);
            Log.Info($"terraria menu: character '{c.Name}' created ({Json.Serialize(look.Template())})");
            CloseSubView();
            View.Selected(c);
        }

        private static void CreateWorld()
        {
            WorldInfo w = WorldStore.Create(_worldName.Text.Trim(), NewGameView.Choice);
            Log.Info($"terraria menu: world '{w.Name}' created");
            Play(SoundID.MENU_Button_Standard_Button_Pressed);
            CloseSubView();
            View.Selected(w);
        }

        internal static void Start(CharacterData c, WorldInfo w)
        {
            Play(SoundID.MENU_Start_New_Game);
            if (Online) RwTerraria.Online.OnlineModule.PublishWorld(w);
            GameLauncher.Start(_menu.manager, c, w);
        }

        internal static void Play(SoundID id) => _menu?.manager.menuMic?.PlaySound(id);
    }
}
