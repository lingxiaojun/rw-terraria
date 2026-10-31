namespace RwTerraria.UI
{
    // 业力圈与雨计时圈照常构造与更新（雨世界多处读它们），只是精灵放进不显示的容器；业力圈钉在左下角外。
    internal static class RwMeters
    {
        private static bool _building;
        private static FContainer _hidden;

        internal static void Enable()
        {
            On.HUD.HUD.InitSinglePlayerHud += (orig, self, cam) =>
            {
                _building = true;
                try { orig(self, cam); }
                finally { _building = false; }
            };
            On.HUD.KarmaMeter.ctor += (orig, self, hud, container, karma, reinforced) => orig(self, hud, _building ? Hidden() : container, karma, reinforced);
            On.HUD.RainMeter.ctor += (orig, self, hud, container) => orig(self, hud, _building ? Hidden() : container);
            On.HUD.KarmaMeter.Update += (orig, self) =>
            {
                orig(self);
                if (!IsHidden(self.hud)) return;
                self.pos = self.lastPos = new UnityEngine.Vector2(5.5f, 25f);
            };
        }

        private static FContainer Hidden()
        {
            if (_hidden == null) _hidden = new FContainer { isVisible = false };
            return _hidden;
        }

        internal static bool IsHidden(HUD.HUD hud) => hud?.karmaMeter != null && hud.karmaMeter.karmaSprite?.container == _hidden && _hidden != null;
    }
}
