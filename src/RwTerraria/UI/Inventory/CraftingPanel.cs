using System.Collections.Generic;
using RwTerraria.Audio;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    /// <summary>
    /// 合成栏：焦点配方居中放大、上方一行为其材料，滚轮切换，按住连续合成（间隔见 StackSplit，快速移动键一次 10 份）。
    /// 向导栏有物品时改列所有用到它的配方，只能浏览不能合成。按泰拉 60 帧推进，泰拉屏幕坐标。
    /// </summary>
    internal sealed class CraftingPanel
    {
        private const int Spacing = 65, MaxSlots = 24, MaxIngredients = 15;

        private readonly List<Recipe> _available = new List<Recipe>();
        private readonly List<float> _y = new List<float>();
        private readonly SlotView[] _slots = new SlotView[MaxSlots];
        private readonly SlotView[] _ingredients = new SlotView[MaxIngredients];
        private readonly TextView _title;
        private readonly ItemStack _scratch = new ItemStack(0);

        private int _focus;
        private bool _bulk;
        private bool _prevent, _hide;
        private int _crafting = -1;
        private float _alpha = 1f;
        private Recipe _lastFocusRecipe;
        private int _guideType = -1;

        /// <summary>向导制作栏里的物品；非空时进入只读的配方查询。</summary>
        internal ItemStack Guide;

        internal ItemStack HoverItem;
        internal string HoverName;
        internal bool Hovering;

        internal IReadOnlyList<Recipe> Available => _available;
        internal Recipe FocusRecipe => _available.Count > 0 ? _available[_focus] : null;

        internal CraftingPanel(FContainer back, FContainer icons, FContainer text)
        {
            for (int i = 0; i < MaxSlots; i++) _slots[i] = new SlotView(back, icons, text);
            for (int i = 0; i < MaxIngredients; i++) _ingredients[i] = new SlotView(back, icons, text);
            _title = new TextView(text, TerraFontId.MouseText);
        }

        private static int AdjY => Ui.H < 700f ? (int)(Ui.H - 508f) / 2 : (int)(Ui.H - 600f) / 2;
        private static int MiddleY => (int)(Ui.H / 600f * (Ui.H < 700f ? 200f : Ui.H < 850f ? 225f : 250f));

        private float SlotScale(int i) => Mathf.Max(0.75f, 100f / (Mathf.Abs(_y[i]) + 100f));

        private void SlotPos(int i, float s, out float x, out float y)
        {
            x = (int)(46f - 26f * s);
            y = (int)(410f + _y[i] * s - 30f * s + AdjY);
        }

        private static void IngredientPos(int j, out float x, out float y)
        {
            x = 80 + j * 40;
            y = 380 + AdjY;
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

        /// <summary>wheel 向上为正；left/right 为按住，leftClick/rightClick 为刚按下；bulk 为按着快速移动键。StackSplit 由调用方先 Step。</summary>
        internal void Frame(PlayerInventory inv, CraftEnv env, Vector2 m, int wheel, bool left, bool right, bool leftClick, bool rightClick, bool bulk = false)
        {
            _bulk = bulk;
            Refresh(inv, env);
            if (wheel != 0 && _available.Count > 0)
            {
                _focus = Mathf.Clamp(_focus + wheel, 0, _available.Count - 1);
                _lastFocusRecipe = FocusRecipe;
            }

            _alpha = _hide ? Mathf.Max(0f, _alpha - 0.1f) : Mathf.Min(1f, _alpha + 0.025f);
            _hide = false;
            AdjustOffsets();

            HoverItem = null;
            HoverName = null;
            Hovering = false;
            if (_available.Count == 0) { ReleaseCheck(left, right); return; }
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

        private void ReleaseCheck(bool left, bool right)
        {
            if (!left && !right) { _prevent = false; _crafting = -1; }
        }

        internal void Refresh(PlayerInventory inv, CraftEnv env)
        {
            int oldFocus = _focus;
            Recipe old = _lastFocusRecipe;
            if (Guide == null) { _guideType = -1; Recipe.Available(inv, env, _available); }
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

        private void AdjustOffsets()
        {
            if (_available.Count == 0) return;
            float y0 = _y[_focus];
            float y1 = Mathf.MoveTowards(y0 * 0.97f, 0f, Spacing / 10f);
            if ((int)(y0 / Spacing) != (int)(y1 / Spacing)) TerraSound.PlayUi(TerraSoundID.MenuTick);
            for (int i = 0; i < _available.Count; i++) _y[i] = y1 + (i - _focus) * Spacing;
        }

        private void HoverRecipe(PlayerInventory inv, int i, bool left, bool right, bool click)
        {
            Recipe r = _available[i];
            _hide = Hovering = true;
            HoverItem = new ItemStack(r.Item, r.Stack);
            HoverName = UiStrings.Name(HoverItem) + (r.Stack > 1 ? " (" + r.Stack + ")" : "");
            bool held = left || right;
            if (_focus == i && Guide == null)
            {
                bool canTry = !_prevent;
                bool switched = _crafting != -1 && _crafting != r.Index;
                bool single = _crafting != -1 && (ItemDef.Get(Recipe.All[_crafting].Item)?.MaxStack ?? 9999) == 1;
                int qty = (StackSplit.SuperFast + 1) * (_bulk ? 10 : 1);
                if (held && !switched && !single && canTry && StackSplit.Ready)
                {
                    bool ok = TryAllowCraft(inv, r, true, out bool moved);
                    if (moved) _prevent = true;
                    if (ok && !moved)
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

        private static bool TryAllowCraft(PlayerInventory inv, Recipe r, bool tryFit, out bool moved)
        {
            moved = false;
            ItemStack m = inv.Mouse;
            if (m == null) return true;
            if (Stackable(m, r)) return true;
            if (!tryFit) return false;
            int left = inv.Add(m);
            if (left == m.Stack) return false;
            if (left <= 0) inv.Mouse = null; else m.Stack = left;
            moved = true;
            return inv.Mouse == null || Stackable(inv.Mouse, r);
        }

        private static bool Stackable(ItemStack m, Recipe r)
        {
            int max = m.Def?.MaxStack ?? 9999;
            return max > 1 && m.Type == r.Item && m.Stack + r.Stack <= max;
        }

        private void Craft(PlayerInventory inv, Recipe r, int qty)
        {
            for (int k = 0; k < qty; k++)
            {
                if (k > 0 && (r.TimesCraftable(Recipe.Owned(inv)) <= 0 || !TryAllowCraft(inv, r, false, out _))) break;
                TerraSound.PlayUi(TerraSoundID.Grab);
                r.ConsumeIngredients(inv);
                int stack = r.Stack + (inv.Mouse?.Stack ?? 0);
                inv.Mouse = inv.Mouse == null ? ItemStack.Rolled(r.Item, stack) : new ItemStack(r.Item, stack, inv.Mouse.Prefix);
                AutoTest.Runner.Trace($"craft {r.Item} x{r.Stack} (recipe {r.Index}) -> mouse {inv.Mouse.Type}x{inv.Mouse.Stack} prefix {inv.Mouse.Prefix}");
                Player p = TerraHud.Current?.Player;
                if (p != null) PopupText.Item(p.room, p.mainBodyChunk.pos, inv.Mouse, r.Stack);
            }
        }

        internal void Draw(int mouseText, bool visible)
        {
            if (!visible) { Hide(); return; }
            float tip = mouseText * _alpha;
            if (_available.Count > 0) _title.Show(TerraLang.Interface(25), 76f, 414f + AdjY, 1f, Ui.Pm(tip, tip, tip, tip));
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

        internal void Hide()
        {
            _title.Hide();
            foreach (SlotView v in _slots) v.Hide();
            foreach (SlotView v in _ingredients) v.Hide();
        }
    }
}
