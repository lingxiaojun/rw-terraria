using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 全屏地图的晶塔视图：各区域按世界图位置摆开。
    internal sealed class PylonWorldMap
    {
        private const float CellW = 170f, CellH = 118f, IconScale = 0.8f, HoverScale = 1.3f, HitW = 15f, HitH = 19f, MaxZoom = 12f;

        private static readonly Color RoomColor = new Color(0.33f, 0.4f, 0.52f, 0.85f),
            HereColor = new Color(0.62f, 0.72f, 0.88f, 0.95f), LinkColor = new Color(0.5f, 0.55f, 0.7f, 0.45f), PlayerColor = new Color(1f, 0.85f, 0.3f, 1f);

        internal static PylonWorldMap Shown { get; private set; }

        internal static bool Open => Shown != null;

        internal static Pylon Hovered { get; private set; }

        private readonly Player _player;
        private readonly FContainer _root = new FContainer();
        private readonly FSprite _here;
        private readonly FContainer _top = new FContainer();
        private readonly PylonSidebar _side;
        private readonly List<(FSprite sprite, string region, string room, Vector2 at, Vector2 size)> _rooms = new List<(FSprite, string, string, Vector2, Vector2)>();
        private readonly List<(FSprite sprite, Vector2 a, Vector2 b)> _links = new List<(FSprite, Vector2, Vector2)>();
        private readonly List<(TextView view, string name, Vector2 at, float width)> _labels = new List<(TextView, string, Vector2, float)>();
        private readonly List<(Pylon pylon, FSprite sprite)> _icons = new List<(Pylon, FSprite)>();
        private readonly Dictionary<string, (Vector2 origin, float scale, MapRegion data)> _place = new Dictionary<string, (Vector2, float, MapRegion)>();
        private bool _built, _dragging;
        private float _zoom = 1f, _zoomTarget = 1f;
        private Vector2 _cam, _camTarget, _lastMouse;

        internal PylonWorldMap(FContainer parent, Player player)
        {
            _player = player;
            parent.AddChild(_root);
            _here = new FSprite("pixel") { scale = 6f, color = PlayerColor };
            _side = new PylonSidebar(_top);
            _root.isVisible = false;
        }

        private static Vector2 Mid => new Vector2(Ui.W / 2f, Ui.H / 2f);

        private Vector2 View(Vector2 layout) => Mid + (layout - _cam) * _zoom;

        private FSprite Pixel(Color c)
        {
            var s = new FSprite("pixel") { anchorX = 0f, anchorY = 1f, color = c };
            _root.AddChild(s);
            return s;
        }

        internal void Show(bool on)
        {
            _root.isVisible = on;
            Shown = on ? this : (Shown == this ? null : Shown);
            if (on)
            {
                _zoom = _zoomTarget = 1f;
                _cam = _camTarget = Mid;
                _dragging = false;
            }
            else Hovered = null;
        }

        private void Build()
        {
            _built = true;
            RainWorldGame game = _player.room.game;
            var regions = WorldMapData.Regions(game);
            Rect world = Rect.zero;
            bool any = false;
            foreach (MapRegion r in regions)
            {
                if (!(MapFlat.Of(r.Code) is MapFlat.Region f)) continue;
                var box = new Rect(f.At - r.Bounds.size / 2f, r.Bounds.size);
                world = any ? Rect.MinMaxRect(Mathf.Min(world.xMin, box.xMin), Mathf.Min(world.yMin, box.yMin), Mathf.Max(world.xMax, box.xMax), Mathf.Max(world.yMax, box.yMax)) : box;
                any = true;
            }
            float all = any ? Mathf.Min(Ui.W * 0.9f / Mathf.Max(1f, world.width), Ui.H * 0.8f / Mathf.Max(1f, world.height)) : 1f;
            foreach (MapRegion r in regions)
            {
                if (MapFlat.Of(r.Code) is MapFlat.Region f)
                {
                    Vector2 top = new Vector2(f.At.x - r.Bounds.width / 2f - world.center.x, world.center.y - (f.At.y + r.Bounds.height / 2f));
                    _place[r.Code] = (Mid + top * all, all, r);
                    continue;
                }
                float scale = Mathf.Min(CellW / Mathf.Max(1f, r.Bounds.width), CellH / Mathf.Max(1f, r.Bounds.height));
                _place[r.Code] = (new Vector2(r.Anchor.x * Ui.W, r.Anchor.y * Ui.H) - r.Bounds.size * scale / 2f, scale, r);
            }
            foreach (var link in WorldMapData.Links(game))
            {
                var s = new FSprite("pixel") { anchorX = 0f, anchorY = 0.5f, color = LinkColor, scaleY = 2f };
                _root.AddChild(s);
                _links.Add((s, Center(link.Key), Center(link.Value)));
            }
            foreach (MapRegion r in regions)
            {
                var (origin, scale, _) = _place[r.Code];
                foreach (MapRoom room in r.Rooms)
                    _rooms.Add((Pixel(RoomColor), r.Code, room.Name, ToLayout(r.Code, room.Center + new Vector2(-room.Size.x, room.Size.y) / 2f), room.Size * scale));
                var label = new TextView(_root, TerraFontId.MouseText);
                string name = RegionName(r.Code);
                _labels.Add((label, name, new Vector2(origin.x + r.Bounds.width * scale / 2f, origin.y), label.Measure(name, 0.85f).x));
            }
            foreach (MapRegion r in regions)
                foreach (Pylon p in Pylons.Of(r.Code))
                {
                    string el = Core.Textures.Element("Images/Extra_182", new RectInt(0, 0, 30, (int)Core.Textures.Size("Images/Extra_182").y));
                    if (el == null) continue;
                    var s = new FSprite(el);
                    _root.AddChild(s);
                    _icons.Add((p, s));
                }
            _root.AddChild(_here);
            _root.AddChild(_top);
        }

        private Vector2 Center(string code)
        {
            var (origin, scale, r) = _place[code];
            return origin + r.Bounds.size * scale / 2f;
        }

        private Vector2 ToLayout(string code, Vector2 map)
        {
            var (origin, scale, r) = _place[code];
            return new Vector2(origin.x + (map.x - r.Bounds.xMin) * scale, origin.y + (r.Bounds.yMax - map.y) * scale);
        }

        private Vector2? PylonMapPos(Pylon p)
        {
            if (!_place.TryGetValue(p.Region, out var pl) || !pl.data.ByName.TryGetValue(p.Room, out MapRoom room)) return null;
            if (!p.Placed && p.Hint.x < 0) return room.Center;
            return room.Center - room.Size / 2f + (p.Base + new Vector2(0f, 20f)) / 20f;
        }

        internal string RegionName(string code) => RegionName(_player.room.game, code);

        internal static string RegionName(RainWorldGame game, string code)
        {
            string n = Region.GetRegionFullName(code, game.StoryCharacter);
            InGameTranslator t = game.rainWorld.inGameTranslator;
            return t != null ? t.Translate(n) : n;
        }

        internal void Focus(Pylon p)
        {
            Vector2? m = PylonMapPos(p);
            if (m == null) return;
            var (_, scale, r) = _place[p.Region];
            Vector2 size = r.Bounds.size * scale;
            _zoomTarget = Mathf.Clamp(Mathf.Min(Ui.W * 0.4f / Mathf.Max(1f, size.x), Ui.H * 0.4f / Mathf.Max(1f, size.y)), 2f, MaxZoom);
            _camTarget = ToLayout(p.Region, m.Value);
        }

        private static Vector2 Clamp(Vector2 cam, float zoom)
        {
            float hw = Ui.W / (2f * zoom), hh = Ui.H / (2f * zoom);
            return new Vector2(Mathf.Clamp(cam.x, hw, Ui.W - hw), Mathf.Clamp(cam.y, hh, Ui.H - hh));
        }

        internal string Draw(float wheel, bool blocked, bool press)
        {
            if (Shown != this || _player.room == null) return null;
            if (!_built) Build();

            RainWorldGame game = _player.room.game;
            Vector2 mouse = TerraInput.MouseScreen;
            Vector2 m = new Vector2(mouse.x, Ui.H - mouse.y);

            string region = _player.room.world.region?.name, here = _player.room.abstractRoom.name;
            Pylon near = Pylons.Near(_player);
            blocked |= _side.Draw(this, game, near, m, press, ref wheel);

            if (wheel != 0f && !blocked)
            {
                Vector2 under = _camTarget + (m - Mid) / _zoomTarget;
                _zoomTarget = Mathf.Clamp(_zoomTarget * Mathf.Pow(1.3f, wheel), 1f, MaxZoom);
                _camTarget = under - (m - Mid) / _zoomTarget;
            }
            bool held = TerraInput.HeldRaw(TerraAction.UseItem);
            if (press && !blocked && Hovered == null) _dragging = true;
            if (!held) _dragging = false;
            if (_dragging)
            {
                _camTarget -= (m - _lastMouse) / _zoom;
                _cam -= (m - _lastMouse) / _zoom;
            }
            _lastMouse = m;
            float k = 1f - Mathf.Exp(-Mathf.Min(Time.deltaTime, 0.1f) * 14f);
            _camTarget = Clamp(_camTarget, _zoomTarget);
            _zoom = Mathf.Lerp(_zoom, _zoomTarget, k);
            _cam = Clamp(Vector2.Lerp(_cam, _camTarget, k), _zoom);

            foreach (var (s, a, b) in _links)
            {
                Vector2 va = View(a), vb = View(b);
                s.SetPosition(new Vector2(va.x, Ui.H - va.y));
                s.scaleX = (vb - va).magnitude;
                s.rotation = Mathf.Atan2(vb.y - va.y, vb.x - va.x) * Mathf.Rad2Deg;
            }
            foreach (var (sprite, r, room, at, size) in _rooms)
            {
                Vector2 v = View(at), wh = new Vector2(Mathf.Max(1f, size.x * _zoom), Mathf.Max(1f, size.y * _zoom));
                sprite.SetPosition(new Vector2(v.x, Ui.H - v.y));
                sprite.scaleX = wh.x;
                sprite.scaleY = wh.y;
                sprite.color = r == region ? (room == here ? HereColor : RoomColor) : RoomColor * 0.8f;
            }
            foreach (var (view, name, at, width) in _labels)
            {
                Vector2 v = View(at);
                view.Show(name, v.x - width / 2f, v.y - 22f, 0.85f, Color.white);
            }

            _here.isVisible = false;
            if (region != null && _place.ContainsKey(region) && _place[region].data.ByName.TryGetValue(here, out MapRoom hr))
            {
                Vector2 at = View(ToLayout(region, hr.Center - hr.Size / 2f + _player.mainBodyChunk.pos / 20f));
                _here.SetPosition(at.x, Ui.H - at.y);
                _here.isVisible = Mathf.FloorToInt(Time.time * 3f) % 2 == 0;
            }

            Pylon hovered = null;
            float best = float.MaxValue;
            foreach (var (p, s) in _icons)
            {
                Vector2? pos = PylonMapPos(p);
                s.isVisible = pos.HasValue && Pylons.Unlocked(game, p);
                if (!s.isVisible) continue;
                Vector2 t = View(ToLayout(p.Region, pos.Value));
                Vector2 at = new Vector2(t.x, Ui.H - t.y);
                bool over = !blocked && !_dragging && Mathf.Abs(mouse.x - at.x) <= HitW && Mathf.Abs(mouse.y - at.y) <= HitH;
                if (over && (mouse - at).sqrMagnitude < best) { best = (mouse - at).sqrMagnitude; hovered = p; }
                s.SetPosition(at);
                s.scale = IconScale * (over ? HoverScale : 1f);
            }
            Hovered = hovered;
            if (hovered == null) return null;
            int karma = Pylons.KarmaShort(game, hovered);
            return Lang.Get(hovered == near ? "map.world.tipHere" : karma > 0 ? "map.world.tipKarma" : "map.world.tip", "region", RegionName(hovered.Region), "room", hovered.Room, "karma", karma);
        }

        internal void Remove()
        {
            if (Shown == this) Shown = null;
            Hovered = null;
            _root.RemoveFromContainer();
        }
    }
}
