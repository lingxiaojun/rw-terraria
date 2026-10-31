using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 界面坐标一律按泰拉屏幕坐标（左上原点、y 向下、UI 缩放 1），落到 Futile 时再翻转 y。
    internal static class Ui
    {
        internal static float W = 1366f, H = 768f;
        /// <summary>小地图让出的高度、装备栏顶边、装备栏是否挤得上移；每帧由 TerraHud 算出。</summary>
        internal static float MH, EquipTop = 174f;
        internal static bool EquipCrowded;

        /// <summary>XNA 预乘色 (r,g,b,a) 换成 Futile 直 alpha 色。</summary>
        internal static Color Pm(float r, float g, float b, float a)
        {
            if (a <= 0f) return new Color(0f, 0f, 0f, 0f);
            return new Color(Mathf.Clamp01(r / a), Mathf.Clamp01(g / a), Mathf.Clamp01(b / a), a / 255f);
        }

        internal static FSprite Sprite(FContainer c)
        {
            var s = new FSprite("pixel") { anchorX = 0f, anchorY = 1f };
            c.AddChild(s);
            return s;
        }

        internal static void Put(FSprite s, string asset, float x, float y, float scale, Color color)
        {
            FAtlasElement e = Textures.Get(asset);
            if (s.element != e) s.element = e;
            Vector2 size = Textures.Size(asset);
            s.scaleX = scale * size.x / e.sourceSize.x;
            s.scaleY = scale * size.y / e.sourceSize.y;
            s.x = Mathf.Round(x);
            s.y = H - Mathf.Round(y);
            s.color = color;
            s.isVisible = true;
        }

        internal static void Stretch(FSprite s, FAtlasElement e, float x, float y, float w, float h, Color color)
        {
            if (s.element != e) s.element = e;
            s.scaleX = w / e.sourceSize.x;
            s.scaleY = h / e.sourceSize.y;
            s.x = Mathf.Round(x);
            s.y = H - Mathf.Round(y);
            s.color = color;
            s.isVisible = true;
        }

        internal static bool In(Vector2 p, float x, float y, float w, float h) => p.x >= x && p.x <= x + w && p.y >= y && p.y <= y + h;
    }

    internal sealed class TextView
    {
        private readonly FNode _node;
        private readonly TerraFontId _font;
        private string _text = "";
        private Color _color = Color.white;
        private bool _smooth;

        internal TextView(FContainer c, TerraFontId font, bool outline = true)
        {
            _font = font;
            _node = TerraText.Make("", font, 1f, Color.white, outline);
            c.AddChild(_node);
        }

        internal FNode Node => _node;

        internal Vector2 Measure(string text, float scale) => TerraText.Measure(text, _font, scale);

        internal void Show(string text, float x, float y, float scale, Color color, float scaleY = -1f)
        {
            if (scaleY < 0f) scaleY = scale;
            bool smooth = scale < 0.99f || scaleY < 0.99f;
            if (text != _text || color != _color || smooth != _smooth)
            {
                _text = text;
                _color = color;
                _smooth = smooth;
                TerraText.Set(_node, text, color, smooth);
            }
            _node.scaleX = scale;
            _node.scaleY = scaleY;
            _node.x = Mathf.Round(x);
            _node.y = Ui.H - Mathf.Round(y) - TerraText.Measure(text, _font, scaleY).y;
            _node.isVisible = true;
        }

        internal void Hide() => _node.isVisible = false;
    }

    internal sealed class PanelView
    {
        internal static readonly Color DefaultColor = Ui.Pm(63f * 0.785f, 65f * 0.785f, 151f * 0.785f, 255f * 0.785f);

        private readonly FSprite[] _parts = new FSprite[9];

        internal PanelView(FContainer c)
        {
            for (int i = 0; i < 9; i++) _parts[i] = Ui.Sprite(c);
        }

        internal void Draw(float x, float y, float w, float h, Color c)
        {
            const string tex = "Images/Inventory_Back13";
            Vector2 ts = Textures.Size(tex);
            int tw = (int)ts.x, th = (int)ts.y;
            w = Mathf.Max(w, 20f);
            h = Mathf.Max(h, 20f);
            int[] sx = { 0, 10, tw - 10 }, sy = { 0, 10, th - 10 };
            float[] dx = { x, x + 10f, x + w - 10f }, dy = { y, y + 10f, y + h - 10f }, dw = { 10f, w - 20f, 10f }, dh = { 10f, h - 20f, 10f };
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                    Ui.Stretch(_parts[j * 3 + i], Textures.Part(tex, sx[i], sy[j], 10, 10), dx[i], dy[j], dw[i], dh[j], c);
        }

        internal void Hide()
        {
            foreach (FSprite s in _parts) s.isVisible = false;
        }
    }

    internal sealed class SlicedView
    {
        private readonly FSprite[] _parts = new FSprite[9];

        internal FSprite[] Parts => _parts;

        internal SlicedView(FContainer c)
        {
            for (int i = 0; i < 9; i++) _parts[i] = Ui.Sprite(c);
        }

        internal void Draw(string tex, int corner, float x, float y, float w, float h, Color c)
        {
            Vector2 ts = Textures.Size(tex);
            int tw = (int)ts.x, th = (int)ts.y, k = corner;
            w = Mathf.Max(w, k * 2f);
            h = Mathf.Max(h, k * 2f);
            int[] sx = { 0, k, tw - k }, sy = { 0, k, th - k }, sw = { k, tw - k * 2, k }, sh = { k, th - k * 2, k };
            float[] dx = { x, x + k, x + w - k }, dy = { y, y + k, y + h - k }, dw = { k, w - k * 2f, k }, dh = { k, h - k * 2f, k };
            for (int j = 0; j < 3; j++)
                for (int i = 0; i < 3; i++)
                    Ui.Stretch(_parts[j * 3 + i], Textures.Part(tex, sx[i], sy[j], sw[i], sh[j]), dx[i], dy[j], dw[i], dh[j], c);
        }

        internal void Hide()
        {
            foreach (FSprite s in _parts) s.isVisible = false;
        }
    }

    internal sealed class SlotView
    {
        private readonly FSprite _back, _icon;
        private readonly TextView _stack, _number;

        internal SlotView(FContainer back, FContainer icons, FContainer text)
        {
            _back = Ui.Sprite(back);
            _icon = Ui.Sprite(icons);
            _stack = new TextView(text, TerraFontId.ItemStack);
            _number = new TextView(text, TerraFontId.ItemStack);
        }

        /// <summary>bg 为 null 时不画背景（鼠标持有物）。</summary>
        /// <summary>count 为单个物品格上要显示的数（如吹针筒的剩余针数）。</summary>
        internal void Draw(float x, float y, float scale, string bg, Color bgColor, ItemStack item, float itemAlpha, string ammo = null)
        {
            if (bg == null) _back.isVisible = false;
            else Ui.Put(_back, bg, x, y, scale, bgColor);
            if (item == null || item.Stack <= 0) { _icon.isVisible = false; _stack.Hide(); return; }
            string tex = item.Texture;
            Vector2 size = Textures.Size(tex);
            float s = Mathf.Max(size.x, size.y) > 32f ? 32f / Mathf.Max(size.x, size.y) : 1f;
            s *= scale;
            float cx = x + 26f * scale, cy = y + 26f * scale;
            Ui.Put(_icon, tex, cx - size.x * s / 2f, cy - size.y * s / 2f, s, new Color(1f, 1f, 1f, itemAlpha));
            if (ammo != null) _stack.Show(ammo, x + 8f * scale, y + 30f * scale, scale * 0.8f, new Color(1f, 1f, 1f, itemAlpha));
            else if (item.Stack > 1) _stack.Show(item.Stack.ToString(), x + 10f * scale, y + 26f * scale, scale, new Color(1f, 1f, 1f, itemAlpha));
            else _stack.Hide();
        }

        internal void Number(string text, float x, float y, float scale, Color color)
        {
            if (text == null) _number.Hide();
            else _number.Show(text, x, y, scale, color);
        }

        internal void Hide()
        {
            _back.isVisible = false;
            _icon.isVisible = false;
            _stack.Hide();
            _number.Hide();
        }
    }
}
