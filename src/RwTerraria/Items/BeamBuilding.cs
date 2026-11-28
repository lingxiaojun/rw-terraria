using System.Collections.Generic;
using RwTerraria.WorldSys;

namespace RwTerraria.Items
{
    // 玩家放置的金属杆：占整格，与实心块互斥。
    internal static class BeamBuilding
    {
        internal static Dictionary<int, int> Drops(FineGrid g, int tx, int ty)
        {
            var d = new Dictionary<int, int>();
            if (!CanRemove(g,tx,ty)) return d;
            int r = g.Rods(tx, ty), n = (r & FineGrid.VBeam) + (r >> 1 & 1);
            if (n > 0) d[BuildingItems.Rod] = n;
            return d;
        }

        // One half-cell at the beam edge bridges the ten-pixel step to a lower walkway.
        internal static int JunctionShape(FineGrid g,int sx,int sy)
        {
            if((sy&1)!=0 || !g.InTiles(sx>>1,sy>>1) || g.Solid(sx,sy) || (g.Rods(sx>>1,sy>>1)&FineGrid.HBeam)==0)return 0;
            int dir=(sx&1)==0?-1:1,nx=sx+dir;
            if(g.Platform(nx,sy)||g.Solid(nx,sy))return 0;
            bool lower=g.Solid(nx,sy-1)||(g.ExtraPlatform?.Invoke(nx,sy-1)??false);
            return lower?(dir<0?2:1):0;
        }
        internal static bool CanRemove(FineGrid g,int tx,int ty) =>
            g.InTiles(tx,ty) && !g.IsProtected(tx*2,ty*2) && !City.Structures.Holds(g,tx,ty) && g.Rods(tx,ty)!=0
            && !(g.Room.world?.region?.name=="SS" && g.OrigBeam(tx,ty));
        internal static string TryPlace(FineGrid g, int tx, int ty)
        {
            if (!g.InTiles(tx, ty)) return "out of reach";
            if (g.Locked) return "boss arena";
            if(g.Room.world?.region?.name=="SS" && g.OrigBeam(tx,ty))return "protected";
            if (City.Structures.Holds(g, tx, ty) || City.CityDecor.Footprint(g.Room, tx, ty)) return "protected";
            FurnitureGrid.TryGet(g, out FurnitureGrid f);
            bool walkway = g.Room.Tiles[tx, ty].Terrain == Room.Tile.TerrainType.Floor;
            for (int k = 0; k < 4; k++)
            {
                int sx = tx * 2 + (k & 1), sy = ty * 2 + (k >> 1);
                if (g.IsProtectedTile(sx, sy)) return "protected";
                if (g.Solid(sx, sy)) return "occupied";
                if (g.NearDen(sx, sy)) return "near a den";
                PlacedObject o = f?.At(sx, g.Height - 1 - sy);
                if (o == null) continue;
                if (o.Tile != 19) return "occupied";
                walkway = true;
            }
            int have = g.Rods(tx, ty);
            if (have == (FineGrid.VBeam | FineGrid.HBeam)) return "occupied";
            bool v = (have & FineGrid.VBeam) == 0 && VerticalAnchor(g, tx, ty);
            bool h = (have & FineGrid.HBeam) == 0 && HorizontalAnchor(g, tx, ty);
            if(!v&&!h){if((have&FineGrid.VBeam)==0)v=true;else h=true;}
            if (!v && h && walkway) return "occupied";
            g.AddBeam(tx, ty, v ? FineGrid.VBeam : FineGrid.HBeam);
            return null;
        }

        private static bool VerticalAnchor(FineGrid g, int tx, int ty) =>
            Faces(g, tx * 2, ty * 2 + 2, 1, 0, FineGrid.Side.Bottom) || Faces(g, tx * 2, ty * 2 - 1, 1, 0, FineGrid.Side.Top)
            || g.InTiles(tx, ty + 1) && g.Room.Tiles[tx, ty + 1].verticalBeam || g.InTiles(tx, ty - 1) && g.Room.Tiles[tx, ty - 1].verticalBeam;

        private static bool HorizontalAnchor(FineGrid g, int tx, int ty) =>
            Faces(g, tx * 2 - 1, ty * 2, 0, 1, FineGrid.Side.Right) || Faces(g, tx * 2 + 2, ty * 2, 0, 1, FineGrid.Side.Left)
            || g.InTiles(tx - 1, ty) && g.Room.Tiles[tx - 1, ty].horizontalBeam || g.InTiles(tx + 1, ty) && g.Room.Tiles[tx + 1, ty].horizontalBeam;

        private static bool Faces(FineGrid g, int sx, int sy, int dx, int dy, FineGrid.Side side)
        {
            for (int k = 0; k < 2; k++)
            {
                int x = sx + dx * k, y = sy + dy * k;
                if (x >= 0 && y >= 0 && g.InTiles(x >> 1, y >> 1) && g.EdgeFull(x, y, side)) return true;
            }
            return false;
        }
    }
}
