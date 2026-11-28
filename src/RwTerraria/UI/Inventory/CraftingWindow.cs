using System.Collections.Generic;
using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 现代合成窗口：打开期间做不了的配方变灰留在原位，换筛选、搜索或重开才重排。
    internal sealed class CraftingWindow
    {
        private const float X0 = 20f, Y0 = 312f, W = 490f, PanelTop = 38f, Pad = 12f, PadRight = 8f, Cell = 44f, GridScale = 0.84615386f, SlotScale = 0.85f;
        private const int Filters = 11, TabW = 40;
        private static readonly int[] TabIcon = { 0, 2, 8, 4, 7, 1, 9, 3, 6, 10, 5 };
        private static readonly string[] TabName = { "TabWeapons", "TabArmor", "TabVanity", "TabBlocks", "TabFurniture", "TabAccessories", "TabAccessoriesMisc", "TabConsumables", "TabTools", "TabMaterials", "TabMisc" };
        private static readonly HashSet<int> ToolIds = new HashSet<int> { 213, 5295, 509, 850, 851, 3612, 3625, 3611, 510, 849, 3620, 1071, 1543, 1072, 1544, 1100, 1545, 50, 3199, 3124,
            5358, 5359, 5360, 5361, 5437, 1326, 5335, 3384, 4263, 4819, 4262, 946, 4707, 205, 206, 207, 1128, 3031, 4820, 5302, 5364, 4460, 4608, 4872, 3032, 5303, 5304, 1991, 4821, 3183, 779, 5134, 1299, 4711, 4049, 114, 5667 };
        private const string SearchButton = "Images/UI/Bestiary/Button_Search_2";
        private static Color SlotBack => Cyan(new Color(16f / 255f, 36f / 255f, 56f / 255f, 180f / 255f), 0.9f);
        private bool _searchBtnHover;
        private static readonly Color Missing = new Color32(255, 140, 160, 255), Enough = new Color32(144, 238, 144, 255), Disabled = new Color32(160, 160, 160, 255);

        internal static bool Visible;
        internal static RecipeFilter Filter;
        private static bool _openedWithoutFilter, _filterChanged;

        private readonly UiPool _ui;
        private readonly FContainer _back, _icons, _text;
        private readonly List<SlotView> _grid = new List<SlotView>();
        private readonly SlotView _result;
        private readonly SlotView[] _materials = new SlotView[15];
        private readonly List<Recipe> _entries = new List<Recipe>(), _shown = new List<Recipe>();
        private Recipe _selected, _hovered;
        private int _tab = -1, _tabHover = -1;
        private float _scroll;
        private bool _dragging, _barHover, _cancelHover;
        private float _dragOffset;
        private TextInput _search;
        internal bool Searching => _search != null;
        private string _query = "";
        private int _guideType = -1;
        internal string MissingLine;
        internal static string TestQuery;

        internal CraftingWindow(FContainer back, FContainer icons, FContainer text)
        {
            var layer = new FContainer();
            back.AddChildAtIndex(layer, 0);
            _ui = new UiPool(layer, true, text);
            _back = back;
            _icons = icons;
            _text = text;
            _result = new SlotView(back, icons, text);
            for (int i = 0; i < _materials.Length; i++) _materials[i] = new SlotView(back, icons, text);
        }

        private static float H => Ui.H - 350f;
        private static Rect Inner => new Rect(X0 + Pad, Y0 + PanelTop + Pad, W - Pad - PadRight, H - PanelTop - Pad * 2f);
        private static Vector2 CraftAt => new Vector2(X0 + 24f, Y0 + 73f);
        internal static Vector2 GuideSlotAt => CraftAt + new Vector2(0f, 58f);
        internal static Vector2 TogglePos => new Vector2(42f, 285f);
        private Rect GridArea(CraftingPanel p)
        {
            Rect r = Inner;
            float top = r.y + (CraftingPanel.InGuide ? 130f : 77f);
            return new Rect(r.x, top, r.width, r.yMax - top);
        }
        private static Rect ListRect(Rect area) => new Rect(area.x, area.y + 7f, area.width - 20f, area.height - 7f);
        private static Rect BarRect(Rect area) => new Rect(area.xMax - 20f, area.y + 4f + 11f, 20f, area.height - 8f - 11f);

        internal static void Open(bool quiet = false, RecipeFilter filter = null)
        {
            if (Visible) return;
            Visible = true;
            CraftingPanel.BigList = false;
            Filter = filter;
            _openedWithoutFilter = filter == null;
            if (!quiet) TerraSound.PlayUi(TerraSoundID.MenuOpen);
            TerraHud.Current?.CraftWindowOpened();
        }

        internal static void Close(bool quiet = false)
        {
            if (!Visible) return;
            Visible = false;
            Filter = null;
            if (!quiet) TerraSound.PlayUi(TerraSoundID.MenuClose);
        }

        internal static void OpenCloseFilter(RecipeFilter f)
        {
            if (!Visible) { Open(false, f); return; }
            if (Filter == null || !Filter.Matches(f))
            {
                if (CraftingPanel.InGuide && TerraHud.Current?.Player is Player p) NpcUi.Close(p, false);
                TerraSound.PlayUi(TerraSoundID.MenuTick);
                Filter = f;
                _filterChanged = true;
            }
            else if (_openedWithoutFilter) { TerraSound.PlayUi(TerraSoundID.MenuTick); Filter = null; _filterChanged = true; }
            else Close();
        }

        internal void Reset(CraftingPanel p)
        {
            _entries.Clear();
            _shown.Clear();
            _guideType = p.Guide?.Type ?? -1;
        }

        internal void OnOpen(CraftingPanel p)
        {
            _selected = p.FocusRecipe;
            _tab = -1;
            _query = "";
            EndSearch();
            Reset(p);
        }

        private static bool FitsTab(int tab, ItemDef d)
        {
            if (tab == 10)
            {
                for (int t = 0; t < 10; t++) if (FitsTab(t, d)) return false;
                return true;
            }
            bool armor = d.HeadSlot != -1 || d.BodySlot != -1 || d.LegSlot != -1;
            bool misc = d.MountType != -1 || PlayerInventory.MiscSlotFor(d) >= 0 || Projectiles.GrappleSpec.IsHook(d);
            switch (tab)
            {
                case 0: return d.Damage > 0;
                case 1: return armor && !d.Vanity;
                case 2: return armor && d.Vanity;
                case 3: return d.CreateWall != -1 || d.TileWand != -1 || d.CreateTile != -1 && !(TileProps.Get(d.CreateTile)?.FrameImportant ?? false);
                case 4: return d.CreateTile != -1 && (TileProps.Get(d.CreateTile)?.FrameImportant ?? false);
                case 5: return !misc && d.Accessory;
                case 6: return misc;
                case 7: return d.Type == 267 || d.Type == 1307 || d.Consumable && d.CreateTile == -1 && d.CreateWall == -1 && d.TileWand == -1;
                case 8: return d.Pick > 0 || d.Axe > 0 || d.Hammer > 0 || d.FishingPole > 0 || d.TileWand != -1 || ToolIds.Contains(d.Type);
                case 9: return d.Material;
            }
            return true;
        }

        private bool FitsSearch(Recipe r, Player player)
        {
            if (_query.Length == 0) return true;
            foreach (TipLine l in ItemTooltip.Lines(new ItemStack(r.Item), null, player, false))
                if (l.Text != null && l.Text.IndexOf(_query, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private bool Fits(Recipe r, Player player)
        {
            ItemDef d = ItemDef.Get(r.Item);
            if (d == null) return false;
            if (_tab >= 0 && !FitsTab(_tab, d)) return false;
            if (Filter != null && !Filter.Accepts(r)) return false;
            return FitsSearch(r, player);
        }

        private void Sync(CraftingPanel p, Player player)
        {
            if ((p.Guide?.Type ?? -1) != _guideType || _filterChanged) { Reset(p); _filterChanged = false; }
            foreach (Recipe r in p.Available)
            {
                if (CraftingPanel.InGuide && p.Guide == null) break;
                if (_entries.Contains(r)) continue;
                _entries.Add(r);
                if (Fits(r, player)) _shown.Add(r);
            }
            if (_selected != null && Filter != null && !Filter.Accepts(_selected)) _selected = null;
            if (_selected != null && !_entries.Contains(_selected)) _selected = null;
            if (_selected != null && p.Available.IndexOf(_selected) is int ai && ai >= 0) p.FocusOn(ai);
        }

        internal void ClearHover()
        {
            _hovered = null;
            MissingLine = null;
        }

        private int PerLine(Rect list) => Mathf.Max(1, (int)(list.width / Cell));

        private float ContentH(Rect list) => Mathf.Ceil(_shown.Count / (float)PerLine(list)) * Cell;

        private static bool RowShown(Rect list, float y) => y + Cell > list.y && y < list.yMax;

        internal void Frame(CraftingPanel p, PlayerInventory inv, CraftEnv env, Vector2 m, int wheel, bool left, bool right, bool leftClick, bool rightClick)
        {
            Player player = TerraHud.Current?.Player;
            if (Filter != null && !Filter.CanRemainOpen(env)) { Close(); return; }
            Sync(p, player);
            ClearHover();
            Rect area = GridArea(p), list = ListRect(area), bar = BarRect(area);
            bool inWindow = Ui.In(m, X0, Y0, W, H) || Ui.In(m, TogglePos.x - 15f, TogglePos.y - 15f, 70f, 30f);
            if (inWindow) p.Hovering = true;

            Rect cancel = CancelRect(), searchBox = SearchRect();
            bool cancelHover = Ui.In(m, cancel.x, cancel.y, cancel.width, cancel.height);
            if (cancelHover && !_cancelHover) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _cancelHover = cancelHover;
            bool searchBtnHover = Ui.In(m, searchBox.x, searchBox.y, Textures.Size(SearchButton).x, searchBox.height);
            if (searchBtnHover && !_searchBtnHover) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _searchBtnHover = searchBtnHover;
            if (TestQuery != null) { _query = TestQuery; TestQuery = null; Reset(p); Sync(p, player); }
            if (_search != null)
            {
                _search.Update();
                if (_search.Text != _query) { _query = _search.Text; Reset(p); Sync(p, player); }
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Escape)) EndSearch();
            }
            if (leftClick && cancelHover)
            {
                if (_query.Length > 0) { _query = ""; if (_search != null) _search.Text = ""; Reset(p); Sync(p, player); TerraSound.PlayUi(TerraSoundID.MenuClose); }
                else TerraSound.PlayUi(TerraSoundID.MenuTick);
                return;
            }
            bool inBox = Ui.In(m, searchBox.x, searchBox.y, searchBox.width, searchBox.height);
            if (rightClick && inBox)
            {
                _query = "";
                if (_search == null) { _search = new TextInput { MaxLength = 50 }; }
                _search.Text = "";
                Reset(p);
                Sync(p, player);
                return;
            }
            if (leftClick && inBox)
            {
                if (_search == null) { _search = new TextInput { Text = _query, MaxLength = 50 }; }
                else EndSearch();
                return;
            }
            if ((leftClick || rightClick) && _search != null) EndSearch();

            int tabHover = -1;
            for (int t = 0; t < Filters; t++) if (Ui.In(m, TabX(t), Y0 + 4f, TabW, TabH)) tabHover = t;
            if (tabHover >= 0 && tabHover != _tabHover) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _tabHover = tabHover;
            if (tabHover >= 0)
            {
                p.Tip = TerraLang.Get("CreativePowers." + TabName[tabHover]);
                if (leftClick) { _tab = _tab == tabHover ? -1 : tabHover; Reset(p); Sync(p, player); }
                return;
            }

            float maxScroll = Mathf.Max(0f, ContentH(list) - list.height);
            if (wheel != 0 && Ui.In(m, area.x, area.y, area.width, area.height)) _scroll -= wheel * 120f;
            Rect handle = Handle(bar, list);
            bool barHover = maxScroll > 0f && Ui.In(m, handle.x, handle.y, handle.width, handle.height);
            if (barHover && !_barHover) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _barHover = barHover;
            if (!left) _dragging = false;
            if (leftClick && maxScroll > 0f && Ui.In(m, bar.x, bar.y, bar.width, bar.height))
            {
                if (barHover) { _dragging = true; _dragOffset = m.y - handle.y; }
                else _scroll = (m.y - Track(bar).y - handle.height / 2f) / Track(bar).height * ContentH(list);
            }
            if (_dragging) _scroll = (m.y - Track(bar).y - _dragOffset) / Track(bar).height * ContentH(list);
            _scroll = Mathf.Clamp(_scroll, 0f, maxScroll);

            if (Ui.In(m, list.x, list.y, list.width, list.height))
            {
                int per = PerLine(list);
                float sx = list.center.x - Cell * per / 2f;
                int col = Mathf.FloorToInt((m.x - sx) / Cell), row = Mathf.FloorToInt((m.y - list.y + _scroll) / Cell), i = row * per + col;
                if (col >= 0 && col < per && i >= 0 && i < _shown.Count && RowShown(list, list.y + row * Cell - _scroll)) { HandleSlot(p, inv, env, _shown[i], left, right, leftClick || rightClick); return; }
            }

            Recipe show = _selected;
            if (show != null)
            {
                Vector2 c = CraftAt;
                if (Ui.In(m, c.x, c.y, 52f, 52f)) { HandleSlot(p, inv, env, show, left, right, leftClick || rightClick); return; }
                float ms = MaterialScale(show);
                for (int j = 0; j < show.Req.Count && j < _materials.Length; j++)
                {
                    Vector2 at = MaterialAt(j, ms);
                    if (!Ui.In(m, at.x, at.y, 52f * 0.7f * ms, 52f * 0.7f * ms)) continue;
                    Ingredient q = show.Req[j];
                    p.HoverItem = new ItemStack(q.DisplayItem, q.Stack);
                    p.HoverName = (q.IsGroup ? q.Group?.Text : null) ?? UiStrings.Name(p.HoverItem);
                    if (q.Stack > 1) p.HoverName += " (" + q.Stack + ")";
                    return;
                }
            }
            p.ReleaseCheck(left, right);
        }

        private void HandleSlot(CraftingPanel p, PlayerInventory inv, CraftEnv env, Recipe r, bool left, bool right, bool click)
        {
            _hovered = r;
            int ai = p.Available.IndexOf(r);
            if (ai >= 0 && _selected == r && !CraftingPanel.InGuide) { p.HoverRecipe(inv, ai, left, right, click); return; }
            p.Hovering = true;
            p.HoverItem = new ItemStack(r.Item, r.Stack);
            int shown = r.Stack * (TerraInput.HeldRaw(TerraAction.QuickMove) ? Mathf.Clamp((ItemDef.Get(r.Item)?.MaxStack ?? 9999) / r.Stack, 1, 10) : 1);
            p.HoverName = UiStrings.Name(p.HoverItem) + (shown > 1 ? " (" + shown + ")" : "");
            if (ai < 0) MissingLine = Reason(r, env);
            if (click && _selected != r)
            {
                _selected = r;
                if (ai >= 0) p.FocusOn(ai);
                StackSplit.Split = 15;
                p.PreventCraft();
                TerraSound.PlayUi(TerraSoundID.MenuTick);
            }
            p.ReleaseCheck(left, right);
        }

        private static string Reason(Recipe r, CraftEnv env)
        {
            var miss = new List<string>();
            if (r.Tile >= 0 && !env.AdjTile.Contains(r.Tile)) miss.Add(NpcHud.TileName(r.Tile));
            if (r.NeedWater && !env.Water) miss.Add(TerraLang.Interface(53));
            if (r.NeedHoney && !env.Honey) miss.Add(TerraLang.Interface(58));
            if (r.NeedLava && !env.Lava) miss.Add(TerraLang.Interface(56));
            if (r.NeedSnow && !env.Snow) miss.Add(TerraLang.Interface(123));
            if (r.NeedGraveyard && !env.Graveyard) miss.Add(TerraLang.Interface(124));
            if (r.NeedTorchGod && !env.TorchGod) miss.Add(TerraLang.Interface(125));
            return miss.Count > 0 ? TerraLang.Interface(22) + " " + string.Join(", ", miss.ToArray()) : TerraLang.Get("GameUI.NotEnoughMaterials");
        }

        private void EndSearch()
        {
            if (_search == null) return;
            _search = null;
            TextInput.Release();
        }

        private static float TabH => Textures.Size("Images/UI/Creative/Infinite_Tabs_B_2").y / 4f - 2f;
        private static float TabX(int t) => X0 + (W - TabW * Filters) / 2f + t * TabW;
        private static float MaterialScale(Recipe r) => Mathf.Min(11f / Mathf.Max(1, r.Req.Count), 1f);
        private static Vector2 MaterialAt(int j, float ms) => CraftAt + new Vector2(72f, 22f) + new Vector2(j * 34f, -16f) * ms;

        private Rect SearchRect()
        {
            Rect r = Inner;
            float titleW = _ui.RectOf("title")?.width ?? 60f;
            float w = r.width - titleW - 10f;
            return new Rect(r.xMax - w, r.y - 4f, w, 24f);
        }

        private Rect CancelRect()
        {
            Rect s = SearchRect();
            Vector2 size = Textures.Size("Images/UI/SearchCancel");
            return new Rect(s.xMax - 2f - size.x - 4f, s.center.y - size.y / 2f, size.x, size.y);
        }

        private static Rect Track(Rect bar) => new Rect(bar.x, bar.y + 5f, bar.width, bar.height - 10f);

        private Rect Handle(Rect bar, Rect list)
        {
            Rect t = Track(bar);
            float content = Mathf.Max(ContentH(list), list.height);
            return new Rect(t.x, t.y + t.height * (_scroll / content) - 3f, 20f, t.height * (list.height / content) + 7f);
        }

        internal void Draw(CraftingPanel p, int mouseText)
        {
            Player player = TerraHud.Current?.Player;
            _ui.Begin();
            Rect area = GridArea(p), list = ListRect(area), bar = BarRect(area), inner = Inner;

            string tabs = "Images/UI/Creative/Infinite_Tabs_B_2", icons = "Images/UI/Creative/Infinite_Icons";
            Vector2 ts = Textures.Size(tabs), isz = Textures.Size(icons);
            int fw = (int)ts.x / 2, fh = (int)ts.y / 4, iw = (int)isz.x / Filters;
            for (int t = 0; t < Filters; t++)
            {
                bool on = _tab == t, hover = _tabHover == t;
                int frameX = on ? 1 : 0, frameY = (on ? 2 : 0) + (hover ? 1 : 0);
                Ui.Stretch(_ui.Sprite("tab" + t), Textures.Part(tabs, frameX * fw, frameY * fh, fw - 2, fh - 2), TabX(t), Y0 + 4f, fw - 2, fh - 2, Color.white);
                Ui.Stretch(_ui.Sprite("icon" + t), Textures.Part(icons, TabIcon[t] * iw, 0, iw - 2, (int)isz.y), TabX(t) + 6f, Y0 + 4f + (fh - 2 - isz.y) / 2f, iw - 2, isz.y, on ? Color.white : new Color(1f, 1f, 1f, 0.5f));
            }

            float py = Y0 + PanelTop, ph = H - PanelTop;
            SlicedView[] panel = _ui.Boxes("panel", 2);
            panel[0].Draw("Images/UI/PanelBackground", 12, X0, py, W, ph, Cyan(new Color(63f / 255f, 82f / 255f, 151f / 255f, 1f), 0.7f * 0.8f));
            panel[1].Draw("Images/UI/PanelBorder", 12, X0, py, W, ph, new Color(0f, 0f, 0f, 0.8f));
            float tip = mouseText / 255f;
            _ui.Place("title", _ui.Text("title", Filter != null ? Filter.Title : TerraLang.Interface(25), TerraFontId.MouseText, inner.x - 1f, inner.y - 2f, 0f, 0f, 1f, Color.white));

            Rect s = SearchRect();
            string btn = SearchButton;
            Vector2 bs = Textures.Size(btn);
            Ui.Put(_ui.Sprite("searchBtn"), btn, s.x, s.center.y - bs.y / 2f, 1f, Color.white);
            Rect box = new Rect(s.x + bs.x + 3f, s.y, s.width - bs.x - 3f - 3f, s.height);
            SlicedView[] sb = _ui.Boxes("search", 2);
            Color boxColor = Cyan(new Color(35f / 255f, 40f / 255f, 83f / 255f, 1f), 1f);
            sb[0].Draw("Images/UI/PanelBackground", 12, box.x, box.y, box.width, box.height, boxColor);
            sb[1].Draw("Images/UI/PanelBorder", 12, box.x, box.y, box.width, box.height, _search != null ? new Color(1f, 231f / 255f, 69f / 255f) : boxColor);
            string shown = _search != null ? _search.Display(Time.realtimeSinceStartup) : _query.Length > 0 ? _query : TerraLang.Get("UI.PlayerNameSlot");
            _ui.Text("query", shown, TerraFontId.MouseText, box.x + 8f, box.center.y, 0f, 0.5f, 0.8f, _search == null && _query.Length == 0 ? Color.gray : Color.white, box.width - 30f);
            Rect cancel = CancelRect();
            Ui.Put(_ui.Sprite("cancel"), "Images/UI/SearchCancel", cancel.x, cancel.y, 1f, _cancelHover ? Color.white : new Color(1f, 1f, 1f, 0.7f));

            SlicedView[] sep = _ui.Boxes("sep", 1);
            sep[0].Draw("Images/UI/CharCreation/Separator1", 2, area.x + 4f, area.y, area.width - 8f, Textures.Size("Images/UI/CharCreation/Separator1").y, Cyan(new Color(89f / 255f, 116f / 255f, 213f / 255f, 1f), 0.9f));
            int per = PerLine(list), n = 0;
            float sx = list.center.x - Cell * per / 2f;
            Color slotBack = SlotBack;
            for (int i = 0; i < _shown.Count; i++)
            {
                float y = list.y + i / per * Cell - _scroll;
                if (!RowShown(list, y)) continue;
                if (n == _grid.Count) _grid.Add(new SlotView(_back, _icons, _text));
                Recipe r = _shown[i];
                bool available = p.Available.Contains(r);
                float x = sx + i % per * Cell;
                _grid[n].Draw(x, y, GridScale, "Images/Inventory_Back18", available ? slotBack : slotBack * Disabled, new ItemStack(r.Item, r.Stack), 1f, null, null, available ? (Color?)null : Disabled, list);
                _grid[n].Number(null, 0f, 0f, 1f, Color.white);
                if (r == _selected) { Vector2 ss = Textures.Size("Images/Inventory_Back24"); Ui.PutClipped(_ui.Sprite("sel" + n), "Images/Inventory_Back24", 0, 0, (int)ss.x, (int)ss.y, x, y, GridScale, Ui.Pm(220f, 220f, 220f, 220f), list); }
                n++;
            }
            for (; n < _grid.Count; n++) _grid[n].Hide();
            float maxScroll = ContentH(list) - list.height;
            if (maxScroll > 0f)
            {
                _ui.Bar("bar", "Images/UI/Scrollbar2", bar, Color.white);
                _ui.Bar("handle", "Images/UI/ScrollbarInner", Handle(bar, list), new Color(1f, 1f, 1f, _dragging || _barHover ? 1f : 0.85f));
            }

            Recipe show = _hovered ?? _selected;
            int k = 0;
            if (show != null)
            {
                Vector2 c = CraftAt;
                bool available = p.Available.Contains(show);
                _result.Draw(c.x, c.y, SlotScale, "Images/Inventory_Back18", available ? SlotBack : SlotBack * Disabled, new ItemStack(show.Item, show.Stack), 1f, null, null, available ? (Color?)null : Disabled);
                _result.Number(null, 0f, 0f, 1f, Color.white);
                Ui.Put(_ui.Sprite("arrow"), "Images/UI/Craft", c.x + 47f, c.y + 13f, 0.8f, Color.white);
                Dictionary<int, int> owned = Recipe.Owned(TerraHud.Current?.Inv, player);
                float ms = MaterialScale(show);
                bool guide = CraftingPanel.InGuide;
                for (; k < show.Req.Count && k < _materials.Length; k++)
                {
                    Ingredient q = show.Req[k];
                    owned.TryGetValue(q.Id, out int have);
                    bool enough = guide || have >= q.Stack;
                    Vector2 at = MaterialAt(k, ms);
                    _materials[k].Draw(at.x, at.y, SlotScale * 0.7f * ms, "Images/Inventory_Back18", enough ? SlotBack : SlotBack * Disabled, new ItemStack(q.DisplayItem, q.Stack), 1f, null, null, enough ? (Color?)null : Disabled);
                    _materials[k].Number(null, 0f, 0f, 1f, Color.white);
                    if (!guide) _ui.Text("own" + k, have > 999 ? "999+" : have.ToString(), TerraFontId.ItemStack, at.x + 3f * ms, at.y + 32f * ms, 0f, 0f, 0.8f * ms, enough ? Enough : Missing);
                }
                if (guide) _ui.Text("guideNeed", TerraLang.Interface(22) + " " + NpcHud.Requirements(show), TerraFontId.MouseText, c.x + 52f, c.y + 36f, 0f, 0f, 1f, Color.white);
            }
            else _result.Hide();
            for (; k < _materials.Length; k++) _materials[k].Hide();
            if (CraftingPanel.InGuide)
            {
                ItemStack g = NpcUi.GuideItem;
                Vector2 gs = GuideSlotAt;
                _ui.Text("guideText", g == null ? TerraLang.Interface(24) : TerraLang.Interface(21) + " " + UiStrings.Name(g), TerraFontId.MouseText, gs.x + 52f, gs.y + 15f, 0f, 0f, 1f, Color.white);
            }
            _ui.End();
        }

        internal void Hide()
        {
            _ui.HideAll();
            foreach (SlotView v in _grid) v.Hide();
            _result.Hide();
            foreach (SlotView v in _materials) v.Hide();
            EndSearch();
        }

        private static Color Cyan(Color c, float mul)
        {
            Rgb2Hsl(c, out float h, out float s, out float l);
            h = ((h - 0.04f) % 1f + 1f) % 1f;
            Color o = Hsl2Rgb(h, Mathf.Clamp01(s + 0.2f), Mathf.Clamp01(l + 0.04f));
            float a = c.a * mul;
            return new Color(o.r, o.g, o.b, a);
        }

        private static void Rgb2Hsl(Color c, out float h, out float s, out float l)
        {
            float max = Mathf.Max(c.r, c.g, c.b), min = Mathf.Min(c.r, c.g, c.b);
            l = (max + min) / 2f;
            if (max == min) { h = s = 0f; return; }
            float d = max - min;
            s = l > 0.5f ? d / (2f - max - min) : d / (max + min);
            h = max == c.r ? (c.g - c.b) / d + (c.g < c.b ? 6f : 0f) : max == c.g ? (c.b - c.r) / d + 2f : (c.r - c.g) / d + 4f;
            h /= 6f;
        }

        private static Color Hsl2Rgb(float h, float s, float l)
        {
            if (s == 0f) return new Color(l, l, l);
            float q = l < 0.5f ? l * (1f + s) : l + s - l * s, p = 2f * l - q;
            return new Color(Hue(p, q, h + 1f / 3f), Hue(p, q, h), Hue(p, q, h - 1f / 3f));
        }

        private static float Hue(float p, float q, float t)
        {
            if (t < 0f) t += 1f;
            if (t > 1f) t -= 1f;
            if (t < 1f / 6f) return p + (q - p) * 6f * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
            return p;
        }
    }

    internal sealed class RecipeFilter
    {
        internal readonly int Tile;
        private readonly bool _water;
        private readonly CraftEnv _accept = new CraftEnv();

        internal RecipeFilter(int tile, bool water)
        {
            Tile = tile;
            _water = water;
            _accept.SetAdjTile(tile);
        }

        internal string Title => TerraLang.Get("CombineFormat.Crafting").Replace("{0}", NpcHud.TileName(Tile));

        internal bool Accepts(Recipe r)
        {
            if (r.Tile < 0 && !r.NeedWater && !r.NeedLava && !r.NeedHoney) return true;
            return _water ? r.NeedWater : r.Tile >= 0 && _accept.AdjTile.Contains(r.Tile);
        }

        internal bool CanRemainOpen(CraftEnv env) => env.AdjTile.Contains(Tile);

        internal bool Matches(RecipeFilter o) => o != null && o.Tile == Tile;
    }
}
