using System.Collections.Generic;
using RwTerraria.WorldSys;

namespace RwTerraria.Items
{
    internal static class NativeMining
    {
        internal sealed class Plan
        {
            internal bool Floor;
            internal readonly List<UnityEngine.Vector2Int> Cells=new List<UnityEngine.Vector2Int>();
            internal readonly Dictionary<int,int> Drops=new Dictionary<int,int>();
        }
        internal static bool NativeCell(FineGrid g,int sx,int sy) => g.Solid(sx,sy) && g.OrigSolid(sx,sy) && !g.Placed.ContainsKey(g.SubIndex(sx,sy));
        internal static bool FloorCell(FineGrid g,int sx,int sy) => (sy&1)==1 && g.NativeFloor(sx>>1,sy>>1) && !g.Solid(sx,sy);
        internal static bool TargetCell(FineGrid g,int sx,int sy) => NativeCell(g,sx,sy) || FloorCell(g,sx,sy);
        internal static bool WallCell(FineGrid g,int sx,int sy) =>
            !g.Solid(sx,sy) && g.NaturalWall(sx,sy) && !g.IsProtected(sx,sy) && !City.Structures.Holds(g,sx>>1,sy>>1) && TileMaterials.For(g).WallAt(sx>>1,sy>>1)!=TileMaterial.Locked;
        internal static Dictionary<int,int> WallDrops(FineGrid g,int tx,int ty)
        {
            var drops=new Dictionary<int,int>();
            for(int k=0;k<4;k++)
            {
                int item=TileMaterials.For(g).WallMetalAt(tx*2+(k&1),ty*2+(k>>1))?BuildingItems.MetalWall:BuildingItems.ConcreteWall;
                drops.TryGetValue(item,out int n);drops[item]=n+1;
            }
            return drops;
        }
        internal static Plan Prepare(FineGrid g,int tx,int ty,int pick,bool explosion=false)
        {
            if(!g.InTiles(tx,ty) || g.Locked || City.Structures.Holds(g,tx,ty) || TileMaterials.For(g).At(tx,ty)==TileMaterial.Locked)return null;
            var plan=new Plan();
            if(g.NativeFloor(tx,ty))
            {
                plan.Floor=true;
                for(int x=0;x<2;x++)
                {
                    int sx=tx*2+x,sy=ty*2+1;
                    if(!FloorCell(g,sx,sy)||g.IsProtected(sx,sy)||Stations.BlocksKill(g.Room,sx,g.Height-1-sy))return null;
                    plan.Cells.Add(new UnityEngine.Vector2Int(sx,sy));
                }
                var kind=TileMaterials.For(g).At(tx,ty);
                int metal=kind==TileMaterial.Metal?2:kind==TileMaterial.Mixed||kind==TileMaterial.Machinery?1:0;
                if(metal>0)plan.Drops[BuildingItems.Scrap]=metal;
                if(metal<2)plan.Drops[BuildingItems.Masonry]=2-metal;
                return plan;
            }
            for(int k=0;k<4;k++)
            {
                int sx=tx*2+(k&1),sy=ty*2+(k>>1);
                if(!NativeCell(g,sx,sy))continue;
                if(g.IsProtected(sx,sy) || Stations.BlocksKill(g.Room,sx,g.Height-1-sy))return null;
                int ore=OreMap.For(g.Room).TileAt(sx,sy);
                if(ore>0 && (pick<ItemUser.MinPick(ore) || explosion && ItemUser.MinPick(ore)>=65))return null;
                int item=ore>0?ItemUser.DropFor(ore):TileMaterials.For(g).MetalAt(sx,sy)?BuildingItems.Scrap:BuildingItems.Masonry;
                plan.Cells.Add(new UnityEngine.Vector2Int(sx,sy));
                plan.Drops.TryGetValue(item,out int n);plan.Drops[item]=n+1;
            }
            return plan.Cells.Count>0?plan:null;
        }
        internal static bool Break(FineGrid g,Plan plan)
        {
            if(plan==null)return false;
            if(plan.Floor)
            {
                if(plan.Cells.Count!=2)return false;
                foreach(var p in plan.Cells)if(!FloorCell(g,p.x,p.y)||g.IsProtected(p.x,p.y)||Stations.BlocksKill(g.Room,p.x,g.Height-1-p.y))return false;
                return g.RemoveFloor(plan.Cells[0].x>>1,plan.Cells[0].y>>1)==EditResult.Changed;
            }
            // Preflight covers every native cell and all supporting-container checks before any mutation.
            foreach(var p in plan.Cells)if(!NativeCell(g,p.x,p.y) || g.IsProtected(p.x,p.y) || Stations.BlocksKill(g.Room,p.x,g.Height-1-p.y))return false;
            foreach(var p in plan.Cells)g.Dig(p.x,p.y);
            return true;
        }
    }
}
