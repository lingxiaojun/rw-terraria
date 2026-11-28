using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.DataStructures;
using Terraria.Enums;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;
using Terraria.ObjectData;

namespace RwTerraria.Items
{
    // 大师圣物：放成 3×4 底座，上面悬浮 Boss 头像。
    public abstract class Relic() : RwItem
    {
        protected abstract int Tile { get; }

        public override void SetDefaults()
        {
            base.SetDefaults();
            Item.createTile = Tile;
            Item.placeStyle = 0;
        }
    }

    public abstract class RelicTile(string sprite) : ModTile
    {
        private const int FrameWidth = 18 * 3, FrameHeight = 18 * 4;

        public override string Texture => "Terraria/Images/Tiles_617";

        public override void SetStaticDefaults()
        {
            Main.tileShine[Type] = 400;
            Main.tileFrameImportant[Type] = true;
            TileID.Sets.InteractibleByNPCs[Type] = true;
            TileObjectData.newTile.CopyFrom(TileObjectData.Style3x4);
            TileObjectData.newTile.LavaDeath = false;
            TileObjectData.newTile.DrawYOffset = 2;
            TileObjectData.newTile.Direction = TileObjectDirection.PlaceLeft;
            TileObjectData.newTile.StyleHorizontal = false;
            // 两种朝向算同一款，挖掉都掉回这件圣物
            TileObjectData.newTile.StyleWrapLimitVisualOverride = 2;
            TileObjectData.newTile.StyleMultiplier = 2;
            TileObjectData.newTile.StyleWrapLimit = 2;
            TileObjectData.newTile.styleLineSkipVisualOverride = 0;
            TileObjectData.newAlternate.CopyFrom(TileObjectData.newTile);
            TileObjectData.newAlternate.Direction = TileObjectDirection.PlaceRight;
            TileObjectData.addAlternate(1);
            TileObjectData.addTile(Type);
            AddMapEntry(new Color(233, 207, 94), Language.GetText("MapObject.Relic"));
        }

        public override bool CreateDust(int i, int j, ref int type) => false;

        public override void DrawEffects(int i, int j, SpriteBatch spriteBatch, ref TileDrawInfo drawData)
        {
            if (drawData.tileFrameX % FrameWidth == 0 && drawData.tileFrameY % FrameHeight == 0) Main.instance.TilesRenderer.AddSpecialLegacyPoint(i, j);
        }

        public override void SpecialDraw(int i, int j, SpriteBatch spriteBatch)
        {
            Tile tile = Main.tile[i, j];
            if (!tile.HasTile) return;
            Texture2D head = ModContent.Request<Texture2D>($"RwTerraria/Assets/{sprite}_head").Value;
            Vector2 offScreen = Main.drawToScreen ? Vector2.Zero : new Vector2(Main.offScreenRange);
            float bob = MathF.Sin(Main.GlobalTimeWrappedHourly * MathHelper.TwoPi / 5f);
            Vector2 at = new Point(i, j).ToWorldCoordinates(24f, 64f) + offScreen - Main.screenPosition + new Vector2(0f, -40f + bob * 4f);
            Color color = Lighting.GetColor(i, j);
            SpriteEffects flip = tile.TileFrameY / FrameHeight != 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            Vector2 origin = head.Size() / 2f;
            spriteBatch.Draw(head, at, null, color, 0f, origin, 1f, flip, 0f);
            Color glow = color;
            glow.A = 0;
            glow *= 0.1f * (MathF.Sin(Main.GlobalTimeWrappedHourly * MathHelper.TwoPi / 2f) * 0.3f + 0.7f);
            for (int k = 0; k < 6; k++)
                spriteBatch.Draw(head, at + (MathHelper.TwoPi * k / 6f).ToRotationVector2() * (6f + bob * 2f), null, glow, 0f, origin, 1f, flip, 0f);
        }
    }

    public class SuLizardRelic() : Relic() { protected override int Tile => ModContent.TileType<SuLizardRelicTile>(); }
    public class HiVultureRelic() : Relic() { protected override int Tile => ModContent.TileType<HiVultureRelicTile>(); }
    public class SpiderQueenRelic() : Relic() { protected override int Tile => ModContent.TileType<SpiderQueenRelicTile>(); }
    public class VsVultureRelic() : Relic() { protected override int Tile => ModContent.TileType<VsVultureRelicTile>(); }
    public class SiCentiwingRelic() : Relic() { protected override int Tile => ModContent.TileType<SiCentiwingRelicTile>(); }

    public class SuLizardRelicTile() : RelicTile("su_lizard_relic");
    public class HiVultureRelicTile() : RelicTile("hi_vulture_relic");
    public class SpiderQueenRelicTile() : RelicTile("spider_queen_relic");
    public class VsVultureRelicTile() : RelicTile("vs_vulture_relic");
    public class SiCentiwingRelicTile() : RelicTile("si_centiwing_relic");
}
