using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Progression;
using RwTerraria.Saves;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 单人 / 多人、选角色、选世界、等待加入、删除确认、载入中 各页（新建角色、世界另有面板）。单击一行即进入（角色 → 选世界，世界 → 开始；
    // 联机客户端角色 → 等待加入），行右侧删除钮；角色行左侧是角色预览（悬停时走动）。滚轮滚动，上下键换选、回车进入、Delete 删除，Esc 返回上一页。
    // 按钮 id（"single"、"multi"、"row:序号"、"del:序号"、"back"、"new"、"join"、"cancel"、"confirm"）供测试点击，"row=名字"、"del=名字" 按名字找行。
    internal sealed class TerraMenuView
    {
        private enum Page { Mode, Characters, Worlds, Join, ConfirmDelete, Loading }

        private const float TextDrop = 4f;
        private const float PW = 600f, PH = 520f, B = 20f, RowH = 60f, RowGap = 6f;
        private static readonly Color Outer = Ui.Pm(33f * 0.685f, 15f * 0.685f, 91f * 0.685f, 255f * 0.685f);
        private static readonly Color RowBase = Ui.Pm(63f * 0.7f, 65f * 0.7f, 151f * 0.7f, 255f * 0.7f);
        private static readonly Color RowLight = Ui.Pm(197.4f * 0.7f, 198f * 0.7f, 223.8f * 0.7f, 255f * 0.7f);
        private static readonly Color BigBack = Ui.Pm(63f * 0.8f, 82f * 0.8f, 151f * 0.8f, 255f * 0.8f);
        private static readonly Color BigHover = new Color(73f / 255f, 94f / 255f, 171f / 255f);
        private static readonly Color BigOff = new Color(0.25f, 0.25f, 0.35f);
        private static readonly Color Favorite = new Color(1f, 231f / 255f, 69f / 255f);
        private static readonly Color Detail = new Color(0.75f, 0.75f, 0.8f);
        private static readonly Color Danger = new Color(1f, 0.45f, 0.4f);

        private readonly FContainer _c;
        private readonly FSprite _dim, _backing;
        private readonly PanelView _outer, _inner;
        private readonly UiPool _ui;
        private string _lastHover;
        private float _time;

        private Page _page, _deleteFrom;
        private List<CharacterData> _chars;
        private List<WorldInfo> _worlds;
        private readonly Dictionary<string, Items.PlayerInventory> _invs = new Dictionary<string, Items.PlayerInventory>();
        private int _charSel = -1, _worldSel = -1, _scroll;

        internal TerraMenuView(FContainer c, TerraMenuView from = null)
        {
            _c = new FContainer();
            c.AddChild(_c);
            _dim = Ui.Sprite(_c);
            _backing = Ui.Sprite(_c);
            _outer = new PanelView(_c);
            _inner = new PanelView(_c);
            _ui = new UiPool(_c);
            _chars = CharacterStore.List();
            _worlds = WorldStore.List();
            _page = TerraMenu.Online ? Page.Characters : Page.Mode;
            if (from != null)
            {
                _page = from._page;
                _charSel = from._charSel;
                _worldSel = from._worldSel;
            }
            else if (_chars.Count > 0) _charSel = 0;
        }

        internal Rect? RectOf(string id)
        {
            int eq = id.IndexOf('=');
            if (eq > 0)
            {
                string name = id.Substring(eq + 1);
                int i = _page == Page.Characters ? _chars.FindIndex(c => c.Name == name) : _worlds.FindIndex(w => w.Name == name);
                id = id.Substring(0, eq) + ":" + i;
            }
            return _ui.RectOf(id);
        }

        internal string PageName => _page.ToString();

        internal void Selected(CharacterData c)
        {
            _chars = CharacterStore.List();
            _charSel = _chars.FindIndex(x => x.Id == c.Id);
            _page = Page.Characters;
            _scroll = 0;
        }

        internal void Selected(WorldInfo w)
        {
            _worlds = WorldStore.List();
            _worldSel = _worlds.FindIndex(x => x.Id == w.Id);
            _page = Page.Worlds;
            _scroll = 0;
        }

        private CharacterData Char => _charSel >= 0 && _charSel < _chars.Count ? _chars[_charSel] : null;
        private WorldInfo World => _worldSel >= 0 && _worldSel < _worlds.Count ? _worlds[_worldSel] : null;

        internal void Draw()
        {
            Vector2 screen = RWCustom.Custom.rainWorld.options.ScreenSize;
            Ui.W = screen.x;
            Ui.H = screen.y;
            _time += Time.unscaledDeltaTime;
            Vector2 f = TerraInput.MouseScreen;
            Vector2 m = new Vector2(f.x, Ui.H - f.y);
            _ui.Begin();

            float x0 = Mathf.Round(Ui.W / 2f - PW / 2f), y0 = Mathf.Round(Ui.H / 2f - PH / 2f);
            FAtlasElement px = Futile.atlasManager.GetElementWithName("pixel");
            Ui.Stretch(_dim, px, 0f, 0f, Ui.W, Ui.H, new Color(0f, 0f, 0f, 0.6f));
            Ui.Stretch(_backing, px, x0 - B + 4f, y0 - B + 4f, PW + B * 2f - 8f, PH + B * 2f - 8f, Color.black);
            _outer.Draw(x0 - B, y0 - B, PW + B * 2f, PH + B * 2f, Outer);
            var inner = new Rect(x0 + B / 2f, y0 + B * 3f / 2f, PW - B, PH - B * 2f - 70f);
            _inner.Draw(inner.x, inner.y, inner.width, inner.height, PanelView.DefaultColor);
            float by = inner.yMax + 16f;
            Rect Btn(int i, int of) { float w = (PW - B * (of + 1) / 2f) / of; return new Rect(x0 + B / 2f + i * (w + B / 2f), by, w, 50f); }

            switch (_page)
            {
                case Page.Mode:
                    Title(Lang.Get("menu.mode.title"), x0);
                    bool meadow = RwTerraria.Online.OnlineModule.Available;
                    BigButton("single", TerraLang.Get("LegacyMenu.12"), new Rect(inner.center.x - 160f, inner.center.y - 70f, 320f, 50f), m, true);
                    BigButton("multi", TerraLang.Get("LegacyMenu.13"), new Rect(inner.center.x - 160f, inner.center.y + 10f, 320f, 50f), m, meadow);
                    if (!meadow) _ui.Text("needMeadow", Lang.Get("menu.online.needMeadow"), TerraFontId.MouseText, inner.center.x, inner.center.y + 80f, 0.5f, 0f, 0.75f, Detail);
                    BigButton("back", TerraLang.Get("UI.Back"), Btn(0, 1), m, true);
                    break;
                case Page.Join:
                    Title(Lang.Get("menu.join.title"), x0);
                    bool canJoin = RwTerraria.Online.OnlineModule.CanJoin;
                    string status = canJoin ? Lang.Get("menu.join.ready", "world", RwTerraria.Online.OnlineModule.HostWorld()?.Name) : Lang.Get("menu.join.waiting");
                    _ui.Text("status", status, TerraFontId.MouseText, inner.center.x, inner.y + 24f, 0.5f, 0f, MenuText.Fit(status, 1f, inner.width - 40f), Color.white);
                    int k = 0;
                    foreach (string name in RwTerraria.Online.OnlineModule.Members())
                        _ui.Text("member:" + k, name, TerraFontId.MouseText, inner.center.x, inner.y + 80f + 30f * k++, 0.5f, 0f, 0.9f, Detail);
                    BigButton("back", TerraLang.Get("UI.Back"), Btn(0, 2), m, true);
                    BigButton("join", Lang.Get("menu.join.button"), Btn(1, 2), m, canJoin);
                    break;
                case Page.Characters:
                    Title(Lang.Get("menu.char.title"), x0);
                    List(_chars.Count, _charSel, i => _chars[i].Name, i => CharDetail(_chars[i]), Lang.Get("menu.char.empty"), inner, m, CharIcon);
                    BigButton("back", TerraLang.Get("UI.Back"), Btn(0, 2), m, true);
                    BigButton("new", Lang.Get("menu.new"), Btn(1, 2), m, true);
                    break;
                case Page.Worlds:
                    Title(Lang.Get("menu.world.title", "name", Char?.Name), x0);
                    List(_worlds.Count, _worldSel, i => _worlds[i].Name, i => WorldDetail(_worlds[i]), Lang.Get("menu.world.empty"), inner, m);
                    BigButton("back", TerraLang.Get("UI.Back"), Btn(0, 2), m, true);
                    BigButton("new", Lang.Get("menu.new"), Btn(1, 2), m, true);
                    break;
                case Page.ConfirmDelete:
                    Title(Lang.Get("menu.delete.title"), x0);
                    string ask = _deleteFrom == Page.Characters ? Lang.Get("menu.delete.askChar", "name", Char?.Name) : Lang.Get("menu.delete.askWorld", "name", World?.Name);
                    _ui.Text("ask", ask, TerraFontId.MouseText, inner.center.x, inner.center.y + TextDrop, 0.5f, 0.5f, MenuText.Fit(ask, 1f, inner.width - 40f), Color.white);
                    BigButton("cancel", Lang.Get("menu.cancel"), Btn(0, 2), m, true);
                    BigButton("confirm", Lang.Get("menu.delete.confirm"), Btn(1, 2), m, true, Danger);
                    break;
                case Page.Loading:
                    Title(Lang.Get("menu.loading.title"), x0);
                    _ui.Text("loading", Lang.Get("menu.loading.text"), TerraFontId.MouseText, inner.center.x, inner.center.y + TextDrop, 0.5f, 0.5f, 1f, Color.white);
                    break;
            }

            _ui.End();

            if (_ui.Hover != null && _ui.Hover != _lastHover) TerraMenu.Play(SoundID.MENU_Button_Select_Mouse);
            _lastHover = _ui.Hover;
            HandleInput();
        }

        private void HandleInput()
        {
            if (_page == Page.Loading) return;
            string click = MenuInput.Clicked() ? _ui.Hover : null;
            if (Input.GetKeyDown(KeyCode.Escape)) click = _page == Page.ConfirmDelete ? "cancel" : "back";
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
                click = _page == Page.ConfirmDelete ? "confirm" : _page == Page.Mode ? "single" : _page == Page.Join ? "join" : "next";
            else if (_page == Page.Characters || _page == Page.Worlds)
            {
                int n = _page == Page.Characters ? _chars.Count : _worlds.Count;
                int sel = _page == Page.Characters ? _charSel : _worldSel;
                int to = Input.GetKeyDown(KeyCode.DownArrow) ? Mathf.Min(n - 1, sel + 1) : Input.GetKeyDown(KeyCode.UpArrow) ? Mathf.Max(0, sel - 1) : -1;
                if (to >= 0 && to != sel)
                {
                    if (_page == Page.Characters) _charSel = to; else _worldSel = to;
                    TerraMenu.Play(SoundID.MENU_Button_Select_Mouse);
                }
                if (Input.GetKeyDown(KeyCode.Delete) && sel >= 0) click = "del:" + sel;
                float wheel = Input.GetAxis("Mouse ScrollWheel");
                if (wheel != 0f) _scroll = Mathf.Clamp(_scroll + (wheel < 0f ? 1 : -1), 0, Mathf.Max(0, n - 1));
            }
            if (click != null) Activate(click);
        }

        private static int Index(string id, string prefix) => id.StartsWith(prefix) ? int.Parse(id.Substring(prefix.Length)) : -1;

        private void Activate(string id)
        {
            switch (_page)
            {
                case Page.Mode:
                    if (id == "back") TerraMenu.Back();
                    else if (id == "single") Go(Page.Characters);
                    else if (id == "multi" && RwTerraria.Online.OnlineModule.Available) TerraMenu.Multiplayer();
                    break;
                case Page.Join:
                    if (id == "back") Go(Page.Characters);
                    else if (id == "join" && Char != null && RwTerraria.Online.OnlineModule.CanJoin)
                    {
                        _page = Page.Loading;
                        TerraMenu.Start(Char, RwTerraria.Online.OnlineModule.HostWorld());
                    }
                    break;
                case Page.Characters:
                    if (Index(id, "row:") >= 0) _charSel = Index(id, "row:");
                    if (Index(id, "del:") >= 0) _charSel = Index(id, "del:");
                    if (id == "back" && TerraMenu.Online) TerraMenu.Back();
                    else if (id == "back") Go(Page.Mode);
                    else if (id == "new") TerraMenu.OpenCharacterView();
                    else if (id.StartsWith("del:") && Char != null) { _deleteFrom = Page.Characters; Go(Page.ConfirmDelete); }
                    else if ((id.StartsWith("row:") || id == "next") && Char != null && !Char.Broken && !SaveVersion.TooNew(Char.SavedBy))
                    {
                        if (!RwTerraria.Online.OnlineModule.IsHost) { Go(Page.Join); break; }
                        _worldSel = _worlds.Count > 0 ? Mathf.Max(0, _worldSel) : -1;
                        Go(Page.Worlds);
                    }
                    break;
                case Page.Worlds:
                    if (Index(id, "row:") >= 0) _worldSel = Index(id, "row:");
                    if (Index(id, "del:") >= 0) _worldSel = Index(id, "del:");
                    if (id == "back") Go(Page.Characters);
                    else if (id == "new") TerraMenu.OpenWorldView();
                    else if (id.StartsWith("del:") && World != null) { _deleteFrom = Page.Worlds; Go(Page.ConfirmDelete); }
                    else if ((id.StartsWith("row:") || id == "next") && World?.Ended != null) { Click(); TerraMenu.ShowStats(World); }
                    else if ((id.StartsWith("row:") || id == "next") && World != null && Char != null && !World.Broken && !World.TooNew)
                    {
                        _page = Page.Loading;
                        TerraMenu.Start(Char, World);
                    }
                    break;
                case Page.ConfirmDelete:
                    if (id == "cancel") Go(_deleteFrom);
                    else if (id == "confirm")
                    {
                        if (_deleteFrom == Page.Characters && Char != null)
                        {
                            CharacterStore.Delete(Char);
                            _chars = CharacterStore.List();
                            _charSel = Mathf.Min(_charSel, _chars.Count - 1);
                        }
                        else if (World != null)
                        {
                            WorldStore.Delete(World);
                            _worlds = WorldStore.List();
                            _worldSel = Mathf.Min(_worldSel, _worlds.Count - 1);
                        }
                        Log.Info($"terraria menu: deleted from {_deleteFrom}");
                        Go(_deleteFrom);
                    }
                    break;
            }
        }

        private void Go(Page p)
        {
            _page = p;
            _scroll = 0;
            Click();
        }

        private static void Click() => TerraMenu.Play(SoundID.MENU_Button_Standard_Button_Pressed);

        private static string CharDetail(CharacterData c) => c.Broken ? Lang.Get("menu.broken.detail") : SaveVersion.TooNew(c.SavedBy) ? TooNew(c.SavedBy) :
            Lang.Get("menu.char.stats", "life", c.MaxLife, "mana", c.MaxMana) + (c.LastPlayed > DateTime.MinValue ? $"  ·  {c.LastPlayed:yyyy-MM-dd HH:mm}" : "");

        // 比当前 mod 新的存档不能进入，也不会被写回
        private static string TooNew(string v) => Lang.Get("menu.tooNew", "save", v, "current", SaveVersion.Stamp);

        private static string WorldDetail(WorldInfo w)
        {
            if (w.Broken) return Lang.Get("menu.broken.detail");
            if (w.TooNew) return TooNew(SaveVersion.Newer(w.SavedBy, w.SavNewest));
            if (w.Ended != null) return Lang.Get("menu.world.ended", "cycle", w.Cycle);
            WorldChoice o = w.Options;
            string diff = Lang.Get(o.Difficulty == Difficulty.Expert ? "menu.world.expert" : o.Difficulty == Difficulty.Master ? "menu.world.master" : "menu.world.classic");
            string route = Lang.Get(o.HardmodeRoute == HardmodeRoute.Palladium ? "menu.world.palladium" : "menu.world.cobalt");
            string progress = w.HasSave ? Lang.Get("menu.world.progress", "stage", w.Tier, "cycle", w.Cycle) : Lang.Get("menu.world.notStarted");
            return $"{diff} · {route}  ·  {progress}";
        }

        private void Title(string text, float x0) => _ui.Text("title", text, TerraFontId.MouseText, x0 + PW / 2f, Mathf.Round(Ui.H / 2f - PH / 2f), 0.5f, 0f, 1f, Color.white);

        private void CharIcon(int i, Rect r, bool hover)
        {
            CharacterData c = _chars[i];
            Ui.Put(_ui.Sprite("row:" + i + "#back"), "Images/UI/PlayerBackground", r.x, r.y, 1f, Color.white);
            if (c.Broken) return;
            if (!_invs.TryGetValue(c.Id, out Items.PlayerInventory inv)) _invs[c.Id] = inv = c.Inventory != null ? Items.InventorySave.Decode(c.Inventory) : null;
            int Slot(int k, Func<ItemDef, int> slot) => inv?.Armor[k]?.Def is ItemDef d ? Mathf.Max(0, slot(d)) : 0;
            var armor = new PlayerSys.ArmorLook { Head = Slot(0, d => d.HeadSlot), Body = Slot(1, d => d.BodySlot), Legs = Slot(2, d => d.LegSlot) }.Matched(c.Look.Male);
            var accs = new List<ItemDef>();
            if (inv != null) foreach (Items.ItemStack s in inv.Accessories) accs.Add(s?.Def);
            PlayerPreview.Body(_ui.Sprite("row:" + i + "#body"), "row" + (i - _scroll), c.Look, armor, PlayerSys.AccessoryLook.Preview(armor, accs), hover, _time, r.x + 10f, r.y - 2f, 1f, false);
        }

        private void List(int n, int sel, Func<int, string> name, Func<int, string> detail, string empty, Rect inner, Vector2 m, Action<int, Rect, bool> icon = null)
        {
            if (n == 0)
            {
                _ui.Text("empty", empty, TerraFontId.MouseText, inner.center.x, inner.center.y + TextDrop, 0.5f, 0.5f, 0.9f, Detail);
                return;
            }
            int visible = Mathf.Max(1, (int)((inner.height - 16f) / (RowH + RowGap)));
            if (sel >= 0 && sel < _scroll) _scroll = sel;
            if (sel >= _scroll + visible) _scroll = sel - visible + 1;
            _scroll = Mathf.Clamp(_scroll, 0, Mathf.Max(0, n - visible));
            for (int k = 0; k < visible && _scroll + k < n; k++)
            {
                int i = _scroll + k;
                string id = "row:" + i;
                var r = new Rect(inner.x + 12f, inner.y + 10f + k * (RowH + RowGap), inner.width - 24f, RowH);
                var del = new Rect(r.xMax - 40f, r.center.y - 14f, 28f, 28f);
                _ui.Hit("del:" + i, del, m);
                _ui.Hit(id, r, m);
                SlicedView[] box = _ui.Boxes(id, 3);
                box[0].Draw("Images/UI/CharCreation/PanelGrayscale", 10, r.x, r.y, r.width, r.height, RowBase);
                if (i == sel) box[1].Draw("Images/UI/CharCreation/CategoryPanelHighlight", 10, r.x + 5f, r.y + 5f, r.width - 10f, r.height - 10f, RowLight);
                else box[1].Hide();
                if (_ui.Hover == id || _ui.Hover == "del:" + i) box[2].Draw("Images/UI/CharCreation/CategoryPanelBorder", 10, r.x, r.y, r.width, r.height, Color.white);
                else box[2].Hide();
                bool rowHover = _ui.Hover == id || _ui.Hover == "del:" + i;
                icon?.Invoke(i, new Rect(r.x + 4f, r.y + 1f, 59f, 58f), rowHover);
                float tx = r.x + (icon != null ? 76f : 16f);
                _ui.Text(id + "#name", name(i), TerraFontId.MouseText, tx, r.y + 8f, 0f, 0f, 1f, Color.white);
                string d = detail(i);
                _ui.Text(id + "#detail", d, TerraFontId.MouseText, tx, r.y + 34f, 0f, 0f, MenuText.Fit(d, 0.75f, r.xMax - 84f - tx), Detail);
                Icon(id + "#play", "Images/UI/ButtonPlay", new Rect(del.x - 36f, del.y, del.width, del.height), _ui.Hover == id ? 1f : rowHover ? 0.8f : 0.5f);
                Icon(id + "#del", "Images/UI/ButtonDelete", del, _ui.Hover == "del:" + i ? 1f : rowHover ? 0.8f : 0.5f);
            }
            if (n > visible) _ui.Text("more", $"{_scroll + 1}-{Mathf.Min(n, _scroll + visible)} / {n}", TerraFontId.MouseText, inner.xMax - 12f, inner.yMax - 6f, 1f, 1f, 0.7f, Detail);
        }

        private void BigButton(string id, string label, Rect r, Vector2 m, bool enabled, Color? hoverText = null)
        {
            if (enabled) _ui.Hit(id, r, m);
            else _ui.Place(id, r);
            bool hov = enabled && _ui.Hover == id;
            SlicedView[] box = _ui.Boxes(id, 2);
            box[0].Draw("Images/UI/PanelBackground", 12, r.x, r.y, r.width, r.height, !enabled ? BigOff : hov ? BigHover : BigBack);
            box[1].Draw("Images/UI/PanelBorder", 12, r.x, r.y, r.width, r.height, hov ? Favorite : Color.black);
            Color tc = !enabled ? new Color(0.6f, 0.6f, 0.6f) : hov && hoverText.HasValue ? hoverText.Value : Color.white;
            _ui.Text(id, label, TerraFontId.MouseText, r.center.x, r.center.y + TextDrop, 0.5f, 0.5f, 1f, tc);
        }

        private void Icon(string id, string tex, Rect r, float alpha)
        {
            FSprite s = _ui.Sprite(id);
            Vector2 size = Textures.Size(tex);
            Ui.Put(s, tex, r.center.x - size.x / 2f, r.center.y - size.y / 2f, 1f, new Color(1f, 1f, 1f, alpha));
        }
    }
}
