using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.UI
{
    // 当前区域的泰拉式地图贴图：只画探索过的部分，三层压平（玩家所在层优先）。
    // 坐标：地图像素，1 像素 = 1 格，原点左下、y 向上。
    internal sealed class RegionMap
    {
        private const float Disc = 7f;
        private static readonly Color32 None = new Color32(0, 0, 0, 0);
        private static readonly Color32 Solid = new Color32(128, 118, 106, 255), SolidWet = new Color32(92, 102, 132, 255),
            Air = new Color32(78, 60, 48, 255), Pipe = new Color32(102, 80, 64, 255), Water = new Color32(30, 70, 176, 255), Edge = new Color32(90, 82, 74, 255);

        private static RegionMap _current;

        internal readonly HUD.Map Source;
        internal readonly string Region;
        internal readonly int W, H;
        internal readonly Texture2D Tex;
        internal readonly string Element;
        internal Rect Bounds { get; private set; }

        private readonly Color32[] _src, _px;
        private readonly bool[] _edge;
        private readonly float[] _disc;
        private readonly int _dw, _dh;
        private int _layer, _scanTimer;
        private bool _dirty;
        private readonly Dictionary<int, Color32> _touched = new Dictionary<int, Color32>();

        private HUD.Map.MapData Data => Source.mapData;

        internal static RegionMap For(HUD.HUD hud)
        {
            HUD.Map map = hud?.map;
            if (map == null || !map.discLoaded || map.discoverTexture == null || map.mapData?.regionName == null) return null;
            if (_current != null && _current.Source == map) return _current;
            _current?.Dispose();
            _current = Load(map);
            return _current;
        }

        private static RegionMap Load(HUD.Map map)
        {
            string region = map.mapData.regionName, name = map.UseMapName();
            string dir = "World" + Path.DirectorySeparatorChar + region + Path.DirectorySeparatorChar;
            string path = AssetManager.ResolveFilePath(dir + "map_" + name + "-" + map.hud.rainWorld.progression.PlayingAsSlugcat?.value + ".png");
            if (!File.Exists(path)) path = AssetManager.ResolveFilePath(dir + "map_" + name + ".png");
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            tex.LoadImage(File.ReadAllBytes(path));
            var m = new RegionMap(map, region, tex.GetPixels32(), tex.width, tex.height / 3);
            Object.Destroy(tex);
            return m;
        }

        private RegionMap(HUD.Map map, string region, Color32[] src, int w, int h)
        {
            Source = map;
            Region = region;
            _src = src;
            W = w;
            H = h;
            _px = new Color32[W * H];
            _edge = new bool[src.Length];
            Texture2D d = map.discoverTexture;
            _dw = d.width;
            _dh = d.height;
            _disc = new float[_dw * _dh];
            Tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Element = "rwterraria_regionmap_" + region + "_" + GetHashCode();
            Futile.atlasManager.LoadAtlasFromTexture(Element, Tex, false);
            MarkEdges();
            ReadDiscovery();
            RebuildAll();
            Log.Info($"region map {region}: {W}x{H}, bounds {Bounds}");
        }

        private void Dispose()
        {
            Futile.atlasManager.UnloadAtlas(Element);
            Object.Destroy(Tex);
        }

        internal int FirstRoom => Data.firstRoomIndex;
        internal string RoomName(int i) => Data.roomNames[i];
        internal int LayerOf(int room) => Data.LayerOfRoom(room);

        internal Vector2 ToMap(int room, Vector2 pos)
        {
            Vector2 size = Data.SizeOfRoom(room).ToVector2() * 20f;
            return Data.PositionOfRoom(room) / 3f + new Vector2(10f, 10f) + (pos - size / 2f) / 20f;
        }

        internal Rect RoomRect(int room)
        {
            Vector2 a = ToMap(room, Vector2.zero), s = Data.SizeOfRoom(room).ToVector2();
            return new Rect(a, s);
        }

        internal int RoomIndex(string name)
        {
            for (int i = 0; i < Data.roomNames.Length; i++)
                if (Data.roomNames[i] == name) return Data.firstRoomIndex + i;
            return -1;
        }

        internal float Explored(Vector2 map, int layer)
        {
            int x = Mathf.FloorToInt(map.x), y = Mathf.FloorToInt(map.y) + layer * H;
            return x < 0 || x >= W || y < 0 || y >= H * 3 ? 0f : DiscAt(x, y);
        }

        internal int RoomAt(Vector2 map)
        {
            int best = -1;
            for (int i = 0; i < Data.roomNames.Length; i++)
            {
                int room = Data.firstRoomIndex + i;
                if (!RoomRect(room).Contains(map) || Explored(map, LayerOf(room)) <= 0f) continue;
                if (best < 0 || LayerOf(room) == _layer) best = room;
            }
            return best;
        }

        internal void Tick(Player p)
        {
            int room = p.abstractCreature.Room.index;
            if (room >= Data.firstRoomIndex && room < Data.firstRoomIndex + Data.roomNames.Length && LayerOf(room) != _layer)
            {
                _layer = LayerOf(room);
                RebuildAll();
            }
            if (--_scanTimer > 0 && !_dirty) return;
            _scanTimer = 10;
            ScanDiscovery();
            if (p.room != null && p.room.abstractRoom.index == room) ApplyEdits(p.room);
            if (_dirty) { Tex.SetPixels32(_px); Tex.Apply(false, false); _dirty = false; }
        }

        private void ReadDiscovery()
        {
            Color32[] d = Source.discoverTexture.GetPixels32();
            for (int i = 0; i < _disc.Length && i < d.Length; i++) _disc[i] = d[i].r / 255f;
        }

        private void ScanDiscovery()
        {
            Color32[] d = Source.discoverTexture.GetPixels32();
            for (int i = 0; i < _disc.Length && i < d.Length; i++)
            {
                float v = d[i].r / 255f;
                if (v == _disc[i]) continue;
                _disc[i] = v;
                int dx = i % _dw, dy = i / _dw;
                for (int y3 = dy * 7; y3 < dy * 7 + 7 && y3 < H * 3; y3++)
                    for (int x = dx * 7; x < dx * 7 + 7 && x < W; x++) Paint(x, y3 % H);
            }
        }

        private float DiscAt(int x, int y3)
        {
            int dx = (int)(x / Disc), dy = (int)(y3 / Disc);
            return dx < 0 || dy < 0 || dx >= _dw || dy >= _dh ? 0f : _disc[dx + dy * _dw];
        }

        private static bool IsVoid(Color32 c) => c.g > 128 && c.r == 0;

        private void MarkEdges()
        {
            Rect all = Rect.zero;
            bool first = true;
            for (int i = 0; i < Data.roomNames.Length; i++)
            {
                int room = Data.firstRoomIndex + i;
                Rect r = RoomRect(room);
                int x0 = Mathf.FloorToInt(r.xMin), y0 = Mathf.FloorToInt(r.yMin), x1 = x0 + Data.roomSizes[i].x - 1, y1 = y0 + Data.roomSizes[i].y - 1;
                int off = LayerOf(room) * H;
                if (!Drawn(x0, y0, x1, y1, off)) continue;
                for (int x = x0; x <= x1; x++) { Mark(x, y0 + off, off); Mark(x, y1 + off, off); }
                for (int y = y0; y <= y1; y++) { Mark(x0, y + off, off); Mark(x1, y + off, off); }
                if (first) { all = r; first = false; }
                else all = Rect.MinMaxRect(Mathf.Min(all.xMin, r.xMin), Mathf.Min(all.yMin, r.yMin), Mathf.Max(all.xMax, r.xMax), Mathf.Max(all.yMax, r.yMax));
            }
            Bounds = all;
        }

        private bool Drawn(int x0, int y0, int x1, int y1, int off)
        {
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(H - 1, y1); y++)
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(W - 1, x1); x++)
                    if (!IsVoid(_src[x + (y + off) * W])) return true;
            return false;
        }

        private void Mark(int x, int y3, int off)
        {
            if (x < 0 || x >= W || y3 < off || y3 >= off + H) return;
            int i = x + y3 * W;
            if (!IsVoid(_src[i])) _edge[i] = true;
        }

        private void RebuildAll()
        {
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++) Paint(x, y);
        }

        private void Paint(int x, int y)
        {
            Color32 c = None;
            for (int k = 0; k < 3; k++)
            {
                int layer = k == 0 ? _layer : (k <= _layer ? k - 1 : k);
                int y3 = y + layer * H, i = x + y3 * W;
                if (IsVoid(_src[i])) continue;
                float a = DiscAt(x, y3);
                if (a <= 0f) continue;
                c = _edge[i] ? Edge : Shade(_src[i]);
                c.a = (byte)(255 * Mathf.Clamp01(a * 1.5f));
                if (layer != _layer) c = Dim(c);
                break;
            }
            int o = x + y * W;
            if (!c.Equals(_px[o])) { _px[o] = c; _dirty = true; }
        }

        private static Color32 Dim(Color32 c) => new Color32((byte)(c.r * 0.75f), (byte)(c.g * 0.75f), (byte)(c.b * 0.75f), c.a);

        // 雨世界地图像素：r = 0 实心，r = 1 空气，r = 0.6 管道/背景；b = 1 水下
        private static Color32 Shade(Color32 s)
        {
            bool wet = s.b > 128;
            if (s.r < 64) return wet ? SolidWet : Solid;
            if (wet) return Water;
            return s.r < 200 ? Pipe : Air;
        }

        // 改过的格按细网格（4 小格里 ≥2 实心算实心）改写源像素，恢复原样的还原
        private void ApplyEdits(Room room)
        {
            FineGrid g = FineGrid.For(room);
            if (g == null) return;
            int index = room.abstractRoom.index;
            if (index < Data.firstRoomIndex || index >= Data.firstRoomIndex + Data.roomNames.Length) return;
            int off = LayerOf(index) * H;
            var seen = new HashSet<int>();
            foreach (int t in g.EditedTiles)
            {
                int tx = t % g.TilesW, ty = t / g.TilesW;
                Vector2 m = ToMap(index, new Vector2(tx * 20f + 10f, ty * 20f + 10f));
                int x = Mathf.FloorToInt(m.x), y = Mathf.FloorToInt(m.y);
                if (x < 0 || x >= W || y < 0 || y >= H) continue;
                int i = x + (y + off) * W;
                seen.Add(i);
                if (!_touched.ContainsKey(i)) _touched[i] = _src[i];
                int solid = 0;
                for (int k = 0; k < 4; k++) if (g.Solid(tx * 2 + (k & 1), ty * 2 + (k >> 1))) solid++;
                Color32 o = _touched[i];
                var want = new Color32(solid >= 2 ? (byte)0 : (o.r < 64 ? (byte)255 : o.r), 0, o.b, 255);
                if (!want.Equals(_src[i])) { _src[i] = want; Paint(x, y); }
            }
            var restore = new List<int>();
            foreach (KeyValuePair<int, Color32> kv in _touched)
            {
                int y3 = kv.Key / W;
                if (seen.Contains(kv.Key) || y3 < off || y3 >= off + H || !RoomRect(index).Contains(new Vector2(kv.Key % W + 0.5f, y3 - off + 0.5f))) continue;
                restore.Add(kv.Key);
            }
            foreach (int i in restore)
            {
                _src[i] = _touched[i];
                _touched.Remove(i);
                Paint(i % W, i / W % H);
            }
        }
    }
}
