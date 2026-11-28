using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    internal sealed partial class ItemUser
    {
        private void PickConstruction(Room room,ConstructionUnits.Unit unit)
        {
            RectInt cells=unit.Cells();if(!ConstructionUnits.CanChange(_grid,cells)||unit.CanMine!=null&&!unit.CanMine())return;
            _toolTime=PlayerStats.Of(_p).ToolTime(_def);var damage=TileDamage.For(_grid);
            int target=100*Mathf.Max(1,(cells.width*cells.height+3)/4);
            int total=damage.Add(cells.xMin,cells.yMin,false,_def.Pick,target,true);
            TileSounds.KillTile(room,ToRoom(unit.Position()),1);
            if(total<target){damage.Prune();return;}
            damage.Clear(cells.xMin,cells.yMin,false,true);ConstructionUnits.Break(room,unit);
        }
        private void PickNative(Room room,int sx,int sy)
        {
            var plan=NativeMining.Prepare(_grid,sx>>1,sy>>1,_def.Pick);
            if(plan==null)return;
            _toolTime=PlayerStats.Of(_p).ToolTime(_def);
            var damage=TileDamage.For(_grid);
            int x=sx&~1,y=sy&~1,target=100*plan.Cells.Count;
            int total=damage.Add(x,y,false,_def.Pick,target,true);
            TileSounds.KillTile(room,CellCorner(sx,sy),RockTile);
            TileFeedback.For(room).SpawnDust(sx,sy,1,total<target?3:10);
            if(total<target){Noise(sx,sy,PickNoise);damage.Prune();return;}
            damage.Clear(x,y,false,true);
            if(!NativeMining.Break(_grid,plan))return;
            foreach(var drop in plan.Drops)WorldItem.Spawn(room,SubCellCenterT(sx,sy),drop.Key,drop.Value);
            Noise(sx,sy,BreakNoise);
        }
        private void PickBeam(Room room,int sx,int sy)
        {
            if(!BeamBuilding.CanRemove(_grid,sx>>1,sy>>1))return;
            _toolTime=PlayerStats.Of(_p).ToolTime(_def);
            var dmg=TileDamage.For(_grid);int x=sx>>1,y=sy>>1;
            int life=Core.ContentDb.Int(Core.ContentDb.Game,"poleLife",100);
            int total=dmg.Add(x,y,true,_def.Pick,life);
            TileSounds.KillTile(room,CellCorner(sx,sy),1);
            if(total<life){dmg.Prune();return;}
            dmg.Clear(x,y,true);BreakBeam(room,sx,sy);
        }
        private void BreakBeam(Room room,int sx,int sy)
        {
            var drops=BeamBuilding.Drops(_grid,sx>>1,sy>>1);
            if(!_grid.RemoveBeam(sx>>1,sy>>1))return;
            foreach(var drop in drops)WorldItem.Spawn(room,SubCellCenterT(sx,sy),drop.Key,drop.Value);
        }
        private void PlaceBeam(PlayerInventory inv)
        {
            if(!Target(PlaceBoost,out int sx,out int sy))return;
            int tx=sx>>1,ty=sy>>1;
            string why=BeamBuilding.TryPlace(_grid,tx,ty);
            if(why!=null){Refuse(tx*2,ty*2,why);return;}
            _lastRefusal=null;
            inv.ConsumeHeld();_itemTime=PlayerStats.ScaledTime(_def.UseTime,PlayerStats.Of(_p).TileSpeed);
            TileSounds.PlaceTile(_p.room,new Vector2(tx*20,ty*20),1);
        }

        private bool ShapeBlock(Room room,int sx,int sy)
        {
            if(_grid.IsProtected(sx,sy))return false;
            int j=_grid.Height-1-sy;
            var o=_grid.Solid(sx,sy)?null:Stations.At(room,sx,j);
            if(o!=null && SmartCursor.PlatformTiles.Contains(o.Tile))
            {
                _toolTime=PlayerStats.Of(_p).ToolTime(_def);
                int first=PlatformAt(room,sx+1,sy+1)||PlatformAt(room,sx-1,sy-1)||(FlatSolid(sx+1,sy)&&!FlatSolid(sx-1,sy))?2:1;
                int next=o.Shape==FineGrid.Half?0:o.Shape==0?first:o.Shape==first?3-first:FineGrid.Half;
                if(!_poundRelease || next==FineGrid.Half && Stations.Supports(room,sx,j))return true;
                _poundRelease=false;
                o.Shape=next;_grid.Touch(sx>>1,sy>>1);
                return true;
            }
            if(!_grid.Solid(sx,sy) || !_grid.Placed.ContainsKey(_grid.SubIndex(sx,sy)) || Stations.Supports(room,sx,j))return false;
            int shape=_grid.ShapeAt(sx,sy),right=_grid.ShapeAt(sx+1,sy);
            bool flip=(FlatSolid(sx+1,sy)||right==1||right==3)&&!FlatSolid(sx-1,sy);
            int a=flip?2:1,b=flip?1:2;
            int[] cycle=FlatSolid(sx,sy+1)&&!FlatSolid(sx,sy-1)?new[]{FineGrid.Half,a+2,b+2,a,b}:new[]{FineGrid.Half,a,b,a+2,b+2};
            int to=shape==0?FineGrid.Half:0;
            for(int k=0;k<cycle.Length-1;k++)if(cycle[k]==shape)to=cycle[k+1];
            _toolTime=PlayerStats.Of(_p).ToolTime(_def);
            if(!_poundRelease)return true;
            _poundRelease=false;
            _grid.SetShape(sx,sy,to);
            return true;
        }
        private bool FlatSolid(int sx,int sy)=>_grid.Solid(sx,sy)&&_grid.ShapeAt(sx,sy)==0;
        private bool PlatformAt(Room room,int sx,int sy)
        {
            var o=_grid.Solid(sx,sy)?null:Stations.At(room,sx,_grid.Height-1-sy);
            return o!=null && SmartCursor.PlatformTiles.Contains(o.Tile);
        }
    }
}
