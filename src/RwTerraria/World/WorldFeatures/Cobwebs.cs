using System.Collections.Generic;
using System.Text;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 蛛网：按存档种子在墙角生成，打掉的记存档；Boss 吐的临时蛛网不记。
    internal static class Cobwebs
    {
        internal const int Tile = 51, Item = 150, Dust = 30;
        private const string BrokenFlag = "cobweb:";

        internal sealed class Webs
        {
            internal readonly HashSet<int> Cells = new HashSet<int>();
            internal readonly Dictionary<int, int> Temp = new Dictionary<int, int>();
            internal int Epoch;
            internal bool Dirty = true;
            internal CosmeticSprite View;
        }

        private static readonly GameTable<Room, Webs> Table = new GameTable<Room, Webs>();

        internal static void Enable()
        {
            On.Room.ShortCutsReady += (orig, self) =>
            {
                orig(self);
                if (self.game != null) Generate(self);
            };
        }

        internal static Webs In(Room room) => room != null && Table.TryGetValue(room, out Webs w) && w.Cells.Count > 0 ? w : null;

        internal static bool At(Room room, int sx, int sy)
        {
            Webs w = In(room);
            if (w == null) return false;
            FineGrid g = FineGrid.For(room);
            return sx >= 0 && sx < g.Width && sy >= 0 && sy < g.Height && w.Cells.Contains(g.SubIndex(sx, sy)) && !g.Solid(sx, sy);
        }

        internal static void Generate(Room room)
        {
            if (!(room.game.session is StoryGameSession) || Table.TryGetValue(room, out _)) return;
            string region = room.world?.region?.name, name = room.abstractRoom.name;
            Dictionary<string, object> cfg = region == null ? null : ContentDb.Obj(Stages.Region(region), "cobwebs");
            if (cfg == null || room.abstractRoom.shelter || room.abstractRoom.gate) return;
            foreach (Bosses.BossDef b in Bosses.BossDirector.Defs) if (b.Room == name) return;
            var w = new Webs { Epoch = WorldRefresh.Record(room)?.Epoch ?? 0 };
            Table.Add(room, w);
            FineGrid g = FineGrid.For(room);
            var rng = new System.Random(WorldGen.Hash(WorldGen.Seed(room.game), name + ":web:" + w.Epoch));
            var seeds = new List<int>();
            for (int sy = 1; sy < g.Height - 1; sy++)
                for (int sx = 1; sx < g.Width - 1; sx++)
                    if (Free(room, g, sx, sy) && (g.Solid(sx, sy + 1) || g.Solid(sx, sy - 1)) && (g.Solid(sx + 1, sy) || g.Solid(sx - 1, sy))) seeds.Add(g.SubIndex(sx, sy));
            int[] cl = ContentDb.Ints(cfg, "clusters"), sz = ContentDb.Ints(cfg, "size");
            int clusters = cl.Length == 2 ? rng.Next(cl[0], cl[1] + 1) : 1;
            var frontier = new List<int>();
            for (int c = 0; c < clusters && seeds.Count > 0; c++)
            {
                int seed = seeds[rng.Next(seeds.Count)];
                seeds.Remove(seed);
                if (w.Cells.Contains(seed)) continue;
                int size = sz.Length == 2 ? rng.Next(sz[0], sz[1] + 1) : 4;
                frontier.Clear();
                frontier.Add(seed);
                for (int n = 0; n < size && frontier.Count > 0; )
                {
                    int i = frontier[rng.Next(frontier.Count)];
                    frontier.Remove(i);
                    if (!w.Cells.Add(i)) continue;
                    n++;
                    int x = i % g.Width, y = i / g.Width;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 1 || ny < 1 || nx >= g.Width - 1 || ny >= g.Height - 1) continue;
                        int j = g.SubIndex(nx, ny);
                        if (!w.Cells.Contains(j) && !frontier.Contains(j) && Free(room, g, nx, ny) && NearWall(g, nx, ny)) frontier.Add(j);
                    }
                }
            }
            foreach (int i in Broken(room.game, name, w.Epoch)) w.Cells.Remove(i);
            if (w.Cells.Count > 0) room.AddObject(w.View = new CobwebView(w));
        }

        internal static void AddTemporary(Room room, int sx, int sy, int w, int h, int life)
        {
            if (!Table.TryGetValue(room, out Webs webs))
            {
                webs = new Webs();
                Table.Add(room, webs);
            }
            FineGrid g = FineGrid.For(room);
            int until = room.game.clock + life, n = 0;
            for (int x = sx - w / 2; x < sx - w / 2 + w; x++)
                for (int y = sy - h / 2; y < sy - h / 2 + h; y++)
                {
                    if (x < 1 || y < 1 || x >= g.Width - 1 || y >= g.Height - 1 || !Free(room, g, x, y)) continue;
                    int i = g.SubIndex(x, y);
                    if (webs.Cells.Add(i) || webs.Temp.ContainsKey(i)) { webs.Temp[i] = until; n++; }
                }
            webs.Dirty = true;
            if (webs.View == null || webs.View.slatedForDeletetion) room.AddObject(webs.View = new CobwebView(webs));
        }

        private static void Expire(Room room, Webs w)
        {
            if (w.Temp.Count == 0) return;
            List<int> gone = null;
            foreach (KeyValuePair<int, int> kv in w.Temp)
                if (room.game.clock >= kv.Value) (gone ?? (gone = new List<int>())).Add(kv.Key);
            if (gone == null) return;
            foreach (int i in gone)
            {
                w.Temp.Remove(i);
                w.Cells.Remove(i);
            }
            w.Dirty = true;
        }

        internal static void Forget(Room room)
        {
            if (!Table.TryGetValue(room, out Webs w)) return;
            w.View?.Destroy();
            Table.Remove(room);
        }

        private static bool Free(Room room, FineGrid g, int sx, int sy)
        {
            if (g.Solid(sx, sy) || g.OrigSolid(sx, sy) || g.IsProtectedTile(sx, sy) || g.Rope(sx, sy) || g.Platform(sx, sy) || g.NearDen(sx, sy)) return false;
            if (Stations.At(room, sx, g.Height - 1 - sy) != null) return false;
            return !room.water || room.FloatWaterLevel(new Vector2(sx * 10f + 5f, sy * 10f)) < sy * 10f;
        }

        private static bool NearWall(FineGrid g, int sx, int sy)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if ((dx != 0 || dy != 0) && g.Solid(sx + dx, sy + dy)) return true;
            return false;
        }

        private static List<int> Broken(RainWorldGame game, string room, int epoch)
        {
            var r = new List<int>();
            string v = SaveFlags.Value(game, BrokenFlag + room);
            if (v == null) return r;
            string[] parts = v.Split(':');
            if (parts.Length != 2 || parts[0] != epoch.ToString()) return r;
            foreach (string s in parts[1].Split('.'))
                if (int.TryParse(s, out int i)) r.Add(i);
            return r;
        }

        internal static string MergeElsewhere(RainWorldGame game, string key, string value)
        {
            if (!key.StartsWith(BrokenFlag) || value == null) return value;
            string room = key.Substring(BrokenFlag.Length);
            string[] parts = value.Split(':');
            if (parts.Length != 2 || !int.TryParse(parts[0], out int epoch)) return value;
            var all = new List<int>(Broken(game, room, epoch));
            foreach (string s in parts[1].Split('.'))
                if (int.TryParse(s, out int i) && !all.Contains(i)) all.Add(i);
            Room r = game.world?.GetAbstractRoom(room)?.realizedRoom;
            if (r != null && Table.TryGetValue(r, out Webs w) && w.Epoch == epoch)
                foreach (int i in all) if (w.Cells.Remove(i)) w.Dirty = true;
            var b = new StringBuilder().Append(epoch).Append(':');
            for (int k = 0; k < all.Count; k++) b.Append(k > 0 ? "." : "").Append(all[k]);
            return b.ToString();
        }

        internal static bool Break(Room room, int sx, int sy)
        {
            if (!At(room, sx, sy)) return false;
            Webs w = In(room);
            FineGrid g = FineGrid.For(room);
            int i = g.SubIndex(sx, sy);
            w.Cells.Remove(i);
            w.Dirty = true;
            if (w.Temp.Remove(i))
            {
                TileFeedback.For(room).SpawnDust(sx, sy, Dust, 6);
                return true;
            }
            string name = room.abstractRoom.name;
            var b = new StringBuilder().Append(w.Epoch).Append(':');
            List<int> broken = Broken(room.game, name, w.Epoch);
            broken.Add(i);
            for (int k = 0; k < broken.Count; k++) b.Append(k > 0 ? "." : "").Append(broken[k]);
            SaveFlags.SetValue(room.game, BrokenFlag + name, b.ToString());
            Vector2 c = new Vector2(sx * TerraTiles.Tile + 8f, (g.Height - 1 - sy) * TerraTiles.Tile + 8f);
            WorldItem.Spawn(room, c, Item, 1);
            TileFeedback.For(room).SpawnDust(sx, sy, Dust, 6);
            Audio.TerraSound.Play(Audio.TerraSoundID.Grass, room, TerraScale.ToRoom(c - new Vector2(8f, 8f), g.Height * 10f));
            return true;
        }

        internal static void Cut(Room room, Rect box)
        {
            if (In(room) == null || box.width <= 0f) return;
            FineGrid g = FineGrid.For(room);
            int i0 = Mathf.FloorToInt(box.xMin / TerraTiles.Tile), i1 = Mathf.FloorToInt(box.xMax / TerraTiles.Tile);
            int j0 = Mathf.FloorToInt(box.yMin / TerraTiles.Tile), j1 = Mathf.FloorToInt(box.yMax / TerraTiles.Tile);
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j1; j++)
                    Break(room, i, g.Height - 1 - j);
        }

        internal static bool Touching(Room room, Rect box, out int sx, out int sy)
        {
            sx = sy = -1;
            if (In(room) == null) return false;
            FineGrid g = FineGrid.For(room);
            for (int i = Mathf.FloorToInt(box.xMin / TerraTiles.Tile); i <= Mathf.FloorToInt(box.xMax / TerraTiles.Tile); i++)
                for (int j = Mathf.FloorToInt(box.yMin / TerraTiles.Tile); j <= Mathf.FloorToInt(box.yMax / TerraTiles.Tile); j++)
                {
                    if (!At(room, i, g.Height - 1 - j)) continue;
                    if (box.xMax > i * TerraTiles.Tile && box.xMin < i * TerraTiles.Tile + TerraTiles.Tile && box.yMax > j * TerraTiles.Tile && box.yMin < j * TerraTiles.Tile + 16.01f)
                    {
                        sx = i;
                        sy = g.Height - 1 - j;
                        return true;
                    }
                }
            return false;
        }

        private sealed class CobwebView : CosmeticSprite
        {
            private const int Pool = 256;
            private readonly Webs _w;
            private readonly List<(int sx, int sy, string el)> _cells = new List<(int, int, string)>();

            internal CobwebView(Webs w) { _w = w; }

            private void Rebuild(FineGrid g)
            {
                _w.Dirty = false;
                _cells.Clear();
                foreach (int i in _w.Cells)
                {
                    int sx = i % g.Width, sy = i / g.Width;
                    if (g.Solid(sx, sy)) continue;
                    bool up = _w.Cells.Contains(i + g.Width), down = _w.Cells.Contains(i - g.Width);
                    bool left = sx > 0 && _w.Cells.Contains(i - 1), right = sx < g.Width - 1 && _w.Cells.Contains(i + 1);
                    int[] f = RopeView.Frames[(up ? 1 : 0) | (down ? 2 : 0) | (left ? 4 : 0) | (right ? 8 : 0)];
                    int v = LevelPixel.Hash(sx, g.Height - 1 - sy, 7) % 3;
                    string el = Textures.Element("Images/Tiles_" + Tile, new RectInt((f[0] + f[2] * v) * 18, (f[1] + f[3] * v) * 18, 16, 16));
                    if (el != null) _cells.Add((sx, sy, el));
                }
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new FSprite[Pool];
                for (int i = 0; i < Pool; i++) sLeaser.sprites[i] = new FSprite("pixel") { anchorX = 0f, anchorY = 1f, isVisible = false };
                AddToContainer(sLeaser, rCam, null);
            }

            public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
            {
                FContainer c = newContatiner ?? rCam.ReturnFContainer("Midground");
                foreach (FSprite s in sLeaser.sprites)
                {
                    s.RemoveFromContainer();
                    c.AddChild(s);
                }
            }

            public override void Update(bool eu)
            {
                base.Update(eu);
                Expire(room, _w);
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                if (slatedForDeletetion || room == null) { base.DrawSprites(sLeaser, rCam, timeStacker, camPos); return; }
                FineGrid g = FineGrid.For(room);
                if (_w.Dirty || g.EditedTiles.Count != _edited) { _edited = g.EditedTiles.Count; Rebuild(g); }
                Vector2 cam = new Vector2(Mathf.Floor(camPos.x), Mathf.Floor(camPos.y));
                Rect view = TerraScale.ViewRect(rCam);
                int n = 0;
                foreach (var c in _cells)
                {
                    if (n >= Pool) break;
                    float x = c.sx * 10f, y = c.sy * 10f;
                    if (x < view.xMin - 20f || y < view.yMin - 20f || x > view.xMax + 20f || y > view.yMax + 20f) continue;
                    FSprite sp = sLeaser.sprites[n++];
                    sp.element = Futile.atlasManager.GetElementWithName(c.el);
                    sp.SetPosition(new Vector2(x, y + 10f) - cam);
                    sp.scale = TerraScale.Px;
                    sp.color = TerraLight.Object(room, rCam, new Vector2(x + 5f, y + 5f));
                    sp.isVisible = true;
                }
                for (; n < Pool; n++) sLeaser.sprites[n].isVisible = false;
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }

            private int _edited = -1;
        }
    }
}
