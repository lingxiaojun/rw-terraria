using System.Collections.Generic;
using System.Linq;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 晶塔世界图左侧的晶塔列表：按区域分组（可折叠），列出已解锁晶塔的房间与格坐标，点击让地图定位；整栏可收成边缘把手。
    internal sealed class PylonSidebar
    {
        private const float X = 10f, Y = 50f, W = 236f, HeadH = 34f, RegionH = 26f, RowH = 24f, Arrow = 10f, Scroll = 30f;

        private static readonly Color Back = Ui.Pm(23f * 0.925f, 25f * 0.925f, 81f * 0.925f, 255f * 0.85f),
            Gold = new Color(1f, 0.9f, 0.5f), Dim = new Color(0.7f, 0.72f, 0.8f, 0.85f), HoverBack = new Color(1f, 1f, 1f, 0.08f);

        private static bool _collapsed;
        private static readonly HashSet<string> Folded = new HashSet<string>();

        private readonly FContainer _c = new FContainer();
        private readonly PanelView _panel;
        private readonly FSprite _hover, _line;
        private readonly List<TextView> _texts = new List<TextView>();
        private readonly List<TriangleMesh> _arrows = new List<TriangleMesh>();
        private int _textUsed, _arrowUsed;
        private float _scroll;

        internal PylonSidebar(FContainer parent)
        {
            parent.AddChild(_c);
            _panel = new PanelView(_c);
            _hover = Ui.Sprite(_c);
            _line = Ui.Sprite(_c);
        }

        private TextView Text(string s, float x, float y, float scale, Color color)
        {
            if (_textUsed == _texts.Count) _texts.Add(new TextView(_c, TerraFontId.MouseText));
            TextView t = _texts[_textUsed++];
            t.Show(s, x, y, scale, color);
            return t;
        }

        private void ArrowAt(float x, float y, float deg, Color color)
        {
            if (_arrowUsed == _arrows.Count)
            {
                var t = new TriangleMesh("Futile_White", new[] { new TriangleMesh.Triangle(0, 1, 2) }, false);
                _c.AddChild(t);
                _arrows.Add(t);
            }
            TriangleMesh a = _arrows[_arrowUsed++];
            float r = deg * Mathf.Deg2Rad, c = Mathf.Cos(r), sn = Mathf.Sin(r), h = Arrow / 2f;
            Vector2[] pts = { new Vector2(-h * 0.6f, -h), new Vector2(-h * 0.6f, h), new Vector2(h * 0.8f, 0f) };
            for (int i = 0; i < 3; i++)
            {
                Vector2 v = new Vector2(pts[i].x * c - pts[i].y * sn, pts[i].x * sn + pts[i].y * c);
                a.MoveVertice(i, new Vector2(x + v.x, Ui.H - (y + v.y)));
            }
            a.color = color;
            a.isVisible = true;
        }

        private static string Coords(Pylon p) => p.Placed ? $"({p.Sx / 2}, {p.Sy / 2})" : $"({p.Hint.x}, {p.Hint.y})";

        internal bool Draw(PylonWorldMap map, RainWorldGame game, Pylon near, Vector2 m, bool press, ref float wheel)
        {
            _textUsed = _arrowUsed = 0;
            _hover.isVisible = false;
            bool over;
            if (_collapsed)
            {
                const float w = 26f, h = 60f;
                over = Ui.In(m, X, Y, w, h);
                _panel.Draw(X, Y, w, h, over ? Back * 1.25f : Back);
                _line.isVisible = false;
                ArrowAt(X + w / 2f, Y + h / 2f, 0f, over ? Gold : Color.white);
                if (over && press) _collapsed = false;
            }
            else over = DrawList(map, game, near, m, press, ref wheel);
            for (int i = _textUsed; i < _texts.Count; i++) _texts[i].Hide();
            for (int i = _arrowUsed; i < _arrows.Count; i++) _arrows[i].isVisible = false;
            if (over) wheel = 0f;
            return over;
        }

        private bool DrawList(PylonWorldMap map, RainWorldGame game, Pylon near, Vector2 m, bool press, ref float wheel)
        {
            var groups = new List<(MapRegion region, List<Pylon> open, int total)>();
            float content = 0f;
            string current = near?.Region;
            foreach (MapRegion r in WorldMapData.Regions(game).OrderBy(r => r.Code == current ? 0 : 1))
            {
                List<Pylon> all = Pylons.Of(r.Code);
                if (all.Count == 0) continue;
                var open = all.FindAll(p => Pylons.Unlocked(game, p));
                groups.Add((r, open, all.Count));
                content += RegionH + (Folded.Contains(r.Code) ? 0f : open.Count * RowH);
            }
            float maxH = Ui.H - Y - 60f, view = Mathf.Min(content, maxH - HeadH - 8f), h = HeadH + view + 8f;
            bool over = Ui.In(m, X, Y, W, h);
            if (over && wheel != 0f) _scroll -= wheel * Scroll;
            _scroll = Mathf.Clamp(_scroll, 0f, Mathf.Max(0f, content - view));

            _panel.Draw(X, Y, W, h, Back);
            Text(Lang.Get("map.sidebar.title"), X + 14f, Y + 8f, 0.95f, Gold);
            bool overClose = Ui.In(m, X + W - 34f, Y, 34f, HeadH);
            ArrowAt(X + W - 18f, Y + HeadH / 2f, 180f, overClose ? Gold : Color.white);
            if (overClose && press) { _collapsed = true; return true; }
            Ui.Stretch(_line, Futile.atlasManager.GetElementWithName("pixel"), X + 10f, Y + HeadH, W - 20f, 1f, new Color(1f, 1f, 1f, 0.2f));

            float top = Y + HeadH + 4f, bottom = top + view, y = top - _scroll;
            if (groups.Count == 0) Text(Lang.Get("map.sidebar.empty"),X + 16f, top + 4f, 0.85f, Dim);
            foreach (var (r, open, total) in groups)
            {
                bool folded = Folded.Contains(r.Code);
                if (Row(m, y, RegionH, top, bottom, out bool headOver))
                {
                    ArrowAt(X + 18f, y + RegionH / 2f, folded ? 0f : 90f, headOver ? Gold : Dim);
                    string name = map.RegionName(r.Code);
                    TextView t = Text(name, X + 30f, y + 4f, 0.85f, headOver ? Gold : Color.white);
                    Text($"{open.Count}/{total}", X + 36f + t.Measure(name, 0.85f).x, y + 5f, 0.75f, Dim);
                    if (headOver && press) { if (folded) Folded.Remove(r.Code); else Folded.Add(r.Code); }
                }
                y += RegionH;
                if (folded) continue;
                foreach (Pylon p in open)
                {
                    if (Row(m, y, RowH, top, bottom, out bool rowOver))
                    {
                        bool here = p == near;
                        Color c = here ? Gold : rowOver ? Color.white : new Color(0.88f, 0.9f, 0.95f);
                        TextView t = Text(p.Room, X + 34f, y + 3f, 0.8f, c);
                        if (here) Text(Lang.Get("map.sidebar.here"),X + 40f + t.Measure(p.Room, 0.8f).x, y + 4f, 0.7f, Gold);
                        string xy = Coords(p);
                        Text(xy, X + W - 14f - t.Measure(xy, 0.75f).x, y + 4f, 0.75f, Dim);
                        if (rowOver && press) map.Focus(p);
                    }
                    y += RowH;
                }
            }
            return over;
        }

        private bool Row(Vector2 m, float y, float h, float top, float bottom, out bool over)
        {
            over = false;
            if (y < top - 0.5f || y + h > bottom + 0.5f) return false;
            over = Ui.In(m, X + 4f, y, W - 8f, h);
            if (over) Ui.Stretch(_hover, Futile.atlasManager.GetElementWithName("pixel"), X + 4f, y, W - 8f, h, HoverBack);
            return true;
        }
    }
}
