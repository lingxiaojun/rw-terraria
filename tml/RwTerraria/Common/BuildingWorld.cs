using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // Patch only the revised base furniture frames; other Terraria furniture styles retain their own art.
    public class BuildingWorld:ModSystem
    {
        private readonly Dictionary<int,Asset<Texture2D>> _items=new();
        private readonly Dictionary<int,Color[]> _tiles=new();
        public override void PostSetupContent()
        {
            if(Main.dedServ)return;
            GraphicsThread(ApplyGraphics);
        }
        private static void GraphicsThread(Action action)
        {
            if(Program.IsMainThread){action();return;}
            Exception failure=null;
            Main.RunOnMainThread(()=>{try{action();}catch(Exception e){failure=e;}}).GetAwaiter().GetResult();
            if(failure!=null)throw new InvalidOperationException("Building texture update failed",failure);
        }
        private void ApplyGraphics()
        {
            var icons=new Dictionary<int,string>{{36,"workbench"},{33,"furnace"},{35,"anvil"},{332,"loom"},{345,"cooking_stove"},{348,"waste_bin"},{336,"metal_bathtub"},{358,"metal_toilet"}};
            foreach(int id in new[]{3509,3505,1,7,3515,3511,3521,3517})icons[id]="tool_"+id;
            foreach(var kv in icons){_items[kv.Key]=TextureAssets.Item[kv.Key];TextureAssets.Item[kv.Key]=ModContent.Request<Texture2D>("RwTerraria/Assets/building_"+kv.Value,AssetRequestMode.ImmediateLoad);}
            foreach(int id in new[]{18,17,16,86,96})
            {
                Main.instance.LoadTiles(id);Texture2D target=TextureAssets.Tile[id].Value;
                var original=new Color[target.Width*target.Height];target.GetData(original);_tiles[id]=(Color[])original.Clone();
                Texture2D art=ModContent.Request<Texture2D>("RwTerraria/Assets/building_native_"+id+"_tiles",AssetRequestMode.ImmediateLoad).Value;
                var pixels=new Color[art.Width*art.Height];art.GetData(pixels);
                for(int y=0;y<art.Height&&y<target.Height;y++)for(int x=0;x<art.Width&&x<target.Width;x++)original[y*target.Width+x]=pixels[y*art.Width+x];
                target.SetData(original);
            }
        }
        public override void Unload()
        {
            if(!Main.dedServ)GraphicsThread(RestoreGraphics);
            RwTerraria.Items.BuildingSpec.Clear();
        }
        private void RestoreGraphics()
        {
            foreach(var kv in _items)TextureAssets.Item[kv.Key]=kv.Value;
            foreach(var kv in _tiles)if(TextureAssets.Tile[kv.Key].IsLoaded&&!TextureAssets.Tile[kv.Key].Value.IsDisposed)TextureAssets.Tile[kv.Key].Value.SetData(kv.Value);
            _items.Clear();_tiles.Clear();RwTerraria.Items.BuildingSpec.Clear();
        }
    }
    public class BuildingGlobalTile:GlobalTile
    {
        public override void ModifyLight(int i,int j,int type,ref float r,ref float g,ref float b)
        {if(type==96){r=1;g=.64f;b=.34f;}}
        public override void DrawEffects(int i,int j,int type,SpriteBatch batch,ref Terraria.DataStructures.TileDrawInfo info)
        {if(type==96&&Main.tile[i,j].TileFrameX<36&&Main.tile[i,j].TileFrameY<36)info.addFrY+=((int)(Main.GlobalTimeWrappedHourly*10)%4)*36;}
    }
}
