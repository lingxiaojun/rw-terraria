using RwTerraria.PlayerSys;

namespace RwTerraria.UI
{
    // 雨世界地图只在后台记录探索、不响应按键；须在 MovementModule 之后注册。
    internal static class MapButton
    {
        internal static void Enable()
        {
            On.Player.checkInput += (orig, self) =>
            {
                orig(self);
                if (TerraBody.Of(self) == null) return;
                self.input[0].mp = false;
                self.mapInput = self.input[0];
            };
        }
    }
}
