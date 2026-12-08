using System.Collections.Generic;
using System.Reflection;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // 依附装饰随支撑消失：支撑被挖掉或换成玩家的块时，归属它的装饰脱落。
    internal static class Decorations
    {
        internal const int NearDepth = 10;
        private const int FillReach = 24, Unowned = -1, AlwaysKept = -2, BeamBase = -10, FarDepth = 20;
        private const int ShardStep = 4, ShardDust = 0;

        // 每个图内像素的归属：Unowned 不是装饰；AlwaysKept 平台或图边；≥0 原实心小格；≤ BeamBase 杆子所在格
        internal sealed class Owners
        {
            internal int[] Of;
            internal int[] Wall;
            internal readonly Dictionary<int, HashSet<int>> TilesBySupportTile = new Dictionary<int, HashSet<int>>();
        }

        internal static void Enable()
        {
            FineGrid.TileChanged += DropAttached;
            // 回到房间时地形改动可能早于蛇草建好，第一拍补查
            On.WormGrass.Update += (orig, self, eu) =>
            {
                if (!Trimmed.TryGetValue(self, out _))
                {
                    Trimmed.Add(self, self);
                    Trim(self, FineGrid.For(self.room), null);
                }
                orig(self, eu);
            };
        }

        private static readonly GameTable<WormGrass, WormGrass> Trimmed = new GameTable<WormGrass, WormGrass>();

        private static void DropAttached(FineGrid g, int tx, int ty)
        {
            List<UpdatableAndDeletable> list = g.Room.updateList;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                UpdatableAndDeletable u = list[i];
                if (u.slatedForDeletetion) continue;
                if (u is SeedCob cob)
                {
                    if (cob.rootPos.y > 0f && Unsupported(g, tx, ty, cob.rootPos)) Items.RwItems.Delete(cob);
                }
                else if (u is CollectToken.TokenStalk ts)
                {
                    if (!Unsupported(g, tx, ty, ts.basePos)) continue;
                    if (ts.token != null && !ts.token.slatedForDeletetion && NearestPlayer(g.Room, ts.token.pos) is Player p) ts.token.Pop(p);
                    if (ts.token != null) ts.token.stalk = null;
                    ts.Destroy();
                }
                else if (u is GarbageWorm w)
                {
                    if (Online.OnlineModule.IsMine(w.abstractCreature) && g.Room.garbageHoles != null && w.hole < g.Room.garbageHoles.Length
                        && (g.Room.garbageHoles[w.hole] == new RWCustom.IntVector2(tx, ty) || w.abstractCreature.pos.Tile == new RWCustom.IntVector2(tx, ty)))
                        Items.RwItems.Delete(w);
                }
                else if (u is WormGrass wg) Trim(wg, g, new RWCustom.IntVector2(tx, ty + 1));
                else if (u is PhysicalObject o && o.abstractPhysicalObject is AbstractConsumable ac)
                {
                    if (!ac.isConsumed && RootOf(o) is Vector2 at && Unsupported(g, tx, ty, at)) Detach(o, ac);
                }
                else if (u.GetType().Name == "Stalk" && typeof(PhysicalObject).IsAssignableFrom(u.GetType().DeclaringType)
                    && Roots.Of(u.GetType()).Own?.GetValue(u) is Vector2 root && Unsupported(g, tx, ty, root)) u.Destroy();
            }
        }

        private static void Trim(WormGrass wg, FineGrid g, RWCustom.IntVector2? only)
        {
            if (g == null) return;
            foreach (WormGrass.WormGrassPatch pt in wg.patches)
                for (int i = 0; i < pt.tiles.Count; i++)
                {
                    RWCustom.IntVector2 t = pt.tiles[i];
                    if (only.HasValue && only.Value != t || pt.sizes[i, 1] == 0f && pt.cosmeticWormPositions[i].Length == 0 || !Floorless(g, t.x, t.y - 1)) continue;
                    pt.sizes[i, 0] = pt.sizes[i, 1] = 0f;
                    pt.cosmeticWormPositions[i] = new Vector2[0];
                    pt.cosmeticWormLengths[i] = new float[0, 2];
                    Gone(wg.room, pt.worms, t);
                    Gone(wg.room, wg.cosmeticWorms, t);
                }
        }

        private static bool Floorless(FineGrid g, int tx, int ty)
        {
            bool had = false;
            for (int sx = tx * 2; sx <= tx * 2 + 1; sx++)
            {
                if (g.Solid(sx, ty * 2 + 1)) return false;
                had |= g.OrigSolid(sx, ty * 2 + 1);
            }
            return had;
        }

        private static void Gone(Room room, List<WormGrass.Worm> worms, RWCustom.IntVector2 t)
        {
            for (int j = worms.Count - 1; j >= 0; j--)
            {
                RWCustom.IntVector2 at = room.GetTilePosition(worms[j].basePos);
                if (at.x != t.x || Mathf.Abs(at.y - t.y) > 1) continue;
                worms[j].Destroy();
                worms.RemoveAt(j);
            }
        }

        private sealed class Roots
        {
            internal FieldInfo Stalk, StalkRoot, Own;
            private static readonly Dictionary<System.Type, Roots> Cache = new Dictionary<System.Type, Roots>();

            internal static Roots Of(System.Type t)
            {
                if (Cache.TryGetValue(t, out Roots r)) return r;
                r = new Roots { Own = Field(t, "growPos", "stuckPos", "rootPos") };
                r.Stalk = Field(t, "stalk", "myStalk");
                if (r.Stalk != null && typeof(UpdatableAndDeletable).IsAssignableFrom(r.Stalk.FieldType)) r.StalkRoot = Field(r.Stalk.FieldType, "stuckPos", "rootPos");
                else r.Stalk = null;
                if (r.Own != null && r.Own.FieldType != typeof(Vector2) && r.Own.FieldType != typeof(Vector2?)) r.Own = null;
                return Cache[t] = r;
            }

            private static FieldInfo Field(System.Type t, params string[] names)
            {
                foreach (string n in names)
                    if (t.GetField(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is FieldInfo f) return f;
                return null;
            }
        }

        private static Vector2? RootOf(PhysicalObject o)
        {
            Roots r = Roots.Of(o.GetType());
            if (r.Stalk?.GetValue(o) is UpdatableAndDeletable stalk) return r.StalkRoot?.GetValue(stalk) as Vector2?;
            return r.Own?.GetValue(o) as Vector2?;
        }

        private static void Detach(PhysicalObject o, AbstractConsumable ac)
        {
            Roots r = Roots.Of(o.GetType());
            UpdatableAndDeletable stalk = r.Stalk?.GetValue(o) as UpdatableAndDeletable;
            ac.Consume();
            (o as IHaveAStalk)?.DetatchStalk();
            if (r.Own?.FieldType == typeof(Vector2?)) r.Own.SetValue(o, null);
            stalk?.Destroy();
        }

        private static bool Unsupported(FineGrid g, int tx, int ty, Vector2 at)
        {
            const float r = 20f;
            int cx = Cell(Mathf.FloorToInt(at.x)), cy = Cell(Mathf.FloorToInt(at.y));
            if (Mathf.Abs((cx >> 1) - tx) > 1 || Mathf.Abs((cy >> 1) - ty) > 1) return false;
            bool had = false;
            for (int sx = Cell(Mathf.FloorToInt(at.x - r)); sx <= Cell(Mathf.FloorToInt(at.x + r)); sx++)
                for (int sy = Cell(Mathf.FloorToInt(at.y - r)); sy <= Cell(Mathf.FloorToInt(at.y + r)); sy++)
                {
                    if (g.Solid(sx, sy)) return false;
                    had |= g.OrigSolid(sx, sy);
                }
            return had;
        }

        private static Player NearestPlayer(Room room, Vector2 at)
        {
            Player best = null;
            foreach (AbstractCreature ac in room.game.Players)
                if (ac.realizedCreature is Player p && p.room == room && (best == null || Vector2.Distance(p.mainBodyChunk.pos, at) < Vector2.Distance(best.mainBodyChunk.pos, at))) best = p;
            return best;
        }

        internal static void Update(FineGrid g, LevelSnapshot s, HashSet<int> dirty)
        {
            if (!(s.SupportLost |= AnyLost(g)) || dirty.Count == 0) return;
            Owners o = For(g, s);
            RoomCamera cam = Camera(g.Room);
            var add = new List<int>();
            foreach (int k in dirty)
                if (o.TilesBySupportTile.TryGetValue(k, out HashSet<int> tiles)) add.AddRange(tiles);
            foreach (int m in add)
            {
                dirty.Add(m);
                if ((cam != null || s.Restoring) && !s.DetachSeen.Contains(m) && SpawnShards(g, s, cam, m, !s.Restoring)) s.DetachSeen.Add(m);
            }
        }

        private static RoomCamera Camera(Room room)
        {
            if (room?.game == null) return null;
            foreach (RoomCamera c in room.game.cameras) if (c.room == room) return c;
            return null;
        }

        private static bool SpawnShards(FineGrid g, LevelSnapshot s, RoomCamera cam, int tile, bool show)
        {
            int tx = tile % g.TilesW, ty = tile / g.TilesW;
            float roomH = g.Height * 10f;
            Items.TileFeedback fb = null;
            for (int py = ShardStep / 2; py < 20; py += ShardStep)
                for (int px = ShardStep / 2; px < 20; px += ShardStep)
                {
                    int rx = tx * 20 + px, ry = ty * 20 + py;
                    if (!s.InImage(rx, ry) || !IsDetached(g, s, rx, ry)) continue;
                    if (!show) return true;
                    fb = fb ?? Items.TileFeedback.For(g.Room);
                    Vector2 t = TerraScale.ToTerra(new Vector2(rx + 0.5f, ry + 0.5f), roomH);
                    Vector2 vel = new Vector2(Random.Range(-15, 16) * 0.1f, Random.Range(0, 20) * 0.1f);
                    Items.TerraDust d = fb.NewDustPerfect(t, ShardDust, vel, 0, LevelPainter.Displayed(cam, s.At(rx, ry)));
                    d.Flat = true;
                }
            return fb != null;
        }

        internal static bool IsDetached(FineGrid g, LevelSnapshot s, int rx, int ry)
        {
            if (!s.SupportLost || !s.InImage(rx, ry)) return false;
            if (WallGone(g, s, rx, ry)) return true;
            int owner = For(g, s).Of[(ry - s.CamY) * s.W + rx - s.CamX];
            if (owner == Unowned || owner == AlwaysKept) return false;
            if (owner >= 0)
            {
                int sx = owner % g.Width, sy = owner / g.Width;
                return g.OrigSolid(sx, sy) && (!g.Solid(sx, sy) || g.Placed.ContainsKey(owner));
            }
            int id=BeamBase-owner;
            return (id&1)==0 ? g.RemovedBeams.Contains(id/2) : g.RemovedFloors.Contains(id/2);
        }

        internal static bool WallGone(FineGrid g, LevelSnapshot s, int rx, int ry)
        {
            if (!s.SupportLost || !s.InImage(rx, ry)) return false;
            int wall = For(g, s).Wall[(ry - s.CamY) * s.W + rx - s.CamX];
            return wall >= 0 && g.RemovedWalls.Contains(wall);
        }

        private static bool AnyLost(FineGrid g)
        {
            if (g.RemovedBeams.Count > 0 || g.RemovedFloors.Count > 0 || g.RemovedWalls.Count > 0) return true;
            foreach (int i in g.Placed.Keys)
                if (g.OrigSolid(i % g.Width, i / g.Width)) return true;
            foreach (int i in g.EditedTiles)
                for (int k = 0; k < 4; k++)
                {
                    int sx = i % g.TilesW * 2 + (k & 1), sy = i / g.TilesW * 2 + (k >> 1);
                    if (g.OrigSolid(sx, sy) && !g.Solid(sx, sy)) return true;
                }
            return false;
        }

        // 支撑须在主线程读：原地形会被门的开合改写
        internal static void Prepare(FineGrid g, LevelSnapshot s, Owners reuse = null)
        {
            int w = s.W, h = s.WritableH;
            int cx0 = Cell(s.CamX), cy0 = Cell(s.CamY), cw = Cell(s.CamX + w - 1) - cx0 + 1, ch = Cell(s.CamY + h - 1) - cy0 + 1;
            var cellSup = new int[cw * ch];
            var cellWall = new int[cw * ch];
            for (int cy = 0; cy < ch; cy++)
                for (int cx = 0; cx < cw; cx++)
                {
                    int sx = cx0 + cx, sy = cy0 + cy, k = cy * cw + cx;
                    cellSup[k] = Support(g, sx, sy);
                    cellWall[k] = cellSup[k] == Unowned && g.OrigNaturalWall(sx >> 1, sy >> 1) ? g.Index(sx >> 1, sy >> 1) : -1;
                }
            int gridW = g.Width, tilesW = g.TilesW;
            s.DecorOwners = System.Threading.Tasks.Task.Run(() => Build(s, cellSup, cellWall, cx0, cy0, cw, gridW, tilesW, reuse));
        }

        private static Owners For(FineGrid g, LevelSnapshot s)
        {
            if (s.DecorOwners == null) Prepare(g, s);
            return s.DecorOwners.Result;
        }

        internal static Owners Finished(LevelSnapshot s) =>
            s?.DecorOwners is System.Threading.Tasks.Task<Owners> t && t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? t.Result : null;

        private static Owners Build(LevelSnapshot s, int[] cellSup, int[] cellWall, int cx0, int cy0, int cw, int gridW, int tilesW, Owners reuse)
        {
            int w = s.W, h = s.WritableH;
            var col = new int[w];
            var row = new int[h];
            for (int ix = 0; ix < w; ix++) col[ix] = Cell(ix + s.CamX) - cx0;
            for (int iy = 0; iy < h; iy++) row[iy] = (Cell(iy + s.CamY) - cy0) * cw;
            var o = new Owners { Of = reuse?.Of?.Length == w * h ? reuse.Of : new int[w * h], Wall = reuse?.Wall?.Length == w * h ? reuse.Wall : null };
            var deco = new bool[w * h];
            for (int iy = 0; iy < h; iy++)
                for (int ix = 0; ix < w; ix++)
                {
                    int p = iy * w + ix;
                    o.Of[p] = Unowned;
                    deco[p] = cellSup[row[iy] + col[ix]] == Unowned && IsNear(s.Pixels[p]);
                }
            var queue = new List<int>();
            for (int iy = 0; iy < h; iy++)
                for (int ix = 0; ix < w; ix++)
                {
                    int p = iy * w + ix;
                    if (!deco[p]) continue;
                    for (int dy = -1; dy <= 1 && o.Of[p] == Unowned; dy++)
                        for (int dx = -1; dx <= 1 && o.Of[p] == Unowned; dx++)
                        {
                            int jx = ix + dx, jy = iy + dy;
                            int sup = jx < 0 || jy < 0 || jx >= w || jy >= h ? AlwaysKept : cellSup[row[jy] + col[jx]];
                            if (sup != Unowned) o.Of[p] = sup;
                        }
                    if (o.Of[p] != Unowned) queue.Add(p);
                }
            for (int q = 0; q < queue.Count; q++)
            {
                int p = queue[q], ix = p % w, iy = p / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int jx = ix + dx, jy = iy + dy;
                        if (jx < 0 || jy < 0 || jx >= w || jy >= h) continue;
                        int j = jy * w + jx;
                        if (!deco[j] || o.Of[j] != Unowned) continue;
                        o.Of[j] = o.Of[p];
                        queue.Add(j);
                    }
            }
            foreach (int p in queue)
            {
                int owner = o.Of[p];
                if (owner == AlwaysKept) continue;
                int supportTile = owner >= 0 ? (owner % gridW >> 1) + (owner / gridW >> 1) * tilesW : (BeamBase - owner)/2;
                int rx = p % w + s.CamX, ry = p / w + s.CamY;
                int tx = Cell(rx) >> 1;
                if (tx < 0 || tx >= tilesW || ry < 0) continue;
                int tile = tx + (Cell(ry) >> 1) * tilesW;
                if (!o.TilesBySupportTile.TryGetValue(supportTile, out HashSet<int> tiles)) o.TilesBySupportTile[supportTile] = tiles = new HashSet<int>();
                tiles.Add(tile);
            }
            BuildWalls(s, o, cellSup, cellWall, row, col, tilesW);
            return o;
        }

        private static void BuildWalls(LevelSnapshot s, Owners o, int[] cellSup, int[] cellWall, int[] row, int[] col, int tilesW)
        {
            int w = s.W, h = s.WritableH;
            if (o.Wall == null) o.Wall = new int[w * h];
            for (int p = 0; p < o.Wall.Length; p++) o.Wall[p] = -1;
            bool Art(int p) => !LevelPixel.IsSky(s.Pixels[p]) && LevelPixel.Depth(s.Pixels[p]) < FarDepth;
            int WallOf(int p) => cellWall[row[p / w] + col[p % w]];
            bool Shell(int p) => o.Of[p] == Unowned && cellSup[row[p / w] + col[p % w]] == Unowned && WallOf(p) < 0 && Art(p);
            int TileOf(int p) => (Cell(p % w + s.CamX) >> 1) + (Cell(p / w + s.CamY) >> 1) * tilesW;
            bool Reach(int p, int wall)
            {
                int t = TileOf(p);
                return Mathf.Abs(t % tilesW - wall % tilesW) <= 1 && Mathf.Abs(t / tilesW - wall / tilesW) <= 1;
            }
            var queue = new List<int>();
            for (int p = 0; p < o.Wall.Length; p++)
            {
                if (!Shell(p)) continue;
                int ix = p % w, iy = p / w;
                for (int dy = -1; dy <= 1 && o.Wall[p] < 0; dy++)
                    for (int dx = -1; dx <= 1 && o.Wall[p] < 0; dx++)
                    {
                        int jx = ix + dx, jy = iy + dy;
                        if (jx < 0 || jy < 0 || jx >= w || jy >= h) continue;
                        int j = jy * w + jx, wall = WallOf(j);
                        if (wall >= 0 && Art(j) && Reach(p, wall)) o.Wall[p] = wall;
                    }
                if (o.Wall[p] >= 0) queue.Add(p);
            }
            for (int q = 0; q < queue.Count; q++)
            {
                int p = queue[q], ix = p % w, iy = p / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int jx = ix + dx, jy = iy + dy;
                        if (jx < 0 || jy < 0 || jx >= w || jy >= h) continue;
                        int j = jy * w + jx;
                        if (o.Wall[j] >= 0 || !Shell(j) || !Reach(j, o.Wall[p])) continue;
                        o.Wall[j] = o.Wall[p];
                        queue.Add(j);
                    }
            }
            foreach (int p in queue)
            {
                if (!o.TilesBySupportTile.TryGetValue(o.Wall[p], out HashSet<int> tiles)) o.TilesBySupportTile[o.Wall[p]] = tiles = new HashSet<int>();
                tiles.Add(TileOf(p));
            }
        }

        private static int Support(FineGrid g, int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            if (!g.InTiles(tx, ty)) return AlwaysKept;
            if (g.OrigSolid(sx, sy)) return g.SubIndex(sx, sy);
            if (g.OrigTerrain(tx, ty) == Room.Tile.TerrainType.Floor && ((sy&1)==1 || !g.OrigBeam(tx,ty))) return BeamBase - g.Index(tx, ty)*2-1;
            if (g.OrigBeam(tx, ty)) return BeamBase - g.Index(tx, ty)*2;
            return Unowned;
        }

        internal static bool IsDecor(FineGrid g, LevelSnapshot s, int rx, int ry) => Support(g, Cell(rx), Cell(ry)) == Unowned && IsNear(s.At(rx, ry));

        internal static void HideDecals(FineGrid g, LevelSnapshot s, RectInt r, Color32[] px)
        {
            if (g.RemovedWalls.Count == 0 && g.Walls.Count == 0 && g.Placed.Count == 0) return;
            int ox = s.CamX + r.x, oy = s.CamY + r.y;
            for (int y = 0; y < r.height; y++)
                for (int x = 0; x < r.width; x++)
                {
                    int rx = ox + x, ry = oy + y, sx = Cell(rx), sy = Cell(ry);
                    if (!g.InTiles(sx >> 1, sy >> 1)) continue;
                    int i = g.SubIndex(sx, sy);
                    if (g.PixelSolid(rx, ry) ? g.Placed.ContainsKey(i) : g.Walls.ContainsKey(i) || g.RemovedWalls.Contains(g.Index(sx >> 1, sy >> 1)))
                        px[y * r.width + x] = new Color32(255, 255, 255, 255);
                }
        }

        private static bool IsNear(Color32 c) => !LevelPixel.IsSky(c) && LevelPixel.Depth(c) < NearDepth;

        internal static Color32 Fill(FineGrid g, LevelSnapshot s, int src, int rx, int ry)
        {
            for (int d = 1; d <= FillReach; d++)
            {
                if (Backdrop(g, s, rx - d, ry)) return s.At(rx - d, ry);
                if (Backdrop(g, s, rx + d, ry)) return s.At(rx + d, ry);
                if (Backdrop(g, s, rx, ry + d)) return s.At(rx, ry + d);
                if (Backdrop(g, s, rx, ry - d)) return s.At(rx, ry - d);
            }
            if (src >= 0)
            {
                Color32 c = s.At(src % g.TilesW * 20 + Mod(rx, 20), src / g.TilesW * 20 + Mod(ry, 20));
                if (!IsNear(c)) return c;
            }
            return LevelPixel.Encode(12 + LevelPixel.Hash(rx / 3, ry / 3) % 4, 1, false);
        }

        private static bool Backdrop(FineGrid g, LevelSnapshot s, int rx, int ry) =>
            s.InImage(rx, ry) && !g.OrigSolid(Cell(rx), Cell(ry)) && !IsNear(s.At(rx, ry));

        private static int Cell(int v) => v >= 0 ? v / 10 : (v - 9) / 10;
        private static int Mod(int v, int m) => ((v % m) + m) % m;
    }
}
