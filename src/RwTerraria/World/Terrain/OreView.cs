using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 矿物图画在关卡图之上、裂纹之下。
    internal sealed class OreView : CosmeticSprite
    {
        private const int Pool = 256, SparklePool = 32, Cap = 7, MaxDrawDepth = 4, SparkleMin = 3, SparkleMax = 6;
        private const float Falloff = 0.56f;

        private static readonly GameTable<Room, OreView> Table = new GameTable<Room, OreView>();

        private struct Cell
        {
            internal int Sx, Sy, Tile, D;
            internal FAtlasElement Element;
        }

        private struct Sparkle
        {
            internal Vector2 Pos;
            internal float Scale, Rot;
            internal bool Grown;
        }

        private readonly FineGrid _grid;
        private OreMap _map;
        private byte[] _dist;
        private RectInt _dirty;
        private readonly List<Cell> _cells = new List<Cell>();
        private readonly List<Sparkle> _sparkles = new List<Sparkle>();
        private float _frameAcc;

        private OreView(FineGrid grid) { _grid = grid; }

        internal static void Ensure(Room room)
        {
            if (Table.TryGetValue(room, out OreView v) && !v.slatedForDeletetion) return;
            if (v != null) Table.Remove(room);
            v = new OreView(FineGrid.For(room));
            Table.Add(room, v);
            room.AddObject(v);
        }

        internal static void Enable()
        {
            FineGrid.TileChanged += (g, tx, ty) =>
            {
                if (!Table.TryGetValue(g.Room, out OreView v) || v._dist == null) return;
                int x0 = tx * 2 - Cap, y0 = ty * 2 - Cap, x1 = tx * 2 + 2 + Cap, y1 = ty * 2 + 2 + Cap;
                OreMap.AirDistance(g, false, v._dist, Cap, x0, y0, x1, y1);
                v.MarkDirty(x0, y0, x1, y1);
            };
        }

        private void MarkDirty(int x0, int y0, int x1, int y1)
        {
            if (_dirty.width > 0) { x0 = Mathf.Min(x0, _dirty.xMin); y0 = Mathf.Min(y0, _dirty.yMin); x1 = Mathf.Max(x1, _dirty.xMax); y1 = Mathf.Max(y1, _dirty.yMax); }
            _dirty = new RectInt(x0, y0, x1 - x0, y1 - y0);
        }

        private void Refresh()
        {
            int w = _grid.Width, h = _grid.Height;
            OreMap m = OreMap.For(room);
            if (m != _map || _dist == null)
            {
                _map = m;
                _dist = new byte[w * h];
                OreMap.AirDistance(_grid, false, _dist, Cap, 0, 0, w, h);
                MarkDirty(0, 0, w, h);
            }
            if (_dirty.width <= 0) return;
            int x0 = Mathf.Max(0, _dirty.xMin), y0 = Mathf.Max(0, _dirty.yMin), x1 = Mathf.Min(w, _dirty.xMax), y1 = Mathf.Min(h, _dirty.yMax);
            _dirty = default;
            _cells.RemoveAll(c => c.Sx >= x0 && c.Sx < x1 && c.Sy >= y0 && c.Sy < y1);
            if (_map.Count == 0 && Meteorites.Blocks(room) == 0) { _cells.Clear(); return; }
            for (int sy = y0; sy < y1; sy++)
                for (int sx = x0; sx < x1; sx++)
                {
                    int tile = Kind(sx, sy);
                    int d = _dist[sx + sy * w];
                    if (tile == 0 || d > SparkleMax || !_grid.Solid(sx, sy)) continue;
                    var c = new Cell { Sx = sx, Sy = sy, Tile = tile, D = d };
                    if (d <= MaxDrawDepth)
                    {
                        Vector2Int f = Frame(Same(sx, sy + 1, tile), Same(sx, sy - 1, tile), Same(sx - 1, sy, tile), Same(sx + 1, sy, tile), LevelPixel.Hash(sx, sy, 9) % 3);
                        c.Element = OreFrames.Element(tile, f.x, f.y);
                    }
                    _cells.Add(c);
                }
            _cells.Sort((a, b) => a.D.CompareTo(b.D));
        }

        private bool Same(int sx, int sy, int tile) => Kind(sx, sy) == tile && _grid.Solid(sx, sy);

        private int Kind(int sx, int sy)
        {
            int t = _map.TileAt(sx, sy);
            if (t == 0 && sx >= 0 && sy >= 0 && sx < _grid.Width && sy < _grid.Height
                && _grid.Placed.TryGetValue(_grid.SubIndex(sx, sy), out int k) && k == Meteorites.Tile) t = k;
            return t;
        }

        internal static Vector2Int Frame(bool u, bool d, bool l, bool r, int v)
        {
            if (u && d && l && r) return new Vector2Int(1 + v, 1);
            if (!u && d && l && r) return new Vector2Int(1 + v, 0);
            if (u && !d && l && r) return new Vector2Int(1 + v, 2);
            if (u && d && !l && r) return new Vector2Int(0, v);
            if (u && d && l && !r) return new Vector2Int(4, v);
            if (!u && d && !l && r) return new Vector2Int(2 * v, 3);
            if (!u && d && l && !r) return new Vector2Int(2 * v + 1, 3);
            if (u && !d && !l && r) return new Vector2Int(2 * v, 4);
            if (u && !d && l && !r) return new Vector2Int(2 * v + 1, 4);
            if (u && d && !l && !r) return new Vector2Int(5, v);
            if (!u && !d && l && r) return new Vector2Int(6 + v, 4);
            if (!u && d && !l && !r) return new Vector2Int(6 + v, 0);
            if (u && !d && !l && !r) return new Vector2Int(6 + v, 3);
            if (!u && !d && !l && r) return new Vector2Int(9, v);
            if (!u && !d && l && !r) return new Vector2Int(12, v);
            return new Vector2Int(9 + v, 3);
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (_map == null || room == null) return;
            RoomCamera cam = room.game.cameras[0];
            if (cam.room != room) { _sparkles.Clear(); return; }
            bool spelunker = PlayerSys.Senses.Spelunker(room);
            Rect view = TerraScale.ViewRect(cam);
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
            {
                if (spelunker)
                    foreach (Cell c in _cells)
                    {
                        if (c.D > MaxDrawDepth) continue;
                        float x = c.Sx * 10f, y = c.Sy * 10f;
                        if (x < view.xMin - 10f || y < view.yMin - 10f || x > view.xMax || y > view.yMax) continue;
                        PlayerSys.Senses.TreasureSparkle(room, new Vector2(c.Sx * TerraTiles.Tile, (_grid.Height - 1 - c.Sy) * TerraTiles.Tile));
                    }
                for (int i = _sparkles.Count - 1; i >= 0; i--)
                {
                    Sparkle s = _sparkles[i];
                    s.Rot += 0.1f * s.Scale;
                    if (!s.Grown) { s.Scale += 0.08f; if (s.Scale >= 1f) { s.Scale = 1f; s.Grown = true; } }
                    else s.Scale -= 0.01f + (s.Scale < 0.8f ? 0.01f : 0f) + (s.Scale < 0.5f ? 0.01f : 0f);
                    if (s.Scale < 0.1f) _sparkles.RemoveAt(i);
                    else _sparkles[i] = s;
                }
                if (_sparkles.Count >= SparklePool) continue;
                foreach (Cell c in _cells)
                {
                    if (c.D < SparkleMin) continue;
                    Vector2 p = new Vector2(c.Sx * 10f + 5f, c.Sy * 10f + 5f);
                    if (!view.Contains(p)) continue;
                    Color l = TerraLight.Tint(room, cam, p);
                    float lum = Mathf.Max(l.r, Mathf.Max(l.g, l.b)) * 255f;
                    if (lum <= 20f) continue;
                    int chance = Mathf.Max(1, (int)(lum * Mathf.Pow(Falloff, c.D - 1) / 30f));
                    if (Random.Range(0, Shine(c.Tile)) >= chance) continue;
                    _sparkles.Add(new Sparkle { Pos = new Vector2(c.Sx * 10f + Random.Range(1f, 9f), c.Sy * 10f + Random.Range(1f, 9f)), Scale = 0.5f });
                    if (_sparkles.Count >= SparklePool) break;
                }
            }
        }

        private static int Shine(int tile)
        {
            switch (tile)
            {
                case 6: case 22: case 204: return 1150;
                case 7: return 1100;
                case 8: return 1000;
                case 9: return 1050;
                case 166: return 1125;
                case 167: return 1075;
                case 168: return 1025;
                case 169: return 975;
                case 63: case 64: case 65: case 66: case 67: case 68: return 900;
                case 211: return 500;
                default: return 1100;
            }
        }

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[Pool + SparklePool];
            for (int i = 0; i < sLeaser.sprites.Length; i++)
                sLeaser.sprites[i] = new FSprite("pixel") { anchorX = i < Pool ? 0f : 0.5f, anchorY = i < Pool ? 0f : 0.5f, isVisible = false };
            AddToContainer(sLeaser, rCam, null);
        }

        public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            base.AddToContainer(sLeaser, rCam, newContatiner ?? rCam.ReturnFContainer("Foreground"));
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
            Refresh();
            Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
            Rect view = TerraScale.ViewRect(rCam);
            bool spelunker = PlayerSys.Senses.Spelunker(room);
            int n = 0;
            foreach (Cell c in _cells)
            {
                if (n >= Pool || c.D > MaxDrawDepth) break;
                if (c.Element == null) continue;
                float x = c.Sx * 10f, y = c.Sy * 10f;
                if (x < view.xMin - 10f || y < view.yMin - 10f || x > view.xMax || y > view.yMax) continue;
                FSprite sp = sLeaser.sprites[n++];
                sp.element = c.Element;
                sp.SetPosition(new Vector2(x, y) - cam);
                Color l = TerraLight.Tint(room, rCam, new Vector2(x + 5f, y + 5f));
                sp.color = spelunker ? PlayerSys.Senses.Treasure(new Color(l.r, l.g, l.b, 1f)) : new Color(l.r, l.g, l.b, Mathf.Pow(Falloff, c.D - 1));
                sp.isVisible = true;
            }
            for (; n < Pool; n++) sLeaser.sprites[n].isVisible = false;

            string el = Core.Textures.Element("Images/Dust", new RectInt(430, 0, 8, 8));
            for (int i = 0; i < SparklePool; i++)
            {
                FSprite sp = sLeaser.sprites[Pool + i];
                if (i >= _sparkles.Count || el == null) { sp.isVisible = false; continue; }
                Sparkle s = _sparkles[i];
                sp.element = Futile.atlasManager.GetElementWithName(el);
                sp.SetPosition(s.Pos - cam);
                sp.scale = s.Scale * TerraScale.Px;
                sp.rotation = s.Rot * Mathf.Rad2Deg;
                sp.color = TerraLight.Tint(room, rCam, s.Pos);
                sp.isVisible = true;
            }
            base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
        }
    }

    internal static class OreFrames
    {
        private const int Cols = 13, Rows = 5, Px = 10, Src = 16;
        private static readonly Dictionary<int, FAtlasElement[]> Atlases = new Dictionary<int, FAtlasElement[]>();

        internal static FAtlasElement Element(int tile, int fx, int fy)
        {
            if (!Atlases.TryGetValue(tile, out FAtlasElement[] els)) Atlases[tile] = els = Build(tile);
            return els == null || fx < 0 || fy < 0 || fx >= Cols || fy >= Rows ? null : els[fy * Cols + fx];
        }

        private static FAtlasElement[] Build(int tile)
        {
            string name = "rwterraria_ore_" + tile;
            FAtlas atlas;
            if (Futile.atlasManager.DoesContainAtlas(name)) atlas = Futile.atlasManager.GetAtlasWithName(name);
            else
            {
                Texture2D src = Core.Textures.Load("Images/Tiles_" + tile);
                if (src == null) return null;
                Color32[] sp = src.GetPixels32();
                int w = Cols * Px, h = Rows * Px;
                var px = new Color32[w * h];
                for (int fy = 0; fy < Rows; fy++)
                    for (int fx = 0; fx < Cols; fx++)
                        for (int oy = 0; oy < Px; oy++)
                            for (int ox = 0; ox < Px; ox++)
                            {
                                float r = 0f, g = 0f, b = 0f, a = 0f, wsum = 0f;
                                float y0 = oy * (float)Src / Px, y1 = (oy + 1) * (float)Src / Px;
                                float x0 = ox * (float)Src / Px, x1 = (ox + 1) * (float)Src / Px;
                                for (int y = (int)y0; y < Mathf.CeilToInt(y1); y++)
                                    for (int x = (int)x0; x < Mathf.CeilToInt(x1); x++)
                                    {
                                        float wt = (Mathf.Min(x + 1, x1) - Mathf.Max(x, x0)) * (Mathf.Min(y + 1, y1) - Mathf.Max(y, y0));
                                        if (wt <= 0f) continue;
                                        int sxp = fx * 18 + x, syp = fy * 18 + y;
                                        if (sxp >= src.width || syp >= src.height) continue;
                                        // Unity 贴图第 0 行在底部
                                        Color32 c = sp[(src.height - 1 - syp) * src.width + sxp];
                                        float ca = c.a / 255f * wt;
                                        r += c.r * ca; g += c.g * ca; b += c.b * ca; a += ca;
                                        wsum += wt;
                                    }
                                Color32 o = default;
                                if (a > 0f) o = new Color32((byte)Mathf.Clamp(r / a, 0, 255), (byte)Mathf.Clamp(g / a, 0, 255), (byte)Mathf.Clamp(b / a, 0, 255), (byte)Mathf.Clamp(a / wsum * 255f, 0, 255));
                                px[(h - 1 - (fy * Px + oy)) * w + fx * Px + ox] = o;
                            }
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                t.SetPixels32(px);
                t.Apply(false, false);
                atlas = Futile.atlasManager.LoadAtlasFromTexture(name, t, false);
            }
            var els = new FAtlasElement[Cols * Rows];
            for (int fy = 0; fy < Rows; fy++)
                for (int fx = 0; fx < Cols; fx++)
                    els[fy * Cols + fx] = atlas.CreateUnnamedElement(fx * Px, atlas.textureSize.y - (fy + 1) * Px, Px, Px);
            return els;
        }
    }
}
