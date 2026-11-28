using System.Collections.Generic;
using RWCustom;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.City
{
    // 结构件烘进关卡图：像素只落在前带（0 到 4 层）和后带（5 到 8 层）。
    internal static class Structures
    {
        private struct Px { internal byte Depth, Group, Lum; internal bool Lut, Lit; internal TileMaterial Material; }
        private struct Geo { internal Room.Tile.TerrainType Terrain; internal bool V, H; }

        private sealed class PixelMap<T> : IEnumerable<KeyValuePair<int, T>>
        {
            private sealed class Chunk
            {
                internal readonly T[] V = new T[400];
                internal readonly bool[] Has = new bool[400];
            }

            private readonly int _w;
            private readonly Dictionary<int, Chunk> _chunks = new Dictionary<int, Chunk>();
            private int _lastTile = -1;
            private Chunk _last;

            internal PixelMap(int w) { _w = w; }

            private Chunk At(int k, bool make, out int i)
            {
                i = 0;
                return k < 0 ? null : At(k % _w, k / _w, make, out i);
            }

            private Chunk At(int rx, int ry, bool make, out int i)
            {
                i = 0;
                if (rx < 0 || ry < 0 || rx >= _w) return null;
                int tile = rx / 20 + ry / 20 * (_w / 20);
                i = rx % 20 + ry % 20 * 20;
                if (tile == _lastTile) return _last;
                if (!_chunks.TryGetValue(tile, out Chunk c))
                {
                    if (!make) return null;
                    _chunks[tile] = c = new Chunk();
                }
                _lastTile = tile;
                return _last = c;
            }

            internal bool TryGetValue(int k, out T v) => Read(At(k, false, out int i), i, out v);

            internal bool TryGet(int rx, int ry, out T v) => Read(At(rx, ry, false, out int i), i, out v);

            private static bool Read(Chunk c, int i, out T v)
            {
                bool has = c != null && c.Has[i];
                v = has ? c.V[i] : default;
                return has;
            }

            internal void Set(int rx, int ry, T v)
            {
                Chunk c = At(rx, ry, true, out int i);
                c.V[i] = v;
                c.Has[i] = true;
            }

            internal bool ContainsKey(int k) => TryGetValue(k, out _);

            internal T this[int k]
            {
                get { TryGetValue(k, out T v); return v; }
                set
                {
                    Chunk c = At(k, true, out int i);
                    c.V[i] = value;
                    c.Has[i] = true;
                }
            }

            internal bool Remove(int k)
            {
                Chunk c = At(k, false, out int i);
                if (c == null || !c.Has[i]) return false;
                c.Has[i] = false;
                return true;
            }

            public IEnumerator<KeyValuePair<int, T>> GetEnumerator()
            {
                int tw = _w / 20;
                foreach (KeyValuePair<int, Chunk> kv in _chunks)
                    for (int i = 0; i < 400; i++)
                        if (kv.Value.Has[i]) yield return new KeyValuePair<int, T>(kv.Key % tw * 20 + i % 20 + (kv.Key / tw * 20 + i / 20) * _w, kv.Value.V[i]);
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private sealed class Overlay
        {
            internal TileMaterial Material = TileMaterial.Metal;
            internal readonly PixelMap<Px> Pixels;
            internal readonly PixelMap<byte> Shadow;
            internal int LastMarked = -1;
            internal Vector2 RayFor;
            internal Vector2Int[] Ray;
            internal readonly Dictionary<int, Geo> Orig = new Dictionary<int, Geo>();
            internal readonly HashSet<int> Tiles = new HashSet<int>(), Painted = new HashSet<int>();
            internal readonly List<Vector4> Ends = new List<Vector4>();
            internal List<IntVector2> Cells;
            internal Site Site;
            internal readonly Dictionary<int, bool> Taken = new Dictionary<int, bool>();
            internal readonly Dictionary<int, Dictionary<int, Px>> Broken = new Dictionary<int, Dictionary<int, Px>>();
            internal readonly Dictionary<int, Geo> BrokenGeo = new Dictionary<int, Geo>();

            internal Overlay(int w)
            {
                Pixels = new PixelMap<Px>(w);
                Shadow = new PixelMap<byte>(w);
            }
        }

        private sealed class Site
        {
            internal bool Recording;
            internal int Shown;
            internal readonly List<Part> Parts = new List<Part>();
            internal readonly Dictionary<int, int> PixelOwner = new Dictionary<int, int>(), ShadowOwner = new Dictionary<int, int>();
            internal readonly Dictionary<int, Px> PixelPrev = new Dictionary<int, Px>();
            internal readonly Dictionary<int, byte> ShadowPrev = new Dictionary<int, byte>();
            internal readonly Dictionary<int, Geo> GeoPrev = new Dictionary<int, Geo>();
            internal readonly List<List<List<int>>> Cells = new List<List<List<int>>>();
            internal int Tiles, At, InPart;
        }

        private const int WoodTile = 30;

        private struct GeoOp { internal int Tile; internal Room.Tile.TerrainType? Terrain; internal bool? V; }

        private sealed class Part
        {
            internal readonly List<int> Pixels = new List<int>(), Shadows = new List<int>();
            internal readonly Dictionary<int, Px> PixelFinal = new Dictionary<int, Px>();
            internal readonly Dictionary<int, byte> ShadowFinal = new Dictionary<int, byte>();
            internal readonly List<GeoOp> Geo = new List<GeoOp>();
            internal readonly List<Vector4> Ends = new List<Vector4>();
        }

        private static readonly GameTable<Room, Overlay> Overlays = new GameTable<Room, Overlay>();

        private const int RearFrom = 5, RearTo = 8;
        private static readonly Px Edge = Fixed(0, 0, false), Dark = Fixed(2, 1, true), Bright = Fixed(4, 1, true), Shine = Fixed(4, 2, true);
        private static readonly Px Seam = Fixed(RearFrom, 0, false), Iron = Fixed(RearFrom, 2, true);
        private const int ShineFrom = 128;

        private static Px Fixed(int depth, int group, bool lit) => new Px { Depth = (byte)depth, Group = (byte)group, Lit = lit };
        private static Px Face(int lum) => lum >= ShineFrom ? Shine : Bright;
        private static Px Rear(int lum) => new Px { Depth = RearFrom, Lum = (byte)Mathf.Min(lum, 255), Lut = true, Lit = true };

        internal static Color32 RearPixel(LevelSnapshot s, int lum, Color32 under, int rx, int ry) =>
            RearPixel(s, lum, LevelPixel.Depth(under) >= 20 ? s.NearLit(rx, ry) : LevelPixel.Lit(under));

        internal static Color32 RearPixel(LevelSnapshot s, int lum, bool lit) => Code(s, Rear(lum), lit);

        internal static bool Holds(FineGrid g, int tx, int ty) => Overlays.TryGetValue(g.Room, out Overlay o) && o.Orig.ContainsKey(g.Index(tx, ty));

        internal static bool Any(Room room) => Overlays.TryGetValue(room, out _);

        internal static Color32 Apply(FineGrid g, LevelSnapshot s, int rx, int ry, Color32 c)
        {
            if (!Overlays.TryGetValue(g.Room, out Overlay o)) return c;
            if (o.Pixels.TryGet(rx, ry, out Px p) && Shows(p, c))
            {
                c = Code(s, p, p.Lit && (LevelPixel.Depth(c) >= 20 ? s.NearLit(rx, ry) : LevelPixel.Lit(c)));
                if (p.Depth < RearFrom) return c;
            }
            if (o.Shadow.TryGet(rx, ry, out byte d) && !LevelPixel.IsSky(c) && LevelPixel.Lit(c) && LevelPixel.Depth(c) >= d) c.r -= 90;
            return c;
        }

        private static Color32 Code(LevelSnapshot s, Px p, bool lit)
        {
            if (!p.Lut) return LevelPixel.Encode(p.Depth, p.Group, lit);
            byte[] lut = s.Codes?.Span(RearFrom + 1, RearTo, lit);
            return lut == null ? LevelPixel.Encode(RearTo - 1, 1, lit) : new Color32(lut[p.Lum], 0, 0, 255);
        }

        private static bool Shows(Px p, Color32 at) => p.Depth < RearFrom || LevelPixel.Depth(at) >= RearFrom;

        // 贴花不印天空：结构件像素换成天空，刻痕和涂鸦就落不到件上
        internal static void HideFromDecals(FineGrid g, LevelSnapshot s, RectInt r, Color32[] px)
        {
            if (!Overlays.TryGetValue(g.Room, out Overlay o)) return;
            int ox = s.CamX + r.x, oy = s.CamY + r.y;
            foreach (int t in o.Painted)
            {
                int x0 = t % g.TilesW * 20 - ox, y0 = t / g.TilesW * 20 - oy;
                for (int y = Mathf.Max(y0, 0); y < Mathf.Min(y0 + 20, r.height); y++)
                    for (int x = Mathf.Max(x0, 0); x < Mathf.Min(x0 + 20, r.width); x++)
                        if (s.InImage(ox + x, oy + y) && o.Pixels.TryGet(ox + x, oy + y, out Px p) && Shows(p, px[y * r.width + x]))
                            px[y * r.width + x] = new Color32(255, 255, 255, 255);
            }
        }

        internal static int Overhead(Room room, int rx, int ry, int reach)
        {
            Overlays.TryGetValue(room, out Overlay o);
            FineGrid g = FineGrid.For(room);
            for (int d = 0; d <= reach; d++)
                if (room.GetTile(rx / 20, (ry + d) / 20).Solid || o != null && o.Pixels.TryGetValue(Key(g, rx, ry + d), out Px p) && p.Depth < RearFrom) return d + 1;
            return 0;
        }

        private static int Key(FineGrid g, int rx, int ry) => rx + ry * g.TilesW * 20;
        private static int H(int a, int b, int salt) => LevelPixel.Hash(a, b, salt);

        private static void Mark(FineGrid g, Overlay o, int tx, int ty)
        {
            int i = g.Index(tx, ty);
            if (i == o.LastMarked) return;
            o.LastMarked = i;
            o.Tiles.Add(i);
            o.Painted.Add(i);
        }

        private static bool Occupied(FineGrid g, int tx, int ty)
        {
            if (g.PlacedBeams.ContainsKey(g.Index(tx, ty))) return true;
            for (int k = 0; k < 4; k++)
            {
                int sx = tx * 2 + (k & 1), sy = ty * 2 + (k >> 1);
                if (g.Placed.ContainsKey(g.SubIndex(sx, sy)) || g.Solid(sx, sy) && !g.OrigSolid(sx, sy) || g.Rope(sx, sy) || Items.Stations.At(g.Room, sx, g.Height - 1 - sy) != null) return true;
            }
            return false;
        }

        private static bool Yields(FineGrid g, Overlay o, int tx, int ty)
        {
            int i = g.Index(tx, ty);
            if (o.Taken.TryGetValue(i, out bool taken)) return taken;
            o.Taken[i] = taken = Occupied(g, tx, ty);
            return taken;
        }

        internal static bool Freed(Room room)
        {
            if (!Overlays.TryGetValue(room, out Overlay o)) return false;
            FineGrid g = FineGrid.For(room);
            foreach (KeyValuePair<int, bool> kv in o.Taken)
                if (kv.Value && !Occupied(g, kv.Key % g.TilesW, kv.Key / g.TilesW)) return true;
            return false;
        }

        private static void Put(FineGrid g, Overlay o, int rx, int ry, Px p)
        {
            int w = g.TilesW * 20, h = g.TilesH * 20, k = Key(g, rx, ry);
            if (rx < 0 || ry < 0 || rx >= w || ry >= h || Yields(g, o, rx / 20, ry / 20)) return;
            bool rear = p.Depth >= RearFrom, recording = o.Site?.Recording == true;
            if (rear && o.Pixels.TryGet(rx, ry, out Px under) && under.Depth < RearFrom) return;
            if (recording && !o.Site.PixelOwner.ContainsKey(k))
            {
                o.Site.PixelOwner[k] = o.Site.Parts.Count - 1;
                o.Site.Parts[o.Site.Parts.Count - 1].Pixels.Add(k);
                if (o.Pixels.TryGet(rx, ry, out Px prev)) o.Site.PixelPrev[k] = prev;
            }
            p.Material=o.Material;
            o.Pixels.Set(rx, ry, p);
            Mark(g, o, rx / 20, ry / 20);
            if (rear) return;
            Vector2 light = g.Room.lightAngle;
            if (o.Ray == null || o.RayFor != light)
            {
                o.RayFor = light;
                o.Ray = new Vector2Int[30];
                for (int i = 1; i < 30; i++) o.Ray[i] = new Vector2Int(Mathf.RoundToInt(light.x * i), -Mathf.RoundToInt(light.y * i));
            }
            for (int i = 1; p.Depth + i < 30; i++)
            {
                int sx = rx + o.Ray[i].x, sy = ry + o.Ray[i].y;
                if (sx < 0 || sy < 0 || sx >= w || sy >= h) break;
                byte t = (byte)(p.Depth + i);
                bool had = o.Shadow.TryGet(sx, sy, out byte old);
                if (had && t >= old) continue;
                int sk = Key(g, sx, sy);
                if (recording && !o.Site.ShadowOwner.ContainsKey(sk))
                {
                    o.Site.ShadowOwner[sk] = o.Site.Parts.Count - 1;
                    o.Site.Parts[o.Site.Parts.Count - 1].Shadows.Add(sk);
                    if (had) o.Site.ShadowPrev[sk] = old;
                }
                o.Shadow.Set(sx, sy, t);
                Mark(g, o, sx / 20, sy / 20);
            }
        }

        private static void Set(FineGrid g, Overlay o, int tx, int ty, Room.Tile.TerrainType? terrain, bool? vBeam)
        {
            if (!g.InTiles(tx, ty) || Yields(g, o, tx, ty)) return;
            if (g.OrigTerrain(tx, ty) == Room.Tile.TerrainType.Solid) terrain = null;
            int i = g.Index(tx, ty);
            if (!o.Orig.ContainsKey(i))
            {
                Room.Tile t = g.Room.Tiles[tx, ty];
                o.Orig[i] = new Geo { Terrain = g.OrigTerrain(tx, ty), V = t.verticalBeam, H = t.horizontalBeam };
            }
            if (o.Site?.Recording == true)
            {
                Room.Tile now = g.Room.Tiles[tx, ty];
                if (!o.Site.GeoPrev.ContainsKey(i)) o.Site.GeoPrev[i] = new Geo { Terrain = now.Terrain, V = now.verticalBeam, H = now.horizontalBeam };
                o.Site.Parts[o.Site.Parts.Count - 1].Geo.Add(new GeoOp { Tile = i, Terrain = terrain, V = vBeam });
            }
            g.SetStructure(tx, ty, terrain, vBeam, null);
            o.Painted.Add(i);
            o.Cells?.Add(new IntVector2(tx, ty));
        }

        private static void Touch(FineGrid g, Overlay o)
        {
            if (o.Cells != null) return;
            foreach (int i in o.Tiles) g.Touch(i % g.TilesW, i / g.TilesW);
            o.Tiles.Clear();
            o.LastMarked = -1;
        }

        private static Overlay Of(Room room) => Overlays.GetValue(room, r => new Overlay(r.TileWidth * 20));

        private static Overlay Piece(Room room,TileMaterial material=TileMaterial.Metal)
        {
            Overlay o = Of(room);
            o.Material=material;
            if (o.Site?.Recording == true) o.Site.Parts.Add(new Part());
            return o;
        }

        private static void End(Overlay o, Vector4 e)
        {
            o.Ends.Add(e);
            if (o.Site?.Recording == true) o.Site.Parts[o.Site.Parts.Count - 1].Ends.Add(e);
        }

        internal static void BeginSite(Room room)
        {
            Overlay o = Of(room);
            o.Site = new Site { Recording = true };
        }

        internal static int EndSite(Room room, float done, int extra)
        {
            Overlay o = Of(room);
            Site site = o.Site;
            site.Recording = false;
            if (site.Parts.Count == 0) site.Parts.Add(new Part());
            site.Shown = site.Parts.Count;
            Hide(room, o, site, 0);
            int w = FineGrid.For(room).TilesW * 20;
            foreach (Part part in site.Parts)
            {
                var cells = new SortedDictionary<int, List<int>>();
                foreach (int k in part.PixelFinal.Keys)
                {
                    int cell = k / w / 20 * 100000 + k % w / 20;
                    if (!cells.TryGetValue(cell, out List<int> keys)) cells[cell] = keys = new List<int>();
                    keys.Add(k);
                }
                var list = cells.Count > 0 ? new List<List<int>>(cells.Values) : new List<List<int>> { new List<int>() };
                site.Cells.Add(list);
                site.Tiles += list.Count;
            }
            Place(room, Mathf.Clamp(Mathf.FloorToInt(done * (site.Tiles + extra)), 0, site.Tiles), false);
            return site.Tiles;
        }

        private static void Hide(Room room, Overlay o, Site site, int shown)
        {
            FineGrid g = FineGrid.For(room);
            var tiles = new HashSet<int>();
            foreach (KeyValuePair<int, int> kv in site.PixelOwner)
            {
                if (kv.Value < shown) continue;
                site.Parts[kv.Value].PixelFinal[kv.Key] = o.Pixels[kv.Key];
                if (site.PixelPrev.TryGetValue(kv.Key, out Px prev)) o.Pixels[kv.Key] = prev;
                else o.Pixels.Remove(kv.Key);
                Mark(g, o, kv.Key % (g.TilesW * 20) / 20, kv.Key / (g.TilesW * 20) / 20);
            }
            foreach (KeyValuePair<int, int> kv in site.ShadowOwner)
            {
                if (kv.Value < shown) continue;
                site.Parts[kv.Value].ShadowFinal[kv.Key] = o.Shadow[kv.Key];
                if (site.ShadowPrev.TryGetValue(kv.Key, out byte prev)) o.Shadow[kv.Key] = prev;
                else o.Shadow.Remove(kv.Key);
                Mark(g, o, kv.Key % (g.TilesW * 20) / 20, kv.Key / (g.TilesW * 20) / 20);
            }
            for (int n = shown; n < site.Parts.Count; n++)
            {
                foreach (GeoOp op in site.Parts[n].Geo) tiles.Add(op.Tile);
                foreach (Vector4 e in site.Parts[n].Ends) o.Ends.Remove(e);
            }
            foreach (int t in tiles)
            {
                Geo prev = site.GeoPrev[t];
                g.SetStructure(t % g.TilesW, t / g.TilesW, prev.Terrain, prev.V, prev.H);
                for (int n = 0; n < shown; n++)
                    foreach (GeoOp op in site.Parts[n].Geo)
                        if (op.Tile == t) g.SetStructure(t % g.TilesW, t / g.TilesW, op.Terrain, op.V, null);
            }
            site.Shown = shown;
            Touch(g, o);
        }

        internal static int SiteShown(Room room) => Overlays.TryGetValue(room, out Overlay o) && o.Site != null ? o.Site.At : -1;

        internal static void Place(Room room, int n, bool live)
        {
            if (!Overlays.TryGetValue(room, out Overlay o) || o.Site == null) return;
            Site site = o.Site;
            FineGrid g = FineGrid.For(room);
            int w = g.TilesW * 20;
            while (site.At < Mathf.Min(n, site.Tiles))
            {
                Part part = site.Parts[site.Shown];
                List<int> cell = site.Cells[site.Shown][site.InPart];
                bool wall = true;
                foreach (int k in cell)
                {
                    o.Pixels[k] = part.PixelFinal[k];
                    wall &= part.PixelFinal[k].Depth >= RearFrom;
                }
                if (cell.Count > 0)
                {
                    int tx = cell[0] % w / 20, ty = cell[0] / w / 20;
                    Vector2 at = new Vector2(tx * 20 + 10, ty * 20 + 10);
                    foreach (GeoOp op in part.Geo)
                        if (op.Tile == ty * g.TilesW + tx) g.SetStructure(tx, ty, op.Terrain, op.V, null);
                    Mark(g, o, tx, ty);
                    if (live && wall) Items.TileSounds.PlaceWall(room, at);
                    else if (live) Items.TileSounds.PlaceTile(room, at, WoodTile);
                }
                site.At++;
                if (++site.InPart < site.Cells[site.Shown].Count) continue;
                site.InPart = 0;
                Reveal(room, site.Shown + 1);
            }
            Touch(g, o);
        }

        internal static Vector2? NextCell(Room room, int ahead = 0)
        {
            if (!Overlays.TryGetValue(room, out Overlay o) || o.Site == null || o.Site.At + ahead >= o.Site.Tiles) return null;
            int part = o.Site.Shown, k = o.Site.InPart + ahead;
            for (; k >= o.Site.Cells[part].Count; part++) k -= o.Site.Cells[part].Count;
            List<int> cell = o.Site.Cells[part][k];
            int w = FineGrid.For(room).TilesW * 20;
            return cell.Count == 0 ? (Vector2?)null : new Vector2(cell[0] % w / 20 * 20 + 10, cell[0] / w / 20 * 20 + 10);
        }

        internal static void Reveal(Room room, int upTo)
        {
            if (!Overlays.TryGetValue(room, out Overlay o) || o.Site == null) return;
            Site site = o.Site;
            FineGrid g = FineGrid.For(room);
            for (; site.Shown < Mathf.Min(upTo, site.Parts.Count); site.Shown++)
            {
                Part part = site.Parts[site.Shown];
                foreach (KeyValuePair<int, Px> kv in part.PixelFinal)
                {
                    o.Pixels[kv.Key] = kv.Value;
                    Mark(g, o, kv.Key % (g.TilesW * 20) / 20, kv.Key / (g.TilesW * 20) / 20);
                }
                foreach (KeyValuePair<int, byte> kv in part.ShadowFinal)
                {
                    o.Shadow[kv.Key] = kv.Value;
                    Mark(g, o, kv.Key % (g.TilesW * 20) / 20, kv.Key / (g.TilesW * 20) / 20);
                }
                foreach (GeoOp op in part.Geo) g.SetStructure(op.Tile % g.TilesW, op.Tile / g.TilesW, op.Terrain, op.V, null);
                o.Ends.AddRange(part.Ends);
            }
            Touch(g, o);
        }

        internal static Dictionary<int,int> MaterialDrops(Room room,int tx,int ty)
        {
            if(!Overlays.TryGetValue(room,out Overlay o))return new Dictionary<int,int>();
            FineGrid g=FineGrid.For(room);int count=0;bool metal=false,stone=false,dense=false;
            for(int y=ty*20;y<ty*20+20;y++)for(int x=tx*20;x<tx*20+20;x++)
                if(o.Pixels.TryGet(x,y,out Px p))
                {
                    count++;metal|=p.Material!=TileMaterial.Masonry;stone|=p.Material!=TileMaterial.Metal;dense|=p.Material==TileMaterial.Machinery;
                }
            TileMaterial kind=dense?TileMaterial.Machinery:metal&&stone?TileMaterial.Mixed:metal?TileMaterial.Metal:TileMaterial.Masonry;
            return WorldSys.ConstructionUnits.MaterialDrops(kind,Mathf.Clamp((count+99)/100,1,4));
        }
        internal static bool Breakable(Room room, int tx, int ty)
        {
            if (!Overlays.TryGetValue(room, out Overlay o)) return false;
            FineGrid g = FineGrid.For(room);
            if (!g.InTiles(tx, ty) || o.Broken.ContainsKey(g.Index(tx, ty))) return false;
            if (o.Orig.ContainsKey(g.Index(tx, ty))) return true;
            for (int ry = ty * 20; ry < ty * 20 + 20; ry++)
                for (int rx = tx * 20; rx < tx * 20 + 20; rx++)
                    if (o.Pixels.ContainsKey(Key(g, rx, ry))) return true;
            return false;
        }

        internal static void Break(Room room, int tx, int ty)
        {
            if (!Overlays.TryGetValue(room, out Overlay o)) return;
            FineGrid g = FineGrid.For(room);
            int t = g.Index(tx, ty);
            if (!g.InTiles(tx, ty) || o.Broken.ContainsKey(t)) return;
            var px = new Dictionary<int, Px>();
            for (int ry = ty * 20; ry < ty * 20 + 20; ry++)
                for (int rx = tx * 20; rx < tx * 20 + 20; rx++)
                    if (o.Pixels.TryGetValue(Key(g, rx, ry), out Px p)) { px[Key(g, rx, ry)] = p; o.Pixels.Remove(Key(g, rx, ry)); }
            o.Broken[t] = px;
            if (o.Orig.TryGetValue(t, out Geo orig))
            {
                Room.Tile now = room.Tiles[tx, ty];
                o.BrokenGeo[t] = new Geo { Terrain = now.Terrain, V = now.verticalBeam, H = now.horizontalBeam };
                g.SetStructure(tx, ty, orig.Terrain, orig.V, orig.H);
            }
            Mark(g, o, tx, ty);
            Touch(g, o);
        }

        internal static List<IntVector2> BrokenTiles(Room room)
        {
            var tiles = new List<IntVector2>();
            if (!Overlays.TryGetValue(room, out Overlay o)) return tiles;
            int w = FineGrid.For(room).TilesW;
            foreach (int t in o.Broken.Keys) tiles.Add(new IntVector2(t % w, t / w));
            return tiles;
        }

        internal static void Mend(Room room, int tx, int ty)
        {
            if (!Overlays.TryGetValue(room, out Overlay o)) return;
            FineGrid g = FineGrid.For(room);
            int t = g.Index(tx, ty);
            if (!o.Broken.TryGetValue(t, out Dictionary<int, Px> px)) return;
            foreach (KeyValuePair<int, Px> kv in px) o.Pixels[kv.Key] = kv.Value;
            o.Broken.Remove(t);
            if (o.BrokenGeo.TryGetValue(t, out Geo geo))
            {
                g.SetStructure(tx, ty, geo.Terrain, geo.V, geo.H);
                o.BrokenGeo.Remove(t);
            }
            Mark(g, o, tx, ty);
            Touch(g, o);
        }

        internal static void FinishSite(Room room)
        {
            if (Overlays.TryGetValue(room, out Overlay o)) o.Site = null;
        }

        internal static void Clear(Room room)
        {
            if (!Overlays.TryGetValue(room, out Overlay o)) return;
            Overlays.Remove(room);
            FineGrid g = FineGrid.For(room);
            foreach (KeyValuePair<int, Geo> kv in o.Orig) g.SetStructure(kv.Key % g.TilesW, kv.Key / g.TilesW, kv.Value.Terrain, kv.Value.V, kv.Value.H);
            foreach (int i in o.Painted) g.Touch(i % g.TilesW, i / g.TilesW);
        }

        private const int TopRows = 3;

        // 板面最上几行在后层，墙前看不见，立在板上的东西要伸过这几行才不悬空
        private static int Sink(FineGrid g, Overlay o, int rx, int ry)
        {
            int n = 0;
            while (n < TopRows && o.Pixels.TryGetValue(Key(g, rx, ry - n - 1), out Px under) && under.Depth >= RearFrom) n++;
            return n;
        }

        private static void Plank(FineGrid g, Overlay o, int x0, int x1, int y0, int thick, int seed, bool leftEnd, bool rightEnd)
        {
            int top = y0 + thick - 1, variant = H(seed, 1, 20);
            for (int rx = x0; rx <= x1; rx++)
                for (int ry = y0; ry <= top; ry++)
                {
                    bool end = (rx == x0 && leftEnd) || (rx == x1 && rightEnd);
                    if (end && (ry == top || ry == y0) && H(rx, ry, 22) < 120) continue;
                    bool grain = ry == top - 1 && H(rx / 7, seed, 23) < 150 && H(rx, ry, 24) > 90;
                    if (ry == y0) Put(g, o, rx, ry, Edge);
                    else if (end) Put(g, o, rx, ry, Dark);
                    else if (ry <= top - TopRows) Put(g, o, rx, ry, Bright);
                    else Put(g, o, rx, ry, Rear(grain ? 0 : Swatches.Lum("metal", variant, rx + seed, ry - y0)));
                }
        }

        private static void PlankRow(FineGrid g, Overlay o, int x0, int x1, int y0, int thick, int seed)
        {
            int top = y0 + thick - 1;
            for (int x = x0; x <= x1;)
            {
                int len = 40 + H(x, seed, 26) % 35, xe = Mathf.Min(x + len - 1, x1);
                Plank(g, o, x, xe, y0, thick, x ^ seed, x == x0, xe == x1);
                if (xe < x1) for (int ry = top - TopRows + 1; ry <= top; ry++) Put(g, o, xe, ry, Rear(0));
                x = xe + 1;
            }
        }

        internal const int PlankBottom = 12;
        internal static int Under(int ty) => ty * 20 + PlankBottom;

        // 工地盖到一半时杆子先立、板子后铺，所以杆头不算工地的
        internal static List<Vector4> Ends(Room room)
        {
            if (!Overlays.TryGetValue(room, out Overlay o)) return new List<Vector4>();
            if (o.Site == null) return o.Ends;
            var site = new HashSet<Vector4>();
            foreach (Part p in o.Site.Parts) site.UnionWith(p.Ends);
            return o.Ends.FindAll(e => !site.Contains(e));
        }

        internal static void Begin(Room room, List<IntVector2> cells)
        {
            Overlay o = Of(room);
            o.Cells = cells;
            foreach (int i in new List<int>(o.Taken.Keys)) if (!o.Taken[i]) o.Taken.Remove(i);
        }

        internal static void End(Room room)
        {
            Overlay o = Of(room);
            o.Cells = null;
            Touch(FineGrid.For(room), o);
        }

        internal static bool Touches(Room room, int x, int y)
        {
            FineGrid g = FineGrid.For(room);
            if (x < 0 || y < 0 || x >= g.TilesW * 20 || y >= g.TilesH * 20) return true;
            Overlays.TryGetValue(room, out Overlay o);
            if (o != null && o.Pixels.ContainsKey(Key(g, x, y))) return true;
            Room.Tile tile = room.GetTile(x / 20, y / 20);
            Room.Tile.TerrainType t = tile.Terrain;
            if (t == Room.Tile.TerrainType.Solid || t == Room.Tile.TerrainType.Slope || t == Room.Tile.TerrainType.Floor && y % 20 >= 10) return true;
            return o != null && o.Orig.TryGetValue(g.Index(x / 20, y / 20), out Geo orig) ? orig.V || orig.H : tile.verticalBeam || tile.horizontalBeam;
        }

        internal static bool Overwritten(Room room, IntVector2 t)
        {
            FineGrid g = FineGrid.For(room);
            return g.InTiles(t.x, t.y) && Overlays.TryGetValue(room, out Overlay o) && o.Orig.TryGetValue(g.Index(t.x, t.y), out Geo orig) && orig.Terrain != room.GetTile(t).Terrain;
        }

        private const int PoleHalf = 2;

        private static void Pole(FineGrid g, Overlay o, int cx, int ry0, int ry1, int seed)
        {
            for (int ry = ry0; ry <= ry1; ry++)
                for (int rx = cx - PoleHalf - 2; rx <= cx + PoleHalf + 2; rx++)
                    if (PolePx(cx, rx, ry, seed, out Px p)) Put(g, o, rx, ry, p);
        }

        private static bool PolePx(int cx, int rx, int ry, int seed, out Px p, bool bound = true, bool jitter = true)
        {
            int half = PoleHalf + (jitter ? H(ry / 12, seed, 28) % 2 : 0), band = ry % 20;
            bool rope = bound && band >= 6 && band <= 10;
            int left = cx - half - (rope ? 1 : 0), right = cx + half + (rope ? 1 : 0);
            p = default;
            if (rx < left || rx > right) return false;
            if (rope) p = (band + rx) % 2 == 0 ? Bright : Shine;
            else if (rx == right || (rx == left && H(rx, ry, 29) < 40)) p = Edge;
            else if (rx < cx) p = Face(Swatches.Lum("metal", H(seed, 2, 27), rx - cx + 8, ry + seed * 7));
            else p = Dark;
            return true;
        }

        internal static bool RodPixel(LevelSnapshot s, bool vertical, bool cross, int tx, int ty, int px, int py, Color32 under, out Color32 c)
        {
            c = under;
            bool hit = vertical ? PolePx(tx * 20 + 10, tx * 20 + px, ty * 20 + py, tx, out Px p, cross, false) : PolePx(ty * 20 + 10, ty * 20 + py, tx * 20 + px, ty + 101, out p, cross, false);
            if (hit) c = Code(s, p, LevelPixel.Lit(under));
            return hit;
        }

        private static void Bar(FineGrid g, Overlay o, int x0, int x1, int y, int seed, bool rear = false)
        {
            for (int rx = x0; rx <= x1; rx++)
                for (int dy = 0; dy < 3; dy++)
                {
                    if ((rx == x0 || rx == x1) && H(rx, dy, 55) < 110) continue;
                    Put(g, o, rx, y + dy, dy == 0 ? rear ? Seam : Edge : rear ? Iron : dy == 1 ? Bright : Face(Swatches.Lum("metal", seed, rx + seed, dy + y)));
                }
        }

        private static void Stick(FineGrid g, Overlay o, int x, int y0, int y1, int seed)
        {
            for (int ry = y0; ry <= y1; ry++)
            {
                Put(g, o, x - 1, ry, Face(Swatches.Lum("metal", seed, x, ry + seed)));
                Put(g, o, x, ry, Bright);
                Put(g, o, x + 1, ry, Edge);
            }
        }

        internal static void Deck(Room room, int x0, int x1, int ty)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            for (int tx = x0; tx <= x1; tx++) Set(g, o, tx, ty, Room.Tile.TerrainType.Floor, null);
            PlankRow(g, o, x0 * 20, (x1 + 1) * 20 - 1, ty * 20 + PlankBottom, 8, ty);
            Touch(g, o);
        }

        internal static void Post(Room room, int tx, int y0, int y1, int reach = 0, bool freeTop = false, int lift = 0)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            End(o, new Vector4(tx * 20 + 10, y0 * 20 + lift, 0, -1));
            if (!freeTop) End(o, new Vector4(tx * 20 + 10, (y1 + 1) * 20 - 1 + reach, 0, 1));
            for (int ty = y0; ty <= y1; ty++) Set(g, o, tx, ty, null, true);
            Pole(g, o, tx * 20 + 10, y0 * 20 + lift, (y1 + 1) * 20 - 1 + reach, tx);
            Touch(g, o);
        }

        internal static void Ladder(Room room, int tx, int y0, int y1)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            End(o, new Vector4(tx * 20 + 10, y0 * 20, 0, -1));
            End(o, new Vector4(tx * 20 + 10, (y1 + 1) * 20 - 1, 0, 1));
            for (int ty = y0; ty <= y1; ty++) Set(g, o, tx, ty, null, true);
            int cx = tx * 20 + 10, top = (y1 + 1) * 20 - 1;
            Pole(g, o, cx, y0 * 20, top, tx + 7);
            for (int ry = y0 * 20 + 4; ry < top - 6; ry += 10) Bar(g, o, cx - 8, cx + 8, ry, tx + ry, true);
            Touch(g, o);
        }

        internal static void Rail(Room room, int x0, int x1, int ty)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            int px0 = x0 * 20 + 3, px1 = (x1 + 1) * 20 - 4, y = ty * 20;
            for (int x = px0; x < px1; x += 60) Stick(g, o, x + 1, y - Sink(g, o, x + 1, y), y + 15, x);
            Stick(g, o, px1 - 1, y - Sink(g, o, px1 - 1, y), y + 15, px1);
            Bar(g, o, px0, px1, y + 13, ty);
            Touch(g, o);
        }

        internal static int RoofRise(int x0, int x1, int tx, bool flip) => 5 * (flip ? x1 - tx : tx - x0);

        internal const int EaveInset = 10 - PoleHalf;
        internal static int RoofUnder(int x0, int x1, int ty, int rx, bool flip) => ty * 20 + PlankBottom + RoofRise(x0, x1, rx / 20, flip) - 1;

        internal static void Roof(Room room, int x0, int x1, int ty, bool flip)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            for (int i = 0; i <= x1 - x0; i++)
            {
                int tx = flip ? x1 - i : x0 + i, rise = RoofRise(x0, x1, tx, flip);
                Set(g, o, tx, ty + rise / 20, Room.Tile.TerrainType.Floor, null);
                Plank(g, o, tx * 20 - 2, tx * 20 + 21, ty * 20 + PlankBottom + rise, 7, tx * 3 + ty, tx == x0, tx == x1);
            }
            Touch(g, o);
        }

        internal static void Counter(Room room, int x0, int x1, int ty)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room,TileMaterial.Mixed);
            int px0 = x0 * 20, px1 = (x1 + 1) * 20 - 1, py = ty * 20;
            for (int y = py, h; y < py + 13; y += h)
            {
                h = Mathf.Min(5 + H(y, x0, 51) % 3, py + 13 - y);
                for (int rx = px0 + 1; rx < px1; rx++)
                    for (int ry = y; ry < y + h; ry++)
                        Put(g, o, rx, ry, ry == y || (rx + H(y, x0, 26)) % 47 == 0 ? Edge : Bright);
            }
            PlankRow(g, o, px0 - 2, px1 + 2, py + 13, 7, ty + x0);
            Touch(g, o);
        }

        private static int GroundTop(FineGrid g, int tx, int ty)
        {
            for (int y = ty + 2; y >= ty - 4; y--)
            {
                Room.Tile.TerrainType t = g.Room.GetTile(tx, y).Terrain;
                if (t == Room.Tile.TerrainType.Slope) return y * 20;
                if (t == Room.Tile.TerrainType.Solid || t == Room.Tile.TerrainType.Floor) return (y + 1) * 20;
            }
            return -1;
        }

        // 格子上站得住但画面上会浮空：地面只是原有的细管或薄板；画面里的缺口比格子宽，两侧各算一格
        internal static bool Thin(Room room, int tx, int ty) => ThinColumn(room, tx - 1, ty) || ThinColumn(room, tx, ty) || ThinColumn(room, tx + 1, ty);

        private static bool ThinColumn(Room room, int tx, int ty)
        {
            for (int y = ty + 2; y >= ty - 4; y--)
            {
                Room.Tile.TerrainType t = room.GetTile(tx, y).Terrain;
                if (t == Room.Tile.TerrainType.Slope || t == Room.Tile.TerrainType.Solid) return false;
                if (t == Room.Tile.TerrainType.Floor) return !Overwritten(room, new IntVector2(tx, y));
            }
            return false;
        }

        internal static void Heap(Room room, int cx, int ty, int size)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room,TileMaterial.Masonry);
            int half = 15 + size * 5, h = 12 + size * 4, by = GroundTop(g, cx / 20, ty), seed = cx * 31 + ty;
            if (by < 0) by = ty * 20;
            for (int rx = cx - half; rx <= cx + half; rx++)
            {
                float u = (rx - cx) / (float)half;
                int top = Mathf.RoundToInt(h * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u))) + H(rx / 3, seed, 52) % 4 - 1, floor = GroundTop(g, rx / 20, ty);
                if (floor < 0) continue;
                for (int ry = floor; ry < by + top; ry++)
                {
                    int blob = H((rx + seed) / 5, ry / 4, 53), next = H((rx + seed + 1) / 5, ry / 4, 53);
                    bool edge = ry >= by + top - 2 || Mathf.Abs(u) > 0.9f;
                    if (edge && H(rx, ry, 54) < 110) continue;
                    int lum = Swatches.Lum(blob < 110 ? "metal" : "wood", blob, rx + seed, ry);
                    Put(g, o, rx, ry, Rear(edge || next != blob ? 0 : lum * (1 + blob % 4) * 2 / 5));
                }
            }
            for (int k = 0; k < 2; k++)
            {
                int sx = cx + (k == 0 ? -half / 2 : half / 3), dir = k == 0 ? -1 : 1, len = h + 4 + H(seed, k, 56) % 6;
                for (int i = 0; i < len; i++) Put(g, o, sx + dir * i * 2 / 3, by + i, Rear(k == 0 ? 160 : 60));
            }
            Touch(g, o);
        }

        internal static void Furnace(Room room, int cx, int ty, int dir)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room,TileMaterial.Machinery);
            int by = ty * 20, seed = cx * 17 + ty;
            for (int dx = -13; dx <= 13; dx++)
            {
                int rx = cx + dx, top = 15 + Mathf.RoundToInt(7f * Mathf.Sqrt(1f - dx * dx / 169f));
                for (int dy = 0; dy <= top; dy++)
                {
                    int ry = by + dy, side = dx * dir, blob = H((rx + seed) / 6, dy / 5, 57);
                    bool mouth = side >= 4 && dy >= 3 && dy <= 12, rim = mouth && (side == 4 || dy == 3 || dy == 12), outline = dy == top || Mathf.Abs(dx) == 13;
                    if (!outline && (rim || dy >= top - 2)) Put(g, o, rx, ry, Rear(Swatches.Lum("metal", blob, rx + seed, ry) * 8 / 5));
                    else Put(g, o, rx, ry, outline || mouth || dy == 8 || dy == 9 || H((rx + seed + 1) / 6, dy / 5, 57) != blob ? Seam : Iron);
                }
            }
            for (int dy = 20; dy <= 52; dy++)
            {
                int px = cx - (dy < 34 ? 6 : 9) * dir, half = dy < 51 ? 2 : 4;
                for (int dx = -half; dx <= half; dx++)
                    Put(g, o, px + dx, by + dy, dx < 0 && dy != 51 ? Iron : Seam);
            }
            Touch(g, o);
        }

        internal static void Brace(Room room, int x0, int y0, int x1, int y1)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            int n = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0), 1);
            End(o, new Vector4(x0, y0, 0, y0 < y1 ? -1 : 1));
            End(o, new Vector4(x1, y1, 0, y1 < y0 ? -1 : 1));
            bool steep = Mathf.Abs(y1 - y0) > Mathf.Abs(x1 - x0);
            for (int i = 0; i <= n; i++)
            {
                int x = x0 + (x1 - x0) * i / n, y = y0 + (y1 - y0) * i / n;
                for (int k = -1; k <= 1; k++)
                    Put(g, o, steep ? x + k : x, steep ? y : y + k, k == 1 ? Edge : k == 0 ? Dark : Bright);
            }
            Touch(g, o);
        }

        internal static void Stakes(Room room, int x0, int x1, int ty, int h, int crenel = 0)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            const int width = 7;
            int by = ty * 20, end = (x1 + 1) * 20;
            for (int x = x0 * 20, i = 0; x + width <= end; x += width, i++)
            {
                int top = h - (crenel > 0 && i / 2 % 2 == 1 ? crenel : 0) + H(x, ty, 59) % 4;
                for (int dy = -Sink(g, o, x + width / 2, by); dy < top; dy++)
                {
                    int inset = Mathf.Max(0, dy - top + 3);
                    for (int dx = inset; dx < width - inset; dx++)
                        Put(g, o, x + dx, by + dy, dx == width - 1 - inset ? Edge : dx == inset ? Bright : Dark);
                }
            }
            for (int rx = x0 * 20; rx < end; rx++)
                for (int k = 0; k < 2; k++) Put(g, o, rx, by + h / 2 + k, k == 0 ? Edge : Bright);
            Touch(g, o);
        }

        internal static void Chimney(Room room, int cx, int y0, int y1)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            for (int y = y0; y <= y1; y++)
            {
                int half = y >= y1 - 3 ? 5 : 3;
                for (int dx = -half; dx <= half; dx++) Put(g, o, cx + dx, y, Mathf.Abs(dx) == half || y % 14 == 0 ? Seam : Iron);
            }
            Touch(g, o);
        }

        internal const int BowlHeight = 52;
        internal static void Bowl(Room room, int cx, int ty, int half)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room,TileMaterial.Machinery);
            int by = ty * 20;
            foreach (int leg in new[] { -half * 7 / 10, 0, half * 7 / 10 })
                for (int dy = 0; dy < 16; dy++)
                    for (int dx = -2; dx <= 2; dx++) Put(g, o, cx + leg + dx + (leg == 0 ? 0 : leg > 0 ? -dy / 4 : dy / 4), by + dy, dx == 2 ? Edge : Dark);
            for (int dy = 14; dy <= BowlHeight; dy++)
            {
                float u = (dy - 14f) / (BowlHeight - 14f);
                int w = Mathf.RoundToInt(half * (0.55f + 0.45f * Mathf.Sqrt(u)));
                for (int dx = -w; dx <= w; dx++)
                {
                    bool rim = dy >= BowlHeight - 3, seam = dy == BowlHeight - 4 || dy == 14 || Mathf.Abs(dx) == w, rivet = dy % 6 == 2 && (dx + w) % 11 == 0;
                    Put(g, o, cx + dx, by + dy, seam ? Edge : rim ? Shine : rivet || dx < -w / 3 ? Bright : Dark);
                }
            }
            Touch(g, o);
        }

        internal static void Crate(Room room, int x0, int x1, int ty, int h)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room);
            int by = ty * 20;
            for (int rx = x0; rx <= x1; rx++)
                for (int dy = 0; dy < h + 4; dy++) Put(g, o, rx, by + dy, Rear(30));
            for (int rx = x0; rx <= x1; rx++)
                for (int dy = 0; dy < h; dy++)
                    Put(g, o, rx, by + dy, dy == 0 || dy == h - 1 || rx == x0 || rx == x1 || (rx + H(dy / 5, x0, 58)) % 23 == 0 || dy % 5 == 0 ? Edge : Bright);
            Touch(g, o);
        }

        internal static void Back(Room room, int x0, int y0, int x1, int y1, int inset = 0, System.Func<int, int> top = null, int gaps = 0)
        {
            FineGrid g = FineGrid.For(room); Overlay o = Piece(room,TileMaterial.Masonry);
            int py0 = y0 * 20, end = (x1 + 1) * 20 - 1 - inset;
            for (int x = x0 * 20 + inset; x <= end;)
            {
                int w = 7 + H(x, y0, 33) % 6, cut = H(x, y1, 34) < 40 ? 6 + H(x, 1, 35) % 10 : 0, variant = H(x, 2, 36);
                if (H(x, y1, 37) % 100 < gaps) { x += w; continue; }
                for (int rx = x; rx < Mathf.Min(x + w, end + 1); rx++)
                {
                    int ry1 = top?.Invoke(rx) ?? (y1 + 1) * 20 - 1;
                    for (int ry = py0 + cut; ry <= ry1; ry++)
                    {
                        bool grime = ry - py0 < 10 && H(rx, ry, 39) < (10 - (ry - py0)) * 16;
                        int lum = Swatches.Lum("metal", variant, ry + x, rx - x);
                        Put(g, o, rx, ry, Rear(rx == x + w - 1 ? 0 : grime ? lum / 2 : lum));
                    }
                }
                x += w;
            }
            Touch(g, o);
        }
    }
}
