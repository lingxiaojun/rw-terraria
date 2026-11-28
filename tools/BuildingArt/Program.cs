using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using System.Text.Json;

string target=Path.GetFullPath(args.Length>0?args[0]:"local/BuildingArt/export");Directory.CreateDirectory(target);
var index=new List<object>();
var names = new string[] {
            "masonry", "scrap", "iron", "spear", "concrete_block", "brick_block", "metal_block",
            "stone_wall", "metal_wall", "stone_platform", "metal_platform", "metal_rod", "metal_railing",
            "workbench", "furnace", "anvil", "loom", "cooking_stove", "gel_lantern",
            "stone_chair", "metal_chair", "stone_table", "metal_table", "stone_chest", "metal_cabinet",
            "stone_door", "metal_door", "stone_bed", "stone_bench", "metal_sign", "metal_stool", "padded_bench",
            "gel_lantern_ceiling", "gel_lantern_left", "gel_lantern_right",
            "stone_door_open_right", "stone_door_open_left", "metal_door_open_right", "metal_door_open_left",
            "concrete_wall", "metal_dresser", "long_stone_table", "stone_bar", "stone_picnic", "cloth_picnic",
            "waste_bin", "metal_bathtub", "metal_toilet", "heart_lantern"
        };
foreach(string name in names)
{
 var t=BuildingArt.Texture(name);var pixels=t.GetPixels32();var rgba=new byte[pixels.Length*4];
 for(int i=0;i<pixels.Length;i++){rgba[i*4]=pixels[i].r;rgba[i*4+1]=pixels[i].g;rgba[i*4+2]=pixels[i].b;rgba[i*4+3]=pixels[i].a;}
 File.WriteAllBytes(Path.Combine(target,"building_"+name+".rgba"),rgba);index.Add(new{name="building_"+name,width=t.width,height=t.height,flip=true});
}
if(args.Length>1)
foreach(int id in new[]{3509,3505,1,7,3515,3511,3521,3517,1859})
{
 var t=XnbReader.ReadTexture(Path.Combine(args[1],"Images","Item_"+id+".xnb"));
 File.WriteAllBytes(Path.Combine(target,"reference_"+id+".rgba"),t.ToStraightAlpha());index.Add(new{name="reference_"+id,width=t.Width,height=t.Height,flip=false});
}
if(args.Length>1)
foreach(int id in new[]{1,38,19,10,11,15,14,21,18,17,16,86,96,79,55,89,88,487})
{
 var t=XnbReader.ReadTexture(Path.Combine(args[1],"Images","Tiles_"+id+".xnb"));
 File.WriteAllBytes(Path.Combine(target,"tile_reference_"+id+".rgba"),t.ToStraightAlpha());index.Add(new{name="tile_reference_"+id,width=t.Width,height=t.Height,flip=false});
}
foreach(string name in (args.Length>1 ? new[]{"Tiles_273","Tiles_325","Wall_5","Wall_147","Wall_167"}.Concat(args.Skip(2)).Distinct() : Array.Empty<string>()))
{
 if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"^(Tiles|Wall)_\d+$"))throw new ArgumentException("Invalid native image name");
 var t=XnbReader.ReadTexture(Path.Combine(args[1],"Images",name+".xnb"));
 File.WriteAllBytes(Path.Combine(target,"native_"+name+".rgba"),t.ToStraightAlpha());index.Add(new{name="native_"+name,width=t.Width,height=t.Height,flip=false});
}
File.WriteAllText(Path.Combine(target,"index.json"),JsonSerializer.Serialize(index));Console.WriteLine("Exported "+index.Count+" native art/reference frames");

namespace UnityEngine
{
 public struct Color32 { public byte r,g,b,a;public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;} }
 public struct Vector2Int {public int x,y;public Vector2Int(int x,int y){this.x=x;this.y=y;} }
 public enum TextureFormat { RGBA32 }
 public enum FilterMode { Point }
 public class Texture2D
 {
  public int width,height;public FilterMode filterMode;private Color32[] data;
  public Texture2D(int w,int h,TextureFormat format,bool mip){width=w;height=h;}
  public void SetPixels32(Color32[] p){data=p;} public Color32[] GetPixels32()=>data;public void Apply(){}
 }
 public static class Mathf
 {
  public const float PI=(float)Math.PI;
  public static int RoundToInt(float f)=>(int)MathF.Round(f);
  public static float Lerp(float a,float b,float t)=>a+(b-a)*t;
  public static float Sin(float f)=>MathF.Sin(f);public static float Cos(float f)=>MathF.Cos(f);
 }
}
