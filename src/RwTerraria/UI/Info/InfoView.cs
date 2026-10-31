using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 物品栏关着时画图标 + 文字行；打开时只画图标作开关（点击隐藏/显示）。常驻行没有开关。
    internal sealed class InfoView
    {
        private const float MaxTextW = 215f;
        private readonly FContainer _icons, _text;
        private readonly List<FSprite> _sprites = new List<FSprite>();
        private readonly List<TextView> _texts = new List<TextView>();
        private FSprite _highlight;
        private int _hoverToggle = -1;

        internal bool CapturesMouse { get; private set; }
        internal int HoverToggle => _hoverToggle;

        internal InfoView(FContainer icons, FContainer text)
        {
            _icons = icons;
            _text = text;
        }

        private static string Tex(int icon) => "Images/UI/InfoIcon_" + icon;

        private void Ensure(int n)
        {
            int had = _sprites.Count;
            while (_sprites.Count < n)
            {
                _sprites.Add(Ui.Sprite(_icons));
                _texts.Add(new TextView(_text, TerraFontId.MouseText));
            }
            if (_highlight == null) _highlight = Ui.Sprite(_icons);
            else if (_sprites.Count > had) _highlight.MoveToFront();
        }

        internal string Draw(List<InfoLine> lines, bool inventory, bool minimap, Vector2 m, int mouseText, System.Action playTick)
        {
            Ensure(lines.Count);
            CapturesMouse = false;
            _highlight.isVisible = false;
            string tip = null;
            int hoveredRow = -10, toggles = 0, hoverToggle = -1;
            float step = Ui.H < 650f ? 20f : 22f;
            for (int i = 0; i < _sprites.Count; i++)
            {
                FSprite s = _sprites[i];
                TextView t = _texts[i];
                if (i >= lines.Count || (inventory && !lines[i].Toggle)) { s.isVisible = false; t.Hide(); continue; }
                InfoLine l = lines[i];
                Vector2 size = Size(l);
                float x, y;
                if (inventory)
                {
                    IconPosition(toggles, minimap, true, out x, out y);
                    bool over = Ui.In(m, x, y, size.x, size.y);
                    bool hidden = TerraSettings.HiddenInfo.Contains(l.Icon);
                    DrawIcon(s, l, x, y, hidden ? Ui.Pm(80f, 80f, 80f, 70f) : Color.white);
                    if (over)
                    {
                        CapturesMouse = true;
                        hoverToggle = l.Icon;
                        tip = l.Tip;
                        Ui.Put(_highlight, Tex(13), x - 2f, y - 2f, 1f, new Color(1f, 231f / 255f, 69f / 255f));
                    }
                    toggles++;
                    t.Hide();
                    continue;
                }
                IconPosition(i, minimap, false, out x, out y);
                y += 74f + step * i + 52f;
                DrawIcon(s, l, x, y, Color.white);
                if (Ui.In(m, x, y, size.x, size.y) && tip == null) { tip = l.Tip; hoveredRow = i; }
                Vector2 ts = t.Measure(l.Text, 1f);
                float scale = ts.x > MaxTextW ? MaxTextW / ts.x : 1f, scaleY = scale < 0.58f ? 1f - scale / 3f : 1f;
                Color c = l.Color;
                c.a = mouseText / 255f;
                if (i > hoveredRow && i < hoveredRow + 2) c = new Color(c.r / 3f, c.g / 3f, c.b / 3f, c.a / 3f);
                t.Show(l.Text, x + 20f, y - 4f, scale, c, scaleY);
            }
            if (hoverToggle != _hoverToggle && hoverToggle >= 0) playTick?.Invoke();
            _hoverToggle = hoverToggle;
            return tip;
        }

        private static Vector2 Size(InfoLine l)
        {
            if (l.Element != null) return new Vector2(16f, 16f);
            return Textures.Size(Tex(l.Icon));
        }

        private static void DrawIcon(FSprite s, InfoLine l, float x, float y, Color c)
        {
            if (l.Element == null) { Ui.Put(s, Tex(l.Icon), x, y, 1f, c); return; }
            FAtlasElement e = Futile.atlasManager.GetElementWithName(l.Element);
            float k = 18f / Mathf.Max(e.sourceSize.x, e.sourceSize.y);
            Ui.Stretch(s, e, x - 1f, y - 1f, e.sourceSize.x * k, e.sourceSize.y * k, c);
        }

        private static void IconPosition(int n, bool minimap, bool inventory, out float x, out float y)
        {
            if (!inventory)
            {
                x = Ui.W - 280f;
                y = -32f + (minimap ? 261f : 0f);
                return;
            }
            bool horizontal = !Ui.EquipCrowded && !(minimap && Ui.H < 820f) && !(!minimap && Ui.W < 855f);
            if (horizontal)
            {
                x = Ui.W - 280f + 20f * n - 10f;
                y = 94f + (minimap ? 261f : 0f);
                return;
            }
            int slot = (int)(52f * 0.6f);
            x = 697 - slot * 4 + Ui.W - 800 + 20 * (n % 2);
            y = 114 + Ui.MH + slot * 7 + slot / 2 + 20 * (n / 2) + 8 * (n / 4) - 20;
            if (TerraHud.MiscPage)
            {
                x += slot + slot / 2;
                y -= slot;
            }
        }

        internal void Hide()
        {
            foreach (FSprite s in _sprites) s.isVisible = false;
            foreach (TextView t in _texts) t.Hide();
            if (_highlight != null) _highlight.isVisible = false;
            CapturesMouse = false;
        }
    }
}
