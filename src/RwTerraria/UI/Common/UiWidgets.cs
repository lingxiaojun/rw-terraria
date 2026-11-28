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
        internal static float MH, EquipTop = 174f;
        internal static bool EquipCrowded;
        internal static int AdjY => H < 700f ? (int)(H - 508f) / 2 : (int)(H - 600f) / 2;
        internal const float FadedAlpha = 0.3f;
        internal static readonly System.Collections.Generic.List<Rect> Pipes = new System.Collections.Generic.List<Rect>();

        internal static float PipeFade(float x, float y, float w, float h)
        {
            var r = new Rect(x, y, w, h);
            foreach (Rect p in Pipes)
                if (r.Overlaps(p)) return FadedAlpha;
            return 1f;
        }

        /// <summary>XNA 预乘色转 Futile 直 alpha 色。</summary>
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

        internal static void FramedButton(FSprite s, string tex, Rect r, bool hover)
        {
            Vector2 size = Textures.Size(tex);
            int fw = (int)size.x / 2;
            FAtlasElement e = Textures.Part(tex, hover ? fw : 0, 0, fw - 2, (int)size.y - 2);
            Stretch(s, e, Mathf.Round(r.center.x - (fw - 2) / 2f), Mathf.Round(r.center.y - (size.y - 2f) / 2f), fw - 2, size.y - 2f, Color.white);
        }

        internal static bool In(Vector2 p, float x, float y, float w, float h) => p.x >= x && p.x <= x + w && p.y >= y && p.y <= y + h;

        internal static void PutClipped(FSprite s, string tex, int sx, int sy, int sw, int sh, float x, float y, float scale, Color c, Rect? clip)
        {
            float bottom = y + sh * scale;
            int cut0 = clip.HasValue ? Mathf.Max(0, Mathf.CeilToInt((clip.Value.y - y) / scale)) : 0;
            int cut1 = clip.HasValue ? Mathf.Max(0, Mathf.CeilToInt((bottom - clip.Value.yMax) / scale)) : 0;
            int h = sh - cut0 - cut1;
            string e = h <= 0 ? null : Textures.Element(tex, new RectInt(sx, sy + cut0, sw, h));
            if (e == null) { s.isVisible = false; return; }
            Stretch(s, Futile.atlasManager.GetElementWithName(e), x, y + cut0 * scale, sw * scale, h * scale, c);
        }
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

        internal void Draw(float x, float y, float scale, string bg, Color bgColor, ItemStack item, float itemAlpha, string ammo = null, CoinAnim.State? coin = null, Color? tint = null, Rect? clip = null)
        {
            bool partial = clip.HasValue && (y < clip.Value.y || y + 52f * scale > clip.Value.yMax);
            if (bg == null) _back.isVisible = false;
            else if (partial) { Vector2 bs = Textures.Size(bg); Ui.PutClipped(_back, bg, 0, 0, (int)bs.x, (int)bs.y, x, y, scale, bgColor, clip); }
            else Ui.Put(_back, bg, x, y, scale, bgColor);
            bool has = item != null && item.Stack > 0;
            int type = has ? item.Type : coin?.FadeType ?? 0;
            if (type == 0) { _icon.isVisible = false; _stack.Hide(); return; }
            float cx = x + 26f * scale, cy = y + 26f * scale - (coin?.YOffset ?? 0f) * scale, alpha = itemAlpha * (coin?.FadeScale ?? 1f);
            Color ic = tint ?? Color.white;
            ic.a = alpha;
            if (coin.HasValue && type >= 71 && type <= 74)
            {
                string tex = "Images/Coin_" + (type - 71);
                Vector2 size = Textures.Size(tex);
                int fw = (int)size.x, fh = (int)size.y / 8;
                float cs = (Mathf.Max(fw, fh) > 32 ? 32f / Mathf.Max(fw, fh) : 1f) * scale;
                Ui.Stretch(_icon, Textures.Part(tex, 0, coin.Value.Frame * fh, fw, fh), cx - fw * cs / 2f, cy - fh * cs / 2f, fw * cs, fh * cs, new Color(1f, 1f, 1f, alpha));
            }
            else
            {
                string tex = item.Texture;
                Vector2 size = Textures.Size(tex);
                float s = Mathf.Max(size.x, size.y) > 32f ? 32f / Mathf.Max(size.x, size.y) : 1f;
                s *= scale;
                int frame = ItemFrame(item.Type, tex);
                float ix = cx - size.x * s / 2f, iy = cy - size.y * s / 2f;
                if (partial || frame > 0) Ui.PutClipped(_icon, tex, 0, frame * (int)size.y, (int)size.x, (int)size.y, ix, iy, s, ic, clip);
                else Ui.Put(_icon, tex, ix, iy, s, ic);
            }
            float textFade = coin?.TextFade ?? -1f, ts = scale * (coin?.TextScale ?? 1f);
            if (ammo != null) _stack.Show(ammo, x + 8f * scale, y + 30f * scale, scale * 0.8f, new Color(1f, 1f, 1f, itemAlpha));
            else if (partial && y + 26f * scale + 14f * scale > clip.Value.yMax) _stack.Hide();
            else if (has && (item.Stack > 1 || textFade > 0f)) _stack.Show(IdStrings.Of("", item.Stack), x + 10f * scale, y + 26f * scale, ts, new Color(1f, 1f, 1f, itemAlpha * (textFade > 0f ? textFade : 1f)));
            else _stack.Hide();
        }

        private static int ItemFrame(int type, string tex)
        {
            if (!tex.StartsWith("Images/Item_", System.StringComparison.Ordinal)
                || !(VanillaData.Dict("itemFrameAnim") is System.Collections.Generic.Dictionary<string, object> anims) || !anims.TryGetValue(IdStrings.Of("", type), out object v)
                || !(v is System.Collections.Generic.List<object> a) || a.Count < 3) return 0;
            int frames = VanillaData.Int(VanillaData.Dict("itemFrames"), IdStrings.Of("", type), 1), ticks = System.Convert.ToInt32(a[0]);
            if (frames <= 1 || ticks <= 0 || System.Convert.ToInt32(a[2]) != 0) return 0;
            int step = TerraHud.UiFrames / ticks, i = step % frames;
            if (System.Convert.ToInt32(a[1]) != 0) { int k = step % (frames * 2 - 2); i = k < frames ? k : frames * 2 - 2 - k; }
            return i;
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
