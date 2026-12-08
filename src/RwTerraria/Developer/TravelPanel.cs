using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Progression;
using RwTerraria.UI;
using RwTerraria.WorldSys;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Developer
{
    internal sealed class TravelPanel : IDisposable
    {
        private MapCatalog _catalog;
        private MapRegion _region;
        private MapRoom _selected;
        private MapGate _gate;
        private bool _world, _panning, _fit = true, _results;
        private Vector2 _center, _lastMouse;
        private float _zoom;
        private float _detailZoom = 1f;
        private Vector2 _detailOffset;
        private bool _detailPanning;
        private string _detailRoom;
        private IntVector2? _tile;
        private IntVector2? _landing, _landingRequest;
        private MapGeometry _landingSource;
        private readonly TextInput _search = new TextInput { MaxLength = 48 };
        private readonly TravelPreview _preview = new TravelPreview();
        private readonly List<KeyValuePair<MapRegion, MapRoom>> _matches = new List<KeyValuePair<MapRegion, MapRoom>>();
        private string _query;
        private string _pendingRoom;
        private int _searchScroll, _revision = -1;

        internal void Draw(DeveloperHud h, ref float y)
        {
            MapCatalog catalog = WorldMapData.For(h.Owner.room.game);
            if (_catalog != catalog)
            {
                if (_catalog == null) { _center = h.Owner.room.abstractRoom.mapPos / 3f + new Vector2(10, 10); _zoom = 1f; _fit = false; }
                string region = _region?.Code ?? h.Owner.room.world.region?.name;
                _pendingRoom = _selected?.Name;
                _catalog = catalog; _region = catalog.Region(region) ?? catalog.Region(h.Owner.room.world.region?.name); _selected = null;
                _query = _search.Text; _revision = -1; _results = false;
            }
            _catalog.Tick(); _preview.Tick();
            if (_pendingRoom != null && _region?.Ready == true)
            {
                _selected = _region.ByName.TryGetValue(_pendingRoom, out MapRoom room) ? room : null;
                _pendingRoom = null;
            }
            h.Button("worldMap", DeveloperHud.L("travel.world"), new Rect(h.X + 12, y, 66, 28), () => { _world = true; _gate = null; }, _world);
            if (_region != null) h.Button("regionMap", RegionName(h, _region.Code), new Rect(h.X + 84, y, 250, 28), () => _world = false, !_world);
            if (DeveloperTravel.HasPrevious) h.Button("travelBack", DeveloperHud.L("travel.back"), new Rect(h.X + 340, y, 68, 28), () => h.Message(DeveloperTravel.Back(h.Owner)));
            y += DeveloperHud.Row;
            h.Field("roomSearch", _search, DeveloperHud.L("travel.search"), new Rect(h.X + 12, y, 352, 28));
            if (_search.Text.Length > 0) h.Button("clearRoomSearch", "×", new Rect(h.X + 370, y, 38, 28), () => _search.Text = "");
            y += DeveloperHud.Row;
            Search(h, ref y);
            MapRoom selected = _world ? null : _selected;
            bool gateDetails = _world ? _gate != null : selected?.Gate == true;
            float reserve = 100 + (selected != null ? 148 : 0) + (gateDetails ? 80 : 0);
            var rect = new Rect(h.X + 12, y, DeveloperHud.Width - 24, Mathf.Clamp(UI.Ui.H - y - reserve, 100, 300));
            h.Fill("mapBackground", rect, new Color(.025f, .035f, .045f));
            if (_world) DrawWorld(h, rect);
            else if (_region?.Ready == true && _region.Error == null && _region.Rooms.Count > 0)
            {
                if (_fit) { _center = _region.Bounds.center; _zoom = Mathf.Min((rect.width - 24) / Mathf.Max(1, _region.Bounds.width), (rect.height - 24) / Mathf.Max(1, _region.Bounds.height)); _fit = false; }
                DrawRegion(h, rect);
                h.Button("fitMap", DeveloperHud.L("travel.fit"), new Rect(rect.xMax - 56, rect.y + 4, 52, 24), () => _fit = true);
            }
            bool indexing = !_catalog.Ready && (_world || _region?.Ready != true || _search.Text.Length > 0);
            if (indexing || !_world && (_preview.Busy || rect.Contains(h.Mouse)))
                h.Fill("mapNoticeBack", new Rect(rect.x, rect.yMax - 28, rect.width, 28), new Color(.025f, .035f, .045f));
            if (!_world && _region?.Ready == true && (_region.Error != null || _region.Rooms.Count == 0))
                h.Label("mapError", DeveloperHud.L("travel." + (_region.Error ?? "noMap")), rect.x + 6, rect.y + 8, Color.gray, rect.width - 12);
            else if (indexing)
                h.Label("mapLoading", Lang.Get("developer.travel.indexing", "region", _catalog.Loading ?? ""), rect.x + 6, rect.yMax - 25, Color.gray, rect.width - 12);
            else if (_preview.Busy && !_world) h.Label("mapLoading", DeveloperHud.L("travel.previewLoading"), rect.x + 6, rect.yMax - 25, Color.gray);
            else if (rect.Contains(h.Mouse) && !_world) h.Label("mapHint", DeveloperHud.L("travel.mapHint"), rect.x + 6, rect.yMax - 25, Color.gray, rect.width - 12);
            y += rect.height + 6;
            if (_world && _gate != null)
            {
                MapGate gate = _gate;
                GateDetails(h, gate.Name, gate.A, gate.B, ref y);
                h.Buttons(ref y, new[] { "gateSideA", "gateSideB" }, new[] { RegionName(h, gate.A), RegionName(h, gate.B) }, new Action[] { () => Select(_catalog.Region(gate.A), gate.Name), () => Select(_catalog.Region(gate.B), gate.Name) });
            }
            if (selected != null)
            {
                if (selected.Gate) GateDetails(h, selected.Name, _region.Code, _catalog.Region(Gates.OtherRegion(selected.Name, _region.Code))?.Code, ref y);
                DrawLanding(h, selected, ref y);
            }
            h.LineLabel("currentRoom", Lang.Get("developer.travel.current", "room", h.Owner.room.abstractRoom.name), ref y);
        }

        private void Search(DeveloperHud h, ref float y)
        {
            if (string.IsNullOrWhiteSpace(_search.Text))
            {
                if (!h.IsFocused(_search)) return;
                for (int i = 0; i < Math.Min(3, DeveloperTravel.Recent.Count); i++)
                {
                    DeveloperTravel.Place p = DeveloperTravel.Recent[i];
                    h.Button("recent" + i, p.Room + " · " + RegionName(h, p.Region), new Rect(h.X + 12, y, DeveloperHud.Width - 24, 25), () => { Select(_catalog.Region(p.Region), p.Room); _tile = p.Tile; }, list: true); y += 28;
                }
                return;
            }
            if (_query != _search.Text || _revision != _catalog.Revision)
            {
                if (_query != _search.Text) _results = true;
                _query = _search.Text; _revision = _catalog.Revision; _matches.Clear(); _searchScroll = 0;
                foreach (MapRegion r in _catalog.Regions)
                {
                    bool regionMatch = RegionName(h, r.Code).IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0;
                    foreach (MapRoom room in r.Rooms)
                        if (regionMatch || room.Name.IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0 || room.Shelter && DeveloperHud.L("travel.shelter").IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0 || room.Gate && DeveloperHud.L("travel.gate").IndexOf(_query, StringComparison.OrdinalIgnoreCase) >= 0)
                            _matches.Add(new KeyValuePair<MapRegion, MapRoom>(r, room));
                }
            }
            if (!_results && !h.IsFocused(_search)) return;
            const int rows = 3;
            _searchScroll = h.Scroll(new Rect(h.X + 12, y, DeveloperHud.Width - 24, rows * 28), _searchScroll, _matches.Count, rows);
            for (int i = 0; i < rows && _searchScroll + i < _matches.Count; i++)
            {
                var match = _matches[_searchScroll + i];
                h.Button("roomMatch" + i, match.Value.Name + " · " + RegionName(h, match.Key.Code), new Rect(h.X + 12, y, DeveloperHud.Width - 24, 25), () => Select(match.Key, match.Value.Name), list: true); y += 28;
            }
            if (_matches.Count == 0 && _catalog.Ready) h.LineLabel("noRooms", DeveloperHud.L("empty"), ref y);
        }

        private void Select(MapRegion region, string room)
        {
            if (region == null) return;
            _region = region; _world = false; _gate = null; _tile = null; _results = false;
            _selected = region.ByName.TryGetValue(room, out MapRoom r) ? r : null; _fit = _selected == null;
            if (_selected != null) { _center = _selected.Center; _zoom = Mathf.Min(2f, 300f / Mathf.Max(_selected.Size.x, _selected.Size.y)); }
        }

        private void DrawLanding(DeveloperHud h, MapRoom room, ref float y)
        {
            TravelPreview.Image image = _preview.Get(room, detailed: true);
            if (image != null && (_landingSource != image.Geometry || !_landingRequest.Equals(_tile)))
            {
                _landingSource = image.Geometry; _landingRequest = _tile; _landing = image.Geometry.Landing(_tile, room.Gate);
            }
            IntVector2? landing = image == null ? null : _landing;
            var preview = new Rect(h.X + 12, y, DeveloperHud.Width - 24, 84);
            h.Fill("landingBack", preview, new Color(.025f, .035f, .045f));
            if (image != null)
            {
                MapGeometry g = image.Geometry;
                string key = room.Region + "/" + room.Name;
                if (_detailRoom != key) { _detailRoom = key; _detailZoom = 1; _detailOffset = Vector2.zero; _detailPanning = false; }
                float fit = Mathf.Min((preview.width - 8) / g.Width, (preview.height - 8) / g.Height);
                float z = fit * _detailZoom;
                if (preview.Contains(h.Mouse))
                {
                    float wheel = Input.mouseScrollDelta.y;
                    if (wheel != 0)
                    {
                        Vector2 point = _detailOffset + new Vector2(h.Mouse.x - preview.center.x, preview.center.y - h.Mouse.y) / z;
                        _detailZoom = Mathf.Clamp(_detailZoom * Mathf.Pow(1.18f, wheel), 1, 20); z = fit * _detailZoom;
                        _detailOffset = _detailZoom == 1 ? Vector2.zero : point - new Vector2(h.Mouse.x - preview.center.x, preview.center.y - h.Mouse.y) / z;
                    }
                    if (Input.GetMouseButtonDown(1)) { _detailPanning = true; _lastMouse = h.Mouse; }
                }
                if (_detailPanning)
                {
                    Vector2 delta = h.Mouse - _lastMouse; _detailOffset += new Vector2(-delta.x, delta.y) / z; _lastMouse = h.Mouse;
                    if (!Input.GetMouseButton(1)) _detailPanning = false;
                }
                var area = new Rect(preview.center.x - (g.Width / 2f + _detailOffset.x) * z, preview.center.y - (g.Height / 2f - _detailOffset.y) * z, g.Width * z, g.Height * z);
                TravelPreview.Draw(h, "landingImage", image, area, preview, Color.white);
                Rect hit = Rect.MinMaxRect(Mathf.Max(area.xMin, preview.xMin), Mathf.Max(area.yMin, preview.yMin), Mathf.Min(area.xMax, preview.xMax), Mathf.Min(area.yMax, preview.yMax));
                h.Ui.Place("landingPreview", hit);
                h.Hit(hit, () => _tile = new IntVector2(Mathf.FloorToInt((h.Mouse.x - area.x) / z), Mathf.FloorToInt((area.yMax - h.Mouse.y) / z)));
                IntVector2? marker = landing ?? _tile;
                if (marker.HasValue)
                {
                    float x = area.x + (marker.Value.x + .5f) * z, yy = area.yMax - (marker.Value.y + .5f) * z;
                    if (preview.Contains(new Vector2(x, yy))) h.Fill("landingMarker", new Rect(x - 3, yy - 3, 6, 6), landing.HasValue ? DeveloperHud.Accent : Color.red);
                }
                if (preview.Contains(h.Mouse)) h.Label("landingHint", DeveloperHud.L("travel.landingHint"), preview.x + 6, preview.y + 3, Color.gray, preview.width - 12);
            }
            else h.Label("landingWait", DeveloperHud.L(room.Error == null ? "travel.previewLoading" : "travel." + room.Error), preview.x + 8, preview.y + 30, Color.gray, preview.width - 16);
            y += 88;
            string label = landing.HasValue ? Lang.Get("developer.travel.landing", "x", landing.Value.x.ToString(), "y", landing.Value.y.ToString()) : DeveloperHud.L("travel.noSpot");
            if (_tile.HasValue) h.Button("autoLanding", label + " · " + DeveloperHud.L("travel.resetLanding"), new Rect(h.X + 12, y, DeveloperHud.Width - 24, 24), () => _tile = null, list: true);
            else h.Label("landingLabel", image == null ? "" : DeveloperHud.L("travel.auto") + " · " + label, h.X + 12, y, Color.gray, DeveloperHud.Width - 24);
            y += 28;
            string region = _region.Code;
            h.Button("travel", Lang.Get("developer.travel.go", "room", room.Name), new Rect(h.X + 12, y, DeveloperHud.Width - 24, 28), () => h.Message(DeveloperTravel.Go(h.Owner, region, room.Name, _tile)), enabled: !DeveloperTravel.Busy && landing.HasValue && room.Error == null);
            y += DeveloperHud.Row;
            if (room.Shelter && ModManager.MSC && region == ContentDb.Str(Tribes.Roster.Cfg, "region"))
                foreach (Tribes.Clan clan in Tribes.Roster.Of(h.Owner.room.game).Clans)
                {
                    int id = clan.Id;
                    string pin = Lang.Get("developer.travel.clanPin", "id", id, "n", clan.Cats.FindAll(c => c.Living).Count, "region", clan.Region, "room", clan.Room);
                    h.Button("clanPin" + id, pin, new Rect(h.X + 12, y, DeveloperHud.Width - 24, 28), () => h.Message(Tribes.Clans.Pin(h.Owner.room.game, id, region, room.Name)));
                    y += DeveloperHud.Row;
                }
        }

        private void GateDetails(DeveloperHud h, string gate, string a, string b, ref float y)
        {
            if (a == null || b == null) return;
            RainWorldGame game = h.Owner.room.game;
            string Need(string from)
            {
                MapRegion r = _catalog.Region(from);
                bool fake = r != null && r.ByName.TryGetValue(gate, out MapRoom room) && room.FakeGate;
                return Gates.NavigationRequirement(game, gate, from, fake);
            }
            h.Label("gateA", a + " → " + b + "  " + DeveloperHud.L("travel.requires") + " " + Need(a), h.X + 12, y, DeveloperHud.Accent, DeveloperHud.Width - 24); y += 24;
            h.Label("gateB", b + " → " + a + "  " + DeveloperHud.L("travel.requires") + " " + Need(b), h.X + 12, y, DeveloperHud.Accent, DeveloperHud.Width - 24); y += 24;
            h.Label("gateKarma", Lang.Get("developer.travel.karma", "karma", ((Stages.Data(game)?.karma ?? 0) + 1).ToString()), h.X + 12, y, Color.gray); y += 26;
        }

        private void DrawWorld(DeveloperHud h, Rect rect)
        {
            Vector2 At(MapRegion r) => new Vector2(rect.x + 30 + r.Anchor.x * (rect.width - 60), rect.y + 18 + r.Anchor.y * (rect.height - 48));
            int i = 0;
            foreach (MapGate gate in _catalog.Gates)
            {
                Vector2 a = At(_catalog.Region(gate.A)), b = At(_catalog.Region(gate.B)), middle = (a + b) / 2;
                int parallel = 0, count = 0;
                foreach (MapGate g in _catalog.Gates)
                    if (g.A == gate.A && g.B == gate.B || g.A == gate.B && g.B == gate.A) { if (g == gate) parallel = count; count++; }
                middle += new Vector2(-(b - a).y, (b - a).x).normalized * ((parallel - (count - 1) / 2f) * 24);
                Color linkColor = _gate == gate ? DeveloperHud.Accent : new Color(.26f, .34f, .39f);
                DrawLine(h, "worldLinkA" + i, a, middle, rect, linkColor);
                DrawLine(h, "worldLinkB" + i, middle, b, rect, linkColor);
                h.Fill("gateDot" + i, new Rect(middle.x - 3, middle.y - 3, 6, 6), new Color(.72f, .45f, .85f));
                var hit = new Rect(middle.x - 10, middle.y - 10, 20, 20);
                h.Ui.Place("worldGate" + i, hit); h.Hit(hit, () => _gate = gate);
                if (hit.Contains(h.Mouse)) h.Label("worldGateHover", gate.Name, rect.x + 6, rect.y + 4, DeveloperHud.Accent);
                i++;
            }
            foreach (MapRegion region in _catalog.Regions)
            {
                Vector2 at = At(region);
                h.Button("worldRegion" + region.Code, region.Code, new Rect(at.x - 24, at.y - 12, 48, 24), () => { _region = region; _selected = null; _tile = null; _world = false; _fit = true; }, region == _region);
                if (new Rect(at.x - 18, at.y - 12, 36, 24).Contains(h.Mouse)) h.Label("worldRegionHover", RegionName(h, region.Code), rect.x + 6, rect.y + 4, DeveloperHud.Accent, rect.width - 12);
            }
        }

        private Vector2 Screen(Vector2 point, Rect rect) => rect.center + new Vector2((point.x - _center.x) * _zoom, -(point.y - _center.y) * _zoom);
        private void DrawRegion(DeveloperHud h, Rect rect)
        {
            if (_selected != null) _preview.Get(_selected);
            if (rect.Contains(h.Mouse))
            {
                float wheel = Input.mouseScrollDelta.y;
                if (wheel != 0)
                {
                    Vector2 before = _center + new Vector2(h.Mouse.x - rect.center.x, rect.center.y - h.Mouse.y) / _zoom;
                    _zoom = Mathf.Clamp(_zoom * Mathf.Pow(1.18f, wheel), .02f, 6f);
                    _center = before - new Vector2(h.Mouse.x - rect.center.x, rect.center.y - h.Mouse.y) / _zoom;
                }
                if (Input.GetMouseButtonDown(1)) { _panning = true; _lastMouse = h.Mouse; }
            }
            if (_panning)
            {
                Vector2 delta = h.Mouse - _lastMouse; _center += new Vector2(-delta.x, delta.y) / _zoom; _lastMouse = h.Mouse;
                if (!Input.GetMouseButton(1)) _panning = false;
            }
            int i = 0;
            foreach (var link in _region.Connections) DrawLine(h, "roomLink" + i++, Screen(_region.ByName[link.Key].Center, rect), Screen(_region.ByName[link.Value].Center, rect), rect, new Color(.2f, .28f, .32f));
            i = 0; MapRoom hovered = null;
            foreach (MapRoom room in _region.Rooms)
            {
                Vector2 center = Screen(room.Center, rect), size = room.Size * _zoom;
                var area = new Rect(center.x - size.x / 2, center.y - size.y / 2, size.x, size.y);
                if (!rect.Overlaps(area)) continue;
                Rect hit = Rect.MinMaxRect(Mathf.Max(rect.xMin, area.xMin), Mathf.Max(rect.yMin, area.yMin), Mathf.Min(rect.xMax, area.xMax), Mathf.Min(rect.yMax, area.yMax));
                Color color = room == _selected ? DeveloperHud.Accent : h.Owner.room.world.region?.name == _region.Code && h.Owner.room.abstractRoom.name == room.Name ? new Color(.4f, 1, .6f) : room.Gate ? new Color(.8f, .55f, 1) : room.Shelter ? new Color(.4f, .7f, 1) : Color.white;
                TravelPreview.Image image = _preview.Get(room);
                if (image != null) TravelPreview.Draw(h, "roomImage" + i, image, area, rect, color);
                else h.Fill("roomPending" + i, hit, room.Error == null ? new Color(.15f, .2f, .23f) : new Color(.4f, .16f, .16f));
                if (room == _selected || room.Gate || room.Shelter) h.Fill("roomMark" + i, new Rect(Mathf.Clamp(center.x - 2, rect.x, rect.xMax - 4), Mathf.Clamp(center.y - 2, rect.y, rect.yMax - 4), 4, 4), color);
                h.Ui.Place("mapRoom" + i, hit); h.Hit(hit, () => { _selected = room; _tile = null; });
                if (hit.Contains(h.Mouse)) hovered = room;
                if (_zoom >= 1.5f && area.width >= 54 && area.height >= 24 && rect.Contains(new Vector2(area.x, area.y)) && area.y >= rect.y + 24 && area.y < rect.yMax - 32)
                    h.Label("roomName" + i, room.Name, area.x, area.y, color, Mathf.Min(area.width, rect.xMax - area.x));
                i++;
            }
            if (hovered != null) h.Label("roomHover", hovered.Name, rect.x + 6, rect.y + 4, DeveloperHud.Accent);
        }

        private static bool Clip(float p, float q, ref float lo, ref float hi)
        {
            if (Mathf.Abs(p) < .0001f) return q >= 0;
            float t = q / p; if (p < 0) lo = Mathf.Max(lo, t); else hi = Mathf.Min(hi, t); return lo <= hi;
        }
        private static void DrawLine(DeveloperHud h, string id, Vector2 a, Vector2 b, Rect clip, Color color)
        {
            Vector2 d = b - a; float lo = 0, hi = 1;
            if (!Clip(-d.x, a.x - clip.xMin, ref lo, ref hi) || !Clip(d.x, clip.xMax - a.x, ref lo, ref hi) || !Clip(-d.y, a.y - clip.yMin, ref lo, ref hi) || !Clip(d.y, clip.yMax - a.y, ref lo, ref hi)) return;
            b = a + d * hi; a += d * lo; d = b - a;
            FSprite s = h.Ui.Sprite(id); s.element = Futile.atlasManager.GetElementWithName("pixel"); s.anchorX = 0; s.anchorY = .5f;
            s.x = a.x; s.y = UI.Ui.H - a.y; s.scaleX = d.magnitude; s.scaleY = 1; s.rotation = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; s.color = color; s.isVisible = true;
        }
        private static string RegionName(DeveloperHud h, string code) => code + " · " + h.hud.rainWorld.inGameTranslator.Translate(Region.GetRegionFullName(code, h.Owner.room.game.StoryCharacter));
        public void Dispose() => _preview.Dispose();
    }
}
