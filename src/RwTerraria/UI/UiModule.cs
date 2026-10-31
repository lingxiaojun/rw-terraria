namespace RwTerraria.UI
{
    // 雨世界呼吸圈去掉，业力圈与雨计时圈隐藏，食物条保留。
    internal static class UiModule
    {
        internal static void Enable()
        {
            On.HUD.HUD.InitSinglePlayerHud += (orig, self, cam) =>
            {
                orig(self, cam);
                if (!(self.owner is Player p)) return;
                foreach (HUD.HudPart part in self.parts)
                    if (part is MoreSlugcats.BreathMeter) part.slatedForDeletion = true;
                self.AddPart(new TerraHud(self, self.fContainers[1], p));
                self.AddPart(new FullMap(self, p));
                self.AddPart(new BestiaryView(self, p));
            };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.room == null || PlayerSys.TerraBody.Of(self) == null) return;
                FullMap.Tick(self);
                BestiaryView.Tick(self);
                InfoDisplays.Tick(self);
                RegionMap.For(self.room.game.cameras[0].hud)?.Tick(self);
            };
            RwMeters.Enable();
            InfoDisplays.Enable();
            PauseMenu.Enable();
            MapButton.Enable();
            TerraChat.Enable();
        }
    }
}
