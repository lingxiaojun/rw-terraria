using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 全屏地图：打开时世界内的移动与使用读作未按（WASD 平移地图）。
    // 区域视图与晶塔世界图（站在可用晶塔旁可切换）；两种视图里左键点已解锁晶塔请求传送。
    internal sealed class FullMap : HUD.HudPart
    {
        private enum View { Region, World }

        private const float DefaultScale = 2.5f, MaxScale = 16f;
        private static readonly HashSet<TerraAction> Block = new HashSet<TerraAction>
        {
            TerraAction.Left, TerraAction.Right, TerraAction.Up, TerraAction.Down, TerraAction.Jump, TerraAction.UseItem, TerraAction.Interact,
            TerraAction.Grapple, TerraAction.SmartCursor, TerraAction.SmartSelect,
        };

        internal static FullMap Current { get; private set; }
        internal static bool IsOpen => Current != null && Current._open;
        /// <summary>物品栏键关掉地图的 tick；该次按键物品栏不响应。</summary>
        internal static int ClosedByInventoryTick = -1;

        private readonly Player _player;
        private readonly FContainer _root = new FContainer();
        private readonly FSprite _bg, _backdrop, _close;
        private readonly FSprite[] _scroll = new FSprite[3];
        private readonly MapCanvas _canvas;
        private readonly PylonWorldMap _world;
        private readonly FContainer _ui = new FContainer();
        private readonly PanelView[] _tabs = new PanelView[2];
        private readonly TextView[] _tabText = new TextView[2];
        private readonly TextView _title, _hint, _tipText;
        private readonly Rect[] _tabRect = new Rect[2];
        private bool _open, _dragging;
        private View _view;
        private float _scale = DefaultScale;
        private Vector2 _center, _lastMouse;
        private Pylon _hoverPylon;
        private bool _wantCenter, _click;

        internal FullMap(HUD.HUD hud, Player player) : base(hud)
        {
            _player = player;
            Current = this;
            _bg = Ui.Sprite(_root);
            for (int i = 0; i < 3; i++) _scroll[i] = Ui.Sprite(_root);
            _backdrop = Ui.Sprite(_root);
            _canvas = new MapCanvas(_root);
            _world = new PylonWorldMap(_root, player);
            _root.AddChild(_ui);
            _title = new TextView(_ui, TerraFontId.DeathText);
            for (int i = 0; i < 2; i++)
            {
                _tabs[i] = new PanelView(_ui);
                _tabText[i] = new TextView(_ui, TerraFontId.MouseText);
            }
            _close = Ui.Sprite(_ui);
            _hint = new TextView(_ui, TerraFontId.MouseText);
            _tipText = new TextView(_ui, TerraFontId.MouseText);
            _root.isVisible = false;
        }

        internal bool WorldView => _open && _view == View.World;
        internal float Scale => _scale;

        internal static void Tick(Player p)
        {
            FullMap m = Current;
            if (m == null || m._player != p) return;
            bool busy = RoomWarp.Busy || RegionWarp.Busy;
            if (!m._open)
            {
                if (p.dead || busy || p.room == null || p.room.world.singleRoomWorld || BestiaryView.IsOpen) return;
                Pylon near = Pylons.Near(p);
                bool rightClick = near != null && !p.inShortcut && TerraInput.Pressed(TerraAction.Interact) && !TerraInput.UiCapturesMouse
                    && Pylons.Covers(near, TerraInput.MouseRoom(p.room.game.cameras[0]));
                if (TerraInput.PressedRaw(TerraAction.Map) || rightClick) m.Show(true, near != null ? View.World : View.Region);
                return;
            }
            if (p.dead || busy) { m.Show(false); return; }
            if (TerraInput.PressedRaw(TerraAction.Map)) { m.Show(false); return; }
            if (TerraInput.PressedRaw(TerraAction.Inventory)) { ClosedByInventoryTick = TerraInput.Ticks; m.Show(false); return; }
            if (m._view == View.World && Pylons.Near(p) == null) m.SetView(View.Region);
            if (TerraInput.PressedRaw(TerraAction.UseItem)) m._click = true;
            Vector2 dir = new Vector2((TerraInput.HeldRaw(TerraAction.Right) ? 1 : 0) - (TerraInput.HeldRaw(TerraAction.Left) ? 1 : 0),
                (TerraInput.HeldRaw(TerraAction.Up) ? 1 : 0) - (TerraInput.HeldRaw(TerraAction.Down) ? 1 : 0));
            if (m._view == View.Region) m._center += dir * 16f * TerraScale.FramesPerTick / m.Z;
            Pylon target = m._view == View.World ? PylonWorldMap.Hovered : m._hoverPylon;
            if (target != null && TerraInput.PressedRaw(TerraAction.UseItem))
            {
                string why = Pylons.Teleport(p, target);
                AutoTest.Runner.Trace($"map click {target}: {why ?? "teleporting"}");
                // 点晶塔先关地图，传不了时 HandleTeleportRequest 把原因发到聊天
                m.Show(false);
                if (why != null) TerraChat.Add(Refusal(why), new Color32(255, 240, 20, 255));
            }
        }

        private float Z => _scale * 2f;

        private void Show(bool on, View view = View.Region)
        {
            if (on == _open) return;
            _open = on;
            TerraInput.Blocked = on ? Block : null;
            if (on)
            {
                PlayerInventory inv = PlayerInventory.For(_player);
                if (inv.Open) TerraHud.Current?.CloseInventory(true);
                if (UI.NpcUi.Talk != null) UI.NpcUi.Close(_player, false);
                _scale = DefaultScale;
                _wantCenter = true;
                _click = false;
                SetView(view);
            }
            else
            {
                _world.Show(false);
                _hoverPylon = null;
            }
            Audio.TerraSound.PlayUi(on ? Audio.TerraSoundID.MenuOpen : Audio.TerraSoundID.MenuClose);
            AutoTest.Runner.Trace($"full map {(on ? "open (" + view + ")" : "closed")}");
        }

        private void SetView(View v)
        {
            _view = v;
            _world.Show(v == View.World);
        }

        internal void SetOpen(bool on, bool world)
        {
            if (on && _open) SetView(world ? View.World : View.Region);
            else Show(on, world ? View.World : View.Region);
        }

        private float MinScale(RegionMap m)
        {
            if (m == null) return 0.25f;
            float fit = Mathf.Min(Ui.W / Mathf.Max(1f, m.Bounds.width), Ui.H / Mathf.Max(1f, m.Bounds.height)) * 0.9f;
            return Mathf.Min(DefaultScale, fit / 2f);
        }

        public override void Draw(float timeStacker)
        {
            TerraHud.Attach(_root, h => h.Modal);
            _root.isVisible = _open;
            if (!_open || _player.room == null) return;
            TerraInput.UiCapturesMouse = true;
            RegionMap map = RegionMap.For(hud);
            Vector2 mouse = TerraInput.MouseScreen;
            Vector2 m = new Vector2(mouse.x, Ui.H - mouse.y);
            bool paused = _player.room.game.GamePaused;
            float wheel = paused ? 0f : Input.mouseScrollDelta.y;
            bool click = _click && !paused;
            _click = false;

            Ui.Stretch(_bg, Textures.Get("Images/MapBG" + Background()), 0f, 0f, Ui.W, Ui.H, Color.white);
            string tip = null;
            Color tipColor = Color.white;
            bool nearPylon = Pylons.Near(_player) != null;

            if (_view == View.Region)
            {
                float min = MinScale(map);
                if (wheel < 0f && _scale <= min + 0.0001f && nearPylon) SetView(View.World);
                else if (wheel != 0f) _scale = Mathf.Clamp(_scale * (1f + wheel * 0.3f), min, MaxScale);
                if (map != null && _wantCenter)
                {
                    _wantCenter = false;
                    _center = _player.room.world.region?.name == map.Region ? map.ToMap(_player.room.abstractRoom.index, _player.mainBodyChunk.pos) : map.Bounds.center;
                }
                bool held = TerraInput.HeldRaw(TerraAction.UseItem) && !OverUi(m);
                if (held && _dragging) _center += new Vector2(-(m.x - _lastMouse.x), m.y - _lastMouse.y) / Z;
                _dragging = held;
                _lastMouse = m;
                if (map != null)
                {
                    Rect b = map.Bounds;
                    _center.x = b.width * Z < Ui.W ? b.center.x : Mathf.Clamp(_center.x, b.xMin, b.xMax);
                    _center.y = b.height * Z < Ui.H ? b.center.y : Mathf.Clamp(_center.y, b.yMin, b.yMax);
                }
                _canvas.Clip = new Rect(0f, 0f, Ui.W, Ui.H);
                _canvas.ScreenCenter = new Vector2(Ui.W / 2f, Ui.H / 2f);
                _canvas.MapCenter = _center;
                _canvas.Z = Z;
                _backdrop.isVisible = false;
                if (map != null) DrawScroll(map);
                else foreach (FSprite s in _scroll) s.isVisible = false;
                _canvas.Draw(map, _player, 1f, Mathf.Min(1f, (_scale * 0.4f + 1f) / 3f) * 1.25f);
                _hoverPylon = null;
                if (_canvas.Hover(m, out MapIcon icon))
                {
                    tip = icon.Text;
                    if (icon.Pylon != null && icon.Pylon.Room != _player.room.abstractRoom.name)
                    {
                        _hoverPylon = nearPylon ? icon.Pylon : null;
                        tip = Lang.Get(nearPylon ? "map.pylon.clickTeleport" : "map.pylon.standToTeleport", "name", tip);
                        tipColor = new Color(1f, 0.9f, 0.5f);
                    }
                }
                else if (map != null)
                {
                    int room = map.RoomAt(_canvas.ToMap(m));
                    if (room >= 0) { tip = map.RoomName(room - map.FirstRoom); tipColor = new Color(1f, 1f, 1f, 0.75f); }
                }
                string region = map != null ? RegionTitle(map.Region) : "";
                _title.Show(region, Ui.W / 2f - _title.Measure(region, 0.8f).x / 2f, 12f, 0.8f, Color.white);
            }
            else
            {
                _canvas.Hide();
                _hoverPylon = null;
                foreach (FSprite s in _scroll) s.isVisible = false;
                Ui.Stretch(_backdrop, Futile.atlasManager.GetElementWithName("pixel"), 0f, 0f, Ui.W, Ui.H, new Color(0.02f, 0.03f, 0.06f, 0.82f));
                tip = _world.Draw(wheel, OverUi(m), click);
                _title.Hide();
            }

            DrawTabs(m, nearPylon, click, ref tip);
            bool overClose = Ui.In(m, 10f, Ui.H - 40f, 32f, 30f);
            Ui.Put(_close, "Images/Map_" + (overClose ? 4 : 0), 10f, Ui.H - 40f, 1f, overClose ? Color.white : new Color(1f, 1f, 1f, 130f / 255f));
            if (overClose && click) Show(false);
            _hint.Show(Lang.Get(_view == View.Region ? "map.hint.region" : "map.hint.world"),
                52f, Ui.H - 36f, 0.8f, new Color(1f, 1f, 1f, 0.7f));
            if (tip != null) DrawTip(m, tip, tipColor);
            else _tipText.Hide();
        }

        // 卷轴贴图中段 (40,5)-(888,243) 对齐区域范围（外扩 10 格），两端木轴按高度等比
        private void DrawScroll(RegionMap map)
        {
            const string tex = "Images/Map";
            const float left = 40f, right = 888f, top = 5f, bottom = 243f;
            Vector2 size = Textures.Size(tex);
            Vector2 a = _canvas.ToScreen(new Vector2(map.Bounds.xMin - 10f, map.Bounds.yMax + 10f)), b = _canvas.ToScreen(new Vector2(map.Bounds.xMax + 10f, map.Bounds.yMin - 10f));
            float sy = (b.y - a.y) / (bottom - top), y = a.y - top * sy, h = size.y * sy, roll = left * sy;
            Ui.Stretch(_scroll[0], Textures.Part(tex, 0, 0, (int)left, (int)size.y), a.x - roll, y, roll, h, Color.white);
            Ui.Stretch(_scroll[1], Textures.Part(tex, (int)left, 0, (int)(right - left), (int)size.y), a.x, y, b.x - a.x, h, Color.white);
            Ui.Stretch(_scroll[2], Textures.Part(tex, (int)right, 0, (int)(size.x - right), (int)size.y), b.x, y, (size.x - right) * sy, h, Color.white);
        }

        private bool OverUi(Vector2 m) => Ui.In(m, 10f, Ui.H - 40f, 32f, 30f) || _tabRect[0].Contains(m) || _tabRect[1].Contains(m);

        private void DrawTabs(Vector2 m, bool nearPylon, bool click, ref string tip)
        {
            string[] labels = { Lang.Get("map.tab.region"), Lang.Get("map.tab.world") };
            float x = 10f;
            for (int i = 0; i < 2; i++)
            {
                float w = _tabText[i].Measure(labels[i], 0.85f).x + 24f;
                var r = new Rect(x, 10f, w, 30f);
                _tabRect[i] = r;
                x += w + 6f;
                bool picked = (int)_view == i, enabled = i == 0 || nearPylon, over = r.Contains(m);
                Color back = picked ? Ui.Pm(73f, 94f, 171f, 240f) : Ui.Pm(63f, 82f, 151f, over && enabled ? 220f : 160f);
                _tabs[i].Draw(r.x, r.y, r.width, r.height, back);
                Color text = !enabled ? new Color(0.6f, 0.6f, 0.6f, 0.8f) : picked ? new Color(1f, 0.9f, 0.5f) : Color.white;
                _tabText[i].Show(labels[i], r.x + 12f, r.y + 5f, 0.85f, text);
                if (!over) continue;
                if (!enabled) tip = Lang.Get("map.tab.locked");
                else if (!picked && click) { SetView((View)i); hud.PlaySound(SoundID.MENU_Button_Standard_Button_Pressed); }
            }
        }

        private static string Refusal(string why)
        {
            switch (why)
            {
                case "already here": return Lang.Get("map.refuse.alreadyHere");
                case "not near a pylon": return Lang.Get("map.refuse.notNear");
                case "target locked": return Lang.Get("map.refuse.locked");
                case "busy": return Lang.Get("map.refuse.busy");
                default: return Lang.Get("map.refuse.other", "reason", why);
            }
        }

        private void DrawTip(Vector2 m, string text, Color color)
        {
            Vector2 size = _tipText.Measure(text, 1f);
            float x = m.x + 20f, y = m.y + 20f;
            if (x + size.x + 40f > Ui.W) x = Ui.W - size.x - 40f;
            if (y + size.y + 40f > Ui.H) y = Ui.H - size.y - 40f;
            _tipText.Show(text, x, y, 1f, color);
        }

        private string RegionTitle(string code)
        {
            string n = Region.GetRegionFullName(code, _player.room.game.StoryCharacter);
            InGameTranslator t = hud.rainWorld.inGameTranslator;
            return t != null ? t.Translate(n) : n;
        }

        private static Dictionary<string, object> _backgrounds;

        private int Background()
        {
            string region = _player.room?.world.region?.name;
            if (_backgrounds == null) _backgrounds = ContentDb.Obj(ContentDb.Read("world/worldmap.json"), "backgrounds") ?? new Dictionary<string, object>();
            return region != null && ContentDb.Has(_backgrounds, region) ? ContentDb.Int(_backgrounds, region, 1) : ContentDb.Int(_backgrounds, "default", 2);
        }

        public override void ClearSprites()
        {
            if (_open) TerraInput.Blocked = null;
            if (Current == this) Current = null;
            _world.Remove();
            _root.RemoveFromContainer();
        }
    }
}
