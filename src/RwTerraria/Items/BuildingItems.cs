using System;
using System.Collections.Generic;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // Stable save IDs.
    internal static class BuildingItems
    {
        internal const int Masonry = 100161, Scrap = 100162, Concrete = 100163, MetalBlock = 100164,
            Brick = 100165, ConcreteWall = 100166, BrickWall = 100167, MetalWall = 100168,
            StonePlatform = 100169, MetalPlatform = 100170, Rod = 100171, Railing = 100172,
            GelLantern = 100173, StoneDoor = 100174, MetalDoor = 100175, StoneChair = 100176,
            MetalChair = 100177, StoneTable = 100178, MetalTable = 100179, StoneChest = 100180,
            MetalCabinet = 100181, StoneBed = 100182, MetalSign = 100183, StoneBench = 100184,
            MetalDresser = 100185, MetalStool = 100186, LongStoneTable = 100187, StoneBar = 100188,
            PaddedBench = 100189, StonePicnic = 100190, ClothPicnic = 100191;
        internal const int MetalTile = 30010, MetalWallType = 30010, RailWallType = 30011, LanternTile = 30012;

        private static readonly Dictionary<int, string> Art = new Dictionary<int, string> {
            [36] = "workbench", [33] = "furnace", [35] = "anvil", [332] = "loom", [345] = "cooking_stove",
            [348] = "waste_bin", [336] = "metal_bathtub", [358] = "metal_toilet",
        };
        internal static string ArtFor(int item) { Art.TryGetValue(item, out string art); return art; }
        internal static string ArtFor(PlacedObject o)
        {
            string a = ArtFor(o.Item);
            if (o.Item == GelLantern)
                return o.FrameX == 1 ? "gel_lantern_ceiling" : o.FrameX == 2 ? "gel_lantern_left" : o.FrameX == 3 ? "gel_lantern_right" : a;
            if (o.DoorOpen != 0 && (o.Item == StoneDoor || o.Item == MetalDoor))
                return a + (o.DoorOpen > 0 ? "_open_right" : "_open_left");
            return a;
        }
        /// <summary>自制图椅子、马桶朝右，床头在左；原版第 0 帧椅子、马桶朝左，床头在右。</summary>
        internal static bool ArtMirrored(PlacedObject o) =>
            o.Tile == 15 || o.Tile == 497 ? o.FrameX == 0 : o.Tile == 79 ? o.FrameX < 72 : o.Tile == 90 && o.FrameX >= 72;
        internal static bool HousingLight(int tile) => tile == LanternTile || tile == 17 || tile == 96;
        internal static Vector3 LightFor(PlacedObject o)
        {
            if(o.Tile == LanternTile)return new Vector3(1f,.75f,.42f);
            if(o.Tile == 96)return new Vector3(1f,.64f,.34f);
            if(o.Tile == 17)return new Vector3(.83f,.6f,.5f);
            if(o.Item == 1859)return new Vector3(1f,.3f,.6f);
            return Vector3.zero;
        }
        internal static bool Lamp(int item) => item == GelLantern || item == 1859;
        internal static string Asset(string art) => "items/sprites/building_" + art + ".png";
        internal static void Register(Action<ItemDef> add)
        {
            foreach (KeyValuePair<string, object> kv in RwItems.Entries)
            {
                var e = (Dictionary<string, object>)kv.Value;
                if (!(Core.ContentDb.Obj(e, "building") is Dictionary<string, object> b)) continue;
                string art = Core.ContentDb.Str(b, "art");
                ItemDef d = RwItems.Def(kv.Key, e);
                d.DisplayName = "item." + d.Type;
                d.Unprefixed = null; d.Prefix = 0; d.Reskin = Core.ContentDb.Int(e, "base", 0);
                d.Rw = new RwItem { Type = d.Type, IconAsset = Asset(art) };
                Vector2Int size = BuildingArt.Size(art);
                d.Width = size.x; d.Height = size.y;
                RwItems.All[d.Type] = d.Rw;
                Art[d.Type] = art;
                d.Value = 0;
                if (d.Type == Masonry || d.Type == Scrap)
                {
                    d.CreateTile = d.CreateWall = -1; d.Place = null;
                    d.UseStyle = d.UseAnimation = d.UseTime = 0; d.Consumable = false; d.Material = true;
                }
                if (d.Type == Concrete) d.CreateTile = 1;
                if (d.Type == Brick) d.CreateTile = 38;
                if (d.Type == MetalBlock) d.CreateTile = MetalTile;
                if (d.Type == ConcreteWall) d.CreateWall = 1;
                if (d.Type == BrickWall) d.CreateWall = 5;
                if (d.Type == MetalWall) d.CreateWall = MetalWallType;
                if(d.Type==ConcreteWall || d.Type==BrickWall || d.Type==MetalWall){d.CreateTile=-1;d.Place=null;}
                if (d.Type == Railing) { d.CreateTile = -1; d.Place = null; d.CreateWall = RailWallType; }
                if (d.Type == Rod) { d.CreateTile = 30013; d.CreateWall = -1; d.Place = null; }
                if (d.Type == GelLantern)
                {
                    d.CreateTile = LanternTile; d.HoldStyle = 1;
                    var floor = P(1,1); floor.Bottom = new[] { 3,1,0 };
                    var ceiling = P(1,1); ceiling.Top = new[] { 1,1,0 }; ceiling.FrameX = 1;
                    var left = P(1,1); left.Left = new[] { 9,1,0 }; left.FrameX = 2;
                    var right = P(1,1); right.Right = new[] { 9,1,0 }; right.FrameX = 3;
                    var wall = P(1,1); wall.Wall = true;
                    floor.Variants = new[] { floor, ceiling, left, right, wall }; d.Place = floor;
                }
                if (d.Type == StoneChest) d.Place = Ground(2,1);
                if (d.Type == MetalCabinet) d.Place = Ground(2,2);
                if (d.Type == StoneBench) d.Place = Ground(3,1);
                add(d);
            }
            TileProps.All[MetalTile] = new TileProps { Solid = true };
            TileProps.All[LanternTile] = new TileProps { FrameImportant = true };
            TileProps.All[30013] = new TileProps();
            foreach (int id in new[] {36,33,35,332,345,348,336,358,1859})
                if (ItemDef.Get(id) is ItemDef d) d.DisplayName = "item." + id;
            if (TileProps.Get(17) is TileProps furnace) furnace.CountsAs = new[] { 215 };
            if (TileProps.Get(96) is TileProps stove) stove.CountsAs = new[] { 215 };
        }
        private static Placement P(int w, int h) => new Placement { W=w,H=h,OriginY=h-1,CoordHeights=new[]{16} };
        private static Placement Ground(int w, int h) { var p=P(w,h);p.Bottom=new[]{3,w,0};return p; }
        internal static int BlockItem(int tile) => tile == 1 ? Concrete : tile == MetalTile ? MetalBlock : tile == 38 ? Brick : 0;
        internal static int WallItem(int wall) => wall == 1 ? ConcreteWall : wall == 5 ? BrickWall : wall == MetalWallType ? MetalWall : wall == RailWallType ? Railing : 0;
    }
}
