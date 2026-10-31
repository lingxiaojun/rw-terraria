using System.Collections.Generic;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    /// <summary>
    /// 即时模式菜单的按 id 复用的控件池：每帧 Begin → 绘制时按 id 取文字/九宫格/贴图并登记命中矩形 → End 隐藏本帧未用到的。
    /// 层级按本帧取用顺序（后取的在上，与泰拉按绘制顺序叠放一致），不按首次创建顺序；Hover 为本帧第一个包含鼠标的 Hit；坐标同 Ui（泰拉屏幕坐标）。
    /// </summary>
    internal sealed class UiPool
    {
        private readonly FContainer _c, _textLayer;
        private readonly bool _outline;
        private readonly Dictionary<string, TextView> _texts = new Dictionary<string, TextView>();
        private readonly Dictionary<string, SlicedView[]> _boxes = new Dictionary<string, SlicedView[]>();
        private readonly Dictionary<string, FSprite> _sprites = new Dictionary<string, FSprite>();
        private readonly Dictionary<string, TriangleMesh> _meshes = new Dictionary<string, TriangleMesh>();
        private readonly Dictionary<string, Rect> _rects = new Dictionary<string, Rect>();
        private readonly HashSet<string> _used = new HashSet<string>();
        private readonly List<FNode> _order = new List<FNode>(), _lastOrder = new List<FNode>();

        internal string Hover { get; private set; }

        internal UiPool(FContainer c, bool outline = true, FContainer textLayer = null) { _c = c; _outline = outline; _textLayer = textLayer ?? c; }

        internal void Begin()
        {
            _used.Clear();
            _order.Clear();
            _rects.Clear();
            Hover = null;
        }

        internal void End()
        {
            foreach (var kv in _texts) if (!_used.Contains(kv.Key)) kv.Value.Hide();
            foreach (var kv in _boxes) if (!_used.Contains(kv.Key)) foreach (SlicedView v in kv.Value) v.Hide();
            foreach (var kv in _sprites) if (!_used.Contains(kv.Key)) kv.Value.isVisible = false;
            foreach (var kv in _meshes) if (!_used.Contains(kv.Key)) kv.Value.isVisible = false;
            bool same = _order.Count == _lastOrder.Count;
            for (int i = 0; same && i < _order.Count; i++) same = _order[i] == _lastOrder[i];
            if (same) return;
            foreach (FNode n in _order) n.MoveToFront();
            _lastOrder.Clear();
            _lastOrder.AddRange(_order);
        }

        internal void HideAll()
        {
            foreach (TextView v in _texts.Values) v.Hide();
            foreach (SlicedView[] b in _boxes.Values) foreach (SlicedView v in b) v.Hide();
            foreach (FSprite s in _sprites.Values) s.isVisible = false;
            foreach (TriangleMesh m in _meshes.Values) m.isVisible = false;
            Hover = null;
        }

        internal Rect? RectOf(string id) => _rects.TryGetValue(id, out Rect r) ? r : (Rect?)null;

        internal void Place(string id, Rect r) => _rects[id] = r;

        internal void Hit(string id, Rect r, Vector2 m)
        {
            _rects[id] = r;
            if (Hover == null && r.Contains(m)) Hover = id;
        }

        /// <summary>(ax, ay) 为锚点，返回所占矩形。同一 id 的字体以首次创建为准。</summary>
        internal Rect Text(string id, string text, TerraFontId font, float x, float y, float ax, float ay, float scale, Color color, float maxWidth = float.PositiveInfinity)
        {
            if (!_texts.TryGetValue(id, out TextView v)) _texts[id] = v = new TextView(_textLayer, font, _outline);
            _used.Add(id);
            _order.Add(v.Node);
            Vector2 size = v.Measure(text, scale);
            if (size.x > maxWidth)
            {
                string source = text;
                int end = source.Length;
                do { text = source.Substring(0, --end) + "…"; size = v.Measure(text, scale); }
                while (end > 0 && size.x > maxWidth);
            }
            var r = new Rect(x - size.x * ax, y - size.y * ay, size.x, size.y);
            v.Show(text, r.x, r.y, scale, color);
            return r;
        }

        internal SlicedView[] Boxes(string id, int n)
        {
            if (!_boxes.TryGetValue(id, out SlicedView[] b))
            {
                b = new SlicedView[n];
                for (int i = 0; i < n; i++) b[i] = new SlicedView(_c);
                _boxes[id] = b;
            }
            _used.Add(id);
            foreach (SlicedView v in b) _order.AddRange(v.Parts);
            return b;
        }

        internal TriangleMesh Mesh(string id, string element)
        {
            if (!_meshes.TryGetValue(id, out TriangleMesh mesh))
            {
                mesh = new TriangleMesh(element, new[] { new TriangleMesh.Triangle(0, 1, 2), new TriangleMesh.Triangle(1, 2, 3) }, false);
                _meshes[id] = mesh; _c.AddChild(mesh);
            }
            else mesh.element = Futile.atlasManager.GetElementWithName(element);
            _used.Add(id); _order.Add(mesh); mesh.isVisible = true;
            return mesh;
        }

        internal FSprite Sprite(string id)
        {
            if (!_sprites.TryGetValue(id, out FSprite s)) _sprites[id] = s = Ui.Sprite(_c);
            _used.Add(id);
            _order.Add(s);
            return s;
        }
    }
}
