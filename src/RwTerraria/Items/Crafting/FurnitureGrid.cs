using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>一件多格家具。泰拉格（1 格 = 1 小格），y 向下，(X, Y) 为左上格。</summary>
    internal sealed class PlacedObject
    {
        internal int Item, Tile, X, Y, W, H, FrameX, FrameY;
        internal Placement P;
        /// <summary>1 向右、-1 向左，关着为 0。</summary>
        internal int DoorOpen;
        internal LightSource Light;


        internal Vector2Int Frame(int i, int j)
        {
            int k = i - X, l = j - Y, fy = FrameY;
            for (int r = 0; r < l; r++) fy += Height(r) + P.CoordPadding;
            return new Vector2Int(FrameX + k * (P.CoordWidth + P.CoordPadding), fy);
        }

        internal int Height(int row) => P.CoordHeights[Mathf.Min(row, P.CoordHeights.Length - 1)];
    }

    // 每个房间的家具层：只给泰拉玩家和掉落物当地形，不回写雨世界格子，生物照旧穿过。
    internal sealed class FurnitureGrid
    {
        private static readonly ConditionalWeakTable<FineGrid, FurnitureGrid> Table = new ConditionalWeakTable<FineGrid, FurnitureGrid>();

        internal static FurnitureGrid For(FineGrid g) => Table.GetValue(g, x => new FurnitureGrid(x));

        internal static bool TryGet(FineGrid g, out FurnitureGrid f) => Table.TryGetValue(g, out f);

        internal readonly FineGrid Grid;
        internal readonly List<PlacedObject> Objects = new List<PlacedObject>();
        private readonly Dictionary<long, PlacedObject> _cells = new Dictionary<long, PlacedObject>();

        private FurnitureGrid(FineGrid g)
        {
            Grid = g;
            g.ExtraSolid = (sx, sy) => SolidForPlayer(sx, g.Height - 1 - sy);
            g.ExtraPlatform = (sx, sy) => PlatformTop(sx, g.Height - 1 - sy);
        }

        private static long Key(int i, int j) => ((long)i << 32) | (uint)j;

        internal PlacedObject At(int i, int j) => _cells.TryGetValue(Key(i, j), out PlacedObject o) ? o : null;

        internal int TileAt(int i, int j) => At(i, j)?.Tile ?? -1;

        internal bool SolidForPlayer(int i, int j)
        {
            PlacedObject o = At(i, j);
            if (o == null) return false;
            TileProps t = TileProps.Get(o.Tile);
            return t != null && t.Solid && !t.SolidTop;
        }

        internal bool PlatformTop(int i, int j)
        {
            PlacedObject o = At(i, j);
            return o != null && (TileProps.Get(o.Tile)?.SolidTop ?? false);
        }


        private bool Empty(int i, int j)
        {
            int sx = i, sy = Grid.Height - 1 - j;
            return sx >= 0 && sy >= 0 && sx < Grid.Width && sy < Grid.Height && !Grid.Solid(sx, sy) && !Grid.IsProtectedTile(sx, sy) && At(i, j) == null;
        }

        private bool SolidBlock(int i, int j) => Grid.Solid(i, Grid.Height - 1 - j);

        private bool Wall(int i, int j) => Grid.WallBehind(i, Grid.Height - 1 - j);

        // SolidTile 1、SolidWithTop 2、Table 4、SolidSide 8
        private bool AnchorOk(int type, int i, int j)
        {
            if ((type & 1) != 0 && SolidBlock(i, j)) return true;
            if ((type & 8) != 0 && SolidBlock(i, j)) return true;
            int sy = Grid.Height - 1 - j;
            PlacedObject o = At(i, j);
            TileProps t = o == null ? null : TileProps.Get(o.Tile);
            if ((type & 2) != 0 && (Grid.Platform(i, sy) || (t != null && t.SolidTop && o.Y == j))) return true;
            if ((type & 4) != 0 && t != null && t.Table && o.Y == j) return true;
            return false;
        }

        private bool AnchorRow(int[] a, int x0, int y, bool horizontal, int len)
        {
            if (!Placement.Has(a)) return true;
            for (int k = a[2]; k < a[2] + a[1] && k < len; k++)
                if (!(horizontal ? AnchorOk(a[0], x0 + k, y) : AnchorOk(a[0], x0, y + k))) return false;
            return true;
        }

        internal string CanPlace(ItemDef def, int i, int j, out int x0, out int y0, out int frameX)
        {
            Placement p = def.Place;
            x0 = i - p.OriginX;
            y0 = j - p.OriginY;
            frameX = p.FrameX;
            for (int a = 0; a < p.W; a++)
                for (int b = 0; b < p.H; b++)
                    if (!Empty(x0 + a, y0 + b)) return "occupied";
            if (def.CreateTile == 4) return TorchFrame(x0, y0, ref frameX) ? null : "nothing to attach to";
            if (def.CreateTile == 19) return Supported1x1(x0, y0) ? null : "nothing to attach to";
            bool any = Placement.Has(p.Bottom) || Placement.Has(p.Top) || Placement.Has(p.Left) || Placement.Has(p.Right) || p.Wall;
            if (!any) return Supported1x1(x0, y0) ? null : "nothing to attach to";
            if (!AnchorRow(p.Bottom, x0, y0 + p.H, true, p.W)) return "needs ground";
            if (!AnchorRow(p.Top, x0, y0 - 1, true, p.W)) return "needs ceiling";
            if (!AnchorRow(p.Left, x0 - 1, y0, false, p.H)) return "needs left wall";
            if (!AnchorRow(p.Right, x0 + p.W, y0, false, p.H)) return "needs right wall";
            if (p.Wall)
                for (int a = 0; a < p.W; a++)
                    for (int b = 0; b < p.H; b++)
                        if (!Wall(x0 + a, y0 + b)) return "needs wall";
            return null;
        }

        private bool TorchFrame(int i, int j, ref int frameX)
        {
            if (SolidBlock(i, j + 1) || PlatformTop(i, j + 1)) { frameX = 0; return true; }
            if (SolidBlock(i - 1, j)) { frameX = 22; return true; }
            if (SolidBlock(i + 1, j)) { frameX = 44; return true; }
            if (Wall(i, j)) { frameX = 0; return true; }
            return false;
        }

        private bool Supported1x1(int i, int j)
        {
            if (Wall(i, j)) return true;
            for (int k = 0; k < 4; k++)
            {
                int ni = i + (k == 0 ? 1 : k == 1 ? -1 : 0), nj = j + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (SolidBlock(ni, nj) || Wall(ni, nj) || TileAt(ni, nj) == 19) return true;
            }
            return false;
        }

        internal PlacedObject Place(ItemDef def, int x0, int y0, int frameX)
        {
            Placement p = def.Place;
            var o = new PlacedObject { Item = def.Type, Tile = def.CreateTile, X = x0, Y = y0, W = p.W, H = p.H, FrameX = frameX, FrameY = p.FrameY, P = p };
            Add(o);
            return o;
        }

        private void Add(PlacedObject o)
        {
            Objects.Add(o);
            AddCells(o);
        }

        private void AddCells(PlacedObject o)
        {
            for (int a = 0; a < o.W; a++)
                for (int b = 0; b < o.H; b++)
                    _cells[Key(o.X + a, o.Y + b)] = o;
        }

        internal void Remove(PlacedObject o)
        {
            Objects.Remove(o);
            RemoveCells(o);
            if (o.Light != null) { o.Light.Destroy(); o.Light = null; }
        }

        private void RemoveCells(PlacedObject o)
        {
            for (int a = 0; a < o.W; a++)
                for (int b = 0; b < o.H; b++)
                    if (At(o.X + a, o.Y + b) == o) _cells.Remove(Key(o.X + a, o.Y + b));
        }

        internal List<PlacedObject> Unsupported()
        {
            var bad = new List<PlacedObject>();
            foreach (PlacedObject o in Objects)
            {
                if (o.Tile == 11) continue;
                ItemDef def = ItemDef.Get(o.Item);
                if (def?.Place == null) continue;
                RemoveCells(o);
                string why = CanPlace(def, o.X + def.Place.OriginX, o.Y + def.Place.OriginY, out _, out _, out int fx);
                if (why == null && o.Tile == 4) o.FrameX = fx;
                AddCells(o);
                if (why != null) bad.Add(o);
            }
            return bad;
        }


        internal bool ToggleDoor(PlacedObject o, int dir)
        {
            if (o.Tile == 10)
            {
                int side = dir > 0 ? o.X + 1 : o.X - 1;
                for (int b = 0; b < 3; b++) if (!Empty(side, o.Y + b)) return false;
                int style = o.FrameY / 54;
                RemoveCells(o);
                o.Tile = 11;
                o.DoorOpen = dir;
                o.X = dir > 0 ? o.X : o.X - 1;
                o.W = 2;
                o.FrameX = dir > 0 ? 0 : 36;
                o.FrameY = style % 36 * 54;
                o.P = OpenDoorPlacement;
                AddCells(o);
                return true;
            }
            if (o.Tile == 11)
            {
                int hinge = o.DoorOpen > 0 ? o.X : o.X + 1;
                RemoveCells(o);
                ItemDef def = ItemDef.Get(o.Item);
                o.Tile = 10;
                o.X = hinge;
                o.W = 1;
                o.FrameX = 0;
                o.FrameY = def?.Place?.FrameY ?? 0;
                o.P = def?.Place ?? o.P;
                o.DoorOpen = 0;
                AddCells(o);
                return true;
            }
            return false;
        }

        private static readonly Placement OpenDoorPlacement = new Placement { W = 2, H = 3, CoordWidth = 16, CoordPadding = 2, CoordHeights = new[] { 16, 16, 16 } };

        internal int PlatformColumn(int i, int j)
        {
            bool l = TileAt(i - 1, j) == 19, r = TileAt(i + 1, j) == 19;
            if (l && r) return 0;
            if (l) return SolidBlock(i + 1, j) ? 72 : 18;
            if (r) return SolidBlock(i - 1, j) ? 54 : 36;
            if (SolidBlock(i - 1, j)) return 54;
            if (SolidBlock(i + 1, j)) return 72;
            return 90;
        }
    }
}
