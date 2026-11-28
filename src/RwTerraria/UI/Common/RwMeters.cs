namespace RwTerraria.UI
{
    // 隐藏雨世界自带的计量；业力圈、雨计时圈多处被读，只藏精灵不移除。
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
                for (int i = self.parts.Count - 1; i >= 0; i--)
                {
                    HUD.HudPart p = self.parts[i];
                    if (!(p is MoreSlugcats.AmmoMeter || p is MoreSlugcats.BreathMeter || p is MoreSlugcats.HypothermiaMeter || p is MoreSlugcats.ThreatPulser
                        || p is MoreSlugcats.GourmandMeter || p is MoreSlugcats.SpeedRunTimer || p is Watcher.CamoMeter
                        || p is JollyCoop.JollyHUD.JollyMeter || p is JollyCoop.JollyHUD.JollyPlayerSpecificHud)) continue;
                    p.ClearSprites();
                    self.parts.RemoveAt(i);
                }
                self.jollyMeter = null;
            };
            On.HUD.HUD.InitSleepHud += (orig, self, screen, map, stats) =>
            {
                orig(self, screen, map, stats);
                self.foodMeter?.ClearSprites();
            };
            On.HUD.KarmaMeter.ctor += (orig, self, hud, container, karma, reinforced) => orig(self, hud, _building ? Hidden() : container, karma, reinforced);
            On.HUD.RainMeter.ctor += (orig, self, hud, container) => orig(self, hud, _building ? Hidden() : container);
            On.HUD.KarmaMeter.Update += (orig, self) =>
            {
                int circles = self.hud.fadeCircles.Count;
                orig(self);
                if (!IsHidden(self.hud)) return;
                self.pos = self.lastPos = new UnityEngine.Vector2(5.5f, 25f);
                for (int i = self.hud.fadeCircles.Count - 1; i >= circles; i--)
                {
                    self.hud.fadeCircles[i].Destroy();
                    self.hud.fadeCircles.RemoveAt(i);
                }
            };
            On.HUD.KarmaMeter.Draw += (orig, self, timeStacker) =>
            {
                orig(self, timeStacker);
                if (!IsHidden(self.hud)) return;
                foreach (FSprite s in new[] { self.ringSprite, self.vectorRingSprite })
                    if (s != null && s.container != _hidden) Hidden().AddChild(s);
            };
            On.HUD.FoodMeter.ctor += (orig, self, hud, maxFood, survivalLimit, pup, pupNumber) =>
            {
                orig(self, hud, maxFood, survivalLimit, pup, pupNumber);
                if (_building) self.ClearSprites();
            };
            On.HUD.FoodMeter.Update += (orig, self) =>
            {
                if (self.hud.owner is Menu.SleepAndDeathScreen screen)
                {
                    if (screen.AllowFoodMeterTick && --self.eatCircleDelay == 0) screen.FoodCountDownDone();
                    return;
                }
                if (!IsHidden(self.hud)) orig(self);
            };
            On.HUD.FoodMeter.Draw += (orig, self, timeStacker) =>
            {
                if (!(self.hud.owner is Menu.SleepAndDeathScreen) && !IsHidden(self.hud)) orig(self, timeStacker);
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
