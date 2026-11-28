using System.Collections.Generic;
using RWCustom;
using RwTerraria.Items;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.City
{
    internal static partial class CityDecor
    {
        private static string DecorKey(DecorItem i)=>i.Kind+":"+Mathf.RoundToInt(i.X)+":"+Mathf.RoundToInt(i.Y)+":"+i.Variant;
        private static IntVector2 UnitAnchor(DecorItem i)=>new IntVector2(Mathf.FloorToInt(i.X/20),Mathf.FloorToInt(i.Y/20));
        private static RectInt UnitCells(DecorItem i)
        {
            Rect b=i.Bounds;
            if(b.width<=0||b.height<=0)b=new Rect(i.X-1,i.Y-1,2,2);
            int x=Mathf.FloorToInt(b.xMin/10),y=Mathf.FloorToInt(b.yMin/10);
            return new RectInt(x,y,Mathf.Max(1,Mathf.CeilToInt(b.xMax/10)-x),Mathf.Max(1,Mathf.CeilToInt(b.yMax/10)-y));
        }
        private static Dictionary<int,int> DecorDrops(DecorItem i)
        {
            switch(i.Kind)
            {
                case "hang":case "stored":case "ware":case "pearls":return new Dictionary<int,int>();
                case "banner":case "curtain":return new Dictionary<int,int>{{225,1},{BuildingItems.Scrap,1}};
                case "bones":return new Dictionary<int,int>{{154,1}};
                case "jar":return ConstructionUnits.MaterialDrops(TileMaterial.Masonry,2);
                case "furnace":case "brazier":return ConstructionUnits.MaterialDrops(TileMaterial.Machinery,4);
                default:return ConstructionUnits.MaterialDrops(TileMaterial.Metal,2);
            }
        }
        private static void BindUnits(Room room,RoomDecor d)
        {
            FineGrid g=FineGrid.For(room);List<string> broken=Settlement.BrokenDecor(room);
            d.DecorDamage=string.Join("/",broken.ToArray());
            foreach(DecorItem item in d.Items)
            {
                DecorItem i=item;IntVector2 anchor=UnitAnchor(i);
                if(Settlement.Of(room)!=null){if(broken.Contains(DecorKey(i)))d.Detached.Add(i);else d.Detached.Remove(i);}
                ConstructionUnits.Register(room,new ConstructionUnits.Unit {
                    Key=i,Cells=()=>UnitCells(i),Present=()=>d.Items.Contains(i)&&Shown(d,i),DirectMine=true,
                    CanMine=()=>d.Site==null||!d.Site.Bounds.Contains(new Vector2Int((int)i.X,(int)i.Y)),
                    Supported=()=>i.Owner!=null&&!d.Ready.Contains(i.Owner)||CityCheck.Attached(room,d,i),
                    Position=()=>new Vector2(i.X/TerraScale.Px,(g.Height*10-i.Y)/TerraScale.Px),Drops=()=>DecorDrops(i),
                    Remove=()=>{
                        d.Detached.Add(i);d.Taken.Add(i);
                        if(d.Hung.TryGetValue(i,out PhysicalObject held))held.abstractPhysicalObject.destroyOnAbstraction=false;
                        Free(d,i);Settlement.BreakDecor(room,DecorKey(i));d.Dirty=true;
                    }
                });
            }
        }
        internal static ConstructionUnits.Unit UnitAt(Room room,int sx,int sy)
        {
            ConstructionUnits.Unit decor=ConstructionUnits.At(room,sx,sy);if(decor!=null)return decor;
            int tx=sx>>1,ty=sy>>1;if(!Breakable(room,tx,ty))return null;
            FineGrid g=FineGrid.For(room);
            return new ConstructionUnits.Unit {
                Key=new IntVector2(tx,ty),Cells=()=>new RectInt(tx*2,ty*2,2,2),Present=()=>Breakable(room,tx,ty),
                CanMine=()=>true,Position=()=>new Vector2(tx*32+16,(g.TilesH-1-ty)*32+16),
                Drops=()=>Structures.MaterialDrops(room,tx,ty),Remove=()=>Dig(room,tx,ty)
            };
        }
    }
}
