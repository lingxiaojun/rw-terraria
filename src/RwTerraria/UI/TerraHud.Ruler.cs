using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed partial class TerraHud
    {
        private const int RulerPool = 200;
        private const string BuilderTex = "Images/UI/BuilderIcons", ToggleHoverTex = "Images/UI/InfoIcon_13";
        private static readonly Vector2 RulerToggleAt = new Vector2(10f, 77f);
        private const string RulerTex = "Images/Extra_2";
        private static readonly Color RulerColor = new Color(0.24f, 0.8f, 0.9f);
        private FSprite[] _ruler;
        private TextView _rulerText;

        private void DrawRuler(bool show)
        {
            if (_ruler == null)
            {
                _ruler = new FSprite[RulerPool];
                for (int i = 0; i < RulerPool; i++) _ruler[i] = Ui.Sprite(World);
                _rulerText = new TextView(_text, TerraFontId.MouseText);
            }
            int n = 0;
            RoomCamera cam = _player.room?.game.cameras[0];
            float speed = PlayerBody.For(_player).Velocity.magnitude;
            if (show && cam != null && cam.room == _player.room && !_player.dead && !_player.inShortcut && speed <= 6f && Inv.RulerOn)
            {
                float roomH = FineGrid.For(_player.room).Height * 10f;
                Rect body = PlayerBody.For(_player).Body;
                Vector2 mouse = TerraScale.ToTerra(TerraInput.MouseRoom(cam), roomH);
                const int T = TerraTiles.Tile;
                bool flipped = TerraPlayerState.For(_player).GravDir < 0f;
                if (flipped) mouse.y += T;
                int x = (int)body.center.x / T, y = (int)(body.yMax - 2f) / T - (flipped ? 1 : 0);
                int mx = Mathf.FloorToInt(mouse.x / T), my = Mathf.FloorToInt(mouse.y / T);
                if (mx != x) x += mouse.x < body.center.x ? -1 : 1;
                int dx = mx - x, dy = my - y;
                if (dx != 0 || dy != 0)
                {
                    float fade = speed >= 2f ? 1f - (speed - 2f) / 6f : 1f;
                    var c = new Color(RulerColor.r, RulerColor.g, RulerColor.b, 0.8f * fade);
                    float s = T * TerraScale.Px * TerraScale.Zoom(cam);
                    void Cell(int i, int j, int frame)
                    {
                        if (n >= RulerPool) return;
                        Vector2 f = TerraScale.RoomToScreen(cam, TerraScale.ToRoom(new Vector2(i * T, j * T), roomH));
                        Ui.Stretch(_ruler[n++], Textures.Part(RulerTex, 0, frame, T, T), f.x, Ui.H - f.y, s, s, c);
                    }
                    Cell(x, y, 0);
                    for (int k = 1; k <= Mathf.Abs(dx); k++) Cell(x + k * (int)Mathf.Sign(dx), y, k == Mathf.Abs(dx) ? 0 : dx > 0 ? 16 : 32);
                    for (int k = 1; k <= Mathf.Abs(dy); k++) Cell(mx, y + k * (int)Mathf.Sign(dy), k == Mathf.Abs(dy) ? 0 : dy > 0 ? 48 : 64);
                    Vector2 m = MouseT();
                    _rulerText.Show((Mathf.Abs(dx) + 1) + "x" + (Mathf.Abs(dy) + 1), m.x + 16f, m.y, 0.8f, RulerColor);
                }
            }
            for (int i = n; i < RulerPool; i++) _ruler[i].isVisible = false;
            if (n == 0) _rulerText.Hide();
        }

        private bool _rulerToggleHover;

        private bool RulerToggleHovered(Vector2 m) => Inv.Open && Mathf.Abs(m.x - RulerToggleAt.x) < 7f && Mathf.Abs(m.y - RulerToggleAt.y) < 7f;

        private string DrawRulerToggle(bool show, Vector2 m)
        {
            bool hover = show && RulerToggleHovered(m);
            if (hover && !_rulerToggleHover) Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
            _rulerToggleHover = hover;
            if (!show) { _rulerIcon.isVisible = _rulerGlow.isVisible = false; return null; }
            bool on = Inv.RulerOn;
            Ui.Stretch(_rulerIcon, Textures.Part(BuilderTex, 0, 16, 14, 14), RulerToggleAt.x - 7f, RulerToggleAt.y - 7f, 14f, 14f, on ? Color.white : new Color(127 / 255f, 127 / 255f, 127 / 255f));
            if (hover)
            {
                Vector2 g = Textures.Size(ToggleHoverTex);
                Ui.Stretch(_rulerGlow, Textures.Part(ToggleHoverTex, 0, 0, (int)g.x, (int)g.y), RulerToggleAt.x - g.x / 2f, RulerToggleAt.y - g.y / 2f, g.x, g.y, new Color(1f, 231f / 255f, 69f / 255f));
            }
            else _rulerGlow.isVisible = false;
            return hover ? VanillaDataSys.TerraLang.Get(on ? "GameUI.RulerOn" : "GameUI.RulerOff") : null;
        }
    }
}
