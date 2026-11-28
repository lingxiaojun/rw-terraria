using System;
using System.Collections.Generic;
using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 按 Unity 帧读原始键鼠，因为暂停时泰拉动作被挂起。
    internal sealed class PauseMenuView
    {
        private const float PW = 670f, PH = 540f, B = 20f;
        private static readonly Color Outer = Ui.Pm(33f * 0.685f, 15f * 0.685f, 91f * 0.685f, 255f * 0.685f);
        private static readonly Color Gold = new Color(1f, 0.843f, 0f);
        private static readonly KeyCode[] Candidates = BuildCandidates();

        private readonly PanelView _outer, _left, _right;
        private readonly UiPool _ui;
        private readonly Dictionary<string, float> _anim = new Dictionary<string, float>();
        private readonly HashSet<KeyCode> _down = new HashSet<KeyCode>();
        private string _lastHover;
        private float _frames;
        private bool _shown;

        internal PauseMenuView(FContainer c)
        {
            _outer = new PanelView(c);
            _left = new PanelView(c);
            _right = new PanelView(c);
            _ui = new UiPool(c);
            _shown = true;
            Hide();
        }

        internal void Draw(Vector2 m)
        {
            if (!PauseMenu.Visible) { Hide(); return; }
            _frames = Mathf.Min(Time.unscaledDeltaTime, 0.1f) * 60f;
            KeyCode? pressed = ScanKeys();
            if (!_shown) pressed = null;
            _shown = true;
            _ui.Begin();

            float x0 = Mathf.Round(Ui.W / 2f - PW / 2f), y0 = Mathf.Round(Ui.H / 2f - PH / 2f);
            _outer.Draw(x0 - B, y0 - B, PW + B * 2f, PH + B * 2f, Outer);
            _ui.Text("title", Lang.Get("menu.pause.title"), TerraFontId.MouseText, x0 + PW / 2f, y0, 0.5f, 0f, 1f, Color.white);
            Rect left = new Rect(x0 + B / 2f, y0 + B * 5f / 2f, PW / 2f - B, PH - B * 3f);
            Rect right = new Rect(x0 + PW / 2f + B, y0 + B * 5f / 2f, PW / 2f - B * 3f / 2f, PH - B * 3f);
            _left.Draw(left.x, left.y, left.width, left.height, PanelView.DefaultColor);
            _right.Draw(right.x, right.y, right.width, right.height, PanelView.DefaultColor);

            string[] ids = { "continue", "settings", "quit" }, labels = { Lang.Get("menu.pause.resume"), Lang.Get("menu.pause.settings"), Lang.Get("menu.pause.quit") };
            float step = (PH - B * 5f) / (ids.Length + 1);
            for (int i = 0; i < ids.Length; i++)
            {
                bool selected = (i == 1 && PauseMenu.Current == PauseMenu.Page.Settings) || (i == 2 && PauseMenu.Current == PauseMenu.Page.ConfirmQuit);
                float s = Anim(ids[i], 0.7f, 0.8f, selected);
                Color col = selected ? Gold : Color.Lerp(Color.gray, Color.white, (s - 0.7f) / 0.1f);
                _ui.Hit(ids[i], _ui.Text(ids[i], labels[i], TerraFontId.DeathText, x0 + PW / 4f, y0 + B * 5f / 2f + step * (1 + i), 0.5f, 0.5f, s, col), m);
            }

            switch (PauseMenu.Current)
            {
                case PauseMenu.Page.Settings: DrawSettings(right, m); break;
                case PauseMenu.Page.ConfirmQuit: DrawConfirm(right, m); break;
                default: DrawMain(right); break;
            }

            if (PauseMenu.Rebinding.HasValue)
            {
                if (pressed.HasValue) PauseMenu.FinishRebind(pressed.Value);
            }
            else if (pressed == KeyCode.Mouse0 && _ui.Hover != null) Activate(_ui.Hover);
            if (_ui.Hover != null && _ui.Hover != _lastHover) PauseMenu.Play(TerraSoundID.MenuTick);
            _lastHover = _ui.Hover;
            _ui.End();
        }

        private void DrawMain(Rect r)
        {
            float y = r.y + 60f;
            _ui.Text("m0", Lang.Get("menu.pause.paused"), TerraFontId.MouseText, r.center.x, y, 0.5f, 0f, 1f, Color.white);
            y += 40f;
            string warn = PauseMenu.QuitWarning;
            y = Paragraph("mw", warn ?? "", r, y, Gold);
            _ui.Text("m1", Lang.Get("menu.pause.escHint"), TerraFontId.MouseText, r.center.x, y + 10f, 0.5f, 0f, 0.8f, Color.gray);
        }

        private void DrawConfirm(Rect r, Vector2 m)
        {
            float y = Paragraph("cw", PauseMenu.QuitWarning ?? "", r, r.y + 60f, Gold);
            _ui.Text("c0", Lang.Get("menu.pause.confirmQuit"), TerraFontId.MouseText, r.center.x, y + 10f, 0.5f, 0f, 0.9f, Color.white);
            RightButton("confirmQuit", Lang.Get("menu.pause.quit"), r.center.x, y + 80f, m);
            RightButton("cancelQuit", Lang.Get("menu.cancel"), r.center.x, y + 120f, m);
        }

        private void DrawSettings(Rect r, Vector2 m)
        {
            var actions = new List<TerraAction>();
            foreach (TerraAction action in Enum.GetValues(typeof(TerraAction)))
                if (action != TerraAction.Developer || TerraSettings.DeveloperEnabled) actions.Add(action);
            int perCol = (actions.Count + 1) / 2;
            float rh = (r.height - 20f) / (perCol + 3), top = r.y + 10f + rh / 2f, cw = (r.width - 16f) / 2f;
            RightButton("focus", Lang.Get(TerraSettings.PauseOnFocusLoss ? "menu.settings.focusPauseOn" : "menu.settings.focusPauseOff"), r.center.x, top, m);
            RightButton("developer", Lang.Get(TerraSettings.DeveloperEnabled ? "developer.enabled" : "developer.disabled"), r.center.x, top + rh, m);
            for (int i = 0; i < actions.Count; i++)
            {
                TerraAction a = actions[i];
                float x = r.x + 8f + cw * (i / perCol), y = top + rh * (2 + i % perCol);
                string id = "bind:" + a;
                bool listening = PauseMenu.Rebinding == a;
                float t = (Anim(id, 0.7f, 0.8f, listening) - 0.7f) / 0.1f;
                Color col = listening ? Gold : Color.Lerp(Color.gray, Color.white, t);
                string name = ActionName(a), keys = listening ? Lang.Get("menu.settings.pressKey") : TerraInput.Bindings[a].Length == 0 ? "-" : KeysName(TerraInput.Bindings[a]);
                float sc = MenuText.Fit(name + "  " + keys, 0.7f, cw - 12f);
                _ui.Text(id, name, TerraFontId.MouseText, x + 6f, y, 0f, 0.5f, sc, col);
                _ui.Text(id + "#k", keys, TerraFontId.MouseText, x + cw - 6f, y, 1f, 0.5f, sc, col);
                _ui.Hit(id, new Rect(x, y - rh / 2f, cw, rh), m);
            }
            RightButton("reset", Lang.Get("menu.settings.reset"), r.center.x, top + rh * (perCol + 2), m);
        }

        private void RightButton(string id, string label, float cx, float cy, Vector2 m)
        {
            float s = Anim(id, 0.8f, 0.9f, false);
            _ui.Hit(id, _ui.Text(id, label, TerraFontId.MouseText, cx, cy, 0.5f, 0.5f, MenuText.Fit(label, s, 290f), Color.Lerp(Color.gray, Color.white, (s - 0.8f) / 0.1f)), m);
        }

        private float Paragraph(string id, string text, Rect r, float y, Color color)
        {
            const float scale = 0.8f;
            List<string> lines = MenuText.Wrap(text, scale, r.width - 30f);
            for (int i = 0; i < lines.Count; i++)
            {
                Rect b = _ui.Text(id + i, lines[i], TerraFontId.MouseText, r.center.x, y, 0.5f, 0f, scale, color);
                y += b.height + 2f;
            }
            return y;
        }

        private float Anim(string id, float min, float max, bool force)
        {
            if (!_anim.TryGetValue(id, out float s)) s = min;
            s += (force || _lastHover == id ? 0.01f : -0.01f) * _frames;
            s = Mathf.Clamp(s, min, max);
            _anim[id] = s;
            return s;
        }

        private static void Activate(string id)
        {
            switch (id)
            {
                case "continue": PauseMenu.Close(); break;
                case "settings":
                    PauseMenu.ShowPage(PauseMenu.Current == PauseMenu.Page.Settings ? PauseMenu.Page.Main : PauseMenu.Page.Settings);
                    PauseMenu.Play(TerraSoundID.MenuOpen);
                    break;
                case "quit":
                case "confirmQuit": PauseMenu.QuitClicked(); break;
                case "cancelQuit":
                    PauseMenu.ShowPage(PauseMenu.Page.Main);
                    PauseMenu.Play(TerraSoundID.MenuTick);
                    break;
                case "focus": PauseMenu.ToggleFocusPause(); break;
                case "developer":
                    TerraSettings.DeveloperEnabled = !TerraSettings.DeveloperEnabled;
                    if (!TerraSettings.DeveloperEnabled) Developer.DeveloperModule.Disable();
                    TerraSettings.Save();
                    break;
                case "reset": PauseMenu.ResetBindings(); break;
                default:
                    if (id.StartsWith("bind:")) PauseMenu.StartRebind((TerraAction)Enum.Parse(typeof(TerraAction), id.Substring(5)));
                    break;
            }
        }

        private KeyCode? ScanKeys()
        {
            KeyCode? first = null;
            foreach (KeyCode k in Candidates)
            {
                bool held = TerraInput.RawKey(k);
                if (held && _down.Add(k)) first = first ?? k;
                else if (!held) _down.Remove(k);
            }
            return first;
        }

        private static KeyCode[] BuildCandidates()
        {
            var list = new List<KeyCode>();
            foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
                if (k != KeyCode.None && k != KeyCode.Escape && k < KeyCode.JoystickButton0 && !list.Contains(k)) list.Add(k);
            // 鼠标键排最前：点击同时按下的键盘键不抢先
            list.Sort((a, b) => (TerraInput.IsMouse(b) ? 1 : 0) - (TerraInput.IsMouse(a) ? 1 : 0));
            return list.ToArray();
        }

        internal static string ActionName(TerraAction a)
        {
            switch (a)
            {
                case TerraAction.Developer: return Lang.Get("developer.shortcut");
                case TerraAction.Left: return Lang.Get("menu.action.left");
                case TerraAction.Right: return Lang.Get("menu.action.right");
                case TerraAction.Up: return Lang.Get("menu.action.up");
                case TerraAction.Down: return Lang.Get("menu.action.down");
                case TerraAction.Jump: return Lang.Get("menu.action.jump");
                case TerraAction.UseItem: return Lang.Get("menu.action.useItem");
                case TerraAction.Interact: return Lang.Get("menu.action.interact");
                case TerraAction.Inventory: return Lang.Get("menu.action.inventory");
                case TerraAction.SmartSelect: return Lang.Get("menu.action.smartSelect");
                case TerraAction.SmartCursor: return Lang.Get("menu.action.smartCursor");
                case TerraAction.Map: return Lang.Get("menu.action.map");
                case TerraAction.Grapple: return Lang.Get("menu.action.grapple");
                case TerraAction.Throw: return Lang.Get("menu.action.throw");
                case TerraAction.MapStyle: return Lang.Get("menu.action.mapStyle");
                case TerraAction.MapZoomIn: return Lang.Get("menu.action.mapZoomIn");
                case TerraAction.MapZoomOut: return Lang.Get("menu.action.mapZoomOut");
                case TerraAction.MapAlphaUp: return Lang.Get("menu.action.mapAlphaUp");
                case TerraAction.MapAlphaDown: return Lang.Get("menu.action.mapAlphaDown");
                case TerraAction.QuickMove: return Lang.Get("menu.action.quickMove");
                case TerraAction.QuickTrash: return Lang.Get("menu.action.quickTrash");
                case TerraAction.Favorite: return Lang.Get("menu.action.favorite");
                case TerraAction.QuickHeal: return Legacy(159, "menu.action.quickHeal");
                case TerraAction.QuickMana: return Legacy(156, "menu.action.quickMana");
                case TerraAction.QuickBuff: return Legacy(157, "menu.action.quickBuff");
                case TerraAction.QuickMount: return Legacy(158, "menu.action.quickMount");
                case TerraAction.EchoStance: return Lang.Get("menu.action.echoStance");
                case TerraAction.EchoBlink: return Lang.Get("menu.action.echoBlink");
                case TerraAction.EchoStill: return Lang.Get("menu.action.echoStill");
                default: return Lang.Get("menu.action.hotbar", "n", a - TerraAction.Hotbar1 + 1);
            }
        }

        private static string Legacy(int i, string key) => TerraLang.Has("LegacyMenu." + i) ? TerraLang.Get("LegacyMenu." + i) : Lang.Get(key);

        internal static string KeysName(KeyCode[] keys)
        {
            var list = new List<KeyCode>(keys);
            var names = new List<string>();
            KeyCode[] lefts = { KeyCode.LeftShift, KeyCode.LeftControl, KeyCode.LeftAlt }, rights = { KeyCode.RightShift, KeyCode.RightControl, KeyCode.RightAlt };
            string[] pairNames = { "Shift", "Ctrl", "Alt" };
            for (int i = 0; i < lefts.Length; i++)
                if (list.Contains(lefts[i]) && list.Contains(rights[i]))
                {
                    list.Remove(lefts[i]);
                    list.Remove(rights[i]);
                    names.Add(pairNames[i]);
                }
            foreach (KeyCode k in list) names.Add(KeyName(k));
            return string.Join(Lang.Get("menu.listSep"), names.ToArray());
        }

        internal static string KeyName(KeyCode k)
        {
            if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9) return ((int)(k - KeyCode.Alpha0)).ToString();
            switch (k)
            {
                case KeyCode.Mouse0: return Lang.Get("menu.key.mouseLeft");
                case KeyCode.Mouse1: return Lang.Get("menu.key.mouseRight");
                case KeyCode.Mouse2: return Lang.Get("menu.key.mouseMiddle");
                case KeyCode.Space: return Lang.Get("menu.key.space");
                case KeyCode.LeftControl: return Lang.Get("menu.key.leftCtrl");
                case KeyCode.RightControl: return Lang.Get("menu.key.rightCtrl");
                case KeyCode.LeftShift: return Lang.Get("menu.key.leftShift");
                case KeyCode.RightShift: return Lang.Get("menu.key.rightShift");
                case KeyCode.LeftAlt: return Lang.Get("menu.key.leftAlt");
                case KeyCode.RightAlt: return Lang.Get("menu.key.rightAlt");
                case KeyCode.Return: return Lang.Get("menu.key.enter");
                case KeyCode.Escape: return "Esc";
                case KeyCode.KeypadPlus: return Lang.Get("menu.key.keypadPlus");
                case KeyCode.KeypadMinus: return Lang.Get("menu.key.keypadMinus");
                case KeyCode.PageUp: return "PgUp";
                case KeyCode.PageDown: return "PgDn";
                default: return k.ToString();
            }
        }

        internal Rect? RectOf(string id) => _ui.RectOf(id);

        internal void Hide()
        {
            if (!_shown) return;
            _outer.Hide();
            _left.Hide();
            _right.Hide();
            _ui.HideAll();
            _lastHover = null;
            _down.Clear();
            _shown = false;
        }
    }
}
