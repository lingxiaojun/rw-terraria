using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.City
{
    // 玩家放的方块、墙、平台和家具的画法，颜色交给房间调色板。
    internal static class PlacedLook
    {
        private enum Family { Wood, Stone, Brick, Metal }

        private const float OriginalShare = 0.3f;

        // 每类只用窄窄几层：跨很多层时深处雾重，亮度相近的两层在屏幕上一黑一白。
        private const int BlockFrom = 0, BlockTo = 4, FurnitureFrom = 3, FurnitureTo = 6, WallFrom = 10, WallTo = 14;

        // dim=false 时阴影里不整体压暗，免得家具和身后变暗的墙糊成一片
        // wall 一律不受光：泰拉墙会探出自己那格几像素，不能按像素所在格判
        private static Color32 Ink(LevelSnapshot s, int lum, int rx, int ry, int d0, int d1, bool dim = true, bool wall = false)
        {
            bool lit = !wall && s.PlacedLit(rx, ry);
            int value = Mathf.Clamp(lum, 0, 255);
            byte[] lut = s.Codes?.Span(d0, d1, lit, dim);
            return lut == null ? LevelPixel.Encode(d0 + (255 - value) * (d1 - d0) / 255, value < 64 ? 0 : value < 180 ? 1 : 2, lit) : new Color32(lut[value], 0, 0, 255);
        }

        private static readonly Dictionary<int, Family> Blocks = new Dictionary<int, Family>(), Walls = new Dictionary<int, Family>();
        private static Dictionary<int, string> _wallNames;

        private static Family FromName(string name)
        {
            if (name == null) return Family.Stone;
            if (name.IndexOf("wood", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.Contains("Mahogany") || name.Contains("Bamboo") || name.Contains("Cactus")) return Family.Wood;
            if (name.Contains("Brick") || name.Contains("Tile")) return Family.Brick;
            if (name.Contains("Bar") || name.Contains("Ore") || name.Contains("Plating") || name.Contains("Metal")) return Family.Metal;
            return Family.Stone;
        }

        private static Family OfBlock(int tile)
        {
            if (!Blocks.TryGetValue(tile, out Family f)) Blocks[tile] = f = FromName(ItemDef.Get(ItemDef.ItemForTile(tile))?.NameKey);
            return f;
        }

        internal static bool IsWood(int tile) => OfBlock(tile) == Family.Wood;

        private static Family OfWall(int wall)
        {
            if (Walls.TryGetValue(wall, out Family f)) return f;
            if (_wallNames == null)
            {
                _wallNames = new Dictionary<int, string>();
                foreach (ItemDef d in ItemDef.Each())
                    if (d.CreateWall >= 0 && !_wallNames.ContainsKey(d.CreateWall)) _wallNames[d.CreateWall] = d.NameKey;
            }
            _wallNames.TryGetValue(wall, out string name);
            return Walls[wall] = FromName(name);
        }

        private static int H(int a, int b, int salt) => LevelPixel.Hash(a, b, salt);
        private static int Floor(int v, int d) => v >= 0 ? v / d : (v - d + 1) / d;
        private static int Mod(int v, int d) => (v % d + d) % d;

        // 新造的石、砖、金属面不取原画小样：逐像素颗粒会在调色板相邻两档间跳成亮点
        private const int BevelLum = 45;

        private static int Face(Family f, int rx, int ry, Vector2 light)
        {
            switch (f)
            {
                case Family.Wood:
                {
                    int row = Floor(ry, 10), x = rx + H(row, 3, 70) % 30;
                    if (Mod(ry, 10) == 0 || Mod(x, 30) == 0) return 0;
                    return Swatches.Lum("wood", H(row, Floor(x, 30), 71), x, ry) + Bevel(Mod(x, 30), Mod(ry, 10), 30, 10, light);
                }
                case Family.Brick:
                {
                    int row = Floor(ry, 5), x = rx + row % 2 * 5;
                    if (Mod(ry, 5) == 0 || Mod(x, 10) == 0) return 10;
                    return 96 + H(row, Floor(x, 10), 73) % 40 + Bevel(Mod(x, 10), Mod(ry, 5), 10, 5, light);
                }
                case Family.Metal:
                {
                    int lx = Mod(rx, 20), ly = Mod(ry, 20);
                    if (lx == 0 || ly == 0) return 20;
                    if ((lx == 3 || lx == 17) && (ly == 3 || ly == 17)) return 150;
                    return 75 + H(Floor(rx, 20), Floor(ry, 20), 74) % 45 + Bevel(lx, ly, 20, 20, light);
                }
                default:
                {
                    int x = rx + H(Floor(ry, 7), 1, 75) % 9, cx = Floor(x, 9), cy = Floor(ry, 7);
                    if (Mod(x, 9) == 0 || Mod(ry, 7) == 0) return 40;
                    return 94 + H(cx, cy, 77) % 50 + Bevel(Mod(x, 9), Mod(ry, 7), 9, 7, light);
                }
            }
        }

        // lx、ly 为块内位置（0 是接缝，y 向上）
        private static int Bevel(int lx, int ly, int w, int h, Vector2 light)
        {
            float n = (lx == 1 ? -light.x : lx == w - 1 ? light.x : 0f) + (ly == 1 ? -light.y : ly == h - 1 ? light.y : 0f);
            return n > 0.2f ? BevelLum : n < -0.2f ? -BevelLum : 0;
        }

        private const int AoReach = 8;
        private static int Occluded(FineGrid g, int rx, int ry, int lum)
        {
            int solid = 0, n = 0;
            for (int dy = -AoReach; dy <= AoReach; dy += 4)
                for (int dx = -AoReach; dx <= AoReach; dx += 4, n++)
                    if (g.PixelSolid(rx + dx, ry + dy)) solid++;
            return Mathf.RoundToInt(lum * (1f - 0.6f * solid / n));
        }

        internal static Color32 Block(LevelSnapshot s, int tile, byte original, int rx, int ry, Color32 under) =>
            Ink(s, Mathf.RoundToInt(Mathf.Lerp(Face(OfBlock(tile), rx, ry, LevelSnapshot.ToLight(s.Room)), original, OriginalShare)), rx, ry, BlockFrom, BlockTo);

        internal static Color32 Wall(LevelSnapshot s, int wall, int rx, int ry, Color32 under)
        {
            Family f = OfWall(wall);
            int lum;
            if (f == Family.Wood)
            {
                int column = Floor(rx, 11);
                lum = Mod(rx, 11) == 0 ? 0 : Swatches.Lum("wood", H(column, 4, 78), ry + column * 7, rx);
            }
            // 墙不做砖边起伏：起伏一跨调色组分界就成一道道别色的线
            else lum = Face(f, rx, ry, Vector2.zero);
            return Ink(s, Occluded(FineGrid.For(s.Room), rx, ry, lum / 2), rx, ry, WallFrom, WallTo, wall: true);
        }

        internal static bool Baked(Items.PlacedObject o) => o.Tile == 19 || BuildingItems.ArtFor(o) != null;

        internal static Color32 Furniture(FineGrid g, LevelSnapshot s, int rx, int ry, Color32 under)
        {
            if (!FurnitureGrid.TryGet(g, out FurnitureGrid f) || f.Objects.Count == 0) return under;
            int sx = Floor(rx, 10), sy = Floor(ry, 10);
            Items.PlacedObject known=f.At(sx,g.Height-1-sy);
            if(known==null||known.Tile==PlatformTile)return PlatformPixel(g,f,s,rx,ry,under);
            string art=BuildingItems.ArtFor(known);
            if(art!=null)
            {
                int x=rx-known.X*10,y=ry-(g.Height-known.Y-known.H)*10;
                if(BuildingItems.ArtMirrored(known))x=known.W*10-1-x;
                Color32 pixel=BuildingArt.Pixel(art,x,y);
                if(pixel.a<128)return Outline(art,x,y)?Ink(s,OutlineLum,rx,ry,FurnitureFrom,FurnitureTo,dim:false):under;
                // 发光处放在后层，中景里 FurnitureGlow 的火光才透得出来
                if(FurnitureGlow.IsEmissive(pixel))return Structures.RearPixel(s,28,s.PlacedLit(rx,ry));
                int shade=Mathf.RoundToInt(pixel.r*.3f+pixel.g*.59f+pixel.b*.11f)+Rim(art,x,y,BuildingItems.ArtMirrored(known),LevelSnapshot.ToLight(s.Room));
                bool door=known.Tile==10 || known.Tile==11;
                return Ink(s,shade,rx,ry,door?5:FurnitureFrom,door?13:FurnitureTo,dim:false);
            }
            return under;
        }

        // 平台按泰拉的帧规则画：i、j 为泰拉格（小格，y 向下），帧 16px 缩到 10px。
        private const int PlatformTile = 19;
        private static readonly Dictionary<string, Texture2D> PlatformSheets = new Dictionary<string, Texture2D>();

        private static Color32 PlatformPixel(FineGrid g, FurnitureGrid f, LevelSnapshot s, int rx, int ry, Color32 under)
        {
            int i = Floor(rx, 10), j = g.Height - 1 - Floor(ry, 10), lx = Mod(rx, 10), yd = 9 - Mod(ry, 10);
            Items.PlacedObject o = Plat(f, i, j), up = Plat(f, i, j - 1);
            Color32 c = default;
            if (o != null)
            {
                int y = o.Shape == FineGrid.Half ? yd - 5 : yd;
                if (y >= 0) c = SheetPixel(o, PlatformFrame(g, f, i, j, o), lx, y);
            }
            else if (up != null && FootFrame(g, f, i, j - 1, out int foot)) c = SheetPixel(up, foot, lx, yd);
            return c.a < 128 ? under : Ink(s, Mathf.RoundToInt(c.r * .3f + c.g * .59f + c.b * .11f), rx, ry, FurnitureFrom, FurnitureTo, dim: false);
        }

        private static Color32 SheetPixel(Items.PlacedObject o, int frameX, int lx, int yd)
        {
            string art = BuildingItems.ArtFor(o) ?? "stone_platform";
            if (!PlatformSheets.TryGetValue(art, out Texture2D t)) PlatformSheets[art] = t = Core.Textures.Load(BuildingItems.Asset(art + "_tiles"));
            return t == null ? default : (Color32)t.GetPixel(frameX + lx * 16 / 10, t.height - 1 - yd * 16 / 10);
        }

        private static Items.PlacedObject Plat(FurnitureGrid f, int i, int j) { Items.PlacedObject o = f.At(i, j); return o?.Tile == PlatformTile ? o : null; }
        private static bool Block(FineGrid g, int i, int j) => i >= 0 && j >= 0 && i < g.Width && j < g.Height && g.Solid(i, g.Height - 1 - j);
        private static bool Active(FineGrid g, FurnitureGrid f, int i, int j) => Block(g, i, j) || f.At(i, j) != null;
        private static int Slope(FurnitureGrid f, int i, int j) { Items.PlacedObject o = Plat(f, i, j); return o == null || o.Shape == FineGrid.Half ? 0 : o.Shape; }
        private static bool Half(FineGrid g, FurnitureGrid f, int i, int j) => Plat(f, i, j) is Items.PlacedObject o ? o.Shape == FineGrid.Half : Block(g, i, j) && g.ShapeAt(i, g.Height - 1 - j) == FineGrid.Half;

        // 平台记 PlatformTile，实心方块记 1，其余记 -1
        private static int Side(FineGrid g, FurnitureGrid f, int i, int j) => Plat(f, i, j) != null ? PlatformTile : Block(g, i, j) ? 1 : -1;

        private static int PlatformFrame(FineGrid g, FurnitureGrid f, int i, int j, Items.PlacedObject o)
        {
            const int P = PlatformTile;
            int slope = Slope(f, i, j);
            bool half = o.Shape == FineGrid.Half;
            int left = Side(g, f, i - 1, j), right = Side(g, f, i + 1, j);
            if (left == P && Half(g, f, i - 1, j) != half) left = -1;
            if (right == P && Half(g, f, i + 1, j) != half) right = -1;
            if (left != -1 && left != P && half) left = -1;
            if (right != -1 && right != P && half) right = -1;
            if (left == -1 && Slope(f, i - 1, j - 1) == 1) left = P;
            if (right == -1 && Slope(f, i + 1, j - 1) == 2) right = P;
            int sl = Slope(f, i - 1, j), sr = Slope(f, i + 1, j);
            if (left == P && sl == 2 && right != P) right = -1;
            if (right == P && sr == 1 && left != P) left = -1;
            bool flatRight = Plat(f, i + 1, j) != null && sr == 0 && !Half(g, f, i + 1, j), flatLeft = Plat(f, i - 1, j) != null && sl == 0 && !Half(g, f, i - 1, j);
            bool leftSide = Active(g, f, i - 1, j) || Slope(f, i - 1, j - 1) == 1, rightSide = Active(g, f, i + 1, j) || Slope(f, i + 1, j - 1) == 2;
            if (slope == 1) return flatRight ? 468 : !Active(g, f, i + 1, j + 1) ? (leftSide ? 360 : 432) : (leftSide ? 180 : 396);
            if (slope == 2) return flatLeft ? 450 : !Active(g, f, i - 1, j + 1) ? (rightSide ? 342 : 414) : (rightSide ? 144 : 378);
            if (left == P && right == P) return sl == 2 && sr == 1 ? 252 : sl == 2 ? 216 : sr == 1 ? 234 : 0;
            if (left == P && right == -1) return sl != 2 ? 18 : 270;
            if (left == -1 && right == P) return sr != 1 ? 36 : 288;
            if (left != P && right == P) return 54;
            if (left == P) return 72;
            if (left != -1 && right == -1) return 108;
            return left != -1 || right == -1 ? 90 : 126;
        }

        private static bool FootFrame(FineGrid g, FurnitureGrid f, int i, int j, out int frameX)
        {
            frameX = 0;
            int slope = Slope(f, i, j), side = slope == 1 ? i + 1 : i - 1;
            if (slope == 0 || Half(g, f, side, j + 1) || Slope(f, side, j + 1) == 3 - slope) return false;
            if (!Block(g, side, j + 1) && Plat(f, side, j + 1) == null) return false;
            if (Block(g, i, j + 1) && g.ShapeAt(i, g.Height - 1 - (j + 1)) == 0) return false;
            bool flat = Plat(f, side, j + 1) != null && Slope(f, side, j + 1) == 0;
            frameX = slope == 1 ? (flat ? 324 : 198) : (flat ? 306 : 162);
            return true;
        }

        // 像素，自底向上
        private static int Surface(int shape, int lx) =>
            shape == 1 ? 10 - lx : shape == 2 ? lx + 1 : shape == FineGrid.Half ? 5 : 10;

        private const int OutlineLum = 20;
        private static bool Outline(string art,int x,int y)=>BuildingArt.Pixel(art,x+1,y).a>=128||BuildingArt.Pixel(art,x-1,y).a>=128||BuildingArt.Pixel(art,x,y+1).a>=128||BuildingArt.Pixel(art,x,y-1).a>=128;

        private const int RimLum = 50;
        private static int Rim(string art,int x,int y,bool mirrored,Vector2 light)
        {
            int dx=light.x>0.3f?1:light.x<-0.3f?-1:0,dy=light.y>0.3f?1:light.y<-0.3f?-1:0;
            if(mirrored)dx=-dx;
            bool Open(int ax,int ay)=>BuildingArt.Pixel(art,ax,ay).a<128;
            if(dx!=0&&Open(x+dx,y)||dy!=0&&Open(x,y+dy))return RimLum;
            if(dx!=0&&Open(x-dx,y)||dy!=0&&Open(x,y-dy))return -RimLum/2;
            return 0;
        }

        internal static Color32 BuildingBlock(FineGrid g,LevelSnapshot s,int tile,int rx,int ry,Color32 under)
        {
            int sx=Floor(rx,10),sy=Floor(ry,10),lx=Mod(rx,10),ly=Mod(ry,10);
            Vector2 light=LevelSnapshot.ToLight(s.Room);
            float n=(lx==0&&!g.Solid(sx-1,sy)?-light.x:0f)+(lx==9&&!g.Solid(sx+1,sy)?light.x:0f)+(ly==0&&!g.Solid(sx,sy-1)?-light.y:0f)+(ly==9&&!g.Solid(sx,sy+1)?light.y:0f);
            bool exposed=(lx==0&&!g.Solid(sx-1,sy))||(lx==9&&!g.Solid(sx+1,sy))||(ly==0&&!g.Solid(sx,sy-1))||(ly==9&&!g.Solid(sx,sy+1));
            int shade=!exposed?Face(OfBlock(tile),rx,ry,light):n>0.2f?174:32;
            return Ink(s,shade,rx,ry,BlockFrom,BlockTo);
        }
        internal static Color32 BuildingWall(LevelSnapshot s,int wall,int rx,int ry,Color32 under)
        {
            if(wall==BuildingItems.RailWallType)
            {
                Color32 pixel=BuildingArt.Pixel("metal_railing",Mod(rx,10),Mod(ry,10));
                return pixel.a<128?under:Ink(s,Mathf.RoundToInt(pixel.r*.3f+pixel.g*.59f+pixel.b*.11f),rx,ry,FurnitureFrom,FurnitureTo);
            }
            return Wall(s,wall,rx,ry,under);
        }
        internal static Color32 BeamConnector(LevelSnapshot s,int shape,int lx,int ly,int rx,int ry,Color32 under)
        {
            int top=Surface(shape,lx)-1;
            return ly>top || ly<top-2 ? under : Ink(s,ly==top?195:ly==top-1?100:32,rx,ry,FurnitureFrom,FurnitureTo);
        }
    }
}
