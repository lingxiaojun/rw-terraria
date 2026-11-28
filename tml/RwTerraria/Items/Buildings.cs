using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.Enums;
using Terraria.GameContent;
using Terraria.GameContent.ObjectInteractions;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ObjectData;

namespace RwTerraria.Items
{
    internal sealed class BuildingSpec
    {
        internal string Key,Art,Role;internal int Id,W,H,Tile;
        private static Dictionary<string,BuildingSpec> _all;
        internal static IEnumerable<BuildingSpec> All(Mod mod)
        {
            if(_all==null)
            {
                _all=new();
                foreach(var (key,e) in ItemData.All(mod))
                    if(e.TryGetProperty("building",out JsonElement b))
                        _all[key]=new BuildingSpec{Key=key,Id=e.GetProperty("id").GetInt32(),Art=b.GetProperty("art").GetString(),Role=b.GetProperty("role").GetString(),W=b.GetProperty("w").GetInt32(),H=b.GetProperty("h").GetInt32(),Tile=b.GetProperty("tile").GetInt32()};
            }
            return _all.Values;
        }
        internal static BuildingSpec Get(Mod mod,string key){All(mod);return _all[key];}
        internal static void Clear(){_all=null;ItemData.Clear();}
    }
    public abstract class BuildingItem():RwItem
    {
        protected override string Sprite=>"building_"+BuildingSpec.Get(Mod,Name).Art;
        public override void SetDefaults()
        {
            var s=BuildingSpec.Get(Mod,Name);base.SetDefaults();Item.value=0;Item.placeStyle=0;
            if(s.Role=="material"){Item.createTile=-1;Item.createWall=-1;Item.useStyle=ItemUseStyleID.None;Item.consumable=false;Item.material=true;Item.maxStack=9999;return;}
            Item.useStyle=ItemUseStyleID.Swing;Item.useAnimation=15;Item.useTime=10;Item.autoReuse=true;Item.useTurn=true;Item.consumable=true;Item.maxStack=9999;
            Item.createTile=s.Role=="wall"?-1:Mod.Find<ModTile>(Name+"Tile").Type;
            Item.createWall=s.Role=="wall"?Mod.Find<ModWall>(Name+"Wall").Type:-1;
            if(s.Role=="light")Item.holdStyle=ItemHoldStyleID.None;
        }
        public override void HoldItem(Player player)
        {if(Carried)Lighting.AddLight(player.Center+new Vector2(10f*player.direction,-5f),new Vector3(1f,.75f,.42f));}
        public override bool Carried=>BuildingSpec.Get(Mod,Name).Role=="light";
    }
    public abstract class BuildingWall(string key):ModWall
    {
        public override string Texture=>"RwTerraria/Assets/building_"+BuildingSpec.Get(Mod,key).Art+"_wall";
        public override void SetStaticDefaults(){Main.wallHouse[Type]=key!="MetalRailing";DustType=key.Contains("Metal")?DustID.Iron:DustID.Stone;AddMapEntry(new Color(100,110,118));}
    }
    public abstract class BuildingTile(string key,bool openDoor=false):ModTile
    {
        private BuildingSpec Spec=>BuildingSpec.Get(Mod,key);
        public override string Texture=>"RwTerraria/Assets/building_"+Spec.Art+(openDoor?"_open_tiles":"_tiles");
        public override void SetStaticDefaults()
        {
            var s=Spec;DustType=s.Key.Contains("Metal")?DustID.Iron:DustID.Stone;HitSound=SoundID.Tink;AddMapEntry(new Color(122,128,134),Language.GetText("Mods.RwTerraria.item."+s.Id));
            RegisterItemDrop(Mod.Find<ModItem>(key).Type);
            if(s.Role=="block"){Main.tileSolid[Type]=true;Main.tileBlockLight[Type]=true;return;}
            Main.tileFrameImportant[Type]=true;Main.tileNoAttach[Type]=true;AdjTiles=s.Tile>=0?[s.Tile]:[];
            if(s.Role=="door")
            {
                Main.tileSolid[Type]=!openDoor;TileID.Sets.NotReallySolid[Type]=!openDoor;TileID.Sets.HousingWalls[Type]=openDoor;
                AddToArray(ref TileID.Sets.RoomNeeds.CountsAsDoor);
                if(!openDoor)
                {
                    TileID.Sets.OpenDoorID[Type]=Mod.Find<ModTile>(key+"OpenTile").Type;
                    TileObjectData.newTile.CopyFrom(TileObjectData.GetTileData(TileID.ClosedDoor,0));TileObjectData.addTile(Type);return;
                }
                TileID.Sets.CloseDoorID[Type]=Mod.Find<ModTile>(key+"Tile").Type;
                TileObjectData.newTile.CopyFrom(TileObjectData.Style2xX);TileObjectData.newTile.Width=2;TileObjectData.newTile.Height=3;TileObjectData.newTile.Origin=new Point16(0,0);
                TileObjectData.newTile.CoordinateHeights=[16,16,16];TileObjectData.newTile.AnchorTop=new AnchorData(AnchorType.SolidTile,1,0);TileObjectData.newTile.AnchorBottom=new AnchorData(AnchorType.SolidTile,1,0);
                TileObjectData.newTile.StyleHorizontal=true;TileObjectData.newTile.StyleMultiplier=2;
                TileObjectData.newAlternate.CopyFrom(TileObjectData.newTile);TileObjectData.newAlternate.Origin=new Point16(1,0);TileObjectData.newAlternate.AnchorTop=new AnchorData(AnchorType.SolidTile,1,1);TileObjectData.newAlternate.AnchorBottom=new AnchorData(AnchorType.SolidTile,1,1);TileObjectData.addAlternate(1);
                TileObjectData.addTile(Type);return;
            }
            TileObjectData.newTile.CopyFrom(TileObjectData.Style1x1);
            TileObjectData.newTile.Width=s.W;TileObjectData.newTile.Height=s.H;TileObjectData.newTile.Origin=new Point16(0,s.H-1);TileObjectData.newTile.CoordinateHeights=Enumerable.Repeat(16,s.H).ToArray();
            TileObjectData.newTile.StyleHorizontal=true;TileObjectData.newTile.CoordinatePadding=2;
            TileObjectData.newTile.AnchorBottom=new AnchorData(AnchorType.SolidTile|AnchorType.SolidWithTop|AnchorType.SolidSide,s.W,0);
            if(s.Role=="platform")
            {
                Main.tileSolid[Type]=true;Main.tileSolidTop[Type]=true;Main.tileTable[Type]=true;TileID.Sets.Platforms[Type]=true;
                TileObjectData.newTile.AnchorBottom=AnchorData.Empty;TileObjectData.newTile.StyleMultiplier=27;TileObjectData.newTile.StyleWrapLimit=27;TileObjectData.newTile.UsesCustomCanPlace=false;
                AddToArray(ref TileID.Sets.RoomNeeds.CountsAsDoor);
            }
            if(s.Role=="rod"){TileObjectData.newTile.AnchorBottom=AnchorData.Empty;Main.tileRope[Type]=true;}
            if(s.Role=="container")
            {
                Main.tileContainer[Type]=true;TileID.Sets.BasicChest[Type]=s.Key!="MetalDresser";TileID.Sets.BasicDresser[Type]=s.Key=="MetalDresser";TileID.Sets.IsAContainer[Type]=true;
                TileObjectData.newTile.HookCheckIfCanPlace=new PlacementHook(Chest.FindEmptyChest,-1,0,true);
                TileObjectData.newTile.HookPostPlaceMyPlayer=new PlacementHook(Chest.AfterPlacement_Hook,-1,0,false);
            }
            if(s.Role=="light")
            {
                Main.tileLighted[Type]=true;AddToArray(ref TileID.Sets.RoomNeeds.CountsAsTorch);
                TileObjectData.newTile.StyleMultiplier=5;
                TileObjectData.newAlternate.CopyFrom(TileObjectData.newTile);TileObjectData.newAlternate.AnchorBottom=AnchorData.Empty;TileObjectData.newAlternate.AnchorTop=new AnchorData(AnchorType.SolidTile,1,0);TileObjectData.addAlternate(1);
                TileObjectData.newAlternate.CopyFrom(TileObjectData.newTile);TileObjectData.newAlternate.AnchorBottom=AnchorData.Empty;TileObjectData.newAlternate.AnchorLeft=new AnchorData(AnchorType.SolidTile|AnchorType.SolidSide,1,0);TileObjectData.addAlternate(2);
                TileObjectData.newAlternate.CopyFrom(TileObjectData.newTile);TileObjectData.newAlternate.AnchorBottom=AnchorData.Empty;TileObjectData.newAlternate.AnchorRight=new AnchorData(AnchorType.SolidTile|AnchorType.SolidSide,1,0);TileObjectData.addAlternate(3);
                TileObjectData.newAlternate.CopyFrom(TileObjectData.newTile);TileObjectData.newAlternate.AnchorBottom=AnchorData.Empty;TileObjectData.newAlternate.AnchorWall=true;TileObjectData.addAlternate(4);
            }
            if(s.Role=="chair"||s.Role=="bed")
            {
                AddToArray(ref TileID.Sets.RoomNeeds.CountsAsChair);
                if(s.Role=="chair"){TileID.Sets.CanBeSatOnForPlayers[Type]=true;TileID.Sets.CanBeSatOnForNPCs[Type]=true;}
                else {TileID.Sets.CanBeSleptIn[Type]=true;TileID.Sets.IsValidSpawnPoint[Type]=true;}
            }
            if(s.Role=="sign")Main.tileSign[Type]=true;
            if(s.Tile>=0&&Main.tileTable[s.Tile]){Main.tileTable[Type]=true;AddToArray(ref TileID.Sets.RoomNeeds.CountsAsTable);}
            TileObjectData.addTile(Type);
        }
        public override void ModifyLight(int i,int j,ref float r,ref float g,ref float b)
        {if(Spec.Role=="light"){float f=.97f+.03f*(float)Math.Sin(Main.GlobalTimeWrappedHourly*7.85+i);r=f;g=.75f*f;b=.42f*f;}}
        private Point16 Origin(int i,int j){Tile t=Main.tile[i,j];return new Point16(i-t.TileFrameX/18%Spec.W,j-t.TileFrameY/18%Spec.H);}
        public override bool CanKillTile(int i,int j,ref bool blockDamaged){var o=Origin(i,j);return Spec.Role!="container"||Chest.CanDestroyChest(o.X,o.Y);}
        public override void KillMultiTile(int i,int j,int frameX,int frameY){if(Spec.Role=="container")Chest.DestroyChest(i,j);}
        public override LocalizedText DefaultContainerName(int frameX,int frameY)=>Language.GetText("Mods.RwTerraria.item."+Spec.Id);
        public override bool HasSmartInteract(int i,int j,SmartInteractScanSettings settings)=>Spec.Role is "container" or "sign" or "chair" or "bed" or "door";
        public override bool RightClick(int i,int j)
        {
            var p=Main.LocalPlayer;var o=Origin(i,j);
            if(Spec.Role=="container")
            {
                if(key=="MetalDresser"&&j>o.Y)
                {
                    Main.playerInventory=false;p.chest=-1;p.CloseSign();p.SetTalkNPC(-1);Main.npcChatText="";
                    Main.interactedDresserTopLeftX=o.X;Main.interactedDresserTopLeftY=o.Y;Main.OpenClothesWindow();Recipe.FindRecipes();return true;
                }
                Main.CancelClothesWindow(true);p.CloseSign();p.SetTalkNPC(-1);Main.npcChatText="";
                if(p.chest>=0&&p.chestX==o.X&&p.chestY==o.Y){p.chest=-1;Recipe.FindRecipes();return true;}
                if(Main.netMode==NetmodeID.MultiplayerClient){NetMessage.SendData(MessageID.RequestChestOpen,number:o.X,number2:o.Y);return true;}
                int chest=Chest.FindChest(o.X,o.Y);if(chest>=0){p.OpenChest(o.X,o.Y,chest);Main.playerInventory=true;Recipe.FindRecipes();}return true;
            }
            if(Spec.Role=="sign"){if(Main.netMode==NetmodeID.MultiplayerClient){NetMessage.SendData(MessageID.RequestReadSign,number:o.X,number2:o.Y);return true;}int sign=Sign.ReadSign(o.X,o.Y);if(sign>=0){p.SetTalkNPC(-1);p.sign=sign;Main.npcChatText=Main.sign[sign].text;Main.editSign=true;}return true;}
            if(Spec.Role=="chair"){p.sitting.SitDown(p,i,j);return true;}
            if(Spec.Role=="bed")
            {
                if(i<o.X+2){if(p.IsWithinSnappngRangeToTile(i,j,PlayerSleepingHelper.BedSleepingMaxDistance))p.sleeping.StartSleeping(p,i,j);}
                else
                {
                    int x=o.X+2,y=o.Y+2;p.FindSpawn();
                    if(p.SpawnX==x&&p.SpawnY==y){p.RemoveSpawn();Main.NewText(Language.GetTextValue("Game.SpawnPointRemoved"),255,240,20);}
                    else if(Player.CheckSpawn(x,y)){p.ChangeSpawn(x,y);Main.NewText(Language.GetTextValue("Game.SpawnPointSet"),255,240,20);}
                }
                return true;
            }
            return false;
        }
        public override void ModifySittingTargetInfo(int i,int j,ref TileRestingInfo info)
        {var o=Origin(i,j);info.AnchorTilePosition=new Point(o.X+Spec.W/2,o.Y+Spec.H-1);info.TargetDirection=info.RestingEntity.direction;}
        public override void ModifySleepingTargetInfo(int i,int j,ref TileRestingInfo info)
        {var o=Origin(i,j);info.AnchorTilePosition=new Point(o.X+Spec.W/2,o.Y+Spec.H-1);info.TargetDirection=info.RestingEntity.direction;}
    }
    public class Masonry():BuildingItem();
    public class Scrap():BuildingItem();
    public class Concrete():BuildingItem();
    public class ConcreteTile():BuildingTile("Concrete");
    public class MetalBlock():BuildingItem();
    public class MetalBlockTile():BuildingTile("MetalBlock");
    public class Brick():BuildingItem();
    public class BrickTile():BuildingTile("Brick");
    public class ConcreteWall():BuildingItem();
    public class ConcreteWallWall():BuildingWall("ConcreteWall");
    public class BrickWall():BuildingItem();
    public class BrickWallWall():BuildingWall("BrickWall");
    public class MetalWall():BuildingItem();
    public class MetalWallWall():BuildingWall("MetalWall");
    public class StonePlatform():BuildingItem();
    public class StonePlatformTile():BuildingTile("StonePlatform");
    public class MetalPlatform():BuildingItem();
    public class MetalPlatformTile():BuildingTile("MetalPlatform");
    public class MetalRod():BuildingItem();
    public class MetalRodTile():BuildingTile("MetalRod");
    public class MetalRailing():BuildingItem();
    public class MetalRailingWall():BuildingWall("MetalRailing");
    public class GelLantern():BuildingItem();
    public class GelLanternTile():BuildingTile("GelLantern");
    public class StoneFrameDoor():BuildingItem();
    public class StoneFrameDoorTile():BuildingTile("StoneFrameDoor");
    public class StoneFrameDoorOpenTile():BuildingTile("StoneFrameDoor",true);
    public class MetalDoor():BuildingItem();
    public class MetalDoorTile():BuildingTile("MetalDoor");
    public class MetalDoorOpenTile():BuildingTile("MetalDoor",true);
    public class StoneChair():BuildingItem();
    public class StoneChairTile():BuildingTile("StoneChair");
    public class MetalChair():BuildingItem();
    public class MetalChairTile():BuildingTile("MetalChair");
    public class StoneTable():BuildingItem();
    public class StoneTableTile():BuildingTile("StoneTable");
    public class MetalTable():BuildingItem();
    public class MetalTableTile():BuildingTile("MetalTable");
    public class StoneStorage():BuildingItem();
    public class StoneStorageTile():BuildingTile("StoneStorage");
    public class MetalCabinet():BuildingItem();
    public class MetalCabinetTile():BuildingTile("MetalCabinet");
    public class StoneBed():BuildingItem();
    public class StoneBedTile():BuildingTile("StoneBed");
    public class MetalSign():BuildingItem();
    public class MetalSignTile():BuildingTile("MetalSign");
    public class StoneBench():BuildingItem();
    public class StoneBenchTile():BuildingTile("StoneBench");
    public class MetalDresser():BuildingItem();
    public class MetalDresserTile():BuildingTile("MetalDresser");
    public class MetalStool():BuildingItem();
    public class MetalStoolTile():BuildingTile("MetalStool");
    public class LongStoneTable():BuildingItem();
    public class LongStoneTableTile():BuildingTile("LongStoneTable");
    public class StoneBar():BuildingItem();
    public class StoneBarTile():BuildingTile("StoneBar");
    public class PaddedBench():BuildingItem();
    public class PaddedBenchTile():BuildingTile("PaddedBench");
    public class StonePicnic():BuildingItem();
    public class StonePicnicTile():BuildingTile("StonePicnic");
    public class ClothPicnic():BuildingItem();
    public class ClothPicnicTile():BuildingTile("ClothPicnic");
}
