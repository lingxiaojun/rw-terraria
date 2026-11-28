using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Localization;
using Terraria.ModLoader;

namespace RwTerraria.Items
{
    // 雨世界物品的基类：类名同雨世界模组的物品名（导出存档按名字对应），数值取 items.json。
    public abstract class RwItem : ModItem
    {
        public int Id => ItemData.Id(Mod, Name);
        protected virtual string Sprite => ItemData.Sprite(Mod, Name);
        public override string Texture => Sprite == null ? $"RwTerraria/Icons/{Name}" : $"RwTerraria/Assets/{Sprite}";
        public virtual string WorldTexture => Sprite == null && ModContent.HasAsset($"RwTerraria/Icons/World/{Name}") ? $"RwTerraria/Icons/World/{Name}" : Texture;

        public float WorldScale => WorldTexture.StartsWith("RwTerraria/Icons/World/") ? 1f / 0.625f : 1f;

        public virtual bool Carried => false;
        public override LocalizedText DisplayName => Language.GetText($"Mods.RwTerraria.item.{Id}");
        public override LocalizedText Tooltip => Text("tmltip") ?? Text("tip") ?? LocalizedText.Empty;

        /// <summary>子类先调它，再设这边才有的类型。</summary>
        public override void SetDefaults() => ItemData.Apply(Item, Mod, Name);

        protected virtual string InventoryTexture => Texture;

        /// <summary>地上图乘的颜色；背包里乘 IconTint。</summary>
        protected virtual Color Tint => Color.White;

        protected virtual Color IconTint => Tint;

        public override bool PreDrawInInventory(SpriteBatch spriteBatch, Vector2 position, Rectangle frame, Color drawColor, Color itemColor, Vector2 origin, float scale)
        {
            if (IconTint == Color.White && InventoryTexture == Texture) return true;
            Texture2D t = Tex(InventoryTexture);
            float fit = System.Math.Min(1f, System.Math.Max(frame.Width, frame.Height) / (float)System.Math.Max(t.Width, t.Height));
            spriteBatch.Draw(t, position, null, drawColor.MultiplyRGBA(IconTint), 0f, t.Size() / 2f, scale * fit, SpriteEffects.None, 0f);
            return false;
        }

        internal virtual IEnumerable<(Texture2D tex, Color tint)> WorldLayers()
        {
            yield return (Tex(WorldTexture), Tint);
        }

        public override bool PreDrawInWorld(SpriteBatch spriteBatch, Color lightColor, Color alphaColor, ref float rotation, ref float scale, int whoAmI)
        {
            foreach ((Texture2D t, Color tint) in WorldLayers()) DrawOnGround(spriteBatch, t, lightColor.MultiplyRGBA(tint));
            return false;
        }

        protected virtual void DrawOnGround(SpriteBatch spriteBatch, Texture2D t, Color light) =>
            spriteBatch.Draw(t, Item.Bottom - Main.screenPosition - new Vector2(0f, t.Height * WorldScale / 2f), null, light, 0f, t.Size() / 2f, WorldScale, SpriteEffects.None, 0f);

        public override void HoldItemFrame(Player player)
        {
            if (Carried) player.SetCompositeArmFront(true, Player.CompositeArmStretchAmount.Quarter, -MathHelper.PiOver2 * player.direction);
        }

        protected static Texture2D Tex(string path) => ModContent.Request<Texture2D>(path, AssetRequestMode.ImmediateLoad).Value;

        protected LocalizedText Text(string key) => Language.Exists($"Mods.RwTerraria.item.{Id}.{key}") ? Language.GetText($"Mods.RwTerraria.item.{Id}.{key}") : null;
    }

    public class LizardScale() : RwItem;

    public class BlueDeadFungus() : RwItem;

    public class YellowDeadFungus() : RwItem;

    public class SteelBeakBlade() : RwItem;

    public class SpiderFang() : RwItem;

    public class CentiShell() : RwItem;

    public class RedCentiShell() : RwItem;

    public class BubbleGrass() : RwItem;

    public class FlyLure() : RwItem
    {
        public override bool Carried => true;
    }

    public class NeedleEgg() : RwItem;

    // 泰拉里没有用处，禁用免得被当食物吃掉
    public class OverseerSeed() : RwItem
    {
        public override bool CanUseItem(Player player) => false;
    }
}
