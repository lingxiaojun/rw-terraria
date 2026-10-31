using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.UI;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Developer
{
    internal sealed class DeveloperHud : HUD.HudPart
    {
        internal const float Width = 420f, Row = 32f;
        internal static readonly Color Accent = new Color(0.35f, 0.78f, 0.86f);
        private static readonly Color Surface = new Color(0.065f, 0.075f, 0.09f, 0.98f);
        private readonly FContainer _container = new FContainer();
        private readonly FSprite _background;
        private readonly FContainer _travelStatus = new FContainer();
        private readonly TextView _travelText;
        private readonly TextView _cancelTravelText;
        private Rect _cancelTravelRect;
        private readonly FSprite _travelBack;
        internal readonly UiPool Ui;
        private readonly List<KeyValuePair<Rect, Action>> _hits = new List<KeyValuePair<Rect, Action>>();
        private readonly Dictionary<string, TextInput> _fields = new Dictionary<string, TextInput>();
        private readonly WorldPanel _world = new WorldPanel();
        private readonly StagePanel _stage = new StagePanel();
        private readonly TravelPanel _travel = new TravelPanel();
        private readonly PlayerPanel _player = new PlayerPanel();
        private readonly MonsterPanel _monsters = new MonsterPanel();
        private TextInput _focus;
        private Action _submit;
        private int _tab, _lastTick = -1;
        private bool _shown, _collapsed, _dragging, _escapeHeld, _enterHeld;
        private Vector2 _dragOffset;
        private Rect _bounds;
        private string _message = "";
        private float _messageUntil;
        internal float X, Y;
        internal Vector2 Mouse { get; private set; }
        internal Player Owner => hud.owner as Player;
        internal bool Captures => DeveloperTravel.CanCancel && _cancelTravelRect.Contains(MouseNow) || _shown && (_dragging || _bounds.Contains(MouseNow) || _monsters.Armed != null || _monsters.Selecting);
        private Vector2 MouseNow => new Vector2(TerraInput.MouseScreen.x, UI.Ui.H - TerraInput.MouseScreen.y);

        internal DeveloperHud(HUD.HUD hud) : base(hud)
        {
            var shapes = new FContainer(); var text = new FContainer();
            _container.AddChild(shapes); _container.AddChild(text);
            _background = UI.Ui.Sprite(shapes);
            Ui = new UiPool(shapes, outline: false, textLayer: text);
            _travelBack = UI.Ui.Sprite(_travelStatus);
            _travelText = new TextView(_travelStatus, TerraFontId.MouseText, false);
            _cancelTravelText = new TextView(_travelStatus, TerraFontId.MouseText, false);
            X = TerraSettings.DeveloperX; Y = TerraSettings.DeveloperY;
            TerraHud.Captures.Add(Capturing);
        }
        private bool Capturing() => Captures;
        internal static string L(string key) => Lang.Get("developer." + key);

        public override void Update()
        {
            if (slatedForDeletion) return;
            if (DeveloperTravel.CanCancel && _cancelTravelRect.Contains(MouseNow) && TerraInput.PressedRaw(TerraAction.UseItem))
            {
                TerraInput.Consume(TerraAction.UseItem); DeveloperTravel.Cancel(); return;
            }
            if (!_shown || Owner?.room == null || TerraInput.Ticks == _lastTick) return;
            _lastTick = TerraInput.Ticks;
            bool escape = TerraInput.RawKey(KeyCode.Escape);
            bool cancel = escape && !_escapeHeld;
            _escapeHeld = escape;
            if ((cancel || TerraInput.PressedRaw(TerraAction.Inventory)) && (_focus != null || _monsters.Armed != null || _monsters.Selecting))
            {
                TerraInput.Consume(TerraAction.Inventory);
                Focus(null, cancel: true); _monsters.Cancel();
                return;
            }
            if (TerraInput.Pressed(TerraAction.Interact) && (_monsters.Armed != null || _monsters.Selecting))
            {
                TerraInput.Consume(TerraAction.Interact);
                _monsters.Cancel();
            }
            else if (TerraInput.Pressed(TerraAction.Interact) && _bounds.Contains(MouseNow)) TerraInput.Consume(TerraAction.Interact);
            if (!(TerraInput.Frozen ? TerraInput.PressedRaw(TerraAction.UseItem) : TerraInput.Pressed(TerraAction.UseItem))) return;
            Vector2 mouse = MouseNow;
            for (int i = _hits.Count - 1; i >= 0; i--)
            {
                var hit = _hits[i];
                if (hit.Key.Contains(mouse))
                {
                    TerraInput.Consume(TerraAction.UseItem);
                    try { hit.Value(); }
                    catch (Exception ex) { Core.Log.Error("developer: " + ex); Message(L("failed")); }
                    return;
                }
            }
            if (_bounds.Contains(mouse)) { Focus(null); TerraInput.Consume(TerraAction.UseItem); return; }
            if (_focus != null) { Focus(null); TerraInput.Consume(TerraAction.UseItem); return; }
            if (!TerraInput.Frozen && (_monsters.Armed != null || _monsters.Selecting))
            {
                TerraInput.Consume(TerraAction.UseItem);
                try { _monsters.ClickWorld(this); }
                catch (Exception ex) { Core.Log.Error("developer placement: " + ex); Message(L("failed")); }
            }
        }

        public override void Draw(float timeStacker)
        {
            if (slatedForDeletion) return;
            Vector2 screen = hud.rainWorld.options.ScreenSize;
            UI.Ui.W = screen.x; UI.Ui.H = screen.y;
            TerraHud.Attach(_container, h => h.Overlay);
            TerraHud.Attach(_travelStatus, h => h.Overlay);
            string travelStatus = DeveloperTravel.Status;
            _travelStatus.isVisible = !string.IsNullOrEmpty(travelStatus) && Owner?.room != null;
            _cancelTravelRect = Rect.zero; _cancelTravelText.Hide();
            if (_travelStatus.isVisible)
            {
                Vector2 size = _travelText.Measure(travelStatus, 1f);
                string cancel = L("travel.cancel");
                Vector2 cancelSize = DeveloperTravel.CanCancel ? _cancelTravelText.Measure(cancel, 1f) : Vector2.zero;
                float extra = DeveloperTravel.CanCancel ? cancelSize.x + 24 : 0;
                float x = (screen.x - size.x - extra) / 2f, yy = screen.y - 52f;
                UI.Ui.Stretch(_travelBack, Futile.atlasManager.GetElementWithName("pixel"), x - 12, yy - 6, size.x + extra + 24, size.y + 12, Surface);
                _travelText.Show(travelStatus, x, yy, 1f, Color.white);
                if (DeveloperTravel.CanCancel)
                {
                    _cancelTravelText.Show(cancel, x + size.x + 24, yy, 1f, Accent);
                    _cancelTravelRect = new Rect(x + size.x + 18, yy - 6, cancelSize.x + 12, size.y + 12);
                }
                _travelStatus.MoveToFront();
            }
            _shown = DeveloperModule.Visible && TerraSettings.DeveloperEnabled && Owner?.room != null && !Owner.room.game.GamePaused && !TerraHud.ModalOpen;
            _container.isVisible = _shown;
            if (!_shown) { ReleaseInteraction(); return; }
            Mouse = MouseNow;
            bool enter = TerraInput.RawKey(KeyCode.Return) || TerraInput.RawKey(KeyCode.KeypadEnter);
            if (_focus != null)
            {
                _focus.Update();
                if (enter && !_enterHeld) Focus(null);
            }
            _enterHeld = enter;
            if (_dragging)
            {
                X = Mouse.x - _dragOffset.x; Y = Mouse.y - _dragOffset.y;
                if (!Input.GetMouseButton(0))
                {
                    _dragging = false;
                    TerraSettings.DeveloperX = X; TerraSettings.DeveloperY = Y; TerraSettings.Save();
                }
            }
            X = Mathf.Clamp(X, 0f, Mathf.Max(0f, screen.x - Width));
            Y = Mathf.Clamp(Y, 0f, Mathf.Max(0f, screen.y - (_collapsed ? 36f : Mathf.Max(36f, _bounds.height))));
            _hits.Clear(); _fields.Clear(); Ui.Begin();
            float y = Y + 8f;
            Fill("header", new Rect(X, Y, Width, 38f), new Color(0.09f, 0.105f, 0.125f));
            Label("title", L("title"), X + 12f, y);
            Hit(new Rect(X, Y, Width - 72f, 32f), () => { _dragging = true; _dragOffset = MouseNow - new Vector2(X, Y); });
            Button("collapse", _collapsed ? "+" : "−", new Rect(X + Width - 70f, Y + 3f, 30f, 28f), () => { _collapsed = !_collapsed; _monsters.Cancel(); Focus(null); });
            Button("hide", "×", new Rect(X + Width - 36f, Y + 3f, 30f, 28f), DeveloperModule.Toggle);
            y += 32f;
            if (!_collapsed)
            {
                string[] tabs = { "world", "stage", "travel", "player", "monsters" };
                for (int i = 0; i < tabs.Length; i++)
                {
                    int tab = i;
                    Button("tab" + i, L("tab." + tabs[i]), new Rect(X + 8f + i * 81f, y, 77f, 28f), () => { _tab = tab; Focus(null); _monsters.Cancel(); }, _tab == i);
                }
                Fill("tabLine", new Rect(X + 8f + _tab * 81f, y + 28f, 77f, 2f), Accent);
                y += 40f;
                switch (_tab)
                {
                    case 0: _world.Draw(this, ref y); break;
                    case 1: _stage.Draw(this, ref y); break;
                    case 2: _travel.Draw(this, ref y); break;
                    case 3: _player.Draw(this, ref y); break;
                    case 4: _monsters.Draw(this, ref y); break;
                }
                string message = !string.IsNullOrEmpty(_message) && Time.realtimeSinceStartup < _messageUntil ? _message : null;
                if (!string.IsNullOrEmpty(message))
                {
                    y += 8f;
                    Label("message", message, X + 12f, y, Color.gray, Width - 24f);
                    y += 24f;
                }
            }
            _bounds = new Rect(X, Y, Width, y - Y + 6f);
            UI.Ui.Stretch(_background, Futile.atlasManager.GetElementWithName("pixel"), X, Y, Width, _bounds.height, Surface);
            if (_monsters.Armed != null && !_bounds.Contains(Mouse))
            {
                Label("ghost", _monsters.Armed.Name, Mouse.x + 18f, Mouse.y + 18f, Accent);
                Label("ghostHint", L(_monsters.Armed.FixedSpot ? "monsters.denHint" : "monsters.placeHint"), Mouse.x + 18f, Mouse.y + 42f);
            }
            else if (_monsters.Selecting && !_bounds.Contains(Mouse))
                Label("selectHint", L("monsters.selectHint"), Mouse.x + 18f, Mouse.y + 18f, Accent);
            _monsters.DrawSelection(this, timeStacker);
            Ui.End();
        }

        internal bool IsFocused(TextInput input) => _focus == input;
        internal void Focus(TextInput input, Action submit = null, bool cancel = false)
        {
            if (_focus == input) return;
            Action previous = _submit;
            if (_focus != null) TextInput.Release();
            _focus = input;
            _submit = submit;
            TerraInput.KeyboardCaptured = input != null;
            if (!cancel) previous?.Invoke();
        }
        internal void Message(string text) { _message = text; _messageUntil = Time.realtimeSinceStartup + 5f; }
        internal void Hit(Rect rect, Action action) => _hits.Add(new KeyValuePair<Rect, Action>(rect, action));
        internal void Label(string id, string text, float x, float y, Color? color = null, float width = float.PositiveInfinity) => Ui.Text(id, text, TerraFontId.MouseText, x, y, 0f, 0f, 1f, color ?? Color.white, width);
        internal void LineLabel(string id, string text, ref float y) { Label(id, text, X + 12f, y, width: Width - 24f); y += Row; }
        internal void Button(string id, string text, Rect rect, Action action, bool selected = false, bool list = false, bool enabled = true, bool icon = false)
        {
            Ui.Place(id, rect); if (enabled) Hit(rect, () => { Focus(null); action(); });
            Color back = selected ? new Color(0.13f, 0.24f, 0.28f) : rect.Contains(Mouse) ? new Color(0.16f, 0.18f, 0.21f) : list ? Color.clear : new Color(0.1f, 0.12f, 0.145f);
            Fill(id + ".back", rect, back);
            Ui.Text(id, text, TerraFontId.MouseText, list ? rect.x + (icon ? 40f : 8f) : rect.center.x, rect.center.y, list ? 0f : 0.5f, 0.5f, 1f, !enabled ? Color.gray : selected ? Accent : Color.white, rect.width - (list ? icon ? 48f : 16f : 8f));
        }
        internal void Buttons(ref float y, string[] ids, string[] labels, Action[] actions, int selected = -1)
        {
            float width = (Width - 24f - (ids.Length - 1) * 6f) / ids.Length;
            for (int i = 0; i < ids.Length; i++) Button(ids[i], labels[i], new Rect(X + 12f + i * (width + 6f), y, width, 28f), actions[i], selected == i);
            y += Row;
        }
        internal void Field(string id, TextInput input, string placeholder, Rect rect, Action submit = null)
        {
            _fields[id] = input;
            Hit(rect, () => Focus(input, submit)); Ui.Place(id, rect);
            Fill(id + ".back", rect, new Color(0.035f, 0.045f, 0.055f));
            Fill(id + ".line", new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), _focus == input ? Accent : new Color(0.25f, 0.29f, 0.33f));
            string text = _focus == input ? input.Display(Time.realtimeSinceStartup) : input.Text.Length == 0 ? placeholder : input.Text;
            Ui.Text(id, text, TerraFontId.MouseText, rect.x + 8f, rect.center.y, 0f, 0.5f, 1f, input.Text.Length == 0 && _focus != input ? Color.gray : Color.white, rect.width - 16f);
        }
        internal Rect? RectOf(string id) => id == "cancelTravel" && DeveloperTravel.CanCancel ? _cancelTravelRect : Ui.RectOf(id);
        internal bool SetField(string id, string text)
        {
            if (!_fields.TryGetValue(id, out TextInput field)) return false;
            field.Text = text; return true;
        }
        internal void Fill(string id, Rect rect, Color color)
        {
            FSprite sprite = Ui.Sprite(id);
            UI.Ui.Stretch(sprite, Futile.atlasManager.GetElementWithName("pixel"), rect.x, rect.y, rect.width, rect.height, color);
        }
        internal int Scroll(Rect rect, int value, int count, int rows)
        {
            int wheel = rect.Contains(Mouse) ? Mathf.RoundToInt(Input.mouseScrollDelta.y) : 0;
            return Mathf.Clamp(value - wheel * 3, 0, Mathf.Max(0, count - rows));
        }
        private void ReleaseInteraction() { Focus(null, cancel: true); _monsters.Cancel(); _dragging = false; _hits.Clear(); }
        internal void Hide() { _shown = false; ReleaseInteraction(); _container.isVisible = false; }
        public override void ClearSprites()
        {
            slatedForDeletion = true;
            Hide(); TerraHud.Captures.Remove(Capturing); _container.RemoveFromContainer();
            _travelStatus.RemoveFromContainer(); _travel.Dispose();
        }
    }
}
