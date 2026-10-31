using System.Runtime.CompilerServices;

namespace RwTerraria.PlayerSys
{
    // 雨世界玩家图形照常运行（手持物位置依赖它），只隐藏其精灵；泰拉贴图缺失时不隐藏
    internal static class VisualModule
    {
        private static readonly ConditionalWeakTable<global::Player, TerraPlayerVisual> Visuals = new ConditionalWeakTable<global::Player, TerraPlayerVisual>();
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
                if (self.room == null || !Available) return;
                TerraPlayerVisual v = For(self);
                if (v != null && !v.slatedForDeletetion && v.room == self.room) return;
                if (v != null) Visuals.Remove(self);
                v = new TerraPlayerVisual(self);
                Visuals.Add(self, v);
                self.room.AddObject(v);
            };

            On.PlayerGraphics.DrawSprites += (orig, self, sLeaser, rCam, timeStacker, camPos) =>
            {
                orig(self, sLeaser, rCam, timeStacker, camPos);
                if (!Available || sLeaser.sprites == null) return;
                foreach (FSprite s in sLeaser.sprites) s.isVisible = false;
            };
        }
    }
}
