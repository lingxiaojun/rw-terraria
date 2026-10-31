using RwTerraria.Core;
using RwTerraria.Combat;
using UnityEngine;

namespace RwTerraria.UI
{
    // 小地图（mapStyle 1）与覆盖地图（2），以玩家为中心；缩放为每泰拉格的像素，1 地图像素 = 2 泰拉格。
    internal sealed class MinimapView
    {
        private const string Dir = "Images/UI/Minimap/Default/";
        private const float Size = 240f, DefaultScale = 1.05f, FadedAlpha = 0.3f, FadeFrames = 10f, NearTiles = 2f;
        private static readonly string[] Buttons = { "MinimapButton_Reset", "MinimapButton_ZoomIn", "MinimapButton_ZoomOut" };
        private static readonly Vector2[] ButtonPos = { new Vector2(150f, 240f), new Vector2(202f, 240f), new Vector2(176f, 240f) };

        internal static float Scale = DefaultScale, Alpha = 1f, Cover = 1f, OverlayScale = 2.5f, OverlayAlpha = 0.35f;

        private readonly FSprite _back, _frame, _button;
        private readonly MapCanvas _mini, _overlay;
        private int _hover = -1;
        private bool _lastHeld;

        internal bool CapturesMouse { get; private set; }

        internal MinimapView(FContainer under, FContainer over)
        {
            _overlay = new MapCanvas(under);
            _back = Ui.Sprite(over);
            _mini = new MapCanvas(over);
            _frame = Ui.Sprite(over);
            _button = Ui.Sprite(over);
        }

        internal static Rect Area => new Rect(Ui.W - 292f, 90f, Size, Size);
        private static Vector2 FramePos => new Vector2(Ui.W - 292f + 4f - 8f, 90f + 4f - 15f);

        internal void Frame(int style, Vector2 m, bool held, System.Action play, Player p)
        {
            CapturesMouse = false;
            bool pressed = held && !_lastHeld;
            _lastHeld = held;
            bool zin = TerraInput.HeldRaw(TerraAction.MapZoomIn), zout = TerraInput.HeldRaw(TerraAction.MapZoomOut);
            bool up = TerraInput.HeldRaw(TerraAction.MapAlphaUp), down = TerraInput.HeldRaw(TerraAction.MapAlphaDown);
            int hover = style == 1 ? ButtonAt(m) : -1;
            if (hover >= 0)
            {
                CapturesMouse = true;
                if (hover != _hover) play?.Invoke();
                if (held)
                {
                    if (hover == 0 && pressed) Scale = DefaultScale;
                    zin |= hover == 1;
                    zout |= hover == 2;
                }
                if (pressed) play?.Invoke();
            }
            _hover = hover;
            if (style == 1)
            {
                Cover = Mathf.MoveTowards(Cover, Covering(p, m) ? FadedAlpha : 1f, (1f - FadedAlpha) / FadeFrames);
                if (zin) Scale *= 1.025f;
                if (zout) Scale *= 0.975f;
                if (up) Alpha += 0.015f;
                if (down) Alpha -= 0.015f;
            }
            else if (style == 2)
            {
                if (zin) OverlayScale *= 1.05f;
                if (zout) OverlayScale *= 0.95f;
                if (up) OverlayAlpha += 0.015f;
                if (down) OverlayAlpha -= 0.015f;
            }
            Scale = Mathf.Clamp(Scale, 0.2f, 3f);
            OverlayScale = Mathf.Clamp(OverlayScale, 0.5f, 16f);
            Alpha = Mathf.Clamp(Alpha, 0.01f, 1f);
            OverlayAlpha = Mathf.Clamp(OverlayAlpha, 0.01f, 1f);
        }

        // 玩家碰撞体、光标或 2 格内的活敌对生物与小地图重叠时淡出
        private static bool Covering(Player p, Vector2 m)
        {
            Rect a = Area;
            if (a.Contains(m) && ButtonAt(m) < 0) return true;
            Room room = p?.room;
            if (room == null || room.game.cameras[0].room != room) return false;
            RoomCamera cam = room.game.cameras[0];
            float zoom = TerraScale.Zoom(cam);
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
            {
                Creature c = ac.realizedCreature;
                if (c == null || c.room != room || (c != p && (c.dead || CreatureHealth.IsCritter(c) || CreatureHealth.For(c).LifeMax <= 5))) continue;
                float pad = c == p ? 0f : NearTiles * 20f;
                foreach (BodyChunk b in c.bodyChunks)
                {
                    Vector2 s = TerraScale.RoomToScreen(cam, b.pos, 1f);
                    s.y = Ui.H - s.y;
                    float r = (b.rad + pad) * zoom;
                    if (s.x + r > a.xMin && s.x - r < a.xMax && s.y + r > a.yMin && s.y - r < a.yMax) return true;
                }
            }
            return false;
        }
        private static int ButtonAt(Vector2 m)
        {
            for (int i = 0; i < 3; i++)
            {
                Vector2 size = Textures.Size(Dir + Buttons[i]);
                Vector2 c = FramePos + ButtonPos[i] + size / 2f, half = Vector2.Max(size, new Vector2(22f, 22f)) / 2f;
                if (Mathf.Abs(m.x - c.x) < half.x && Mathf.Abs(m.y - c.y) < half.y) return i;
            }
            return -1;
        }

        internal string Draw(Player p, RegionMap map, int style, Vector2 m)
        {
            string tip = null;
            if (style == 1)
            {
                _overlay.Hide();
                Rect a = Area;
                Ui.Stretch(_back, Futile.atlasManager.GetElementWithName("pixel"), a.x - 2f, a.y - 2f, 244f, 244f, new Color(0f, 0f, 0f, Alpha * Cover));
                Center(_mini, p, map, a, Scale * 2f);
                _mini.Draw(map, p, Alpha * Cover, Mathf.Min(1f, (Scale * 0.5f + 1f) / 3f), Cover);
                if (_mini.Hover(m, out MapIcon icon)) tip = icon.Text;
                Vector2 f = FramePos;
                Ui.Put(_frame, Dir + "MinimapFrame", f.x, f.y, 1f, new Color(1f, 1f, 1f, Cover));
                if (_hover >= 0) Ui.Put(_button, Dir + Buttons[_hover], f.x + ButtonPos[_hover].x, f.y + ButtonPos[_hover].y, 1f, new Color(1f, 1f, 1f, Cover));
                else _button.isVisible = false;
            }
            else
            {
                _mini.Hide();
                _back.isVisible = _frame.isVisible = _button.isVisible = false;
                if (style == 2)
                {
                    Center(_overlay, p, map, new Rect(0f, 0f, Ui.W, Ui.H), OverlayScale * 2f);
                    _overlay.Draw(map, p, OverlayAlpha, Mathf.Min(1f, (OverlayScale * 0.4f + 1f) / 3f));
                }
                else _overlay.Hide();
            }
            return tip;
        }

        private static void Center(MapCanvas c, Player p, RegionMap map, Rect area, float z)
        {
            c.Clip = area;
            c.Z = z;
            c.ScreenCenter = area.center;
            if (map != null && p.room != null && p.room.world.region?.name == map.Region)
                c.MapCenter = map.ToMap(p.room.abstractRoom.index, p.mainBodyChunk.pos);
        }

        internal void Hide()
        {
            _mini.Hide();
            _overlay.Hide();
            _back.isVisible = _frame.isVisible = _button.isVisible = false;
            CapturesMouse = false;
        }
    }
}
