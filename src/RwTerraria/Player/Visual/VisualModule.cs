
namespace RwTerraria.PlayerSys
{
    // 雨世界玩家图形照常运行（手持物位置依赖它），只隐藏其精灵；泰拉贴图缺失时不隐藏
    internal static class VisualModule
    {
        private static readonly GameTable<global::Player, TerraPlayerVisual> Visuals = new GameTable<global::Player, TerraPlayerVisual>();
        private static bool? _available;

        internal static bool Available => _available ?? (_available = new TerraAppearance().Available).Value;

        internal static TerraPlayerVisual For(global::Player p) => Visuals.TryGetValue(p, out var v) ? v : null;

        internal static void Enable()
        {
            Senses.Enable();
            Obstruction.Enable();
            VultureMaskHelmet.Enable();
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.room == null || !Available || self.isNPC) return;
                TerraPlayerVisual v = For(self);
                if (v != null && !v.slatedForDeletetion && v.room == self.room) return;
                if (v != null) Visuals.Remove(self);
                v = new TerraPlayerVisual(self);
                Visuals.Add(self, v);
                self.room.AddObject(v);
            };

            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                TerraPlayerVisual.Release(self);
            };
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                orig(self);
                TerraPlayerVisual.Release(null);
            };

            On.PlayerGraphics.DrawSprites += (orig, self, sLeaser, rCam, timeStacker, camPos) =>
            {
                orig(self, sLeaser, rCam, timeStacker, camPos);
                if (!Available || sLeaser.sprites == null || self.player.isNPC) return;
                // 可见性每帧被重设，所以挪进不上舞台的容器来隐藏
                foreach (FSprite s in sLeaser.sprites) if (s.container != Offstage) Offstage.AddChild(s);
            };

            // 云等背景景物与泰拉角色、NPC、投射物同在 Water 层，它的遮挡判断看不到这些，排在后面就会盖住它们，所以挪到层底并保持彼此先后
            On.BackgroundScene.BackgroundSceneElement.AddToContainer += (orig, self, sLeaser, rCam, newContatiner) =>
            {
                orig(self, sLeaser, rCam, newContatiner);
                FContainer water = rCam.ReturnFContainer("Water");
                int at = 0;
                while (at < water.GetChildCount() && Scenery.TryGetValue(water.GetChildAt(at), out _)) at++;
                foreach (FSprite s in sLeaser.sprites)
                {
                    if (s.container != water) continue;
                    water.AddChildAtIndex(s, at++);
                    Scenery.Remove(s);
                    Scenery.Add(s, null);
                }
            };
        }

        private static readonly FContainer Offstage = new FContainer();

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FNode, object> Scenery = new System.Runtime.CompilerServices.ConditionalWeakTable<FNode, object>();
    }
}
