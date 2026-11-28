using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Items;
using Terraria;
using Terraria.Graphics.Capture;
using Terraria.ID;
using Terraria.IO;
using Terraria.ModLoader;
using Terraria.ObjectData;

namespace RwTerraria.Developer
{
    // Explicit command-line opt-in, isolated gallery world only. No hooks affect normal worlds.
    public class BuildingPreview:ModSystem
    {
        private readonly List<object> _placements=new();
        private int _ticks,_page,_capturePage,_readyTick;private bool _night,_finished;
        private string Output=>Program.LaunchParameters.TryGetValue("-building-preview",out string path)?Path.GetFullPath(path):null;
        private bool Enabled=>Output!=null;
        private int Left=>Main.spawnTileX-38;
        private int Floor=>Main.spawnTileY-10;
        private int Block=>ModContent.TileType<ConcreteTile>();
        private bool Gallery=>Enabled&&(Main.ActiveWorldFileData?.Name=="Building Gallery"||Main.worldName=="Building Gallery")&&Path.GetFullPath(Main.ActiveWorldFileData.Path).StartsWith(Output+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
        public override void PostSetupContent()
        {
            if(!Enabled||Main.dedServ||!Path.GetFullPath(Main.SavePath).StartsWith(Output+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return;
            var player=new Player{name="Building Review"};
            int slot=0;
            foreach(var spec in RwTerraria.Items.BuildingSpec.All(Mod))player.inventory[slot++]=new Item(Mod.Find<ModItem>(spec.Key).Type,99);
            var data=new PlayerFileData(Path.Combine(Main.PlayerPath,"Building_Review.plr"),false){Player=player,Metadata=FileMetadata.FromCurrentSettings(FileType.Player)};
            Directory.CreateDirectory(Main.PlayerPath);Player.SavePlayer(data,true);
        }
        private void Solid(int x,int y,int type){Tile t=Main.tile[x,y];t.ClearEverything();t.HasTile=true;t.TileType=(ushort)type;}
        private int ItemType(string name)=>int.TryParse(name,out int id)?id:Mod.Find<ModItem>(name).Type;
        private void Place(string name,int page,int slot,int row,int alternate=0,bool open=false)
        {
            int id=ItemType(name);var item=new Item(id);int tile=item.createTile;
            var d=TileObjectData.GetTileData(tile,item.placeStyle,alternate);
            int x=Left+page*84+slot*10+2,ground=Floor+row*11;
            if(d==null)throw new Exception("No placement data for "+name);
            int y=ground-d.Height;
            if(name.Contains("Door")||id==1859){Solid(x,y-1,Block);Solid(x,ground,Block);}
            if(alternate==1){Solid(x,y-1,Block);Main.tile[x,ground].ClearTile();}
            if(alternate==2){Solid(x-1,y,Block);Main.tile[x,ground].ClearTile();}
            if(alternate==3){Solid(x+1,y,Block);Main.tile[x,ground].ClearTile();}
            if(alternate==4){Main.tile[x,y].WallType=(ushort)ModContent.WallType<MetalWallWall>();Main.tile[x,ground].ClearTile();}
            bool ok=WorldGen.PlaceObject(x+d.Origin.X,y+d.Origin.Y,tile,true,item.placeStyle,alternate);
            if(open&&ok)ok=WorldGen.OpenDoor(x,y,1);
            _placements.Add(new{name,id,tile,x,y,w=d.Width,h=d.Height,alternate,open,frameX=Main.tile[x,y].TileFrameX,frameY=Main.tile[x,y].TileFrameY,ok});
            if(!ok)Mod.Logger.Warn("Building gallery failed to place "+name+" alt "+alternate);
        }
        public override void PostWorldGen()
        {
            if(!Gallery)return;
            _placements.Clear();
            for(int k=0;k<Main.chest.Length;k++)if(Main.chest[k] is Chest c && c.x>=Left-5 && c.x<Left+84*4 && c.y>=Floor-15 && c.y<Floor+17)Main.chest[k]=null;
            int left=Left,top=Floor-15;
            for(int x=left-5;x<left+84*4;x++)for(int y=top;y<Floor+17;y++){Main.tile[x,y].ClearEverything();}
            for(int page=0;page<4;page++)for(int x=left+page*84;x<left+page*84+78;x++)
                for(int row=0;row<2;row++)for(int dy=0;dy<2;dy++)Solid(x,Floor+row*11+dy,Block);
            string[][] pages={
                new[]{"36","33","35","332","345","GelLantern","1859","StoneStorage","MetalCabinet","MetalDresser","348","336","358","StoneBed"},
                new[]{"StoneFrameDoor","MetalDoor","StoneChair","MetalChair","StoneTable","MetalTable","MetalStool","StoneBench","LongStoneTable","StoneBar","PaddedBench","StonePicnic","ClothPicnic","MetalSign"}
            };
            for(int page=0;page<pages.Length;page++)for(int k=0;k<pages[page].Length;k++)Place(pages[page][k],page,k%7,k/7);
            for(int i=0;i<3;i++)
            {
                int x=Left+168+i*22+2;int tile=i==0?Block:i==1?ModContent.TileType<BrickTile>():ModContent.TileType<MetalBlockTile>();
                int wall=i==0?ModContent.WallType<ConcreteWallWall>():i==1?ModContent.WallType<BrickWallWall>():ModContent.WallType<MetalWallWall>();
                for(int xx=x;xx<x+13;xx++)for(int yy=Floor-7;yy<Floor;yy++){Main.tile[xx,yy].WallType=(ushort)wall;if(yy>Floor-3&&xx<x+5)Solid(xx,yy,tile);}
                int platform=i==2?ModContent.TileType<MetalPlatformTile>():ModContent.TileType<StonePlatformTile>();
                for(int step=0;step<7;step++){int px=x+step,py=Floor+10-step;WorldGen.PlaceTile(px,py,platform,true,true);if(step>0){var cell=Main.tile[px,py];cell.Slope=(SlopeType)2;WorldGen.SquareTileFrame(px,py);}}
            }
            Place("MetalRod",2,7,0);Place("StoneFrameDoor",3,0,0);Place("StoneFrameDoor",3,1,0,open:true);Place("MetalDoor",3,2,0);Place("MetalDoor",3,3,0,open:true);Place("1859",3,6,0);
            for(int mount=0;mount<5;mount++)Place("GelLantern",3,mount,1,mount);
            Place("MetalRod",3,5,1);
            for(int x=Left+252+64;x<Left+252+70;x++)for(int y=Floor+6;y<Floor+11;y++)Main.tile[x,y].WallType=(ushort)ModContent.WallType<MetalRailingWall>();
            Directory.CreateDirectory(Output);File.WriteAllText(Path.Combine(Output,"placements.json"),JsonSerializer.Serialize(_placements,new JsonSerializerOptions{WriteIndented=true}));
            AuditRecipes();
        }
        private void AuditRecipes()
        {
            var rows=new List<object>();
            foreach(var spec in RwTerraria.Items.BuildingSpec.All(Mod))
            {
                string key=spec.Key;int type=Mod.Find<ModItem>(key).Type;
                var recipes=Main.recipe.Take(Recipe.numRecipes).Where(r=>!r.Disabled&&r.createItem.type==type).Select(r=>new{stack=r.createItem.stack,ingredients=r.requiredItem.Select(i=>new{type=i.type,name=i.Name,stack=i.stack}),tiles=r.requiredTile}).ToArray();
                rows.Add(new{key,type,recipes});
            }
            File.WriteAllText(Path.Combine(Output,"tml-recipes.json"),JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
            using var changes=JsonDocument.Parse(Mod.GetFileBytes("Data/recipes.json"));var audit=new List<object>();
            foreach(string action in new[]{"add","edit"})foreach(var entry in changes.RootElement.GetProperty(action).EnumerateArray())
            {
                string name=entry.GetProperty("item").GetString();bool available=RwTerraria.Common.RwRecipes.Find(name,out int type);
                var req=entry.GetProperty("req").EnumerateArray().Select(q=>{bool found=RwTerraria.Common.RwRecipes.Find(q[0].GetString(),out int id);return(id,amount:q[1].GetInt32(),found);}).ToArray();
                bool inputs=req.All(q=>q.found);int count=entry.TryGetProperty("stack",out var n)?n.GetInt32():1;
                int station=entry.TryGetProperty("tile",out var t)?t.GetInt32():-1;
                int exact=available&&inputs?Main.recipe.Take(Recipe.numRecipes).Count(r=>!r.Disabled&&r.createItem.type==type&&r.createItem.stack==count&&r.requiredItem.Count==req.Length&&req.All(q=>r.requiredItem.Any(i=>i.type==q.id&&i.stack==q.amount))&&(station<0?r.requiredTile.Count==0:r.requiredTile.Contains(station))):0;
                int equivalent=name=="rw:InkSac"?Main.recipe.Take(Recipe.numRecipes).Count(r=>!r.Disabled&&r.createItem.type==type&&r.requiredItem.Count==1&&r.requiredItem[0].type==ItemID.BlackInk&&r.requiredItem[0].stack==1):0;
                audit.Add(new{action,name,available,inputs,matchingActiveRecipes=exact,matchingNativeReplacementRecipes=equivalent});
            }
            File.WriteAllText(Path.Combine(Output,"tml-all-recipe-changes.json"),JsonSerializer.Serialize(audit,new JsonSerializerOptions{WriteIndented=true}));
        }
        public override void OnWorldLoad(){_ticks=0;_page=0;_capturePage=0;_readyTick=240;_night=false;_finished=false;if(Gallery)AuditRecipes();}
        public override void PostUpdateWorld()
        {
            if(!Gallery||Main.dedServ)return;
            _ticks++;if(_ticks==1)PostWorldGen();Main.dayTime=!_night;Main.time=_night?18000:27000;Main.raining=false;Main.rainTime=0;
            foreach(var npc in Main.npc)npc.active=false;
            var player=Main.LocalPlayer;player.statLife=player.statLifeMax2;player.immune=true;player.immuneTime=120;
            player.position=new Vector2((Left+_page*84+37)*16,(Floor+13)*16-player.height);player.velocity=Vector2.Zero;
            Main.hideUI=true;
            if(CaptureManager.Instance.IsCapturing)return;
            if(_capturePage>=8){if(!_finished){File.WriteAllText(Path.Combine(Output,"capture-complete.json"),JsonSerializer.Serialize(new{pages=8,placements=_placements.Count}));_finished=true;}return;}
            int page=_capturePage%4;bool night=_capturePage>=4;
            if(page!=_page||night!=_night){_page=page;_night=night;_readyTick=_ticks+120;return;}
            if(_ticks>=_readyTick)CapturePage();
        }
        private void CapturePage()
        {
            if(_capturePage>=8)return;
            CaptureManager.Instance.Capture(new CaptureSettings{Area=new Rectangle(Left+_page*84-1,Floor-11,79,26),OutputName="building-gallery-"+(_night?"night-":"day-")+_page,UseScaling=false,CaptureEntities=true,CaptureBackground=true});_capturePage++;
        }
        public override void ModifyScreenPosition(){if(Gallery&&!Main.dedServ)Main.screenPosition=new Vector2((Left+_page*84+38)*16-Main.screenWidth/2,(Floor+1)*16-Main.screenHeight/2);}
    }
}
