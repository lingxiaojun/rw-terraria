using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed class EmotesView : HUD.HudPart
    {
        private const float Width = 590f, Cell = 36f, Header = 30f, Gap = 14f, ListW = Width - 24f, BarW = 25f;
        private const int PerRow = 14;
        private static readonly Color Gold = new Color(1f, 231f / 255f, 69f / 255f);
        private static readonly string[] Titles =
        {
            "UI.EmoteCategoryGeneral", "UI.EmoteCategoryRPS", "UI.EmoteCategoryItems", "UI.EmoteCategoryBiomesAndEvents",
            "UI.EmoteCategoryTownNPCs", "UI.EmoteCategoryCritters", "UI.EmoteCategoryBosses",
        };
        private static readonly int[][] Groups =
        {
            new[] { 0, 1, 2, 3, 15, 136, 94, 16, 135, 134, 137, 138, 139, 17, 87, 88, 89, 91, 92, 93, 8, 9, 10, 11, 14, 100, 146, 147, 148 },
            new[] { 36, 37, 38, 33, 34, 35 },
            new[] { 7, 73, 74, 75, 76, 131, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86, 90, 132, 126, 127, 128, 129, 149 },
            new[] { 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 18, 19, 20, 21, 99, 4, 5, 6, 95, 96, 97, 98 },
            new[] { 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123, 124, 125, 130, 140, 141, 142, 145 },
            new[] { 12, 13, 61, 62, 63, 67, 68, 69, 70, 72 },
        };

        internal static EmotesView Current { get; private set; }
        internal static bool IsOpen => Current != null && Current._open;
        internal static bool ButtonHovered;

        private readonly Player _player;
        private readonly FContainer _root = new FContainer();
        private readonly UiPool _ui;
        private bool _open, _click, _buttonHover;
        private string _lastHover;
        private float _scroll, _time;

        internal EmotesView(HUD.HUD hud, Player player) : base(hud)
        {
            _player = player;
            Current = this;
            _ui = new UiPool(_root);
            TerraHud.Captures.Add(Capturing);
        }

        private bool Capturing() => _open || _buttonHover;

        private static bool ButtonShown(Player p) =>
            Items.PlayerInventory.For(p).Open && !p.dead && !FullMap.IsOpen && p.room != null && !p.room.game.GamePaused;

        private static Rect ButtonRect => new Rect(534f + (TerraHud.ChestOrShopOpen ? 5f : 0f), 278f + (TerraHud.ChestOrShopOpen ? 168f : 0f) + (TerraHud.Renaming ? 24f : 0f), 30f, 30f);

        internal static void Tick(Player p)
        {
            EmotesView v = Current;
            if (v == null || v._player != p) return;
            if (!v._open)
            {
                if (v._buttonHover && ButtonShown(p) && TerraInput.Pressed(TerraAction.UseItem))
                {
                    TerraInput.Consume(TerraAction.UseItem);
                    v.Show(true);
                }
                return;
            }
            if (p.dead) { v.Show(false); return; }
            if (TerraInput.PressedRaw(TerraAction.Inventory)) { FullMap.ClosedByInventoryTick = TerraInput.Ticks; v.Show(false); return; }
            if (TerraInput.PressedRaw(TerraAction.UseItem)) v._click = true;
        }

        private void Show(bool on)
        {
            if (on == _open) return;
            _open = on;
            if (on)
            {
                TerraHud.Current?.CloseInventory(true);
                if (NpcUi.Talk != null) NpcUi.Close(_player, false);
                _scroll = 0f;
            }
            _click = false;
            _buttonHover = false;
            _lastHover = null;
            Audio.TerraSound.PlayUi(on ? Audio.TerraSoundID.MenuTick : Audio.TerraSoundID.MenuClose);
        }

        public override void Draw(float timeStacker)
        {
            TerraHud.Attach(_root, h => _open ? h.Modal : h.Panels);
            Vector2 mouse = TerraInput.MouseScreen;
            var m = new Vector2(mouse.x, Ui.H - mouse.y);
            _ui.Begin();
            if (_open && _player.room != null)
            {
                ButtonHovered = false;
                DrawMenu(m);
                string h = _ui.Hover;
                if (h != _lastHover && h != null) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                _lastHover = h;
            }
            else
            {
                bool was = _buttonHover;
                _buttonHover = ButtonHovered = ButtonShown(_player) && ButtonRect.Contains(m);
                if (_buttonHover && !was) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                if (ButtonShown(_player)) Ui.FramedButton(_ui.Sprite("button"), "Images/UI/Emotes", ButtonRect, _buttonHover);
            }
            _ui.End();
        }

        private int[] Group(int i) => i < Groups.Length ? Groups[i]
            : Bosses.BossDirector.Defeated(_player.room.game, "moon_lord") ? new[] { 53 } : new int[0];

        private static int RowsOf(int[] ids) => (ids.Length + PerRow - 1) / PerRow;

        private void DrawMenu(Vector2 m)
        {
            TerraInput.UiCapturesMouse = true;
            bool paused = _player.room.game.GamePaused, click = _click && !paused;
            _click = false;
            _time += Time.deltaTime;
            float ox = Mathf.Round((Ui.W - Width) / 2f);
            var panel = new Rect(ox, 120f, Width, Ui.H - 120f - 110f);
            Box("panel", panel, Ui.Pm(33f * 0.8f, 43f * 0.8f, 79f * 0.8f, 255f * 0.8f), Color.black);

            float content = 0f;
            for (int i = 0; i < Titles.Length; i++)
                if (Group(i).Length > 0) content += Header + RowsOf(Group(i)) * Cell + Gap;
            float innerH = panel.height - 12f, listH = innerH - 50f;
            bool scrolls = content > listH;
            float lw = scrolls ? ListW - BarW : ListW;
            var list = new Rect(panel.x + 12f + (ListW - lw) / 2f, panel.y + 50f, lw, listH);
            if (!paused && list.Contains(m)) _scroll -= Input.mouseScrollDelta.y * 120f;
            _scroll = Mathf.Clamp(_scroll, 0f, Mathf.Max(0f, content - listH));

            Vector2 sheet = Textures.Size(EmoteBubble.Sheet);
            int fw = (int)sheet.x / 8, fh = (int)sheet.y / EmoteBubble.Rows, anim = (int)(_time * 60f) % 20 >= 10 ? 1 : 0;
            Vector2 border = Textures.Size("Images/UI/EmoteBubbleBorder");
            const string sepTex = "Images/UI/CharCreation/Separator1";
            float sepH = Textures.Size(sepTex).y, y = list.y - _scroll;
            string tip = null;
            for (int g = 0; g < Titles.Length; g++)
            {
                int[] ids = Group(g);
                if (ids.Length == 0) continue;
                if (y + Header - sepH >= list.y && y + Header <= list.yMax)
                {
                    _ui.Boxes("sep" + g, 1)[0].Draw(sepTex, 2, list.x + 10f, y + Header - sepH, list.width - 20f, sepH, new Color(91.8f / 255f, 93.5f / 255f, 166.6f / 255f, 0.9f));
                    _ui.Text("title" + g, TerraLang.Get(Titles[g]), TerraFontId.MouseText, list.center.x, y + Header - 6f, 0.5f, 1f, 1f, Color.white);
                }
                for (int i = 0; i < ids.Length; i++)
                {
                    float bx = list.x + Cell * (i % PerRow) + 16f, by = y + Header + i / PerRow * Cell + 6f;
                    if (by + fh <= list.y || by >= list.yMax) continue;
                    string id = "e" + ids[i];
                    if (list.Contains(m)) _ui.Hit(id, new Rect(bx, by, fw, fh), m);
                    bool hover = _ui.Hover == id;
                    Ui.PutClipped(_ui.Sprite(id + "b"), EmoteBubble.Sheet, fw, 0, fw, fh, bx, by, 1f, Color.white, list);
                    Ui.PutClipped(_ui.Sprite(id), EmoteBubble.Sheet, (ids[i] % 4 * 2 + anim) * fw, (ids[i] / 4 + 1) * fh, fw, fh, bx, by, 1f, Color.white, list);
                    Ui.PutClipped(_ui.Sprite(id + "o"), "Images/UI/EmoteBubbleBorder", 0, 0, (int)border.x, (int)border.y, bx - 2f, by - 2f, 1f, hover ? Gold : Color.black, list);
                    if (!hover) continue;
                    tip = "/" + TerraLang.Get("EmojiName." + EmoteBubble.Names[ids[i]]);
                    if (click) { EmoteBubble.PlayerEmote(_player, ids[i]); Show(false); return; }
                }
                y += Header + RowsOf(ids) * Cell + Gap;
            }

            if (scrolls)
            {
                var bar = new Rect(panel.x + 12f + ListW - 20f, panel.y + 15f, 20f, innerH - 20f);
                float range = bar.height - 10f;
                _ui.Bar("bar", "Images/UI/Scrollbar", bar, Color.white);
                _ui.Bar("handle", "Images/UI/ScrollbarInner", new Rect(bar.x, bar.y + 5f + range * (_scroll / content) - 3f, 20f, range * (listH / content) + 7f), new Color(1f, 1f, 1f, 0.85f));
            }

            var back = new Rect(ox + Width / 4f + 5f, Ui.H - 95f, Width / 2f - 10f, 50f);
            _ui.Hit("back", back, m);
            bool bh = _ui.Hover == "back";
            Box("back", back, bh ? new Color32(73, 94, 171, 255) : (Color)new Color32(63, 82, 151, 204), bh ? Gold : Color.black);
            _ui.Text("backText", TerraLang.Get("UI.Back"), TerraFontId.DeathText, back.center.x, back.center.y + 4f, 0.5f, 0.5f, 0.7f, Color.white);
            if (bh && click) { Show(false); return; }

            if (tip != null)
            {
                Vector2 size = TerraText.Measure(tip, TerraFontId.MouseText, 1f);
                _ui.Text("tip", tip, TerraFontId.MouseText, Mathf.Min(m.x + 16f, Ui.W - size.x - 20f), m.y + 16f, 0f, 0f, 1f, Color.white);
            }
        }

        private void Box(string id, Rect r, Color back, Color border)
        {
            SlicedView[] b = _ui.Boxes(id, 2);
            b[0].Draw("Images/UI/PanelBackground", 12, r.x, r.y, r.width, r.height, back);
            b[1].Draw("Images/UI/PanelBorder", 12, r.x, r.y, r.width, r.height, border);
        }

        public override void ClearSprites()
        {
            TerraHud.Captures.Remove(Capturing);
            if (Current == this) Current = null;
            _root.RemoveFromContainer();
        }
    }
}
