using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace RwTerraria.UI
{
    // 当前区域的泰拉式地图贴图（1 像素 = 1 格，原点左下），只画探索过的部分。
    internal sealed class RegionMap
    {
        private const float Disc = 7f;
        private const int Band = 64;
        private static readonly Color32 None = new Color32(0, 0, 0, 0);
        private static readonly Color32 Edge = new Color32(90, 82, 74, 255);

        // 源像素压成一字节：低位是地形类别，最高位是房间边框，次高位是该层地形的外轮廓
        private const byte Void = 0, Solid = 1, SolidWet = 2, Water = 3, Pipe = 4, Air = 5, VoidWet = 6, EdgeBit = 0x80, OutlineBit = 0x40, KindMask = 0x3F;
        private static readonly Color32[] Shades =
        {
            default, new Color32(128, 118, 106, 255), new Color32(92, 102, 132, 255), new Color32(30, 70, 176, 255),
            new Color32(102, 80, 64, 255), new Color32(78, 60, 48, 255), default
        };

        private static RegionMap _current;

        internal readonly HUD.Map Source;
        internal readonly string Region;
        internal readonly int W, H;
        private readonly RenderTexture _tex;
        internal readonly string Element;
        internal Rect Bounds { get; private set; }
        internal readonly List<Link> Links = new List<Link>();

        internal struct Link
        {
            internal int A, B;
            internal Vector2 AtA, AtB;
        }

        private byte[] _src;
        private NativeArray<Color32> _px;
        private readonly Task _build;
        private int _row, _rowFrame;
        private readonly float[] _disc;
        private readonly byte[] _discRaw;
        private readonly int _dw, _dh;
        private readonly int _sw, _sh;
        // 每间房在源图里的范围（层内坐标）和搬到平铺图上的偏移；房间之间是整块平移，不必逐像素记对应
        // Under：源图上与它重叠、排在前面的房间，重叠的像素归它们
        private struct Span { internal int X0, Y0, X1, Y1, Off, Ox, Oy; internal bool Drawn; internal int[] Under; }
        private readonly Span[] _spans;
        private HashSet<string> _sky;
        private readonly Vector2[] _offset;
        private int _scanTimer;
        private bool _dirty;
        private int _dy0 = int.MaxValue, _dy1 = -1;
        private Texture2D _stage;
        private readonly Dictionary<int, byte> _touched = new Dictionary<int, byte>();

        private HUD.Map.MapData Data => Source.mapData;

        internal static RegionMap For(HUD.HUD hud)
        {
            HUD.Map map = hud?.map;
            if (map == null || !map.discLoaded || map.discoverTexture == null || map.mapData?.regionName == null) return null;
            if (_current != null && _current.Source != map)
            {
                if (!_current._build.IsCompleted) return null;
                _current.Dispose();
                _current = null;
            }
            if (_current == null) _current = Load(map);
            return _current != null && _current.Ready() ? _current : null;
        }

        private static RegionMap Load(HUD.Map map)
        {
            string region = map.mapData.regionName, name = map.UseMapName();
            string dir = "World" + Path.DirectorySeparatorChar + region + Path.DirectorySeparatorChar;
            string MapFile(string ext)
            {
                string path = AssetManager.ResolveFilePath(dir + "map_" + name + "-" + map.hud.rainWorld.progression.PlayingAsSlugcat?.value + ext);
                return File.Exists(path) ? path : AssetManager.ResolveFilePath(dir + "map_" + name + ext);
            }
            string txt = MapFile(".txt");
            if (map.mapTexture != null && map.mapTexture.isReadable) return new RegionMap(map, region, map.mapTexture, txt);
            string png = MapFile(".png");
            if (!File.Exists(png)) return null;
            var tex = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            tex.LoadImage(File.ReadAllBytes(png));
            var m = new RegionMap(map, region, tex, txt);
            Object.Destroy(tex);
            return m;
        }

        // 连接行形如 "Connection: 房间A,房间B,ax,ay,bx,by,dirA,dirB"，只留世界里真连着的。
        private void ReadLinks(string[] lines)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var any = System.Globalization.NumberStyles.Any;
            foreach (string line in lines)
            {
                if (!line.StartsWith("Connection: ")) continue;
                string[] f = line.Substring(12).Split(',');
                if (f.Length != 8 || Data.roomConnections == null || !Data.roomConnections.Contains(f[0] + "," + f[1]) && !Data.roomConnections.Contains(f[1] + "," + f[0])) continue;
                int a = RoomIndex(f[0]), b = RoomIndex(f[1]);
                if (a < 0 || b < 0 || !int.TryParse(f[2], any, ci, out int ax) || !int.TryParse(f[3], any, ci, out int ay)
                    || !int.TryParse(f[4], any, ci, out int bx) || !int.TryParse(f[5], any, ci, out int by)) continue;
                Links.Add(new Link { A = a, B = b, AtA = ToMap(a, new Vector2(ax * 20f + 10f, ay * 20f + 10f)), AtB = ToMap(b, new Vector2(bx * 20f + 10f, by * 20f + 10f)) });
            }
        }

        private unsafe RegionMap(HUD.Map map, string region, Texture2D src, string links)
        {
            Source = map;
            Region = region;
            _sw = src.width;
            _sh = src.height / 3;
            _offset = new Vector2[Data.roomNames.Length];
            for (int i = 0; i < _offset.Length; i++) _offset[i] = MapFlat.Offset(region, Data.roomNames[i]);
            Vector2 size = MapFlat.Of(region)?.Size ?? Vector2.zero;
            W = Mathf.Max(_sw, (int)size.x);
            H = Mathf.Max(_sh, (int)size.y);
            _spans = new Span[Data.roomNames.Length];
            Texture2D d = map.discoverTexture;
            _dw = d.width;
            _dh = d.height;
            _disc = new float[_dw * _dh];
            _discRaw = new byte[_dw * _dh];
            ScanDiscovery(false);
            _tex = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            _tex.Create();
            _px = new NativeArray<Color32>(W * H, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            Element = "rwterraria_regionmap_" + region + "_" + GetHashCode();
            Futile.atlasManager.LoadAtlasFromTexture(Element, _tex, false);
            // 只有地图自带的源图一直有人持有，后台才能直接读原始数据
            int red = 0, n = src.width * src.height, stride = src == map.mapTexture ? Stride(src.format, out red) : 0;
            var raw = stride > 0 ? (System.IntPtr)((byte*)NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(src.GetRawTextureData<byte>()) + red) : System.IntPtr.Zero;
            Color32[] px = stride > 0 ? null : src.GetPixels32();
            _build = Task.Run(() =>
            {
                UnsafeUtility.MemClear(NativeArrayUnsafeUtility.GetUnsafePtr(_px), _px.Length * 4L);
                _src = Kinds((byte*)raw, stride, px, n);
                MarkOutlines();
                MarkEdges();
                RebuildAll();
                if (File.Exists(links)) ReadLinks(File.ReadAllLines(links));
            });
            _rowFrame = Time.frameCount;
        }

        private bool Ready()
        {
            if (_row >= H) return true;
            if (!_build.IsCompleted || _rowFrame == Time.frameCount) return false;
            _build.GetAwaiter().GetResult();
            _rowFrame = Time.frameCount;
            Upload(_row, _row);
            _row += Band;
            if (_row < H) return false;
            Clean();
            Log.Info($"region map {Region}: {W}x{H}, bounds {Bounds}");
            return true;
        }

        private void Dispose()
        {
            Futile.atlasManager.UnloadAtlas(Element);
            Object.Destroy(_tex);
            Object.Destroy(_stage);
            _px.Dispose();
        }

        internal int FirstRoom => Data.firstRoomIndex;
        internal int RoomCount => Data.roomNames.Length;
        internal string RoomName(int i) => Data.roomNames[i];
        private int LayerOf(int room) => Data.LayerOfRoom(room);

        internal Vector2 ToMap(int room, Vector2 pos) => RawMap(room, pos) + Offset(room);

        internal Rect RoomRect(int room) => new Rect(ToMap(room, Vector2.zero), Data.SizeOfRoom(room).ToVector2());

        private Vector2 Offset(int room)
        {
            int i = room - Data.firstRoomIndex;
            return i >= 0 && i < _offset.Length ? _offset[i] : Vector2.zero;
        }

        private Vector2 RawMap(int room, Vector2 pos)
        {
            Vector2 size = Data.SizeOfRoom(room).ToVector2() * 20f;
            return Data.PositionOfRoom(room) / 3f + new Vector2(10f, 10f) + (pos - size / 2f) / 20f;
        }

        private Rect RawRect(int room) => new Rect(RawMap(room, Vector2.zero), Data.SizeOfRoom(room).ToVector2());

        internal int RoomIndex(string name)
        {
            for (int i = 0; i < Data.roomNames.Length; i++)
                if (Data.roomNames[i] == name) return Data.firstRoomIndex + i;
            return -1;
        }

        internal float Explored(Vector2 map)
        {
            int x = Mathf.FloorToInt(map.x), y = Mathf.FloorToInt(map.y);
            foreach (Span s in _spans)
            {
                int sx = x - s.Ox, sy = y - s.Oy;
                if (s.Drawn && sx >= s.X0 && sx <= s.X1 && sy >= s.Y0 && sy <= s.Y1) return Owns(s, sx, sy) ? DiscAt(sx, sy + s.Off) : 0f;
            }
            return 0f;
        }

        internal int RoomAt(Vector2 map, bool explored = true)
        {
            for (int i = 0; i < Data.roomNames.Length; i++)
            {
                int room = Data.firstRoomIndex + i;
                if (RoomRect(room).Contains(map) && (!explored || Explored(map) > 0f)) return room;
            }
            return -1;
        }

        internal void Tick(Player p)
        {
            int room = p.abstractCreature.Room.index;
            if (--_scanTimer > 0 && !_dirty) return;
            _scanTimer = 10;
            ScanDiscovery();
            if (p.room != null && p.room.abstractRoom.index == room) ApplyEdits(p.room);
            Flush();
        }

        private static int Stride(TextureFormat f, out int red)
        {
            red = f == TextureFormat.ARGB32 ? 1 : 0;
            return f == TextureFormat.RGB24 ? 3 : f == TextureFormat.RGBA32 || f == TextureFormat.ARGB32 ? 4 : 0;
        }

        // 直接读原始数据，免得复制整张贴图。
        private unsafe void ScanDiscovery(bool paint = true)
        {
            Texture2D t = Source.discoverTexture;
            int stride = Stride(t.format, out int red);
            NativeArray<byte> data = stride > 0 ? t.GetRawTextureData<byte>() : default;
            byte* raw = stride > 0 ? (byte*)NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(data) + red : null;
            Color32[] d = stride > 0 ? null : t.GetPixels32();
            int n = Mathf.Min(_disc.Length, stride > 0 ? data.Length / stride : d.Length);
            for (int i = 0; i < n; i++)
            {
                byte v = stride > 0 ? raw[i * stride] : d[i].r;
                if (v == _discRaw[i]) continue;
                _discRaw[i] = v;
                _disc[i] = v / 255f;
                int dx = i % _dw, dy = i / _dw;
                if (paint && _sky == null) PaintArea(dx * 7, dy * 7, dx * 7 + 6, dy * 7 + 6);
            }
        }

        private float DiscAt(int x, int y3)
        {
            int dx = (int)(x / Disc), dy = (int)(y3 / Disc);
            return dx < 0 || dy < 0 || dx >= _dw || dy >= _dh ? 0f : _disc[dx + dy * _dw];
        }

        // Color32 默认的 Equals 会装箱走反射，整图重画时撑爆 GC
        private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        private static bool IsVoid(byte k) => (k & KindMask) == Void || (k & KindMask) == VoidWet;

        // 雨世界地图像素：g 高且 r = 0 为虚空，r = 0 实心，r = 1 空气，r = 0.6 管道/背景；b = 1 水下
        private static byte Kind(byte r, byte g, byte b)
        {
            bool wet = b > 128;
            if (g > 128 && r == 0) return wet ? VoidWet : Void;
            if (r < 64) return wet ? SolidWet : Solid;
            if (wet) return Water;
            return r < 200 ? Pipe : Air;
        }

        private static unsafe byte[] Kinds(byte* p, int stride, Color32[] px, int n)
        {
            var k = new byte[n];
            if (px != null) for (int i = 0; i < n; i++) k[i] = Kind(px[i].r, px[i].g, px[i].b);
            else for (int i = 0; i < n; i++, p += stride) k[i] = Kind(p[0], p[1], p[2]);
            return k;
        }

        private static bool Wet(byte k) => (k &= KindMask) == SolidWet || k == Water || k == VoidWet;

        private void MarkOutlines()
        {
            for (int l = 0; l < 3; l++)
                for (int y = 0; y < _sh; y++)
                    for (int x = 0; x < _sw; x++)
                    {
                        int i = x + (y + l * _sh) * _sw;
                        if (IsVoid(_src[i])) continue;
                        if (x == 0 || x == _sw - 1 || y == 0 || y == _sh - 1 || IsVoid(_src[i - 1]) || IsVoid(_src[i + 1]) || IsVoid(_src[i - _sw]) || IsVoid(_src[i + _sw]))
                            _src[i] |= OutlineBit;
                    }
        }

        private void MarkEdges()
        {
            Rect all = Rect.zero;
            bool first = true;
            for (int i = 0; i < Data.roomNames.Length; i++)
            {
                int room = Data.firstRoomIndex + i;
                Rect r = RawRect(room);
                int x0 = Mathf.FloorToInt(r.xMin), y0 = Mathf.FloorToInt(r.yMin), x1 = x0 + Data.roomSizes[i].x - 1, y1 = y0 + Data.roomSizes[i].y - 1;
                int off = LayerOf(room) * _sh;
                if (!Drawn(x0, y0, x1, y1, off)) continue;
                for (int x = x0; x <= x1; x++) { Mark(x, y0 + off, off); Mark(x, y1 + off, off); }
                for (int y = y0; y <= y1; y++) { Mark(x0, y + off, off); Mark(x1, y + off, off); }
                _spans[i] = new Span
                {
                    X0 = Mathf.Max(0, x0), Y0 = Mathf.Max(0, y0), X1 = Mathf.Min(_sw - 1, x1), Y1 = Mathf.Min(_sh - 1, y1), Off = off,
                    Ox = Mathf.RoundToInt(_offset[i].x), Oy = Mathf.RoundToInt(_offset[i].y), Drawn = true,
                };
                r = RoomRect(room);
                if (first) { all = r; first = false; }
                else all = Rect.MinMaxRect(Mathf.Min(all.xMin, r.xMin), Mathf.Min(all.yMin, r.yMin), Mathf.Max(all.xMax, r.xMax), Mathf.Max(all.yMax, r.yMax));
            }
            Bounds = all;
            for (int i = 0; i < _spans.Length; i++)
            {
                Span s = _spans[i];
                var under = new List<int>();
                for (int j = 0; j < i; j++)
                {
                    Span u = _spans[j];
                    if (s.Drawn && u.Drawn && u.Off == s.Off && u.X0 <= s.X1 && s.X0 <= u.X1 && u.Y0 <= s.Y1 && s.Y0 <= u.Y1) under.Add(j);
                }
                _spans[i].Under = under.ToArray();
            }
        }

        private bool Drawn(int x0, int y0, int x1, int y1, int off)
        {
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(_sh - 1, y1); y++)
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(_sw - 1, x1); x++)
                    if (!IsVoid(_src[x + (y + off) * _sw])) return true;
            return false;
        }

        private void Mark(int x, int y3, int off)
        {
            if (x < 0 || x >= _sw || y3 < off || y3 >= off + _sh) return;
            int i = x + y3 * _sw;
            if (!IsVoid(_src[i])) _src[i] |= EdgeBit;
        }

        // 骑秃鹫选房：只画能飞进的房间，不管探索过没有；null 恢复按探索画
        internal void SetSky(HashSet<string> rooms)
        {
            if (rooms == _sky) return;
            _sky = rooms;
            if (rooms == null) RebuildAll();
            else for (int i = _spans.Length - 1; i >= 0; i--) PaintSpan(i, 0, 0, _sw, _sh, rooms.Contains(Data.roomNames[i]) ? 1f : 0f);
            Flush();
        }

        // 重叠处排在前面的房间优先，所以倒着画
        private void RebuildAll()
        {
            for (int i = _spans.Length - 1; i >= 0; i--) PaintSpan(i, 0, 0, _sw, _sh);
        }

        // 源图上 (x0, y0)～(x1, y1) 这块（含三层的纵坐标）里所有房间的像素
        private void PaintArea(int x0, int y0, int x1, int y1)
        {
            for (int i = _spans.Length - 1; i >= 0; i--) PaintSpan(i, x0, y0 - _spans[i].Off, x1, y1 - _spans[i].Off);
        }

        // 第 i 间房在层内 (x0, y0)～(x1, y1) 的像素；a < 0 时按探索程度
        private void PaintSpan(int i, int x0, int y0, int x1, int y1, float a = -1f)
        {
            Span s = _spans[i];
            if (!s.Drawn) return;
            for (int y = Mathf.Max(y0, s.Y0); y <= Mathf.Min(y1, s.Y1); y++)
                for (int x = Mathf.Max(x0, s.X0); x <= Mathf.Min(x1, s.X1); x++)
                {
                    int fx = x + s.Ox, fy = y + s.Oy;
                    if (fx >= 0 && fx < W && fy >= 0 && fy < H && Owns(s, x, y)) Paint(fx + fy * W, x + (y + s.Off) * _sw, a);
                }
        }

        private bool Owns(Span s, int x, int y)
        {
            foreach (int j in s.Under)
            {
                Span u = _spans[j];
                if (x >= u.X0 && x <= u.X1 && y >= u.Y0 && y <= u.Y1) return false;
            }
            return true;
        }

        private void Paint(int f, int src, float a)
        {
            Color32 c = None;
            if (!IsVoid(_src[src]))
            {
                if (a < 0f) a = DiscAt(src % _sw, src / _sw);
                if (a > 0f)
                {
                    c = (_src[src] & EdgeBit) != 0 ? Edge : Shades[_src[src] & KindMask];
                    c.a = (byte)(255 * Mathf.Clamp01(a * 1.5f));
                }
            }
            if (!Same(c, _px[f])) { _px[f] = c; Touch(f / W); }
        }

        private void Touch(int y)
        {
            _dirty = true;
            _dy0 = Mathf.Min(_dy0, y);
            _dy1 = Mathf.Max(_dy1, y);
        }

        private void Flush()
        {
            if (!_dirty) return;
            Upload(_dy0, _dy1);
            Clean();
        }

        private void Upload(int y0, int y1)
        {
            int band = Mathf.Min(Band, H);
            if (_stage == null) _stage = new Texture2D(W, band, TextureFormat.RGBA32, false);
            for (int y = y0; y <= y1; y += band)
            {
                int s = Mathf.Min(y, H - band);
                _stage.SetPixelData(_px, 0, s * W);
                _stage.Apply(false);
                Graphics.CopyTexture(_stage, 0, 0, 0, 0, W, band, _tex, 0, 0, 0, s);
            }
        }

        private void Clean()
        {
            _dirty = false;
            _dy0 = int.MaxValue;
            _dy1 = -1;
        }

        private void ApplyEdits(Room room)
        {
            FineGrid g = FineGrid.For(room);
            if (g == null) return;
            int index = room.abstractRoom.index;
            if (index < Data.firstRoomIndex || index >= Data.firstRoomIndex + Data.roomNames.Length) return;
            int off = LayerOf(index) * _sh;
            var seen = new HashSet<int>();
            foreach (int t in g.EditedTiles)
            {
                int tx = t % g.TilesW, ty = t / g.TilesW;
                Vector2 m = RawMap(index, new Vector2(tx * 20f + 10f, ty * 20f + 10f));
                int x = Mathf.FloorToInt(m.x), y = Mathf.FloorToInt(m.y);
                if (x < 0 || x >= _sw || y < 0 || y >= _sh) continue;
                int i = x + (y + off) * _sw;
                seen.Add(i);
                if (!_touched.ContainsKey(i)) _touched[i] = _src[i];
                int solid = 0;
                for (int k = 0; k < 4; k++) if (g.Solid(tx * 2 + (k & 1), ty * 2 + (k >> 1))) solid++;
                byte o = _touched[i], ko = (byte)(o & KindMask);
                bool wet = Wet(o);
                byte want = solid >= 2 ? (wet ? SolidWet : Solid)
                    : ko == Solid || ko == SolidWet || IsVoid(ko) ? (wet ? Water : Air) : ko;
                want |= (byte)(o & (EdgeBit | OutlineBit));
                if (want != _src[i]) { _src[i] = want; PaintSpan(index - Data.firstRoomIndex, x, y, x, y); }
            }
            var restore = new List<int>();
            foreach (KeyValuePair<int, byte> kv in _touched)
            {
                int y3 = kv.Key / _sw;
                if (seen.Contains(kv.Key) || y3 < off || y3 >= off + _sh || !RawRect(index).Contains(new Vector2(kv.Key % _sw + 0.5f, y3 - off + 0.5f))) continue;
                restore.Add(kv.Key);
            }
            foreach (int i in restore)
            {
                _src[i] = _touched[i];
                _touched.Remove(i);
                PaintSpan(index - Data.firstRoomIndex, i % _sw, i / _sw - off, i % _sw, i / _sw - off);
            }
        }
    }
}
