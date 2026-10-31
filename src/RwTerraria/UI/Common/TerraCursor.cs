using UnityEngine;

namespace RwTerraria.UI
{
    // 智能光标开启时换用 Cursor_12 描边与 Cursor_1；快速移动/收藏时只画白色 Cursor_N
    internal sealed class TerraCursor
    {
        private static readonly Color32 MouseColor = new Color32(255, 50, 95, 255);
        private static readonly Vector2[] Border = { new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(0f, -1f), new Vector2(-1f, 0f) };

        private readonly FSprite[] _border = new FSprite[4];
        private readonly FSprite _shadow, _main;
        private float _alpha = 1f;
        private int _dir = -1;

        internal float Scale { get; private set; } = 1.1f;

        internal TerraCursor(FContainer c)
        {
            for (int i = 0; i < 4; i++) _border[i] = Ui.Sprite(c);
            _shadow = Ui.Sprite(c);
            _main = Ui.Sprite(c);
        }

        internal void Step()
        {
            _alpha += _dir * 0.015f;
            if (_alpha >= 1f) { _alpha = 1f; _dir = -1; }
            if (_alpha <= 0.6f) { _alpha = 0.6f; _dir = 1; }
            Scale = _alpha * 0.3f + 0.7f + 0.1f;
        }

        internal void Draw(Vector2 m, bool visible, bool smart = false, int cursorOverride = -1)
        {
            if (!visible) { Hide(); return; }
            if (cursorOverride >= 0)
            {
                foreach (FSprite s in _border) s.isVisible = false;
                _shadow.isVisible = false;
                Ui.Put(_main, "Images/UI/Cursor_" + cursorOverride, m.x, m.y, Scale, Color.white);
                return;
            }
            float a = 255f * (_alpha * 0.3f + 0.7f);
            float r = MouseColor.r * _alpha, g = MouseColor.g * _alpha, b = MouseColor.b * _alpha;
            for (int i = 0; i < 4; i++)
            {
                Vector2 p = m + Border[i] + new Vector2(2f, 2f) - new Vector2(2f, 2f) * Scale * 1.1f;
                Ui.Put(_border[i], smart ? "Images/UI/Cursor_12" : "Images/UI/Cursor_11", p.x, p.y, Scale * 1.1f, Ui.Pm(64f, 64f, 64f, 64f));
            }
            Vector2 bonus = new Vector2(2f, 2f);
            Ui.Put(_shadow, smart ? "Images/UI/Cursor_1" : "Images/UI/Cursor_0", m.x + bonus.x + 1f, m.y + bonus.y + 1f, Scale * 1.1f, Ui.Pm(r * 0.2f, g * 0.2f, b * 0.2f, a * 0.5f));
            Ui.Put(_main, smart ? "Images/UI/Cursor_1" : "Images/UI/Cursor_0", m.x + bonus.x, m.y + bonus.y, Scale, Ui.Pm(r, g, b, a));
        }

        internal void Hide()
        {
            foreach (FSprite s in _border) s.isVisible = false;
            _shadow.isVisible = _main.isVisible = false;
        }
    }
}
