using System;
using System.Collections.Generic;
using RWCustom;

namespace RwTerraria.WorldSys
{
    internal enum EditResult { Changed, Unchanged, Protected, OutOfRoom }

    // 10px 细网格：1 个 RW 格 = 2×2 小格（小格坐标 = 格坐标 × 2 + 0/1，y 向上）。
    internal class FineGrid
    {
        private static readonly GameTable<Room, FineGrid> Grids = new GameTable<Room, FineGrid>();

        /// <summary>参数为格坐标。</summary>
        internal static event Action<FineGrid, int, int> TileChanged;

        internal readonly Room Room;
        internal readonly int TilesW, TilesH;
        internal int Width => TilesW * 2;
        internal int Height => TilesH * 2;

        private readonly byte[] _mask, _origMask;
        private readonly Room.Tile.TerrainType[] _origTerrain;
        private readonly Room.Tile.TerrainType[] _seen;
        private readonly bool[] _protected, _pitWall;
        private readonly bool[] _origVBeam, _origHBeam;

        internal bool Locked;

        internal readonly HashSet<int> EditedTiles = new HashSet<int>();

        internal static FineGrid For(Room room) => room == null ? null : Grids.GetValue(room, r => new FineGrid(r));

        /// <summary>小格划分规则改了就加一。</summary>
        private const int ShapeVersion = 1;

        internal readonly string Shape;
        internal readonly uint MaterialShape;

        private FineGrid(Room room)
        {
            Room = room;
            TilesW = room.TileWidth;
            TilesH = room.TileHeight;
            int n = TilesW * TilesH;
            _mask = new byte[n];
            _origMask = new byte[n];
            _origTerrain = new Room.Tile.TerrainType[n];
            _seen = new Room.Tile.TerrainType[n];
            _protected = new bool[n];
            _pitWall = new bool[n];
            _origVBeam = new bool[n];
            _origHBeam = new bool[n];

            bool wholeRoom = room.abstractRoom.shelter || room.abstractRoom.gate, fixedRock = Bosses.MoonLord.RiftSpace.IsRiftRoom(room);
            bool iterator = room.world?.region?.name == "SS";
            for (int x = 0; x < TilesW; x++)
                for (int y = 0; y < TilesH; y++)
                {
                    int i = Index(x, y);
                    Room.Tile t = room.Tiles[x, y];
                    _origTerrain[i] = _seen[i] = t.Terrain;
                    _mask[i] = _origMask[i] = InitialMask(room, x, y);
                    _origVBeam[i] = t.verticalBeam;
                    _origHBeam[i] = t.horizontalBeam;
                    // 放块或恢复家具不能清掉空气格里的原生杆。
                    _protected[i] = wholeRoom || (fixedRock || iterator) && t.Terrain != Room.Tile.TerrainType.Air
                        || iterator && (t.verticalBeam || t.horizontalBeam)
                        || x == 0 || y == 0 || x == TilesW - 1 || y == TilesH - 1 || IsShortcutNear(room, x, y);
                }
            ProtectHiddenPits(room);
            MaterialShape = TileMaterials.GeometryHash(this);
            unchecked
            {
                uint h = 2166136261;
                foreach (int v in new[] { ShapeVersion, TilesW, TilesH }) h = (h ^ (uint)v) * 16777619;
                for (int i = 0; i < n; i++) h = (h ^ (uint)(_origMask[i] | (_origTerrain[i] == Room.Tile.TerrainType.Floor ? 0x10 : 0))) * 16777619;
                Shape = h.ToString("x8");
            }
        }

        // 通到底边的隐藏出房坑：围着它的原生实心不许打穿。
        private void ProtectHiddenPits(Room room)
        {
            int n = TilesW * TilesH;
            var seen = new bool[n];
            var queue = new List<int>();
            bool Open(int i) => _origTerrain[i] != Room.Tile.TerrainType.Solid && _origTerrain[i] != Room.Tile.TerrainType.ShortcutEntrance;
            void Spread(int start, List<int> into)
            {
                into.Add(start);
                seen[start] = true;
                for (int q = into.Count - 1; q < into.Count; q++)
                {
                    int x = into[q] % TilesW, y = into[q] / TilesW;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (!InTiles(nx, ny)) continue;
                        int j = Index(nx, ny);
                        if (seen[j] || !Open(j)) continue;
                        seen[j] = true;
                        into.Add(j);
                    }
                }
            }
            for (int i = 0; i < n; i++)
                if (room.Tiles[i % TilesW, i / TilesW].shortCut > 0 && !seen[i]) Spread(i, queue);
            if (queue.Count == 0) return;
            var pit = new List<int>();
            for (int i = 0; i < TilesW; i++)
            {
                if (seen[i] || !Open(i)) continue;
                pit.Clear();
                Spread(i, pit);
                foreach (int c in pit)
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int nx = c % TilesW + dx, ny = c / TilesW + dy;
                            if (InTiles(nx, ny) && _origTerrain[Index(nx, ny)] == Room.Tile.TerrainType.Solid) _pitWall[Index(nx, ny)] = true;
                        }
            }
        }

        private static byte InitialMask(Room room, int x, int y)
        {
            Room.Tile.TerrainType t = room.Tiles[x, y].Terrain;
            if (t == Room.Tile.TerrainType.Solid || t == Room.Tile.TerrainType.ShortcutEntrance) return 0xF;
            if (t != Room.Tile.TerrainType.Slope) return 0;

            Room.SlopeDirection dir = room.IdentifySlope(x, y);
            int cx, cy;
            if (dir == Room.SlopeDirection.UpRight) { cx = 0; cy = 0; }
            else if (dir == Room.SlopeDirection.UpLeft) { cx = 1; cy = 0; }
            else if (dir == Room.SlopeDirection.DownRight) { cx = 0; cy = 1; }
            else if (dir == Room.SlopeDirection.DownLeft) { cx = 1; cy = 1; }
            else return 0xF;
            return (byte)(0xF & ~(1 << ((1 - cx) | ((1 - cy) << 1))));
        }

        private static bool IsShortcutNear(Room room, int x, int y)
        {
            Room.Tile t = room.Tiles[x, y];
            if (t.shortCut > 0) return true;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    if (room.GetTile(x + dx, y + dy).Terrain == Room.Tile.TerrainType.ShortcutEntrance) return true;
            return false;
        }

        internal int Index(int tx, int ty) => tx + ty * TilesW;
        internal bool InTiles(int tx, int ty) => tx >= 0 && ty >= 0 && tx < TilesW && ty < TilesH;
        private static int Bit(int sx, int sy) => 1 << ((sx & 1) | ((sy & 1) << 1));

        internal bool Solid(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            return !InTiles(tx, ty) || (_mask[Index(tx, ty)] & Bit(sx, sy)) != 0;
        }

        internal bool OrigSolid(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            return !InTiles(tx, ty) || (_origMask[Index(tx, ty)] & Bit(sx, sy)) != 0;
        }

        internal bool IsProtected(int sx, int sy) => Locked || IsProtectedTile(sx, sy) || _pitWall[Index(sx >> 1, sy >> 1)];

        internal bool IsProtectedTile(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            return !InTiles(tx, ty) || _protected[Index(tx, ty)];
        }

        private List<IntVector2> _dens;
        private static int _denRadius = -1;

        internal bool NearDen(int sx, int sy)
        {
            if (_denRadius < 0) _denRadius = Core.ContentDb.Int(Core.ContentDb.Game, "denNoPlaceRadius", 5);
            if (_dens == null)
            {
                if (!Room.shortCutsReady || Room.shortcuts == null) return false;
                _dens = new List<IntVector2>();
                foreach (ShortcutData s in Room.shortcuts)
                    if (s.shortCutType == ShortcutData.Type.CreatureHole) _dens.Add(s.StartTile);
            }
            foreach (IntVector2 d in _dens)
            {
                int dx = Math.Max(Math.Max(d.x * 2 - sx, 0), sx - (d.x * 2 + 1));
                int dy = Math.Max(Math.Max(d.y * 2 - sy, 0), sy - (d.y * 2 + 1));
                if (dx * dx + dy * dy <= _denRadius * _denRadius) return true;
            }
            return false;
        }

        internal int[] LockAllowedTiles = new int[0];

        internal void SyncVanilla()
        {
            for (int x = 0; x < TilesW; x++)
                for (int y = 0; y < TilesH; y++)
                {
                    int i = Index(x, y);
                    Room.Tile.TerrainType t = Room.Tiles[x, y].Terrain;
                    if (t == _seen[i]) continue;
                    RemovedFloors.Remove(i);
                    _seen[i] = _origTerrain[i] = t;
                    _mask[i] = _origMask[i] = InitialMask(Room, x, y);
                    EditedTiles.Remove(i);
                }
        }

        internal Room.Tile.TerrainType OrigTerrain(int tx, int ty) => _origTerrain[Index(tx, ty)];

        internal bool Reshaped(int i) => _mask[i] != _origMask[i] || RemovedFloors.Contains(i);

        internal readonly HashSet<int> RemovedFloors = new HashSet<int>();
        internal bool NativeFloor(int tx, int ty) => InTiles(tx, ty) && _origTerrain[Index(tx, ty)] == Room.Tile.TerrainType.Floor && !RemovedFloors.Contains(Index(tx, ty));
        internal EditResult RemoveFloor(int tx, int ty)
        {
            if (!InTiles(tx, ty)) return EditResult.OutOfRoom;
            if (IsProtected(tx * 2, ty * 2) || City.Structures.Holds(this, tx, ty)) return EditResult.Protected;
            if (!NativeFloor(tx, ty)) return EditResult.Unchanged;
            SetFloorRemoved(tx, ty, true);
            return EditResult.Changed;
        }

        // 回放不能绕过永久设施保护。
        internal void SetFloorRemoved(int tx, int ty, bool removed)
        {
            if (!InTiles(tx, ty) || _origTerrain[Index(tx, ty)] != Room.Tile.TerrainType.Floor) return;
            if (IsProtectedTile(tx * 2, ty * 2)) removed = false;
            int i = Index(tx, ty);
            if (!(removed ? RemovedFloors.Add(i) : RemovedFloors.Remove(i))) return;
            Room.Tiles[tx, ty].Terrain = _seen[i] = TerrainFor(i);
            Touch(tx, ty);
        }

        internal bool PlacedTile(int tx, int ty)
        {
            if (!InTiles(tx, ty) || !Room.GetTile(tx, ty).Solid || OrigTerrain(tx, ty) == Room.Tile.TerrainType.Solid) return false;
            for (int i = 0; i < 4; i++)
            {
                int sx = tx * 2 + (i & 1), sy = ty * 2 + (i >> 1);
                if (Solid(sx, sy) && !OrigSolid(sx, sy)) return true;
            }
            return false;
        }

        internal bool WallBehind(int sx, int sy) => NaturalWall(sx, sy) || (InTiles(sx >> 1, sy >> 1) && Walls.ContainsKey(SubIndex(sx, sy)));

        internal bool NaturalWall(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            return OrigNaturalWall(tx, ty) && !RemovedWalls.Contains(Index(tx, ty));
        }

        // 实心格不带 wallbehind 标记，挖开后一律视为背后有墙
        internal bool OrigNaturalWall(int tx, int ty) =>
            InTiles(tx, ty) && (_origTerrain[Index(tx, ty)] == Room.Tile.TerrainType.Solid || Room.Tiles[tx, ty].wallbehind);

        internal readonly HashSet<int> RemovedWalls = new HashSet<int>();

        internal void SetWallRemoved(int tx, int ty, bool removed)
        {
            if (!OrigNaturalWall(tx, ty)) return;
            if (IsProtectedTile(tx * 2, ty * 2)) removed = false;
            int i = Index(tx, ty);
            if (!(removed ? RemovedWalls.Add(i) : RemovedWalls.Remove(i))) return;
            Touch(tx, ty);
        }

        internal readonly Dictionary<int, int> Walls = new Dictionary<int, int>();

        /// <summary>参数为小格坐标。</summary>
        internal static event Action<FineGrid, int, int> WallChanged;

        internal void SetWall(int sx, int sy, int wall)
        {
            if (wall > 0 && IsProtectedTile(sx, sy)) return;
            int i = SubIndex(sx, sy);
            if (wall > 0) Walls[i] = wall; else if (!Walls.Remove(i)) return;
            WallChanged?.Invoke(this, sx, sy);
        }

        /// <summary>只对泰拉玩家和掉落物生效，不回写 Room.Tile。</summary>
        internal Func<int, int, bool> ExtraSolid, ExtraPlatform;

        internal void SetStructure(int tx, int ty, Room.Tile.TerrainType? terrain, bool? vBeam, bool? hBeam)
        {
            if (!InTiles(tx, ty)) return;
            Room.Tile t = Room.Tiles[tx, ty];
            int i = Index(tx, ty);
            if (terrain.HasValue)
            {
                RemovedFloors.Remove(i);
                t.Terrain = _seen[i] = _origTerrain[i] = terrain.Value;
                _mask[i] = _origMask[i] = InitialMask(Room, tx, ty);
            }
            if (vBeam.HasValue) t.verticalBeam = _origVBeam[i] = vBeam.Value;
            if (hBeam.HasValue) t.horizontalBeam = _origHBeam[i] = hBeam.Value;
            Touch(tx, ty);
        }

        internal void Touch(int tx, int ty)
        {
            EditedTiles.Add(Index(tx, ty));
            TileChanged?.Invoke(this, tx, ty);
        }

        internal bool Platform(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            if (!InTiles(tx, ty) || Solid(sx, sy)) return false;
            if (ExtraPlatform != null && ExtraPlatform(sx, sy)) return true;
            Room.Tile t = Room.Tiles[tx, ty];
            return (sy & 1) == 1 ? NativeFloor(tx, ty) : t.horizontalBeam;
        }

        internal bool Pole(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            return InTiles(tx, ty) && !Solid(sx, sy) && Room.Tiles[tx, ty].verticalBeam;
        }

        internal readonly HashSet<int> RemovedBeams = new HashSet<int>();

        internal const int VBeam = 1, HBeam = 2;

        internal readonly Dictionary<int, int> PlacedBeams = new Dictionary<int, int>();

        internal bool Beam(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            if (!InTiles(tx, ty) || Solid(sx, sy)) return false;
            Room.Tile t = Room.Tiles[tx, ty];
            return t.verticalBeam || t.horizontalBeam;
        }

        internal bool OrigBeam(int tx, int ty) => _origVBeam[Index(tx, ty)] || _origHBeam[Index(tx, ty)];

        internal int Rods(int tx, int ty)
        {
            if (!InTiles(tx, ty)) return 0;
            int i = Index(tx, ty);
            int r = PlacedBeams.TryGetValue(i, out int p) ? p : 0;
            if (!RemovedBeams.Contains(i)) r |= (_origVBeam[i] ? VBeam : 0) | (_origHBeam[i] ? HBeam : 0);
            return r;
        }

        internal bool Choppable(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            return Beam(sx, sy) && Rods(tx, ty) != 0 && !City.Structures.Holds(this, tx, ty);
        }

        internal bool RemoveBeam(int tx, int ty)
        {
            if (!Items.BeamBuilding.CanRemove(this,tx,ty)) return false;
            ClearRods(tx, ty);
            Touch(tx, ty);
            return true;
        }

        internal void AddBeam(int tx, int ty, int rod)
        {
            if (IsProtectedTile(tx * 2, ty * 2)) return;
            int i = Index(tx, ty);
            PlacedBeams[i] = (PlacedBeams.TryGetValue(i, out int p) ? p : 0) | rod;
            SyncBeam(tx, ty);
            Touch(tx, ty);
        }

        internal void SetBeams(int tx, int ty, int placed, bool removed)
        {
            if (!InTiles(tx, ty)) return;
            if (IsProtectedTile(tx * 2, ty * 2)) { placed = 0; removed = false; }
            int i = Index(tx, ty);
            if (placed != 0) PlacedBeams[i] = placed; else PlacedBeams.Remove(i);
            if (removed && OrigBeam(tx, ty)) RemovedBeams.Add(i); else RemovedBeams.Remove(i);
            SyncBeam(tx, ty);
            Touch(tx, ty);
        }

        internal void SuppressNativeBeam(int tx, int ty)
        {
            if (!InTiles(tx, ty) || IsProtectedTile(tx * 2, ty * 2) || !OrigBeam(tx, ty) || City.Structures.Holds(this, tx, ty) || !RemovedBeams.Add(Index(tx, ty))) return;
            SyncBeam(tx, ty);
            Touch(tx, ty);
        }

        private void ClearRods(int tx, int ty)
        {
            int i = Index(tx, ty);
            PlacedBeams.Remove(i);
            if (OrigBeam(tx, ty)) RemovedBeams.Add(i);
            SyncBeam(tx, ty);
        }

        private void SyncBeam(int tx, int ty)
        {
            Room.Tile t = Room.Tiles[tx, ty];
            int r = Rods(tx, ty);
            bool v = (r & VBeam) != 0 || HasRope(tx, ty), h = (r & HBeam) != 0;
            if (t.verticalBeam == v && t.horizontalBeam == h) return;
            t.verticalBeam = v;
            t.horizontalBeam = h;
            BeamChanged?.Invoke(this, tx, ty);
        }

        internal readonly Dictionary<int, int> Ropes = new Dictionary<int, int>();

        /// <summary>参数为小格坐标。</summary>
        internal static event Action<FineGrid, int, int> RopeChanged;

        /// <summary>参数为格坐标。</summary>
        internal static event Action<FineGrid, int, int> BeamChanged;

        internal bool Rope(int sx, int sy) => InTiles(sx >> 1, sy >> 1) && Ropes.ContainsKey(SubIndex(sx, sy));

        internal bool HasRope(int tx, int ty) => Rope(tx * 2, ty * 2) || Rope(tx * 2 + 1, ty * 2) || Rope(tx * 2, ty * 2 + 1) || Rope(tx * 2 + 1, ty * 2 + 1);

        internal bool SetRope(int sx, int sy, int tile)
        {
            int tx = sx >> 1, ty = sy >> 1;
            if (sx < 0 || sy < 0 || !InTiles(tx, ty)) return false;
            int k = SubIndex(sx, sy);
            if (tile > 0)
            {
                if (IsProtectedTile(sx, sy) || Solid(sx, sy) || Ropes.ContainsKey(k)) return false;
                Ropes[k] = tile;
            }
            else if (!Ropes.Remove(k)) return false;
            SyncBeam(tx, ty);
            RopeChanged?.Invoke(this, sx, sy);
            return true;
        }

        internal readonly Dictionary<int, int> Placed = new Dictionary<int, int>();

        internal int SubIndex(int sx, int sy) => sx + sy * Width;

        /// <summary>换物块种类不改实心时也要通知，否则画面停在旧贴图。</summary>
        internal void SetPlaced(int sx, int sy, int kind)
        {
            if (kind > 0 && IsProtectedTile(sx, sy)) return;
            int i = SubIndex(sx, sy);
            if ((Placed.TryGetValue(i, out int old) ? old : 0) == kind) return;
            if (kind > 0) Placed[i] = kind; else Placed.Remove(i);
            TileChanged?.Invoke(this, sx >> 1, sy >> 1);
        }

        internal EditResult Dig(int sx, int sy) => Set(sx, sy, false, false);
        internal EditResult Place(int sx, int sy) => Set(sx, sy, true, false);

        internal EditResult Force(int sx, int sy, bool solid) => Set(sx, sy, solid, true);

        private EditResult Set(int sx, int sy, bool solid, bool force)
        {
            if (sx < 0 || sy < 0) return EditResult.OutOfRoom;
            int tx = sx >> 1, ty = sy >> 1;
            if (!InTiles(tx, ty)) return EditResult.OutOfRoom;
            int i = Index(tx, ty);
            // force 也不许破坏受保护的原生几何；重置仍可恢复原掩码（如门变了状态）。
            if (_protected[i] && (!force || solid != OrigSolid(sx, sy))) return EditResult.Protected;
            if (!force && (Locked || _pitWall[i] || City.Structures.Holds(this, tx, ty))) return EditResult.Protected;
            byte m = solid ? (byte)(_mask[i] | Bit(sx, sy)) : (byte)(_mask[i] & ~Bit(sx, sy));
            if (m == _mask[i]) return EditResult.Unchanged;

            Shapes.Remove(SubIndex(sx, sy));
            if (!solid) Placed.Remove(SubIndex(sx, sy));
            else SetRope(sx, sy, 0);
            _mask[i] = m;
            if (solid && (!force || !OrigSolid(sx, sy)) && Rods(tx, ty) != 0) ClearRods(tx, ty);
            if (m == _origMask[i] && !RemovedFloors.Contains(i) && !RemovedBeams.Contains(i) && !PlacedBeams.ContainsKey(i) && !Shaped(tx, ty)) EditedTiles.Remove(i); else EditedTiles.Add(i);
            Room.Tiles[tx, ty].Terrain = _seen[i] = TerrainFor(i);
            TileChanged?.Invoke(this, tx, ty);
            return EditResult.Changed;
        }

        internal const int Half = 5;

        /// <summary>玩家放的块的形状：小格序号 → 1–4 泰拉斜坡、Half 半砖；整块不记。</summary>
        internal readonly Dictionary<int, int> Shapes = new Dictionary<int, int>();

        internal Func<int, int, int> ExtraShape;

        internal int ShapeAt(int sx, int sy)
        {
            if (sx < 0 || sy < 0 || !InTiles(sx >> 1, sy >> 1)) return 0;
            if (!Solid(sx, sy))
            {
                int junction=Items.BeamBuilding.JunctionShape(this,sx,sy);
                return junction!=0 ? junction : ExtraShape?.Invoke(sx,sy)??0;
            }
            return Shapes.TryGetValue(SubIndex(sx, sy), out int s) ? s : NativeSlope(sx, sy);
        }

        // 雨世界斜坡格是缺一角的 2×2：缺角对面那格整块，另两格沿 45° 斜切
        private int NativeSlope(int sx, int sy)
        {
            int i = Index(sx >> 1, sy >> 1);
            if (_origTerrain[i] != Room.Tile.TerrainType.Slope || _mask[i] != _origMask[i] || Placed.ContainsKey(SubIndex(sx, sy))) return 0;
            int gap = 0xF & ~_origMask[i];
            if (gap == 0 || (gap & (gap - 1)) != 0) return 0;
            int k = gap == 1 ? 0 : gap == 2 ? 1 : gap == 4 ? 2 : 3, cx = k & 1, cy = k >> 1;
            if ((sx & 1) != cx && (sy & 1) != cy) return 0;
            return cy == 1 ? (cx == 1 ? 1 : 2) : (cx == 1 ? 3 : 4);
        }

        private bool Shaped(int tx, int ty)
        {
            for (int k = 0; k < 4; k++) if (Shapes.ContainsKey(SubIndex(tx * 2 + (k & 1), ty * 2 + (k >> 1)))) return true;
            return false;
        }

        internal void SetShape(int sx, int sy, int shape)
        {
            if (sx < 0 || sy < 0 || !InTiles(sx >> 1, sy >> 1) || !Solid(sx, sy)) return;
            if (shape > 0 && IsProtectedTile(sx, sy)) return;
            int i = SubIndex(sx, sy);
            if (OrigSolid(sx, sy) && !Placed.ContainsKey(i)) return;
            if ((Shapes.TryGetValue(i, out int old) ? old : 0) == shape) return;
            if (shape > 0) Shapes[i] = shape; else Shapes.Remove(i);
            Touch(sx >> 1, sy >> 1);
        }

        /// <summary>lx、ly 为小格内像素 0–9，y 向上。</summary>
        internal static bool Inside(int shape, int lx, int ly)
        {
            switch (shape)
            {
                case 1: return lx + ly < 10;
                case 2: return ly <= lx;
                case 3: return ly >= lx;
                case 4: return lx + ly >= 9;
                case Half: return ly < 5;
                default: return true;
            }
        }

        internal bool PixelSolid(int rx, int ry)
        {
            int sx = rx >= 0 ? rx / 10 : (rx - 9) / 10, sy = ry >= 0 ? ry / 10 : (ry - 9) / 10;
            if (!Solid(sx, sy)) return false;
            if (!InTiles(sx >> 1, sy >> 1) || !Shapes.TryGetValue(SubIndex(sx, sy), out int s)) return true;
            return Inside(s, rx - sx * 10, ry - sy * 10);
        }

        internal enum Side { Top, Bottom, Left, Right }

        internal bool EdgeFull(int sx, int sy, Side side)
        {
            if (!Solid(sx, sy)) return false;
            switch (ShapeAt(sx, sy))
            {
                case 0: return true;
                case 1: return side == Side.Bottom || side == Side.Left;
                case 2: return side == Side.Bottom || side == Side.Right;
                case 3: return side == Side.Top || side == Side.Left;
                case 4: return side == Side.Top || side == Side.Right;
                default: return side == Side.Bottom;
            }
        }

        private Room.Tile.TerrainType TerrainFor(int i)
        {
            bool floor = _origTerrain[i] == Room.Tile.TerrainType.Floor;
            if (_mask[i] == _origMask[i]) return floor && RemovedFloors.Contains(i) ? Room.Tile.TerrainType.Air : _origTerrain[i];
            if (_mask[i] == 0) return floor && !RemovedFloors.Contains(i) ? Room.Tile.TerrainType.Floor : Room.Tile.TerrainType.Air;
            return Room.Tile.TerrainType.Solid;
        }
    }
}
