using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 会话内的地图导航索引：浏览时不构建 World、不生成生物。
    internal sealed class MapCatalog
    {
        internal readonly List<MapRegion> Regions = new List<MapRegion>();
        internal readonly List<MapGate> Gates = new List<MapGate>();
        internal int Revision { get; private set; }
        internal string Loading { get; private set; }
        internal bool Ready => _work == null;
        private readonly RainWorldGame _game;
        private readonly Dictionary<string, MapRegion> _resolvedRegions = new Dictionary<string, MapRegion>(StringComparer.Ordinal);
        private IEnumerator _work;
        private int _frame = -1;

        internal MapCatalog(RainWorldGame game)
        {
            _game = game;
            var anchors = ContentDb.Obj(ContentDb.Read("worldmap.json"), "regions");
            var included = new HashSet<string>(ContentDb.Layers.RegionCodes(), StringComparer.Ordinal);
            foreach (Region r in game.overWorld.regions)
            {
                if (!included.Contains(r.name) || !Progression.Stages.RegionExists(r.name)) continue;
                float[] a = ContentDb.Floats(anchors, r.name);
                Regions.Add(new MapRegion { Code = r.name, Anchor = a.Length == 2 ? new Vector2(a[0], a[1]) : new Vector2(0.12f + Regions.Count % 5 * .18f, .92f) });
            }
            _work = ReadAll();
        }

        internal void Tick()
        {
            if (_frame == Time.frameCount || _work == null) return;
            _frame = Time.frameCount;
            var watch = Stopwatch.StartNew();
            try { do { if (!_work.MoveNext()) { _work = null; Loading = null; break; } } while (watch.ElapsedMilliseconds < 3); }
            catch (Exception e) { Log.Error("navigation index: " + e); _work = null; Loading = null; }
        }

        internal MapRegion Region(string code)
        {
            if (code == null) return null;
            if (_resolvedRegions.TryGetValue(code, out MapRegion region)) return region;
            string proper = RegionCode(code);
            region = Regions.Find(r => r.Code == proper);
            _resolvedRegions.Add(code, region);
            return region;
        }

        internal void Complete()
        {
            while (_work != null)
                if (!_work.MoveNext()) { _work = null; Loading = null; }
        }
        private string RegionCode(string code) => global::Region.GetProperRegionAcronym(_game.TimelinePoint, code);

        private IEnumerator ReadAll()
        {
            var order = new List<MapRegion>(Regions);
            string here = _game.world.region?.name;
            int current = order.FindIndex(r => r.Code == here);
            if (current > 0) { MapRegion first = order[current]; order.RemoveAt(current); order.Insert(0, first); }
            foreach (MapRegion region in order)
            {
                Loading = region.Code;
                yield return null;
                var watch = Stopwatch.StartNew();
                IEnumerator read = ReadRegion(region);
                while (true)
                {
                    bool more;
                    try { more = read.MoveNext(); }
                    catch (Exception e) { region.Error = "mapInvalid"; Log.Error("navigation " + region.Code + ": " + e); break; }
                    if (!more) break;
                    yield return null;
                }
                region.Ready = true; Revision++;
                Log.Info($"navigation index {region.Code}: {region.Rooms.Count} rooms, {watch.ElapsedMilliseconds} ms including yields");
            }
            foreach (MapRegion region in Regions)
                foreach (MapRoom room in region.Rooms)
                {
                    if (!room.Gate) continue;
                    string other = Progression.Gates.OtherRegion(room.Name, region.Code);
                    MapRegion to = Region(other);
                    yield return null;
                    if (to == null || !to.ByName.ContainsKey(room.Name) || Gates.Exists(g => g.Name == room.Name)) continue;
                    Gates.Add(new MapGate { Name = room.Name, A = region.Code, B = to.Code });
                }
            Revision++;
        }

        private IEnumerator ReadRegion(MapRegion region)
        {
            string code = region.Code;
            string dir = "World/" + code + "/";
            string mapName = WorldLoader.MapNameManipulator(code, _game).ToLowerInvariant();
            string map = AssetManager.ResolveFilePath(dir + "map_" + mapName + "-" + _game.TimelinePoint?.value + ".txt");
            if (!File.Exists(map)) map = AssetManager.ResolveFilePath(dir + "map_" + mapName + ".txt");
            var positions = new Dictionary<string, Vector2>();
            var sizes = new Dictionary<string, Vector2>();
            string image = AssetManager.ResolveFilePath(dir + "map_image_" + mapName + ".txt");
            if (File.Exists(image)) foreach (string line in File.ReadAllLines(image))
            {
                string[] p = line.Split(':');
                if (p.Length != 2) continue;
                string[] v = p[1].Split(',');
                if (v.Length == 4 && float.TryParse(v[2], out float w) && float.TryParse(v[3], out float height)) sizes[p[0].Trim()] = new Vector2(w, height);
            }
            if (File.Exists(map)) foreach (string line in File.ReadAllLines(map))
            {
                string[] p = line.Split(':');
                if (p.Length != 2) continue;
                string[] v = p[1].Split(new[] { "><" }, StringSplitOptions.None);
                if (v.Length >= 2 && float.TryParse(v[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) && float.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y))
                    positions[p[0].Trim()] = new Vector2(x / 3f + 10f, y / 3f + 10f);
            }
            World live = _game.world.region?.name == code ? _game.world : null;
            var definitions = new Dictionary<string, string[]>();
            var replacements = new Dictionary<string, string>();
            var conditions = new List<string[]>();
            var hidden = new HashSet<string>();
            string path = AssetManager.ResolveFilePath(dir + "world_" + code.ToLowerInvariant() + ".txt");
            if (!File.Exists(path)) { region.Error = "noMap"; yield break; }
            bool rooms = false, links = false;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = WorldLoader.Preprocessing.PreprocessLine(raw, _game, _game.TimelinePoint)?.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//")) continue;
                if (line == "ROOMS") { rooms = true; continue; }
                if (line == "END ROOMS") { rooms = false; continue; }
                if (line == "CONDITIONAL LINKS") { links = true; continue; }
                if (line == "END CONDITIONAL LINKS") { links = false; continue; }
                string[] p = Array.ConvertAll(line.Split(':'), s => s.Trim());
                if (rooms && p.Length >= 2) definitions[p[0]] = p;
                if (links && p.Length >= 3)
                {
                    bool matches = Array.IndexOf(p[0].Split(','), _game.TimelinePoint?.value) >= 0;
                    if ((p[1] == "HIDEROOM" && matches) || (p[1] == "EXCLUSIVEROOM" && !matches)) hidden.Add(p[2]);
                    else if (matches && p.Length >= 4)
                    {
                        if (p[1] == "REPLACEROOM") replacements[p[2]] = p[3];
                        else if (p[1] != "HIDEROOM" && p[1] != "EXCLUSIVEROOM") conditions.Add(p);
                    }
                }
            }
            if (live != null)
            {
                definitions.Clear();
                foreach (AbstractRoom ar in live.abstractRooms)
                {
                    if (ar.offScreenDen || live.DisabledMapRooms.Contains(ar.name)) continue;
                    var exits = new List<string>();
                    foreach (int exit in ar.connections) exits.Add(exit >= 0 ? live.GetAbstractRoom(exit)?.name ?? "DISCONNECTED" : "DISCONNECTED");
                    definitions[ar.name] = new[] { ar.name, string.Join(",", exits), ar.shelter ? "SHELTER" : ar.gate ? "GATE" : "" };
                    replacements[ar.name] = ar.FileName;
                    positions[ar.name] = ar.mapPos / 3f + new Vector2(10f, 10f);
                }
            }
            foreach (var def in definitions)
            {
                string[] p = def.Value;
                if (hidden.Contains(p[0]) || p[0] == "OFFSCREEN" || p[0].StartsWith("OFFSCREEN_", StringComparison.OrdinalIgnoreCase)) continue;
                string file = replacements.TryGetValue(p[0], out string alt) ? alt : p[0];
                var room = new MapRoom { Name = p[0], Region = code, FileName = WorldLoader.RoomNameManipulator(file, _game), Exits = Array.ConvertAll(p[1].Split(','), s => s.Trim()), Shelter = Array.IndexOf(p, "SHELTER") >= 0 || Array.IndexOf(p, "ANCIENTSHELTER") >= 0, Gate = Array.IndexOf(p, "GATE") >= 0 };
                AbstractRoom actual = live?.GetAbstractRoom(room.Name);
                room.Size = actual != null ? actual.size.ToVector2() : sizes.TryGetValue(room.Name, out Vector2 size) ? size : new Vector2(48, 35);
                if (room.Gate) room.FakeGate = new RoomSettings(file, _game.overWorld.GetRegion(code), false, false, _game.TimelinePoint, _game).GetEffectAmount(RoomSettings.RoomEffect.Type.FakeGate) > 0;
                room.Center = positions.TryGetValue(room.Name, out Vector2 at) ? at + MapFlat.Offset(code, room.Name) : new Vector2(region.Rooms.Count % 8 * 180, -600 - region.Rooms.Count / 8 * 100);
                if (live == null) foreach (string[] c in conditions)
                {
                    if (c[1] != room.Name) continue;
                    if (int.TryParse(c[2], out int nth))
                    {
                        for (int i = 0, n = 0; i < room.Exits.Length; i++) if (room.Exits[i] == "DISCONNECTED" && ++n == nth) { room.Exits[i] = c[3]; break; }
                    }
                    else { int i = Array.IndexOf(room.Exits, c[2]); if (i >= 0) room.Exits[i] = c[3]; }
                }
                region.Rooms.Add(room); region.ByName[room.Name] = room;
                Rect bounds = new Rect(room.Center - room.Size / 2f, room.Size);
                region.Bounds = region.Rooms.Count == 1 ? bounds : Rect.MinMaxRect(Mathf.Min(region.Bounds.xMin, bounds.xMin), Mathf.Min(region.Bounds.yMin, bounds.yMin), Mathf.Max(region.Bounds.xMax, bounds.xMax), Mathf.Max(region.Bounds.yMax, bounds.yMax));
                yield return null;
            }
            var seen = new HashSet<string>();
            foreach (MapRoom room in region.Rooms) foreach (string to in room.Exits)
            {
                if (!region.ByName.ContainsKey(to)) continue;
                string key = string.CompareOrdinal(room.Name, to) < 0 ? room.Name + ":" + to : to + ":" + room.Name;
                if (seen.Add(key)) region.Connections.Add(new KeyValuePair<string, string>(room.Name, to));
            }
        }
    }

    internal sealed class MapGate
    {
        internal string Name, A, B;
    }
}
