using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;

namespace RwTerraria.WorldSys
{
    internal enum EditResult { Changed, Unchanged, Protected, OutOfRoom }

    // 10px 细网格：1 个 RW 格 = 2×2 小格（小格坐标 = 格坐标 × 2 + 0/1，y 向上）。
    // 回写 Room.Tile：小格图案与加载时相同则恢复原地形（保留斜坡/平台），全空为 Air（原为平台则 Floor），否则 Solid。
    internal class FineGrid
    {
        private static readonly ConditionalWeakTable<Room, FineGrid> Grids = new ConditionalWeakTable<Room, FineGrid>();

        /// <summary>参数为格坐标。</summary>
        internal static event Action<FineGrid, int, int> TileChanged;

        internal readonly Room Room;
        internal readonly int TilesW, TilesH;
        internal int Width => TilesW * 2;
        internal int Height => TilesH * 2;

        private readonly byte[] _mask, _origMask;
        private readonly Room.Tile.TerrainType[] _origTerrain;
        private readonly Room.Tile.TerrainType[] _seen;
        private readonly bool[] _protected;
        private readonly bool[] _origVBeam, _origHBeam;

        internal bool Locked;

        internal readonly HashSet<int> EditedTiles = new HashSet<int>();

        internal static FineGrid For(Room room) => room == null ? null : Grids.GetValue(room, r => new FineGrid(r));

        /// <summary>细网格的生成规则版本：改了小格划分（InitialMask 等）就加一，房间记录里按格存的改动随之收起。</summary>
        private const int ShapeVersion = 1;

        internal readonly string Shape;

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
            _origVBeam = new bool[n];
            _origHBeam = new bool[n];

            bool wholeRoom = room.abstractRoom.shelter || room.abstractRoom.gate;
            for (int x = 0; x < TilesW; x++)
                for (int y = 0; y < TilesH; y++)
                {
                    int i = Index(x, y);
                    Room.Tile t = room.Tiles[x, y];
                    _origTerrain[i] = _seen[i] = t.Terrain;
                    _mask[i] = _origMask[i] = InitialMask(room, x, y);
                    _origVBeam[i] = t.verticalBeam;
                    _origHBeam[i] = t.horizontalBeam;
                    _protected[i] = wholeRoom || x == 0 || y == 0 || x == TilesW - 1 || y == TilesH - 1 || IsShortcutNear(room, x, y);
                }
            unchecked
            {
                uint h = 2166136261;
                foreach (int v in new[] { ShapeVersion, TilesW, TilesH }) h = (h ^ (uint)v) * 16777619;
                for (int i = 0; i < n; i++) h = (h ^ (uint)(_origMask[i] | (_origTerrain[i] == Room.Tile.TerrainType.Floor ? 0x10 : 0))) * 16777619;
                Shape = h.ToString("x8");
            }
        }

        private static byte InitialMask(Room room, int x, int y)
        {
            Room.Tile.TerrainType t = room.Tiles[x, y].Terrain;
            if (t == Room.Tile.TerrainType.Solid || t == Room.Tile.TerrainType.ShortcutEntrance) return 0xF;
            if (t != Room.Tile.TerrainType.Slope) return 0;

            // 斜坡近似成两级台阶：除远离实心邻格的那个角外 3 个小格实心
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

        internal bool IsProtected(int sx, int sy) => Locked || IsProtectedTile(sx, sy);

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
                    _seen[i] = _origTerrain[i] = t;
                    _mask[i] = _origMask[i] = InitialMask(Room, x, y);
                    EditedTiles.Remove(i);
                }
        }

        internal Room.Tile.TerrainType OrigTerrain(int tx, int ty) => _origTerrain[Index(tx, ty)];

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
            return InTiles(tx, ty) && (_origTerrain[Index(tx, ty)] == Room.Tile.TerrainType.Solid || Room.Tiles[tx, ty].wallbehind);
        }

        internal readonly Dictionary<int, int> Walls = new Dictionary<int, int>();

        /// <summary>参数为小格坐标。</summary>
        internal static event Action<FineGrid, int, int> WallChanged;

        internal void SetWall(int sx, int sy, int wall)
        {
            int i = SubIndex(sx, sy);
            if (wall > 0) Walls[i] = wall; else if (!Walls.Remove(i)) return;
            WallChanged?.Invoke(this, sx, sy);
        }

        /// <summary>家具层：只对泰拉玩家和掉落物生效，不回写 Room.Tile。</summary>
        internal Func<int, int, bool> ExtraSolid, ExtraPlatform;

        internal bool Platform(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            if (!InTiles(tx, ty) || Solid(sx, sy)) return false;
            if (ExtraPlatform != null && ExtraPlatform(sx, sy)) return true;
            Room.Tile t = Room.Tiles[tx, ty];
            return (sy & 1) == 1 ? t.Terrain == Room.Tile.TerrainType.Floor : t.horizontalBeam;
        }

        internal bool Pole(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            return InTiles(tx, ty) && !Solid(sx, sy) && Room.Tiles[tx, ty].verticalBeam;
        }

        /// <summary>不存档：杆子每个周期重新长出。</summary>
        internal readonly HashSet<int> RemovedBeams = new HashSet<int>();

        internal bool Beam(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            if (!InTiles(tx, ty) || Solid(sx, sy)) return false;
            Room.Tile t = Room.Tiles[tx, ty];
            return t.verticalBeam || t.horizontalBeam;
        }

        internal bool OrigBeam(int tx, int ty) => _origVBeam[Index(tx, ty)] || _origHBeam[Index(tx, ty)];

        internal bool Choppable(int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            if (!Beam(sx, sy)) return false;
            int i = Index(tx, ty);
            return !RemovedBeams.Contains(i) && (_origVBeam[i] || _origHBeam[i]);
        }

        internal bool RemoveBeam(int tx, int ty)
        {
            if (!InTiles(tx, ty) || Locked) return false;
            Room.Tile t = Room.Tiles[tx, ty];
            if (!t.verticalBeam && !t.horizontalBeam) return false;
            t.verticalBeam = t.horizontalBeam = false;
            int i = Index(tx, ty);
            RemovedBeams.Add(i);
            if (HasRope(tx, ty)) t.verticalBeam = true;
            else BeamChanged?.Invoke(this, tx, ty);
            EditedTiles.Add(i);
            TileChanged?.Invoke(this, tx, ty);
            return true;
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
                if (Solid(sx, sy) || Ropes.ContainsKey(k)) return false;
                Ropes[k] = tile;
            }
            else if (!Ropes.Remove(k)) return false;
            int i = Index(tx, ty);
            bool v = HasRope(tx, ty) || (_origVBeam[i] && !RemovedBeams.Contains(i));
            if (Room.Tiles[tx, ty].verticalBeam != v)
            {
                Room.Tiles[tx, ty].verticalBeam = v;
                BeamChanged?.Invoke(this, tx, ty);
            }
            RopeChanged?.Invoke(this, sx, sy);
            return true;
        }

        internal readonly Dictionary<int, int> Placed = new Dictionary<int, int>();

        internal int SubIndex(int sx, int sy) => sx + sy * Width;

        /// <summary>换物块种类不改实心时也要通知，否则画面停在旧贴图。</summary>
        internal void SetPlaced(int sx, int sy, int kind)
        {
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
            if (!force && (_protected[i] || Locked)) return EditResult.Protected;
            byte m = solid ? (byte)(_mask[i] | Bit(sx, sy)) : (byte)(_mask[i] & ~Bit(sx, sy));
            if (m == _mask[i]) return EditResult.Unchanged;

            if (!solid) Placed.Remove(SubIndex(sx, sy));
            else SetRope(sx, sy, 0);
            _mask[i] = m;
            if (m == _origMask[i] && !RemovedBeams.Contains(i)) EditedTiles.Remove(i); else EditedTiles.Add(i);
            Room.Tiles[tx, ty].Terrain = _seen[i] = TerrainFor(i);
            TileChanged?.Invoke(this, tx, ty);
            return EditResult.Changed;
        }

        private Room.Tile.TerrainType TerrainFor(int i)
        {
            if (_mask[i] == _origMask[i]) return _origTerrain[i];
            if (_mask[i] == 0) return _origTerrain[i] == Room.Tile.TerrainType.Floor ? Room.Tile.TerrainType.Floor : Room.Tile.TerrainType.Air;
            return Room.Tile.TerrainType.Solid;
        }
    }
}
