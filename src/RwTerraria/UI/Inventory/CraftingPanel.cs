using System.Collections.Generic;
using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    /// <summary>合成栏：焦点配方居中，滚轮切换、按住连续合成。</summary>
    internal sealed class CraftingPanel
    {
        private const int Spacing = 65, MaxSlots = 24, MaxIngredients = 15;
        private const int Cell = 42, GridX = 310, GridY = 340;

        private readonly List<Recipe> _available = new List<Recipe>();
        private readonly List<float> _y = new List<float>();
        private readonly SlotView[] _slots = new SlotView[MaxSlots];
        private readonly SlotView[] _ingredients = new SlotView[MaxIngredients];
        private readonly TextView _title;
        private readonly ItemStack _scratch = new ItemStack(0);
        private readonly List<SlotView> _grid = new List<SlotView>();
        private readonly FContainer _back, _icons, _text;
        private readonly FSprite _toggle, _chestToggle, _up, _down;
        private int _start;
        private bool _toggleHover, _chestHover;

        private int _focus;
        private bool _bulk;
        private bool _prevent, _hide;
        private int _crafting = -1;
        private float _alpha = 1f;
        private Recipe _lastFocusRecipe;
        private int _guideType = -1;

        internal ItemStack Guide;
        internal static bool InGuide => NpcUi.Talk != null && NpcUi.Mode == TalkMode.Craft;

        internal ItemStack HoverItem;
        internal string HoverName;
        internal bool Hovering;
        internal string Tip;
        internal static bool BigList;
        internal static RecipeFilter ClassicFilter;
        internal static bool CoversChest => BigList || CraftingWindow.Visible;
        internal readonly CraftingWindow Window;

        internal List<Recipe> Available => _available;
        internal Recipe FocusRecipe => _available.Count > 0 ? _available[_focus] : null;

        internal CraftingPanel(FContainer back, FContainer icons, FContainer text)
        {
            for (int i = 0; i < MaxSlots; i++) _slots[i] = new SlotView(back, icons, text);
            for (int i = 0; i < MaxIngredients; i++) _ingredients[i] = new SlotView(back, icons, text);
            _title = new TextView(text, TerraFontId.MouseText);
            _back = back;
            _icons = icons;
            _text = text;
            _toggle = Ui.Sprite(icons);
            _chestToggle = Ui.Sprite(icons);
            _up = Ui.Sprite(icons);
            _down = Ui.Sprite(icons);
            Window = new CraftingWindow(back, icons, text);
        }

        private Vector2 TogglePos => CraftingWindow.Visible ? CraftingWindow.TogglePos : new Vector2(94f, 450f + Ui.AdjY - (InGuide ? 150f : 0f));
        private Vector2 ChestTogglePos => TogglePos + (CraftingWindow.Visible ? new Vector2(40f, 0f) : new Vector2(0f, 40f));
        private bool ToggleShown => _available.Count > 0 || CraftingWindow.Visible;
        private static int PerRow => Mathf.Max(1, ((int)Ui.W - GridX - 280) / Cell);
        private static int PerCol => Mathf.Max(1, ((int)Ui.H - GridY - 20) / Cell);
        private int LastStart => Mathf.Max(0, _available.Count - PerRow * PerCol);
        private static bool InGrid(Vector2 m) => Ui.In(m, GridX, GridY, PerRow * Cell, PerCol * Cell);
        private static Vector2 UpPos => new Vector2(GridX - 20, GridY + 2);
        private static Vector2 DownPos => new Vector2(GridX - 20, GridY + 22);

        private static bool OnButton(Vector2 m, Vector2 at) => Ui.In(m, at.x, at.y, Textures.Size("Images/RecUp").x, Textures.Size("Images/RecUp").y);

        private static int MiddleY => (int)(Ui.H / 600f * (Ui.H < 700f ? 200f : Ui.H < 850f ? 225f : 250f));

        private float SlotScale(int i) => Mathf.Max(0.75f, 100f / (Mathf.Abs(_y[i]) + 100f));

        private void SlotPos(int i, float s, out float x, out float y)
        {
            x = (int)(46f - 26f * s);
            y = (int)(410f + _y[i] * s - 30f * s + Ui.AdjY);
        }

        private static void IngredientPos(int j, out float x, out float y)
        {
            x = 80 + j * 40;
            y = 380 + Ui.AdjY;
        }

        private void SlotColors(int i, out float backAlpha, out float itemAlpha)
        {
            const float fade = 100f;
            int middle = MiddleY;
            backAlpha = 220f + 50f;
            itemAlpha = 255f;
            float d = Mathf.Abs(_y[i]);
            if (d > middle - fade)
            {
                backAlpha = 150f * (fade - (d - (middle - fade))) * 0.01f;
                itemAlpha = 255f * (fade - (d - (middle - fade))) * 0.01f;
            }
            backAlpha = Mathf.Max(0f, backAlpha - 50f);
        }

        internal void Frame(PlayerInventory inv, CraftEnv env, Vector2 m, int wheel, bool left, bool right, bool leftClick, bool rightClick, bool bulk = false)
        {
            _bulk = bulk;
            if (ClassicFilter != null && !ClassicFilter.CanRemainOpen(env)) ClassicFilter = null;
            Refresh(inv, env);
            if (_available.Count == 0) BigList = false;
            if (!BigList) _start = 0;
            if (BigList && wheel != 0 && InGrid(m))
            {
                _start = Mathf.Clamp(_start + wheel * PerRow, 0, LastStart);
                if (wheel > 0) TerraSound.PlayUi(TerraSoundID.MenuTick);
            }
            else if (wheel != 0 && _available.Count > 0 && !CraftingWindow.Visible)
            {
                _focus = Mathf.Clamp(_focus + wheel, 0, _available.Count - 1);
                _lastFocusRecipe = FocusRecipe;
            }

            _alpha = _hide ? Mathf.Max(0f, _alpha - 0.1f) : Mathf.Min(1f, _alpha + 0.025f);
            _hide = false;
            if (CraftingWindow.Visible) _snap = true;
            else
            {
                if (_snap) Snap();
                AdjustOffsets();
            }

            HoverItem = null;
            HoverName = null;
            Hovering = false;
            Tip = null;
            Vector2 c = ChestTogglePos;
            bool chestHover = !InGuide && Mathf.Abs(m.x - c.x) < 15f && Mathf.Abs(m.y - c.y) < 15f;
            if (chestHover && !_chestHover) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _chestHover = chestHover;
            if (_chestHover)
            {
                Hovering = true;
                Tip = TerraLang.Get(Core.TerraSettings.CraftFromNearbyChests ? "GameUI.CraftFromNearbyChestsOn" : "GameUI.CraftFromNearbyChestsOff");
                if (leftClick)
                {
                    Core.TerraSettings.CraftFromNearbyChests = !Core.TerraSettings.CraftFromNearbyChests;
                    Core.TerraSettings.Save();
                    TerraSound.PlayUi(TerraSoundID.MenuTick);
                    Window.Reset(this);
                }
                _toggleHover = false;
                ReleaseCheck(left, right);
                return;
            }
            if (!ToggleShown) { _toggleHover = false; ReleaseCheck(left, right); return; }
            Vector2 t = TogglePos;
            bool toggleHover = Mathf.Abs(m.x - t.x) < 15f && Mathf.Abs(m.y - t.y) < 15f;
            if (toggleHover && !_toggleHover) TerraSound.PlayUi(TerraSoundID.MenuTick);
            _toggleHover = toggleHover;
            if (_toggleHover)
            {
                Hovering = true;
                Tip = ItemTooltip.InputNames(TerraLang.Get(TerraSettings.CraftingModern ? "GameUI.CraftingWindowTip" : "GameUI.CraftingWindowClassicTip"));
                if (leftClick)
                {
                    if (TerraSettings.CraftingModern)
                    {
                        BigList = false;
                        if (CraftingWindow.Visible) CraftingWindow.Close(); else CraftingWindow.Open();
                        _prevent = true;
                        TerraSound.PlayUi(TerraSoundID.MenuTick);
                    }
                    else
                    {
                        CraftingWindow.Close(true);
                        Toggle(!BigList);
                    }
                }
                else if (rightClick)
                {
                    TerraSettings.CraftingModern = !TerraSettings.CraftingModern;
                    TerraSettings.Save();
                    TerraSound.PlayUi(TerraSoundID.MenuTick);
                }
                ReleaseCheck(left, right);
                return;
            }
            if (CraftingWindow.Visible) { Window.Frame(this, inv, env, m, wheel, left, right, leftClick, rightClick); return; }
            if (BigList && GridFrame(m, leftClick)) { ReleaseCheck(left, right); return; }
            int middle = MiddleY;
            for (int i = 0; i < _available.Count; i++)
            {
                if (Mathf.Abs(_y[i]) > middle) continue;
                float s = SlotScale(i);
                SlotPos(i, s, out float x, out float y);
                if (Ui.In(m, x, y, 52f * s, 52f * s)) { HoverRecipe(inv, i, left, right, leftClick || rightClick); return; }
            }
            Recipe fr = _available[_focus];
            float ingAlpha = 270f - Mathf.Abs(_y[_focus]) * 2f;
            for (int j = 0; j < fr.Req.Count && j < MaxIngredients && ingAlpha != 0f; j++)
            {
                IngredientPos(j, out float x, out float y);
                if (!Ui.In(m, x, y, 52f * 0.6f, 52f * 0.6f)) continue;
                _hide = Hovering = true;
                Ingredient q = fr.Req[j];
                HoverItem = new ItemStack(q.DisplayItem, q.Stack);
                HoverName = (q.IsGroup ? q.Group?.Text : null) ?? UiStrings.Name(HoverItem);
                if (q.Stack > 1) HoverName += " (" + q.Stack + ")";
                break;
            }
            ReleaseCheck(left, right);
        }

        private void Toggle(bool open)
        {
            BigList = open;
            _prevent = true;
            TerraSound.PlayUi(TerraSoundID.MenuTick);
        }

        private bool GridFrame(Vector2 m, bool click)
        {
            _start = Mathf.Clamp(_start, 0, LastStart);
            if (_start > 0 && OnButton(m, UpPos))
            {
                Hovering = true;
                if (click) { _start = Mathf.Max(0, _start - PerRow); TerraSound.PlayUi(TerraSoundID.MenuTick); }
                return true;
            }
            if (_start < LastStart && OnButton(m, DownPos))
            {
                Hovering = true;
                if (click) { _start = Mathf.Min(_start + PerRow, LastStart); TerraSound.PlayUi(TerraSoundID.MenuTick); }
                return true;
            }
            if (!InGrid(m)) return false;
            int i = _start + (int)((m.y - GridY) / Cell) * PerRow + (int)((m.x - GridX) / Cell);
            if (i >= _available.Count || (m.x - GridX) % Cell > 52f * 0.75f || (m.y - GridY) % Cell > 52f * 0.75f) return false;
            Recipe r = _available[i];
            _hide = Hovering = true;
            HoverItem = new ItemStack(r.Item, r.Stack);
            HoverName = UiStrings.Name(HoverItem) + (r.Stack > 1 ? " (" + r.Stack + ")" : "");
            if (click)
            {
                _focus = i;
                _lastFocusRecipe = r;
                Snap();
                Toggle(false);
            }
            return true;
        }

        internal void FocusOn(int i)
        {
            _focus = i;
            _lastFocusRecipe = _available[i];
        }

        internal void PreventCraft() => _prevent = true;

        internal void ClearHover()
        {
            HoverItem = null;
            HoverName = null;
            Hovering = false;
            Tip = null;
            Window.ClearHover();
        }

        internal static void ClassicOpenCloseFilter(PlayerInventory inv, RecipeFilter f)
        {
            if (inv.Open && BigList)
            {
                ClassicFilter = null;
                inv.Open = false;
                TerraSound.PlayUi(TerraSoundID.MenuClose);
                return;
            }
            Chests.Close(false);
            ClassicFilter = f;
            inv.Open = true;
            BigList = true;
            TerraSound.PlayUi(TerraSoundID.MenuOpen);
        }

        internal void ReleaseCheck(bool left, bool right)
        {
            if (!left && !right) { _prevent = false; _crafting = -1; }
        }

        internal void Refresh(PlayerInventory inv, CraftEnv env)
        {
            int oldFocus = _focus;
            Recipe old = _lastFocusRecipe;
            if (Guide == null)
            {
                _guideType = -1;
                Recipe.Available(inv, TerraHud.Current?.Player, env, _available);
                if (ClassicFilter != null && !TerraSettings.CraftingModern) _available.RemoveAll(r => !ClassicFilter.Accepts(r));
            }
            else if (Guide.Type != _guideType)
            {
                _guideType = Guide.Type;
                _available.Clear();
                Recipe.EnsureLoaded();
                foreach (Recipe r in Recipe.All)
                    if (r.Req.Exists(q => q.Matches(_guideType))) _available.Add(r);
            }
            int idx = old == null ? -1 : _available.IndexOf(old);
            if (idx >= 0) _focus = idx;
            if (_focus >= _available.Count) _focus = _available.Count - 1;
            if (_focus < 0) _focus = 0;
            while (_y.Count < _available.Count) _y.Add(Spacing * (_y.Count - _focus));
            if (_available.Count > 0 && oldFocus < _y.Count)
            {
                float d = _y[_focus] - _y[oldFocus];
                for (int i = 0; i < _y.Count; i++) _y[i] -= d;
            }
            _lastFocusRecipe = FocusRecipe;
        }

        private bool _snap;

        private void Snap()
        {
            for (int k = 0; k < _y.Count; k++) _y[k] = (k - _focus) * Spacing;
            _snap = false;
        }

        private void AdjustOffsets()
        {
            if (_available.Count == 0) return;
            float y0 = _y[_focus];
            float y1 = Mathf.MoveTowards(y0 * 0.97f, 0f, Spacing / 10f);
            if ((int)(y0 / Spacing) != (int)(y1 / Spacing)) TerraSound.PlayUi(TerraSoundID.MenuTick);
            for (int i = 0; i < _available.Count; i++) _y[i] = y1 + (i - _focus) * Spacing;
        }

        internal void HoverRecipe(PlayerInventory inv, int i, bool left, bool right, bool click)
        {
            Recipe r = _available[i];
            _hide = Hovering = true;
            HoverItem = new ItemStack(r.Item, r.Stack);
            int shown = r.Stack * (_bulk ? Mathf.Clamp((ItemDef.Get(r.Item)?.MaxStack ?? 9999) / r.Stack, 1, 10) : 1);
            HoverName = UiStrings.Name(HoverItem) + (shown > 1 ? " (" + shown + ")" : "");
            bool held = left || right;
            if (_focus == i && Guide == null)
            {
                Player p = TerraHud.Current?.Player;
                bool canTry = !_prevent && (p == null || ItemUser.For(p).ItemAnimation <= 0 && !ItemUser.For(p).Channel);
                bool switched = _crafting != -1 && _crafting != r.Index;
                bool single = _crafting != -1 && (ItemDef.Get(Recipe.All[_crafting].Item)?.MaxStack ?? 9999) == 1;
                int qty = (StackSplit.SuperFast + 1) * (_bulk ? 10 : 1);
                if (held && !switched && !single && canTry && StackSplit.Ready)
                {
                    if (FitsMouse(inv, r))
                    {
                        if (_crafting == -1) _crafting = r.Index;
                        StackSplit.Refresh();
                        Craft(inv, r, qty);
                    }
                }
            }
            else if (click)
            {
                _focus = i;
                _lastFocusRecipe = r;
                StackSplit.Split = 15;
                _prevent = true;
                TerraSound.PlayUi(TerraSoundID.MenuTick);
            }
            ReleaseCheck(left, right);
        }

        private static bool FitsMouse(PlayerInventory inv, Recipe r) => inv.Mouse == null || Stackable(inv.Mouse, r);

        private static bool Stackable(ItemStack m, Recipe r)
        {
            int max = m.Def?.MaxStack ?? 9999;
            return max > 1 && m.Type == r.Item && m.Prefix == 0 && m.Def?.PrefixSet == null && m.Stack + r.Stack <= max;
        }

        private void Craft(PlayerInventory inv, Recipe r, int qty)
        {
            TerraSound.PlayUi(TerraSoundID.Grab);
            for (int k = 0; k < qty; k++)
            {
                if (k > 0 && (r.TimesCraftable(Recipe.Owned(inv, TerraHud.Current?.Player)) <= 0 || !FitsMouse(inv, r))) break;
                int segments = r.ConsumeIngredients(inv, TerraHud.Current?.Player);
                int stack = r.Stack + (inv.Mouse?.Stack ?? 0);
                inv.Mouse = inv.Mouse == null ? ItemStack.Rolled(r.Item, stack) : new ItemStack(r.Item, stack);
                if (Items.CentiItems.IsMail(r.Item)) inv.Mouse.Data = segments.ToString();
                Player p = TerraHud.Current?.Player;
                if (p != null) PopupText.Item(p.room, p.mainBodyChunk.pos, inv.Mouse, r.Stack);
            }
        }

        internal void Draw(int mouseText, bool visible)
        {
            if (!visible) { Hide(); return; }
            DrawGrid();
            if (CraftingWindow.Visible)
            {
                _title.Hide();
                foreach (SlotView v in _slots) v.Hide();
                foreach (SlotView v in _ingredients) v.Hide();
                Window.Draw(this, mouseText);
                return;
            }
            Window.Hide();
            float tip = mouseText * _alpha;
            string title = ClassicFilter != null && !TerraSettings.CraftingModern ? ClassicFilter.Title : TerraLang.Interface(25);
            if (_available.Count > 0) _title.Show(title, 76f, 414f + Ui.AdjY, 1f, Ui.Pm(tip, tip, tip, tip));
            else _title.Hide();
            int n = 0, middle = MiddleY;
            for (int i = 0; i < _available.Count && n < MaxSlots; i++)
            {
                if (Mathf.Abs(_y[i]) > middle) continue;
                float s = SlotScale(i);
                SlotPos(i, s, out float x, out float y);
                SlotColors(i, out float back, out float item);
                Recipe r = _available[i];
                _scratch.Type = r.Item;
                _scratch.Stack = r.Stack;
                SlotView v = _slots[n++];
                if (i == _focus)
                {
                    float a = back / 255f;
                    a = a < 0.7f ? Mathf.InverseLerp(0f, 0.7f, a) : 1f;
                    v.Draw(x, y, s, "Images/Inventory_Back14", new Color(1f, 1f, 1f, a), _scratch, item / 255f);
                }
                else v.Draw(x, y, s, "Images/Inventory_Back4", Ui.Pm(back, back, back, back), _scratch, item / 255f);
                v.Number(null, 0f, 0f, 1f, Color.white);
            }
            for (; n < MaxSlots; n++) _slots[n].Hide();

            Recipe fr = FocusRecipe;
            float ing = fr == null ? 0f : 270f - Mathf.Abs(_y[_focus]) * 2f;
            int k = 0;
            if (fr != null && ing != 0f)
            {
                ing = Mathf.Max(0f, ing - 50f);
                for (; k < fr.Req.Count && k < MaxIngredients; k++)
                {
                    Ingredient q = fr.Req[k];
                    IngredientPos(k, out float x, out float y);
                    var stack = new ItemStack(q.DisplayItem, q.Stack);
                    _ingredients[k].Draw(x, y, 0.6f, "Images/Inventory_Back4", Ui.Pm(ing, ing, ing, ing), stack, 1f);
                    _ingredients[k].Number(null, 0f, 0f, 1f, Color.white);
                }
            }
            for (; k < MaxIngredients; k++) _ingredients[k].Hide();
        }

        private void DrawGrid()
        {
            if (!ToggleShown) _toggle.isVisible = false;
            else
            {
                string tex = "Images/UI/Craft_Toggle_" + ((CraftingWindow.Visible ? 4 : BigList ? 0 : 2) + (_toggleHover ? 1 : 0));
                Vector2 size = Textures.Size(tex), t = TogglePos;
                Ui.Put(_toggle, tex, t.x - size.x / 2f, t.y - size.y / 2f, 1f, Color.white);
            }
            _chestToggle.isVisible = !InGuide;
            if (_chestToggle.isVisible)
            {
                string tex = "Images/UI/ChestCraft_" + (2 - (Core.TerraSettings.CraftFromNearbyChests ? 2 : 0) + (_chestHover ? 1 : 0));
                Vector2 size = Textures.Size(tex), c = ChestTogglePos;
                Ui.Put(_chestToggle, tex, c.x - size.x / 2f, c.y - size.y / 2f, 1f, Color.white);
            }
            Color button = Ui.Pm(200f, 200f, 200f, 200f);
            _up.isVisible = BigList && _start > 0;
            if (_up.isVisible) Ui.Put(_up, "Images/RecUp", UpPos.x, UpPos.y, 1f, button);
            _down.isVisible = BigList && _start < LastStart;
            if (_down.isVisible) Ui.Put(_down, "Images/RecDown", DownPos.x, DownPos.y, 1f, button);
            int n = 0;
            if (BigList)
                for (int i = _start; i < _available.Count && n < PerRow * PerCol; i++, n++)
                {
                    if (n == _grid.Count) _grid.Add(new SlotView(_back, _icons, _text));
                    Recipe r = _available[i];
                    _grid[n].Draw(GridX + n % PerRow * Cell, GridY + n / PerRow * Cell, 0.75f, "Images/Inventory_Back4", Ui.Pm(220f, 220f, 220f, 220f), new ItemStack(r.Item, r.Stack), 1f);
                    _grid[n].Number(null, 0f, 0f, 1f, Color.white);
                }
            for (; n < _grid.Count; n++) _grid[n].Hide();
        }

        internal void Hide()
        {
            Window.Hide();
            _toggle.isVisible = _chestToggle.isVisible = _up.isVisible = _down.isVisible = false;
            foreach (SlotView v in _grid) v.Hide();
            _title.Hide();
            foreach (SlotView v in _slots) v.Hide();
            foreach (SlotView v in _ingredients) v.Hide();
        }
    }
}
