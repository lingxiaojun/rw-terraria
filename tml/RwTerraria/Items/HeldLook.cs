using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 手上的雨世界物品画成实物图。
    public class HeldLookSwap : PlayerDrawLayer
    {
        internal static Asset<Texture2D> Kept;
        internal static int KeptType, From;

        public override Position GetDefaultPosition() => new BeforeParent(PlayerDrawLayers.HeldItem);

        protected override void Draw(ref PlayerDrawSet drawInfo)
        {
            if (drawInfo.heldItem.ModItem is not RwItem r || r.WorldTexture == r.Texture) return;
            KeptType = r.Type;
            Kept = TextureAssets.Item[KeptType];
            From = drawInfo.DrawDataCache.Count;
            TextureAssets.Item[KeptType] = ModContent.Request<Texture2D>(r.WorldTexture, AssetRequestMode.ImmediateLoad);
        }
    }

    public class HeldLookRestore : PlayerDrawLayer
    {
        public override Position GetDefaultPosition() => new AfterParent(PlayerDrawLayers.HeldItem);

        protected override void Draw(ref PlayerDrawSet drawInfo)
        {
            if (HeldLookSwap.Kept == null) return;
            Texture2D world = TextureAssets.Item[HeldLookSwap.KeptType].Value;
            TextureAssets.Item[HeldLookSwap.KeptType] = HeldLookSwap.Kept;
            HeldLookSwap.Kept = null;
            if (drawInfo.heldItem.ModItem is not RwItem r) return;
            var cache = drawInfo.DrawDataCache;
            for (int i = HeldLookSwap.From; i < cache.Count; i++)
            {
                DrawData held = cache[i];
                if (held.texture != world) continue;
                cache.RemoveAt(i);
                foreach ((Texture2D t, Color tint) in r.WorldLayers())
                    cache.Insert(i++, held with { texture = t, color = held.color.MultiplyRGBA(tint), scale = held.scale * r.WorldScale });
                i--;
            }
        }
    }

    public class HeldCarry : PlayerDrawLayer
    {
        private const float CarriedSize = 26f / 0.625f;

        public override Position GetDefaultPosition() => new BeforeParent(PlayerDrawLayers.ArmOverItem);

        public override bool GetDefaultVisibility(PlayerDrawSet d) =>
            d.shadow == 0f && !d.drawPlayer.dead && d.drawPlayer.itemAnimation <= 0 && d.heldItem.ModItem is RwItem { Carried: true };

        protected override void Draw(ref PlayerDrawSet d)
        {
            Player p = d.drawPlayer;
            var r = (RwItem)d.heldItem.ModItem;
            Vector2 at = (d.Position - Main.screenPosition + p.Size / 2f + new Vector2(8f * p.direction, 0f)).Floor();
            Color light = Lighting.GetColor(p.Center.ToTileCoordinates());
            SpriteEffects flip = p.direction < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            foreach ((Texture2D t, Color tint) in r.WorldLayers())
            {
                float scale = System.Math.Min(r.WorldScale, CarriedSize / System.Math.Max(t.Width, t.Height)) * p.GetAdjustedItemScale(d.heldItem);
                d.DrawDataCache.Add(new DrawData(t, at, null, light.MultiplyRGBA(tint), 0f, t.Size() / 2f, scale, flip));
            }
        }
    }
}
