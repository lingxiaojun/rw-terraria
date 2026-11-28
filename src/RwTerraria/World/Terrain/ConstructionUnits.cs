using System;
using System.Collections.Generic;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.WorldSys
{
    // One removal/support transaction for furniture, bound decorations and city construction cells.
    internal static class ConstructionUnits
    {
        internal sealed class Unit
        {
            internal object Key;
            internal Func<RectInt> Cells;
            internal Func<bool> Present,Supported,CanMine;
            internal Action Remove;
            internal Func<Dictionary<int,int>> Drops;
            internal Func<Vector2> Position;
            internal bool DirectMine;
        }
        private sealed class Registry { internal readonly Dictionary<object,Unit> Units=new Dictionary<object,Unit>(); }
        private static readonly GameTable<Room,Registry> Rooms=new GameTable<Room,Registry>();
        private static readonly HashSet<Room> Dirty=new HashSet<Room>();
        internal static void Enable()
        {
            FineGrid.TileChanged+=(g,x,y)=>Dirty.Add(g.Room);
            FineGrid.WallChanged+=(g,x,y)=>Dirty.Add(g.Room);
            FineGrid.BeamChanged+=(g,x,y)=>Dirty.Add(g.Room);
            FineGrid.RopeChanged+=(g,x,y)=>Dirty.Add(g.Room);
            On.Room.Update+=(orig,self)=>{orig(self);if(Dirty.Remove(self)&&Online.OnlineModule.OwnsRoom(self))Sweep(self);};
            On.Room.Unloaded+=(orig,self)=>{Dirty.Remove(self);orig(self);};
        }
        internal static void Register(Room room,Unit unit)
        { Rooms.GetValue(room,r=>new Registry()).Units[unit.Key]=unit;Dirty.Add(room); }
        internal static bool CanChange(FineGrid g,RectInt cells)
        {
            if(g.Locked)return false;
            for(int y=cells.yMin;y<cells.yMax;y++)for(int x=cells.xMin;x<cells.xMax;x++)
                if(x<0||y<0||x>=g.Width||y>=g.Height||g.IsProtectedTile(x,y))return false;
            return true;
        }
        internal static Unit At(Room room,int sx,int sy)
        {
            if(!Rooms.TryGetValue(room,out Registry r))return null;
            foreach(Unit u in r.Units.Values)
                if(u.DirectMine&&u.Present()&&u.Cells().Contains(new Vector2Int(sx,sy)))return u;
            return null;
        }
        internal static bool Break(Room room,Unit unit,bool forced=false)
        {
            if(unit==null||!unit.Present()||!Online.OnlineModule.OwnsRoom(room))return false;
            if(!forced&&(!CanChange(FineGrid.For(room),unit.Cells())||unit.CanMine!=null&&!unit.CanMine()))return false;
            Vector2 at=unit.Position();Dictionary<int,int> drops=unit.Drops();
            unit.Remove();
            foreach(var d in drops)if(d.Value>0)WorldItem.Spawn(room,at,d.Key,d.Value);
            Dirty.Add(room);return true;
        }
        internal static bool Break(Room room,object key,bool forced=false) =>
            Rooms.TryGetValue(room,out Registry r)&&r.Units.TryGetValue(key,out Unit u)&&Break(room,u,forced);
        private static void Sweep(Room room)
        {
            if(!Rooms.TryGetValue(room,out Registry r))return;
            bool changed;
            do
            {
                changed=false;
                foreach(Unit u in new List<Unit>(r.Units.Values))
                {
                    if(!u.Present()){r.Units.Remove(u.Key);continue;}
                    if(u.Supported!=null&&!u.Supported())changed|=Break(room,u,true);
                }
            }while(changed);
        }
        internal static Dictionary<int,int> MaterialDrops(TileMaterial kind,int units)
        {
            var d=new Dictionary<int,int>();if(units<=0||kind==TileMaterial.Locked)return d;
            int metal=kind==TileMaterial.Metal?units:kind==TileMaterial.Mixed?units/4:kind==TileMaterial.Machinery?(units+1)/2:0;
            if(units-metal>0)d[BuildingItems.Masonry]=units-metal;
            if(metal>0)d[BuildingItems.Scrap]=metal;
            return d;
        }
        internal static RectInt FurnitureCells(FineGrid g,Items.PlacedObject o)=>new RectInt(o.X,g.Height-o.Y-o.H,o.W,o.H);
        internal static void Furniture(Room room,FineGrid g,FurnitureGrid f,Items.PlacedObject o)
        {
            Register(room,new Unit {
                Key=o,Cells=()=>FurnitureCells(g,o),Present=()=>f.Objects.Contains(o),Supported=()=>f.HasSupport(o),CanMine=()=>!Chests.HasItems(o),
                Position=()=>new Vector2((o.X+o.W*.5f)*16,(o.Y+o.H*.5f)*16),
                Drops=()=>new Dictionary<int,int>{{o.Item,1}},
                Remove=()=>{
                    if(o.Items!=null)for(int k=0;k<o.Items.Length;k++)if(o.Items[k] is ItemStack s){WorldItem.Spawn(room,new Vector2((o.X+o.W*.5f)*16,(o.Y+o.H*.5f)*16),s.Copy(s.Stack));o.Items[k]=null;}
                    Stations.Remove(room,o);
                }
            });
        }
    }
}
