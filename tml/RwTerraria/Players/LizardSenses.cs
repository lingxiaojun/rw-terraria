using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Common;
using Terraria;
using Terraria.Localization;
using Terraria.ModLoader;

namespace RwTerraria.Players
{
    // 穿齐蜥鳞套后触角与细须的感知显示。
    public class HunterInfo : InfoDisplay
    {
        public override string Texture => "RwTerraria/RwSprites/Kill_Yellow_Lizard@18";

        public override LocalizedText DisplayName => Language.GetText("Mods.RwTerraria.ui.info.hunters.tip");

        public override bool Active()
        {
            RwPlayer p = Main.LocalPlayer.GetModPlayer<RwPlayer>();
            return p.Antennae && p.LizardSet;
        }

        public override string DisplayValue(ref Color displayColor, ref Color displayShadowColor)
        {
            int n = Main.LocalPlayer.GetModPlayer<RwPlayer>().Hunters;
            if (n == 0) displayColor = InactiveInfoTextColor;
            return Language.GetTextValueWith("Mods.RwTerraria.ui.info.hunters.line", new { n });
        }
    }

    public class WhiskerHalos : ModSystem
    {
        private static readonly Color Sensed = new(0.7f, 0.85f, 1f);

        public override void Load()
        {
            if (Main.dedServ) return;
            On_Main.DrawDust += (orig, self) =>
            {
                orig(self);
                Draw();
            };
        }

        private static void Draw()
        {
            RwPlayer p = Main.LocalPlayer.GetModPlayer<RwPlayer>();
            if (!p.Whiskers || !p.LizardSet) return;
            var screen = new Rectangle((int)Main.screenPosition.X - 200, (int)Main.screenPosition.Y - 200, Main.screenWidth + 400, Main.screenHeight + 400);
            bool any = false;
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (n.townNPC || n.lifeMax <= 1 || !n.Hitbox.Intersects(screen)) continue;
                Point at = n.Center.ToTileCoordinates();
                if (Lighting.Brightness(at.X, at.Y) > 0.75f) continue;
                if (!any) FxDraw.Begin(true);
                any = true;
                float d = 3.2f * (n.width + n.height) / 4f + 3.2f * 8f / 0.625f;
                FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, n.Center + new Vector2(0f, n.gfxOffY), new Vector2(d), 0f, Sensed * 0.35f);
            }
            if (any) FxDraw.Flush();
        }
    }
}
