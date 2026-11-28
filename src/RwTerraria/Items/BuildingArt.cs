using System;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Items
{
    // Shared furniture pixels for placed geometry and inventory icons.
    internal static class BuildingArt
    {
        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Color32[]> PixelCache = new Dictionary<string, Color32[]>();
        internal static Color32 Pixel(string name,int x,int y)
        {
            Texture2D t=Texture(name);
            if(x<0 || y<0 || x>=t.width || y>=t.height)return default;
            if(!PixelCache.TryGetValue(name,out Color32[] px))PixelCache[name]=px=t.GetPixels32();
            return px[y*t.width+x];
        }
        private static readonly Color32 Outline = new Color32(32, 35, 40, 255);
        private static readonly Color32 Stone = new Color32(123, 120, 112, 255);
        private static readonly Color32 StoneDark = new Color32(82, 82, 79, 255);
        private static readonly Color32 StoneLight = new Color32(174, 168, 153, 255);
        private static readonly Color32 Metal = new Color32(109, 126, 137, 255);
        private static readonly Color32 MetalDark = new Color32(62, 76, 87, 255);
        private static readonly Color32 MetalLight = new Color32(188, 209, 212, 255);
        private static readonly Color32 Cloth = new Color32(125, 143, 139, 255);
        private static readonly Color32 Gel = new Color32(255, 189, 94, 255);
        private static readonly Color32 Fire = new Color32(239, 166, 78, 255);
        private static readonly Color32 Crystal = new Color32(206, 45, 74, 255);
        private static readonly Color32 CrystalDark = new Color32(112, 22, 44, 255);
        private static readonly Color32 CrystalLight = new Color32(255, 150, 170, 255);

        private sealed class Canvas
        {
            internal readonly Texture2D Texture;
            private readonly Color32[] _pixels;
            private readonly int _width, _height;

            internal Canvas(int width, int height)
            {
                _width = width;
                _height = height;
                _pixels = new Color32[width * height];
                Texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            }

            internal void Rect(int x, int y, int w, int h, Color32 color)
            {
                for (int j = Math.Max(0, y); j < Math.Min(_height, y + h); j++)
                    for (int i = Math.Max(0, x); i < Math.Min(_width, x + w); i++)
                        _pixels[j * _width + i] = color;
            }

            internal void Frame(int x, int y, int w, int h, Color32 face, Color32 rim)
            {
                Rect(x, y, w, h, rim);
                Rect(x + 1, y + 1, w - 2, h - 2, face);
            }

            internal void Line(int x, int y, int endX, int endY, Color32 color)
            {
                int length = Math.Max(Math.Abs(endX - x), Math.Abs(endY - y));
                for (int i = 0; i <= length; i++)
                {
                    float t = length == 0 ? 0 : (float)i / length;
                    Rect(Mathf.RoundToInt(Mathf.Lerp(x, endX, t)), Mathf.RoundToInt(Mathf.Lerp(y, endY, t)), 1, 1, color);
                }
            }

            internal void Finish()
            {
                Texture.SetPixels32(_pixels);
                Texture.Apply();
            }

            internal void Mirror()
            {
                for (int y = 0; y < _height; y++)
                    for (int x = 0; x < _width / 2; x++)
                    {
                        int a = y * _width + x, b = y * _width + _width - 1 - x;
                        Color32 pixel = _pixels[a];
                        _pixels[a] = _pixels[b];
                        _pixels[b] = pixel;
                    }
            }
        }

        internal static Texture2D Texture(string name)
        {
            if (Cache.TryGetValue(name, out Texture2D texture)) return texture;
            Vector2Int size = Size(name);
            var c = new Canvas(size.x, size.y);
            Draw(c, name);
            if (name.EndsWith("_open_left") || name == "gel_lantern_right") c.Mirror();
            c.Finish();
            Cache[name] = c.Texture;
            return c.Texture;
        }

        internal static Vector2Int Size(string name)
        {
            switch (name)
            {
                case "masonry": case "scrap": return new Vector2Int(20, 16);
                case "iron": return new Vector2Int(20, 10);
                case "spear": return new Vector2Int(30, 30);
                case "workbench": case "anvil": return new Vector2Int(20, 10);
                case "stone_bench": return new Vector2Int(30, 10);
                case "furnace": case "loom": case "stone_table": case "metal_table":
                case "padded_bench": case "metal_dresser": case "long_stone_table": case "stone_bar": return new Vector2Int(30, 20);
                case "stone_picnic": case "cloth_picnic": case "metal_bathtub": return new Vector2Int(40, 20);
                case "waste_bin": return new Vector2Int(20, 20);
                case "stone_chest": return new Vector2Int(20, 10);
                case "metal_cabinet": case "cooking_stove": case "metal_sign": return new Vector2Int(20, 20);
                case "stone_chair": case "metal_chair": case "metal_stool": case "metal_toilet": case "heart_lantern":
                    return new Vector2Int(10, 20);
                case "stone_door": case "metal_door": return new Vector2Int(10, 30);
                case "stone_door_open_right": case "stone_door_open_left":
                case "metal_door_open_right": case "metal_door_open_left": return new Vector2Int(20, 30);
                case "stone_bed": return new Vector2Int(40, 20);
                case "metal_rod": return new Vector2Int(20, 20);
                default: return new Vector2Int(10, 10);
            }
        }

        private static void Draw(Canvas c, string name)
        {
            switch (name)
            {
                case "masonry":
                    c.Rect(2, 2, 12, 8, Outline);
                    c.Rect(1, 5, 15, 6, StoneDark);
                    c.Rect(4, 9, 8, 4, Stone);
                    c.Line(3, 10, 7, 13, StoneLight);
                    c.Rect(2, 6, 3, 3, Stone);
                    c.Rect(12, 5, 3, 3, Stone);
                    c.Rect(16, 1, 3, 3, StoneDark);
                    c.Rect(17, 3, 2, 1, StoneLight);
                    c.Rect(7, 4, 2, 1, Outline);
                    break;
                case "scrap":
                    c.Frame(1, 3, 12, 10, Metal, Outline);
                    c.Rect(2, 10, 10, 2, MetalLight);
                    c.Line(8, 3, 14, 9, MetalDark);
                    c.Rect(4, 7, 3, 3, Outline);
                    c.Rect(5, 9, 2, 1, MetalLight);
                    c.Rect(14, 2, 3, 9, MetalDark);
                    c.Rect(16, 4, 2, 9, Metal);
                    c.Rect(17, 11, 2, 3, MetalLight);
                    break;
                case "iron":
                    c.Frame(2, 2, 16, 5, Metal, Outline);
                    c.Rect(4, 6, 12, 2, MetalLight);
                    c.Rect(2, 2, 3, 3, MetalDark);
                    c.Rect(5, 3, 11, 1, MetalLight);
                    break;
                case "spear":
                    c.Line(2, 3, 25, 26, Outline);
                    c.Line(3, 2, 26, 25, Metal);
                    c.Line(4, 2, 26, 24, MetalLight);
                    c.Line(22, 24, 28, 28, MetalLight);
                    c.Line(24, 22, 28, 28, MetalDark);
                    c.Line(23, 23, 28, 28, MetalLight);
                    c.Line(10, 8, 12, 7, Cloth);
                    c.Line(12, 10, 14, 9, Cloth);
                    break;
                case "concrete_block": case "brick_block": case "metal_block":
                case "stone_wall": case "metal_wall": case "concrete_wall":
                    bool panel = name.StartsWith("metal");
                    if(name=="metal_wall" || name=="stone_wall" || name=="concrete_wall")
                    {
                        c.Frame(2,0,8,8,panel?MetalDark:StoneDark,Outline);
                        c.Frame(0,2,8,8,panel?Metal:Stone,Outline);
                        c.Rect(1,8,6,1,panel?MetalLight:StoneLight);
                        if(name=="stone_wall"){c.Rect(1,5,6,1,StoneDark);c.Rect(4,6,1,2,StoneDark);c.Rect(3,3,1,2,StoneDark);}
                        else if(panel){c.Rect(1,3,6,1,MetalDark);c.Rect(2,7,1,1,MetalLight);}
                        else{c.Rect(2,4,1,1,StoneDark);c.Rect(5,6,1,1,StoneDark);}
                        break;
                    }
                    if (name == "concrete_wall")
                    {
                        c.Frame(0, 0, 10, 10, StoneDark, Outline);
                        c.Rect(1, 8, 8, 1, Stone);
                        c.Rect(2, 5, 1, 1, Stone);
                        c.Rect(6, 2, 1, 1, Stone);
                        c.Rect(7, 6, 1, 1, Outline);
                        c.Rect(4, 3, 1, 1, Outline);
                        break;
                    }
                    c.Frame(0, 0, 10, 10, panel ? Metal : Stone, Outline);
                    c.Rect(1, 8, 8, 1, panel ? MetalLight : StoneLight);
                    if (panel)
                    {
                        c.Rect(1, 1, 8, 1, MetalDark);
                        c.Rect(2, 6, 1, 1, MetalLight);
                        c.Rect(7, 2, 1, 1, MetalLight);
                    }
                    else
                    {
                        c.Rect(3, 5, 1, 1, StoneDark);
                        c.Rect(7, 3, 1, 1, StoneDark);
                        c.Rect(5, 2, 1, 1, StoneLight);
                        if (name == "brick_block" || name == "stone_wall")
                        {
                            c.Rect(1, 4, 8, 1, StoneDark);
                            c.Rect(5, 5, 1, 3, StoneDark);
                            c.Rect(3, 1, 1, 3, StoneDark);
                        }
                    }
                    break;
                case "stone_platform":
                    c.Rect(0, 5, 10, 4, StoneDark);
                    c.Rect(0, 7, 10, 2, Stone);
                    c.Rect(0, 9, 10, 1, StoneLight);
                    c.Rect(2, 6, 1, 1, Outline);
                    break;
                case "metal_platform":
                    c.Rect(0, 7, 10, 2, MetalDark);
                    c.Rect(0, 9, 10, 1, MetalLight);
                    for (int i = 0; i < 10; i += 3) c.Rect(i, 8, 2, 1, Metal);
                    break;
                case "metal_rod":
                    c.Frame(8, 0, 4, 20, Metal, Outline);
                    c.Rect(9, 0, 1, 20, MetalLight);
                    c.Rect(7, 2, 6, 2, MetalDark);
                    c.Rect(7, 16, 6, 2, MetalDark);
                    break;
                case "metal_railing":
                    c.Rect(0, 8, 10, 2, MetalLight);
                    c.Rect(0, 1, 10, 1, MetalDark);
                    c.Rect(1, 1, 1, 8, Metal);
                    c.Rect(8, 1, 1, 8, Metal);
                    c.Line(2, 2, 7, 7, MetalDark);
                    break;
                case "workbench":
                    c.Rect(2, 0, 3, 6, StoneDark);
                    c.Rect(15, 0, 3, 6, StoneDark);
                    c.Rect(2, 1, 1, 5, Stone);
                    c.Rect(15, 1, 1, 5, Stone);
                    c.Rect(5, 2, 10, 1, StoneDark);
                    c.Rect(0, 6, 20, 3, Stone);
                    c.Rect(0, 9, 20, 1, StoneLight);
                    c.Rect(7, 6, 1, 1, StoneDark);
                    c.Rect(13, 5, 2, 1, StoneDark);
                    break;
                case "furnace":
                    c.Frame(2, 0, 26, 4, StoneDark, Outline);
                    c.Rect(4, 3, 22, 10, Outline);
                    c.Rect(6, 13, 18, 3, Outline);
                    c.Rect(9, 16, 12, 2, Outline);
                    c.Rect(5, 3, 20, 10, Stone);
                    c.Rect(7, 12, 16, 3, Stone);
                    c.Rect(10, 15, 10, 2, Stone);
                    c.Rect(10, 17, 10, 1, StoneLight);
                    c.Rect(12, 18, 6, 2, MetalDark);
                    c.Rect(12, 19, 6, 1, Metal);
                    c.Rect(5, 6, 4, 1, StoneDark);
                    c.Rect(5, 10, 4, 1, StoneDark);
                    c.Rect(21, 6, 4, 1, StoneDark);
                    c.Rect(21, 10, 4, 1, StoneDark);
                    c.Rect(7, 7, 1, 3, StoneDark);
                    c.Rect(23, 3, 1, 3, StoneDark);
                    c.Rect(8, 3, 14, 7, MetalDark);
                    c.Rect(9, 10, 12, 2, MetalDark);
                    c.Rect(11, 12, 8, 2, MetalDark);
                    c.Rect(10, 4, 10, 6, Outline);
                    c.Rect(11, 10, 8, 2, Outline);
                    c.Rect(12, 11, 6, 1, Outline);
                    c.Rect(10, 3, 10, 1, Metal);
                    c.Rect(11, 4, 8, 2, Fire);
                    c.Rect(12, 6, 3, 3, Fire);
                    c.Rect(16, 6, 2, 4, Fire);
                    c.Rect(13, 5, 2, 2, Gel);
                    c.Rect(17, 5, 1, 2, Gel);
                    c.Rect(3, 2, 24, 1, StoneLight);
                    break;
                case "anvil":
                    c.Rect(5, 0, 11, 2, MetalDark);
                    c.Frame(8, 2, 6, 5, Metal, Outline);
                    c.Rect(2, 6, 16, 3, MetalDark);
                    c.Rect(4, 8, 14, 2, Metal);
                    c.Rect(4, 9, 14, 1, MetalLight);
                    c.Line(0, 8, 4, 6, Metal);
                    c.Rect(16, 5, 3, 4, Metal);
                    break;
                case "loom":
                    c.Rect(13, 0, 3, 6, MetalDark);
                    c.Rect(26, 0, 2, 7, MetalDark);
                    c.Line(14, 3, 21, 11, Metal);
                    c.Line(27, 3, 21, 11, MetalDark);
                    for (int i = 0; i < 24; i++)
                    {
                        float angle = i * Mathf.PI / 12, next = (i + 1) * Mathf.PI / 12;
                        c.Line(21 + Mathf.RoundToInt(Mathf.Cos(angle) * 7), 11 + Mathf.RoundToInt(Mathf.Sin(angle) * 7),
                            21 + Mathf.RoundToInt(Mathf.Cos(next) * 7), 11 + Mathf.RoundToInt(Mathf.Sin(next) * 7), MetalDark);
                        c.Line(21 + Mathf.RoundToInt(Mathf.Cos(angle) * 6), 11 + Mathf.RoundToInt(Mathf.Sin(angle) * 6),
                            21 + Mathf.RoundToInt(Mathf.Cos(next) * 6), 11 + Mathf.RoundToInt(Mathf.Sin(next) * 6), MetalLight);
                    }
                    for (int i = 0; i < 8; i++)
                    {
                        float angle = i * Mathf.PI / 4;
                        c.Line(21, 11, 21 + Mathf.RoundToInt(Mathf.Cos(angle) * 5),
                            11 + Mathf.RoundToInt(Mathf.Sin(angle) * 5), Metal);
                    }
                    c.Rect(0, 10, 14, 1, Metal);
                    c.Rect(3, 7, 6, 7, MetalDark);
                    c.Rect(4, 8, 4, 5, Cloth);
                    c.Rect(4, 9, 4, 1, StoneLight);
                    c.Rect(4, 11, 4, 1, StoneLight);
                    c.Line(9, 11, 21, 11, StoneLight);
                    c.Rect(20, 10, 3, 3, MetalLight);
                    c.Rect(21, 11, 1, 1, MetalDark);
                    c.Rect(16, 0, 8, 1, Metal);
                    c.Line(19, 1, 21, 7, MetalDark);
                    break;
                case "cooking_stove":
                    c.Frame(1, 0, 3, 10, Metal, Outline);
                    c.Frame(16, 0, 3, 10, Metal, Outline);
                    c.Rect(3, 3, 14, 1, MetalDark);
                    c.Rect(7, 3, 6, 3, Fire);
                    c.Rect(9, 6, 3, 3, Fire);
                    c.Frame(3, 9, 14, 7, Metal, Outline);
                    c.Rect(5, 8, 10, 3, MetalDark);
                    c.Rect(1, 14, 18, 2, MetalLight);
                    c.Rect(3, 16, 14, 1, MetalDark);
                    c.Rect(4, 17, 12, 1, Metal);
                    c.Rect(8, 18, 4, 2, MetalDark);
                    c.Rect(5, 12, 1, 2, MetalLight);
                    break;
                case "gel_lantern": case "gel_lantern_ceiling":
                    c.Rect(3, 1, 4, 1, MetalDark);
                    c.Rect(3, 2, 4, 4, Gel);
                    c.Rect(4, 4, 1, 1, MetalLight);
                    c.Rect(3, 6, 4, 1, MetalLight);
                    c.Rect(4, 7, 1, 2, Metal);
                    c.Rect(3, 9, 4, 1, MetalDark);
                    if (name == "gel_lantern") c.Rect(3, 0, 4, 1, Metal);
                    break;
                case "gel_lantern_left": case "gel_lantern_right":
                    c.Rect(0, 2, 1, 7, MetalDark);
                    c.Rect(1, 7, 5, 1, Metal);
                    c.Rect(5, 6, 1, 2, MetalLight);
                    c.Rect(4, 1, 4, 1, MetalDark);
                    c.Rect(4, 2, 4, 3, Gel);
                    c.Rect(5, 3, 1, 1, MetalLight);
                    c.Rect(4, 5, 4, 1, MetalLight);
                    break;
                case "stone_chair":
                    c.Rect(1, 0, 2, 8, StoneDark);
                    c.Rect(7, 0, 2, 7, StoneDark);
                    c.Rect(1, 7, 8, 2, Stone);
                    c.Rect(1, 9, 8, 1, StoneLight);
                    c.Rect(1, 10, 2, 9, Stone);
                    c.Rect(1, 19, 2, 1, StoneLight);
                    break;
                case "metal_chair":
                    c.Rect(1, 0, 2, 8, MetalDark);
                    c.Rect(7, 0, 2, 7, MetalDark);
                    c.Rect(0, 5, 10, 2, Metal);
                    c.Rect(0, 7, 10, 1, MetalLight);
                    c.Rect(1, 8, 1, 11, Metal);
                    c.Rect(1, 19, 2, 1, MetalLight);
                    c.Rect(3, 2, 4, 1, Metal);
                    break;
                case "stone_bench":
                    c.Frame(3, 0, 6, 7, Stone, Outline);
                    c.Frame(21, 0, 6, 7, StoneDark, Outline);
                    c.Frame(0, 6, 30, 4, Stone, Outline);
                    c.Rect(1, 9, 28, 1, StoneLight);
                    c.Rect(14, 7, 1, 1, StoneDark);
                    break;
                case "stone_table":
                    c.Rect(3, 0, 3, 16, StoneDark);
                    c.Rect(24, 0, 3, 16, StoneDark);
                    c.Rect(3, 1, 1, 15, Stone);
                    c.Rect(24, 1, 1, 15, Stone);
                    c.Rect(0, 16, 30, 3, Stone);
                    c.Rect(0, 19, 30, 1, StoneLight);
                    c.Rect(10, 16, 1, 1, StoneDark);
                    c.Rect(23, 15, 2, 1, StoneDark);
                    break;
                case "metal_table":
                    c.Rect(2, 0, 2, 18, MetalDark);
                    c.Rect(26, 0, 2, 18, MetalDark);
                    c.Rect(3, 2, 24, 1, Metal);
                    c.Rect(0, 17, 30, 2, Metal);
                    c.Rect(0, 19, 30, 1, MetalLight);
                    c.Rect(3, 17, 1, 1, MetalLight);
                    c.Rect(26, 17, 1, 1, MetalLight);
                    break;
                case "stone_chest":
                    c.Frame(3, 0, 14, 7, StoneDark, Outline);
                    c.Rect(4, 1, 12, 5, Stone);
                    c.Rect(5, 2, 2, 1, StoneDark);
                    c.Rect(14, 3, 1, 1, StoneDark);
                    c.Rect(2, 7, 16, 2, StoneLight);
                    c.Rect(3, 9, 14, 1, Stone);
                    c.Rect(9, 5, 2, 3, MetalDark);
                    c.Rect(9, 6, 1, 1, MetalLight);
                    break;
                case "metal_cabinet":
                    c.Rect(4, 0, 2, 2, MetalDark);
                    c.Rect(14, 0, 2, 2, MetalDark);
                    c.Frame(3, 2, 14, 18, MetalDark, Outline);
                    c.Frame(5, 4, 10, 13, Metal, Outline);
                    c.Rect(6, 16, 8, 1, MetalLight);
                    c.Rect(14, 4, 1, 12, MetalLight);
                    c.Rect(13, 8, 1, 3, MetalLight);
                    c.Rect(4, 6, 1, 2, MetalLight);
                    c.Rect(4, 14, 1, 2, MetalLight);
                    c.Rect(7, 12, 4, 1, MetalDark);
                    c.Rect(7, 14, 4, 1, MetalDark);
                    c.Rect(3, 19, 14, 1, MetalLight);
                    break;
                case "stone_door":
                    c.Rect(4, 0, 3, 30, StoneDark);
                    c.Rect(5, 1, 1, 28, Stone);
                    c.Rect(4, 29, 3, 1, StoneLight);
                    c.Rect(4, 5, 3, 1, Metal);
                    c.Rect(4, 24, 3, 1, Metal);
                    c.Rect(7, 14, 1, 1, MetalLight);
                    break;
                case "metal_door":
                    c.Rect(4, 0, 2, 30, MetalDark);
                    c.Rect(5, 0, 1, 30, Metal);
                    c.Rect(4, 29, 2, 1, MetalLight);
                    c.Rect(6, 14, 1, 2, MetalLight);
                    break;
                case "stone_door_open_right": case "stone_door_open_left":
                    c.Frame(4, 0, 15, 30, Stone, MetalDark);
                    c.Rect(5, 28, 13, 1, StoneLight);
                    c.Rect(4, 0, 2, 30, Metal);
                    c.Rect(6, 5, 12, 1, MetalDark);
                    c.Rect(6, 24, 12, 1, MetalDark);
                    c.Rect(16, 14, 1, 2, MetalLight);
                    c.Rect(11, 7, 1, 16, StoneDark);
                    break;
                case "metal_door_open_right": case "metal_door_open_left":
                    c.Frame(4, 0, 15, 30, default, Metal);
                    c.Rect(4, 0, 2, 30, MetalLight);
                    c.Rect(5, 28, 13, 1, MetalLight);
                    c.Rect(9, 1, 1, 27, MetalDark);
                    c.Rect(14, 1, 1, 27, MetalDark);
                    c.Rect(5, 14, 13, 1, Metal);
                    c.Rect(17, 12, 2, 4, MetalLight);
                    break;
                case "stone_bed":
                    c.Frame(1, 0, 38, 8, Stone, Outline);
                    c.Frame(0, 7, 40, 5, Cloth, Outline);
                    c.Rect(1, 11, 38, 1, MetalLight);
                    c.Rect(2, 8, 7, 3, StoneLight);
                    c.Frame(0, 8, 2, 11, Stone, Outline);
                    c.Frame(37, 8, 3, 7, Stone, Outline);
                    c.Rect(10, 8, 27, 2, Metal);
                    break;
                case "metal_sign":
                    c.Frame(8, 0, 4, 12, Metal, Outline);
                    c.Frame(1, 9, 18, 10, Metal, Outline);
                    c.Rect(2, 18, 16, 1, MetalLight);
                    c.Rect(4, 14, 11, 1, MetalDark);
                    c.Rect(4, 12, 7, 1, MetalDark);
                    break;
                case "metal_stool":
                    c.Rect(1, 0, 2, 17, MetalDark);
                    c.Rect(7, 0, 2, 17, MetalDark);
                    c.Rect(2, 5, 6, 1, Metal);
                    c.Frame(0, 16, 10, 4, Metal, Outline);
                    c.Rect(1, 19, 8, 1, MetalLight);
                    break;
                case "padded_bench":
                    c.Frame(1, 0, 28, 8, Stone, Outline);
                    c.Frame(0, 7, 30, 5, Cloth, Outline);
                    c.Frame(1, 11, 3, 8, Stone, Outline);
                    c.Frame(26, 11, 3, 8, StoneDark, Outline);
                    c.Rect(4, 10, 22, 1, MetalLight);
                    break;
                case "metal_dresser":
                    c.Rect(0, 16, 30, 4, Outline);
                    c.Rect(1, 17, 28, 2, Metal);
                    c.Rect(1, 18, 28, 1, MetalLight);
                    c.Rect(2, 3, 26, 14, Outline);
                    c.Rect(2, 0, 4, 3, Outline);
                    c.Rect(24, 0, 4, 3, Outline);
                    c.Rect(3, 0, 2, 3, MetalDark);
                    c.Rect(25, 0, 2, 3, MetalDark);
                    foreach (int x in new[] { 3, 21 })
                        foreach (int y in new[] { 4, 8, 12 })
                        {
                            int h = y == 12 ? 4 : 3;
                            c.Rect(x, y, 6, h, Metal);
                            c.Rect(x, y + h - 1, 6, 1, MetalLight);
                            c.Rect(x + 2, y + 1, 2, 1, Outline);
                        }
                    foreach (int y in new[] { 4, 11 })
                    {
                        int h = y == 4 ? 6 : 5;
                        c.Rect(10, y, 10, h, Metal);
                        c.Rect(10, y + h - 1, 10, 1, MetalLight);
                        c.Rect(13, y + h / 2 - 1, 4, 1, Outline);
                    }
                    c.Rect(3, 4, 1, 11, MetalDark);
                    break;
                case "long_stone_table":
                    c.Rect(0, 14, 30, 6, Outline);
                    c.Rect(1, 15, 28, 4, Stone);
                    c.Rect(1, 18, 28, 1, StoneLight);
                    c.Rect(1, 15, 28, 1, StoneDark);
                    c.Rect(3, 12, 24, 2, Outline);
                    c.Rect(4, 13, 22, 1, StoneDark);
                    c.Rect(1, 13, 2, 1, Outline);
                    c.Rect(27, 13, 2, 1, Outline);
                    c.Rect(11, 3, 8, 9, Outline);
                    c.Rect(12, 3, 6, 9, StoneDark);
                    c.Rect(13, 4, 1, 8, Stone);
                    c.Rect(11, 10, 8, 1, Outline);
                    c.Rect(7, 0, 16, 3, Outline);
                    c.Rect(8, 1, 14, 1, Stone);
                    c.Rect(9, 2, 12, 1, Outline);
                    c.Rect(10, 2, 10, 1, StoneLight);
                    c.Rect(23, 16, 2, 1, StoneDark);
                    c.Rect(7, 17, 1, 1, StoneDark);
                    break;
                case "stone_bar":
                    c.Rect(0, 15, 30, 5, Outline);
                    c.Rect(1, 16, 28, 3, Metal);
                    c.Rect(1, 18, 28, 1, MetalLight);
                    c.Rect(1, 16, 28, 1, MetalDark);
                    c.Rect(2, 3, 26, 12, Outline);
                    for (int x = 3; x < 27; x += 4)
                    {
                        c.Rect(x, 3, 3, 12, Stone);
                        c.Rect(x, 14, 3, 1, StoneDark);
                        c.Rect(x, 4, 1, 10, StoneLight);
                    }
                    c.Rect(1, 0, 28, 3, Outline);
                    c.Rect(2, 1, 26, 1, Stone);
                    c.Rect(2, 2, 26, 1, StoneLight);
                    c.Rect(9, 7, 1, 1, StoneDark);
                    c.Rect(20, 10, 1, 1, StoneDark);
                    break;
                case "stone_picnic": case "cloth_picnic":
                    c.Line(12, 13, 5, 0, Outline);
                    c.Line(13, 13, 6, 0, StoneDark);
                    c.Line(14, 13, 7, 0, Outline);
                    c.Line(27, 13, 34, 0, Outline);
                    c.Line(26, 13, 33, 0, StoneDark);
                    c.Line(25, 13, 32, 0, Outline);
                    c.Rect(3, 4, 34, 3, Outline);
                    c.Rect(4, 5, 32, 1, StoneDark);
                    c.Rect(0, 7, 10, 3, Outline);
                    c.Rect(30, 7, 10, 3, Outline);
                    c.Rect(1, 8, 8, 1, StoneLight);
                    c.Rect(31, 8, 8, 1, StoneLight);
                    c.Rect(10, 13, 20, 2, Outline);
                    c.Rect(11, 14, 18, 1, StoneDark);
                    c.Rect(8, 15, 24, 5, Outline);
                    c.Rect(9, 16, 22, 3, Stone);
                    c.Rect(9, 18, 22, 1, StoneLight);
                    c.Rect(15, 16, 1, 1, StoneDark);
                    if (name == "stone_picnic") break;
                    c.Rect(7, 10, 26, 10, Outline);
                    c.Rect(10, 10, 20, 3, Outline);
                    for (int y = 11; y < 19; y++)
                        for (int x = 8; x < 32; x++)
                            if (y > 12 || x < 10 || x > 29)
                                c.Rect(x, y, 1, 1, (x / 2 + y / 2) % 2 == 0 ? Cloth : MetalLight);
                    c.Rect(10, 12, 20, 1, StoneDark);
                    break;
                case "waste_bin":
                    c.Rect(7, 17, 6, 3, Outline);
                    c.Rect(8, 18, 4, 1, Metal);
                    c.Rect(1, 14, 18, 4, Outline);
                    c.Rect(2, 15, 16, 2, Metal);
                    c.Rect(2, 16, 16, 1, MetalLight);
                    c.Rect(3, 1, 14, 13, Outline);
                    c.Rect(4, 2, 12, 12, Metal);
                    c.Rect(4, 13, 12, 1, MetalDark);
                    c.Rect(5, 2, 1, 11, MetalLight);
                    foreach (int x in new[] { 7, 10, 13 }) c.Rect(x, 3, 1, 10, MetalDark);
                    c.Rect(4, 0, 12, 1, Outline);
                    c.Rect(4, 2, 12, 1, MetalDark);
                    break;
                case "metal_bathtub":
                    c.Rect(35, 13, 2, 6, Outline);
                    c.Rect(32, 18, 5, 2, Outline);
                    c.Rect(32, 16, 2, 2, Outline);
                    c.Rect(33, 19, 3, 1, Metal);
                    c.Rect(36, 14, 1, 5, Metal);
                    c.Rect(0, 10, 40, 4, Outline);
                    c.Rect(1, 11, 38, 2, Metal);
                    c.Rect(1, 12, 38, 1, MetalLight);
                    c.Rect(2, 4, 36, 6, Outline);
                    c.Rect(1, 6, 38, 4, Outline);
                    c.Rect(3, 5, 34, 5, Metal);
                    c.Rect(2, 7, 36, 3, Metal);
                    c.Rect(3, 9, 34, 1, MetalDark);
                    c.Rect(4, 7, 22, 1, MetalLight);
                    c.Rect(30, 5, 7, 1, MetalDark);
                    c.Rect(4, 0, 4, 4, Outline);
                    c.Rect(32, 0, 4, 4, Outline);
                    c.Rect(5, 1, 2, 2, MetalDark);
                    c.Rect(33, 1, 2, 2, MetalDark);
                    c.Rect(5, 2, 1, 1, MetalLight);
                    c.Rect(33, 2, 1, 1, MetalLight);
                    break;
                case "metal_toilet":
                    c.Rect(5, 17, 5, 3, Outline);
                    c.Rect(6, 18, 3, 1, MetalLight);
                    c.Rect(6, 9, 3, 8, Outline);
                    c.Rect(7, 10, 1, 7, Metal);
                    c.Rect(0, 8, 10, 4, Outline);
                    c.Rect(1, 9, 8, 2, Metal);
                    c.Rect(1, 10, 6, 1, MetalLight);
                    c.Rect(1, 3, 8, 5, Outline);
                    c.Rect(2, 4, 6, 4, Metal);
                    c.Rect(2, 7, 6, 1, MetalDark);
                    c.Rect(3, 4, 1, 3, MetalLight);
                    c.Rect(2, 0, 7, 3, Outline);
                    c.Rect(3, 1, 5, 1, MetalDark);
                    break;
                case "heart_lantern":
                    c.Rect(4, 18, 2, 2, MetalDark);
                    c.Rect(4, 19, 1, 1, Metal);
                    c.Rect(1, 15, 8, 3, Outline);
                    c.Rect(2, 16, 6, 1, Metal);
                    c.Rect(3, 16, 2, 1, MetalLight);
                    c.Rect(0, 4, 1, 11, MetalDark);
                    c.Rect(9, 4, 1, 11, MetalDark);
                    c.Rect(1, 2, 8, 3, Outline);
                    c.Rect(2, 3, 6, 1, Metal);
                    c.Rect(4, 0, 2, 2, MetalDark);
                    int[] heart = { 0x18, 0x3C, 0x7E, 0xFF, 0xFF, 0xFF, 0x66 };
                    for (int row = 0; row < heart.Length; row++)
                        for (int col = 0; col < 8; col++)
                            if ((heart[row] >> (7 - col) & 1) != 0) c.Rect(1 + col, 6 + row, 1, 1, CrystalDark);
                    c.Rect(4, 7, 2, 1, Crystal);
                    c.Rect(3, 8, 4, 1, Crystal);
                    c.Rect(2, 9, 6, 3, Crystal);
                    c.Rect(3, 12, 1, 1, Crystal);
                    c.Rect(6, 12, 1, 1, Crystal);
                    c.Rect(3, 10, 1, 2, CrystalLight);
                    c.Rect(4, 11, 1, 1, CrystalLight);
                    break;
                default:
                    throw new ArgumentException("Unknown building art " + name);
            }
        }
    }
}
