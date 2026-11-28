namespace RwTerraria.Items
{
    // 跑在泰拉移动之后，读到本 tick 的位置。
    internal static class ItemUseModule
    {
        internal static void Enable()
        {
            On.Player.Update += (orig, self, eu) =>
            {
                if (PlayerSys.TerraBody.Of(self) != null) ItemUser.RightClickDropsMouseItem(self);
                orig(self, eu);
                if (PlayerSys.TerraBody.Of(self) != null) ItemUser.For(self).Tick();
            };
        }
    }
}
