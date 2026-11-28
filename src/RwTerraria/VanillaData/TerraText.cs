using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.VanillaDataSys
{
    internal enum TerraFontId { MouseText, ItemStack, CombatText, CombatCrit, DeathText }

    /// <summary>泰拉字体文字；缩小显示用双线性采样的副本，否则丢像素成噪点。</summary>
    internal static class TerraText
    {
        internal const float DefaultSpread = 1.5f;

        internal static FNode Make(string text, TerraFontId font, float scale, Color color) =>
            Make(text, font, scale, color, true, DefaultSpread);

        internal static FNode Make(string text, TerraFontId font, float scale, Color color, bool outline, float spread = DefaultSpread)
        {
            var f = Get(font);
            if (f == null)
                return new FLabel(RWCustom.Custom.GetFont(), text) { color = color, scale = scale, alignment = FLabelAlignment.Left, anchorY = 0f };
            var node = new Node { Font = f, Scale = scale, Outline = outline, Spread = spread };
            node.Rebuild(text ?? "", color, scale < 0.99f);
            return node;
        }

        internal static void Set(FNode node, string text, Color color, bool smooth = false)
        {
            if (node is Node n) n.Rebuild(text ?? "", color, smooth || n.Scale < 0.99f);
            else if (node is FLabel l) { l.text = text; l.color = color; }
        }

        internal static Vector2 Measure(string text, TerraFontId font, float scale)
        {
            var f = Get(font);
            if (f == null) return new Vector2((text ?? "").Length * 6f * scale, 15f * scale);
            f.Data.Measure(text ?? "", out float w, out float h);
            return new Vector2(w * scale, h * scale);
        }

        internal sealed class Node : FContainer
        {
            internal Font Font;
            internal float Scale, Spread;
            internal bool Outline, Smooth;
            internal string Text;
            internal Color Color;
            private readonly List<FSprite> _sprites = new List<FSprite>();
            private readonly List<bool> _shadows = new List<bool>();

            internal void Rebuild(string text, Color color, bool smooth)
            {
                if (text == Text && smooth == Smooth)
                {
                    if (color == Color) return;
                    Color = color;
                    var dark = new Color(0f, 0f, 0f, color.a);
                    for (int i = 0; i < _sprites.Count; i++) _sprites[i].color = _shadows[i] ? dark : color;
                    return;
                }
                Text = text;
                Color = color;
                Smooth = smooth;
                var shadow = new Color(0f, 0f, 0f, color.a);
                Font.Data.Measure(text, out _, out float mh);
                int used = 0;
                Font.Data.Draw(text, Outline, Spread, (g, x, y, ox, oy, isShadow) =>
                {
                    if (g.W <= 0 || g.H <= 0) return;
                    var el = Font.Element(g, Smooth);
                    if (el == null) return;
                    FSprite s;
                    if (used < _sprites.Count) { s = _sprites[used]; s.element = el; _shadows[used] = isShadow; }
                    else
                    {
                        s = new FSprite(el) { anchorX = 0f, anchorY = 0f };
                        _sprites.Add(s);
                        _shadows.Add(isShadow);
                        AddChild(s);
                    }
                    used++;
                    s.scale = Scale;
                    s.color = isShadow ? shadow : color;
                    s.x = x * Scale + ox;
                    s.y = (mh - y - g.H) * Scale - oy;
                });
                for (int i = _sprites.Count - 1; i >= used; i--)
                {
                    _sprites[i].RemoveFromContainer();
                    _sprites.RemoveAt(i);
                    _shadows.RemoveAt(i);
                }
            }
        }

        internal sealed class Font
        {
            internal TerraFontData Data;
            internal string Name;
            private readonly Dictionary<int, FAtlas> _atlases = new Dictionary<int, FAtlas>();
            private readonly Dictionary<long, FAtlasElement> _elements = new Dictionary<long, FAtlasElement>();

            internal FAtlasElement Element(TerraGlyph g, bool smooth)
            {
                long key = (smooth ? 1L << 62 : 0L) | (long)g.Page << 40 | (long)g.X << 20 | (long)g.Y;
                if (_elements.TryGetValue(key, out var el)) return el;
                var atlas = Atlas(g.Page, smooth);
                el = atlas?.CreateUnnamedElement(g.X, Data.PageHeight(g.Page) - g.Y - g.H, g.W, g.H);
                _elements[key] = el;
                return el;
            }

            private FAtlas Atlas(int page, bool smooth)
            {
                int key = smooth ? ~page : page;
                if (_atlases.TryGetValue(key, out var a)) return a;
                try
                {
                    var tex = Textures.Build(Data.DecodePage(page));
                    if (smooth) tex.filterMode = FilterMode.Bilinear;
                    tex.name = "rwterraria_font_" + Name + "_" + page + (smooth ? "_smooth" : "");
                    a = Futile.atlasManager.LoadAtlasFromTexture(tex.name, tex, false);
                }
                catch (System.Exception e) { Log.Error("font page " + Name + "/" + page + " failed: " + e.Message); }
                _atlases[key] = a;
                return a;
            }
        }

        private static readonly string[] Files = { "Mouse_Text", "Item_Stack", "Combat_Text", "Combat_Crit", "Death_Text" };
        private static readonly Dictionary<TerraFontId, Font> Fonts = new Dictionary<TerraFontId, Font>();

        private static Font Get(TerraFontId id)
        {
            if (Fonts.TryGetValue(id, out var f)) return f;
            string name = Files[(int)id];
            try
            {
                string dir = TerrariaInstall.ContentDir;
                if (dir == null) Log.Warn("Terraria install not found; TerraText falls back to FLabel");
                else
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    f = new Font { Name = name, Data = TerraFontData.Load(Path.Combine(dir, "Fonts", name + ".xnb"), Path.Combine(Path.Combine(Application.persistentDataPath, "rwterraria"), "fonts")) };
                    Log.Info("font " + name + " loaded in " + sw.ElapsedMilliseconds + " ms (" + f.Data.PageCount + " pages)");
                }
            }
            catch (System.Exception e) { Log.Error("font " + name + " failed: " + e.Message); }
            Fonts[id] = f;
            return f;
        }
    }
}
