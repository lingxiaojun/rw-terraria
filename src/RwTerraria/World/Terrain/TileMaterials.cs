using System;
using System.IO;
using System.Text;
using RwTerraria.Core;

namespace RwTerraria.WorldSys
{
    internal enum TileMaterial : byte { Masonry, Metal, Mixed, Machinery, Locked }

    // Tile materials are prepared offline; no image analysis on the game thread.
    internal sealed class TileMaterials
    {
        private static readonly GameTable<Room, TileMaterials> Maps = new GameTable<Room, TileMaterials>();
        private readonly FineGrid _grid;
        private readonly byte[] _cells, _walls;
        internal bool Authored { get; private set; }
        internal static TileMaterials For(FineGrid g) => Maps.GetValue(g.Room, r => new TileMaterials(g));
        private TileMaterials(FineGrid g)
        {
            _grid=g;
            string name=g.Room.abstractRoom.name;
            if (name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name.Contains("..")) return;
            name=name.ToUpperInvariant();
            try
            {
                byte[] map=FromPack(name.Split('_')[0],name+"."+g.MaterialShape.ToString("x8"),name);
                if (map==null) { Log.Info("materials: "+name+" uses masonry fallback (no matching source map)");return; }
                using (var b=new BinaryReader(new MemoryStream(map)))
                {
                    if (b.ReadUInt32()!=0x314d5752 || b.ReadUInt16()!=g.TilesW || b.ReadUInt16()!=g.TilesH || b.ReadUInt32()!=g.MaterialShape)
                    { Log.Warn("materials: "+name+" source map geometry mismatch; using masonry");return; }
                    int n=g.TilesW*g.TilesH;
                    byte[] cells=b.ReadBytes(n),walls=b.ReadBytes(n);
                    if(walls.Length!=n || b.BaseStream.Position!=b.BaseStream.Length) throw new InvalidDataException("material map size");
                    foreach(byte v in cells)if(v>3)throw new InvalidDataException("material code");
                    foreach(byte v in walls)if(v>3)throw new InvalidDataException("material code");
                    _cells=cells;_walls=walls;Authored=true;
                }
            }
            catch(Exception e){Log.Warn("materials: "+name+": "+e.Message);}
        }
        // Region pack written by tools/TileMaterials/build.py: "RWMP", count, (key, offset, size) index, RWM1 blobs.
        private static byte[] FromPack(string pack,string hashed,string plain)
        {
            string path=ContentDb.PathOf("materials/"+pack+".rwmpack");
            if (!File.Exists(path)) return null;
            using (var b=new BinaryReader(File.OpenRead(path)))
            {
                if (b.ReadUInt32()!=0x504d5752) throw new InvalidDataException("material pack");
                long found=-1;int size=0;
                for (uint i=b.ReadUInt32();i>0;i--)
                {
                    string key=Encoding.ASCII.GetString(b.ReadBytes(b.ReadByte()));
                    uint offset=b.ReadUInt32(),length=b.ReadUInt32();
                    if (key!=hashed && key!=plain) continue;
                    found=offset;size=(int)length;
                    if (key==hashed) break;
                }
                if (found<0) return null;
                b.BaseStream.Position=found;
                return b.ReadBytes(size);
            }
        }
        internal static uint GeometryHash(FineGrid g)
        {
            unchecked
            {
                uint h=2166136261;
                h=(h^(uint)g.TilesW)*16777619;h=(h^(uint)g.TilesH)*16777619;
                for(int y=g.TilesH-1;y>=0;y--)for(int x=0;x<g.TilesW;x++)h=(h^(uint)(int)g.OrigTerrain(x,y))*16777619;
                return h;
            }
        }
        internal TileMaterial At(int tx,int ty)
        {
            if (_grid.Room.world?.region?.name=="SS" && _grid.OrigTerrain(tx,ty)!=Room.Tile.TerrainType.Air)return TileMaterial.Locked;
            return _cells==null?TileMaterial.Masonry:(TileMaterial)_cells[tx+(_grid.TilesH-1-ty)*_grid.TilesW];
        }
        internal TileMaterial WallAt(int tx,int ty)
        {
            if (_grid.Room.world?.region?.name=="SS")return TileMaterial.Locked;
            return _walls==null?TileMaterial.Masonry:(TileMaterial)_walls[tx+(_grid.TilesH-1-ty)*_grid.TilesW];
        }
        internal bool MetalAt(int sx,int sy) => Metal(At(sx>>1,sy>>1),sx,sy);
        internal bool WallMetalAt(int sx,int sy) => Metal(WallAt(sx>>1,sy>>1),sx,sy);
        private static bool Metal(TileMaterial kind,int sx,int sy)
        {
            if(kind==TileMaterial.Metal)return true;
            if(kind!=TileMaterial.Mixed && kind!=TileMaterial.Machinery)return false;
            int slot=((sx&1)|((sy&1)<<1))+(LevelPixel.Hash(sx>>1,sy>>1,29)&3);
            return (slot&3)<(kind==TileMaterial.Machinery?2:1);
        }
    }
}
