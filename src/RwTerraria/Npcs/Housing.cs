using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Npcs
{
    /// <summary>入住判定，在房间细网格的泰拉格（y 向下）上；受保护的小格（管道、边界、避难所、业力门）出现在房间里即不合格。</summary>
    internal static class Housing
    {
        internal const int MaxRoomTiles = 750, MaxRoomSize = 100, MinRoomTiles = 60;

        internal enum Failure : byte { None, RoomIsTooBig, RoomIsTooSmall, HoleInWallIsTooBig, RoomCheckStartedInASolidTile, Protected, NoRoof }

        internal struct Tile
        {
            internal bool Active, Solid, SolidTop, Wall;
            internal int Type, FrameX;
        }

        internal struct Occupant
        {
            internal string Who;
            internal int X, Y;
        }

        private static readonly int[] Chairs = { 15, 79, 89, 102, 487, 497 };
        private static readonly int[] Tables = { 14, 18, 87, 88, 90, 101, 354, 355, 464, 469, 487, 699 };
        private static readonly int[] Torches = { 4, 33, 34, 35, 42, 49, 93, 95, 98, 100, 149, 173, 174, 270, 271, 316, 317, 318, 92, 372, 646, 405, 592, 572, 581, 660 };
        private static readonly int[] Doors = { 10, 11, 19, 387, 386, 388, 389, 436, 435, 438, 427, 439, 437 };

        private static bool AnyBuildingLight()
        {
            foreach(int tile in HouseTile)if(BuildingItems.HousingLight(tile))return true;
            return false;
        }
        private static bool HousingWalls(int type) => type == 11 || type == 389 || type == 386;
        private static bool IgnoredInHouseScore(int type) => type == 4 || type == 3 || type == 73 || type == 82 || type == 83 || type == 84 || type == 386;
        private static bool BasicChest(int type) => type == 21 || type == 467;

        private static FineGrid _g;
        private static FurnitureGrid _f;

        internal static void Use(FineGrid g)
        {
            _g = g;
            FurnitureGrid.TryGet(g, out _f);
        }

        internal static Tile TileAt(int i, int j)
        {
            var t = new Tile();
            if (i < 0 || j < 0 || i >= _g.Width || j >= _g.Height)
            {
                t.Active = t.Solid = true;
                t.Type = 1;
                return t;
            }
            int sx = i, sy = _g.Height - 1 - j;
            t.Wall = _g.NaturalWall(sx,sy) || (_g.Walls.TryGetValue(_g.SubIndex(sx,sy),out int wall) && wall!=BuildingItems.RailWallType);
            if (_g.Solid(sx, sy))
            {
                t.Active = t.Solid = true;
                t.Type = _g.Placed.TryGetValue(_g.SubIndex(sx, sy), out int k) ? k : 1;
                return t;
            }
            Items.PlacedObject o = _f?.At(i, j);
            if (o != null)
            {
                TileProps p = TileProps.Get(o.Tile);
                t.Active = true;
                t.Type = o.Tile;
                t.FrameX = o.Frame(i, j).x;
                t.Solid = p != null && p.Solid;
                t.SolidTop = p != null && p.SolidTop;
                return t;
            }
            if ((sy & 1) == 1 && _g.Room.Tiles[sx >> 1, sy >> 1].Terrain == Room.Tile.TerrainType.Floor)
            {
                t.Active = t.Solid = t.SolidTop = true;
                t.Type = 19;
            }
            return t;
        }

        private static bool Protected(int i, int j) => _g.IsProtectedTile(i, _g.Height - 1 - j);

        private static bool OpenDoorAnchor(Tile t)
        {
            if (!t.Active || t.Type != 11) return false;
            int n = t.FrameX % 72;
            return n < 18 || n >= 54;
        }

        internal static int RoomX1, RoomX2, RoomY1, RoomY2, NumRoomTiles, BestX, BestY, HiScore;
        internal static bool CanSpawn;
        internal static Failure Reason;
        private static bool _torch, _door, _chair, _table, _occupied, _standing;
        private static int _sharedX;
        private static readonly HashSet<int> HouseTile = new HashSet<int>();
        private static readonly Stack<Vector2Int> Pending = new Stack<Vector2Int>();
        private const int BitsSize = MaxRoomSize * 2 + 1;
        private static readonly bool[] Bits = new bool[BitsSize * BitsSize];
        private static int _offX, _offY;

        internal static readonly List<Vector2Int> Cells = new List<Vector2Int>();

        private static bool InBounds(int x, int y)
        {
            int a = x - _offX, b = y - _offY;
            return a >= 0 && a < BitsSize && b >= 0 && b < BitsSize;
        }

        internal static bool InRoom(int i, int j) => InBounds(i, j) && Bits[(j - _offY) * BitsSize + (i - _offX)];

        internal static bool StartRoomCheck(int x, int y)
        {
            RoomX1 = RoomX2 = x;
            RoomY1 = RoomY2 = y;
            _offX = x - MaxRoomSize;
            _offY = y - MaxRoomSize;
            System.Array.Clear(Bits, 0, Bits.Length);
            Cells.Clear();
            NumRoomTiles = 0;
            HouseTile.Clear();
            CanSpawn = true;
            Reason = Failure.None;
            Tile start = TileAt(x, y);
            if (start.Active && start.Solid)
            {
                Reason = Failure.RoomCheckStartedInASolidTile;
                return CanSpawn = false;
            }
            Pending.Clear();
            Pending.Push(new Vector2Int(x, y));
            while (Pending.Count > 0 && CanSpawn)
            {
                Vector2Int p = Pending.Pop();
                if (!CheckRoom(p.x, p.y)) continue;
                for (int a = -1; a <= 1; a++)
                    for (int b = -1; b <= 1; b++)
                        if (a != 0 || b != 0) Pending.Push(new Vector2Int(p.x + a, p.y + b));
            }
            if (!CanSpawn) return false;
            if (NumRoomTiles < MinRoomTiles)
            {
                Reason = Failure.RoomIsTooSmall;
                return CanSpawn = false;
            }
            if (!Roofed())
            {
                Reason = Failure.NoRoof;
                return CanSpawn = false;
            }
            return true;
        }

        private static bool Roofed()
        {
            var top = new Dictionary<int, int>();
            foreach (Vector2Int c in Cells)
                if (c.x >= 0 && c.x < _g.Width && (!top.TryGetValue(c.x, out int y) || c.y < y)) top[c.x] = c.y;
            foreach (KeyValuePair<int, int> kv in top)
            {
                bool covered = false;
                for (int j = kv.Value; j >= 0 && !covered; j--)
                    covered = j < _g.Height && _g.Solid(kv.Key, _g.Height - 1 - j);
                if (!covered) return false;
            }
            return true;
        }

        private static bool CheckRoom(int x, int y)
        {
            if (!InBounds(x, y)) { Reason = Failure.RoomIsTooBig; return CanSpawn = false; }
            int bit = (y - _offY) * BitsSize + (x - _offX);
            if (Bits[bit]) return false;
            Bits[bit] = true;
            Cells.Add(new Vector2Int(x, y));
            NumRoomTiles++;
            if (NumRoomTiles >= MaxRoomTiles) { Reason = Failure.RoomIsTooBig; return CanSpawn = false; }
            if (x < RoomX1) RoomX1 = x;
            if (x > RoomX2) RoomX2 = x;
            if (y < RoomY1) RoomY1 = y;
            if (y > RoomY2) RoomY2 = y;
            if (RoomX2 - RoomX1 >= MaxRoomSize || RoomY2 - RoomY1 >= MaxRoomSize) { Reason = Failure.RoomIsTooBig; return CanSpawn = false; }
            Tile t = TileAt(x, y);
            if (t.Active)
            {
                HouseTile.Add(t.Type);
                if (t.Solid) return false;
                if (t.Type == 11 && (t.FrameX == 0 || t.FrameX == 54 || t.FrameX == 72 || t.FrameX == 126)) return false;
            }
            if (Protected(x, y)) { Reason = Failure.Protected; return CanSpawn = false; }
            bool h = false, v = false;
            for (int k = -2; k < 3; k++)
            {
                Tile a = TileAt(x + k, y);
                if (a.Wall || (a.Active && (a.Solid || HousingWalls(a.Type)))) h = true;
                Tile b = TileAt(x, y + k);
                if (b.Wall || (b.Active && (b.Solid || HousingWalls(b.Type)))) v = true;
            }
            if (!h || !v) { Reason = Failure.HoleInWallIsTooBig; return CanSpawn = false; }
            return true;
        }

        internal static bool RoomNeeds()
        {
            _chair = Any(Chairs);
            _table = Any(Tables);
            _torch = Any(Torches) || AnyBuildingLight();
            _door = Any(Doors);
            return CanSpawn = _chair && _table && _torch && _door;
        }

        private static bool Any(int[] types)
        {
            foreach (int t in types) if (HouseTile.Contains(t)) return true;
            return false;
        }

        private static bool OccupiedBySomeone(string ignore, List<Occupant> occupants)
        {
            if (occupants == null) return false;
            foreach (Occupant o in occupants)
            {
                if (o.Who == ignore || !InRoom(o.X, o.Y) || !InRoom(o.X, o.Y - 1)) continue;
                return true;
            }
            return false;
        }

        internal static void ScoreRoom(string ignore, List<Occupant> occupants)
        {
            _occupied = _standing = false;
            _sharedX = -1;
            if (OccupiedBySomeone(ignore, occupants)) { _occupied = true; HiScore = -1; return; }
            HiScore = 0;
            const int baseScore = 50;
            for (int i = RoomX1 + 1; i < RoomX2; i++)
                for (int j = RoomY1 + 2; j < RoomY2 + 2; j++)
                {
                    Tile floor = TileAt(i, j);
                    if (!floor.Active || !floor.Solid || SolidTiles(i - 1, i + 1, j - 3, j - 1)) continue;
                    Tile l = TileAt(i - 1, j), r = TileAt(i + 1, j);
                    if (!l.Active || !l.Solid || !r.Active || !r.Solid) continue;
                    int num = baseScore, above = 0, chests = 0;
                    for (int k = i - 2; k < i + 3; k++)
                        for (int m = j - 4; m < j; m++)
                        {
                            Tile t = TileAt(k, m);
                            if (!t.Active || IgnoredInHouseScore(t.Type) || (t.Type == 11 && !OpenDoorAnchor(t))) continue;
                            if (k == i) above++;
                            else if (BasicChest(t.Type)) chests++;
                            else if (t.Type == 10 || t.Type == 388) num -= 20;
                            else if (OpenDoorAnchor(t) || t.Type == 389) num -= 20;
                            else if (!t.Solid) num += 5;
                            else num -= 5;
                        }
                    if (num > 0) _standing = true;
                    if (_sharedX >= 0 && num >= 1 && Mathf.Abs(_sharedX - i) < 3) num = 1;
                    if (num > 0 && chests > 0) num = Mathf.Max(1, num - 30 * chests);
                    if (num > 0 && above > 0) num = Mathf.Max(1, num - 15 * above);
                    if (num <= HiScore) continue;
                    bool ok = InRoom(i, j);
                    for (int m = 1; m <= 3; m++)
                    {
                        Tile t = TileAt(i, j - m);
                        if ((t.Active && t.Solid) || !InRoom(i, j - m)) ok = false;
                    }
                    if (ok && InRoom(i, j - 1))
                    {
                        HiScore = num;
                        BestX = i;
                        BestY = j;
                    }
                }
        }

        private static bool SolidTiles(int x0, int x1, int y0, int y1)
        {
            for (int i = x0; i <= x1; i++)
                for (int j = y0; j <= y1; j++)
                {
                    Tile t = TileAt(i, j);
                    if (t.Active && t.Solid && !t.SolidTop) return true;
                }
            return false;
        }

        internal static bool Check(FineGrid g, int x, int y, string ignore, List<Occupant> occupants, List<string> said)
        {
            Use(g);
            if (!StartRoomCheck(x, y))
            {
                if (Reason == Failure.NoRoof || Reason == Failure.Protected)
                {
                    said?.Add(Lang.Get(Reason == Failure.NoRoof ? "msg.housing.noRoof" : "msg.housing.protected"));
                    return false;
                }
                string key = "LegacyInterface.40";
                switch (Reason)
                {
                    case Failure.HoleInWallIsTooBig: key = "TownNPCHousingFailureReasons.HoleInWallIsTooBig"; break;
                    case Failure.RoomCheckStartedInASolidTile: key = "TownNPCHousingFailureReasons.RoomCheckStartedInASolidTile"; break;
                    case Failure.RoomIsTooBig: key = "TownNPCHousingFailureReasons.RoomIsTooBig"; break;
                    case Failure.RoomIsTooSmall: key = "TownNPCHousingFailureReasons.RoomIsTooSmall"; break;
                }
                said?.Add(TerraLang.Get(key));
                return false;
            }
            if (!RoomNeeds())
            {
                var missing = new List<string>();
                if (!_torch) missing.Add(TerraLang.Get("Game.HouseLightSource"));
                if (!_door) missing.Add(TerraLang.Get("Game.HouseDoor"));
                if (!_table) missing.Add(TerraLang.Get("Game.HouseTable"));
                if (!_chair) missing.Add(TerraLang.Get("Game.HouseChair"));
                string f = TerraLang.Get("Game.HouseMissing_" + missing.Count);
                for (int k = 0; k < missing.Count; k++) f = f.Replace("{" + k + "}", missing[k]);
                said?.Add(f);
                return false;
            }
            ScoreRoom(ignore, occupants);
            if (HiScore <= 0)
            {
                if (_occupied) said?.Add(TerraLang.Interface(41));
                else if (!_standing) said?.Add(TerraLang.Get("TownNPCHousingFailureReasons.RoomHasNoStandingSpace"));
                else said?.Add(TerraLang.Interface(40));
                return false;
            }
            return true;
        }

        internal static bool StillHome(FineGrid g, int homeX, int homeY, string who, List<Occupant> occupants)
        {
            Use(g);
            bool found = StartRoomCheck(homeX, homeY - 1);
            for (int i = homeX - 1; !found && i < homeX + 2; i++)
                for (int j = homeY - 1; !found && j < homeY + 2; j++)
                    found = StartRoomCheck(i, j);
            if (!found || !RoomNeeds()) return false;
            ScoreRoom(who, occupants);
            if (HiScore <= 0) return false;
            if (occupants != null)
                foreach (Occupant o in occupants)
                    if (o.Who != who && o.X == BestX && o.Y == BestY) return false;
            return true;
        }

        internal static void WalkSpan(int homeX, int homeY, out int left, out int right)
        {
            left = right = homeX;
            bool Walkable(int i)
            {
                Tile floor = TileAt(i, homeY);
                if (!floor.Active || !floor.Solid) return false;
                for (int m = 1; m <= 2; m++)
                {
                    if (!InRoom(i, homeY - m)) return false;
                    Tile t = TileAt(i, homeY - m);
                    if (t.Active && (t.Solid || OpenDoorAnchor(t))) return false;
                }
                return true;
            }
            if (!InRoom(homeX, homeY - 1)) return;
            while (left - 1 > homeX - MaxRoomSize && Walkable(left - 1)) left--;
            while (right + 1 < homeX + MaxRoomSize && Walkable(right + 1)) right++;
        }

        /// <summary>有人住的房子记成住户的家位置：房子改动后最佳落脚点会挪，按坐标比对认不出已被占。</summary>
        internal static List<Vector2Int> Scan(FineGrid g, List<Occupant> occupants)
        {
            var homes = new List<Vector2Int>();
            if (!FurnitureGrid.TryGet(g, out FurnitureGrid f)) return homes;
            var starts = new List<Vector2Int>();
            foreach (Items.PlacedObject o in f.Objects)
                if (System.Array.IndexOf(Chairs, o.Tile) >= 0) starts.Add(new Vector2Int(o.X, o.Y - 1));
            foreach (Vector2Int s in starts)
            {
                if (!Check(g, s.x, s.y, null, null, null)) continue;
                var home = new Vector2Int(BestX, BestY);
                foreach (Occupant o in occupants)
                    if (InRoom(o.X, o.Y) && InRoom(o.X, o.Y - 1)) home = new Vector2Int(o.X, o.Y);
                if (!homes.Contains(home)) homes.Add(home);
            }
            return homes;
        }

        internal static int BannerRow(FineGrid g, int homeX, int homeY, out bool platform)
        {
            Use(g);
            int j = homeY - 1;
            platform = false;
            while (j > 0)
            {
                Tile t = TileAt(homeX, j);
                if (t.Active && t.Solid) { platform = t.Type == 19; break; }
                j--;
            }
            return j + 1;
        }
    }
}
