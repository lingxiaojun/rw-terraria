using System.Runtime.CompilerServices;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // 深处（带 VoidMelt 房间特效的房间，含虚空之海）的金色效果对泰拉人按 game.json voidSea.depthsFilter 减弱，
    // 即把该房间的 VoidMelt 强度乘上比例。着色器 alpha 非线性：金色描边只在 MeltFloor 以上出现，故原值高于 MeltFloor 时比例只作用在其上那段，否则按比例缩放。
    internal static class DepthsFilter
    {
        private const float MeltFloor = 0.6f;

        internal static void Enable()
        {
            On.RoomCamera.DrawUpdate += (orig, self, timeStacker, timeSpeed) =>
            {
                orig(self, timeStacker, timeSpeed);
                float amount = Amount(self.room);
                if (amount <= 0f) return;
                float s = Scale;
                FSprite fx = self.fullScreenEffect;
                if (fx != null && self.lightBloomAlphaEffect == RoomSettings.RoomEffect.Type.VoidMelt)
                {
                    // 不是每帧都重写 alpha 时，按上次的原值缩放，不累乘
                    float[] last = Filtered.GetValue(self, _ => new[] { -1f, -1f });
                    float raw = fx.alpha == last[1] ? last[0] : fx.alpha;
                    fx.alpha = Map(raw, s);
                    last[0] = raw;
                    last[1] = fx.alpha;
                }
                if (self.levelGraphic != null && self.levelGraphic.shader == self.game.rainWorld.Shaders["LevelMelt"])
                    self.levelGraphic.alpha = Map(amount, s);
            };
            On.MeltLights.MeltLight.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                self.lightSource.setAlpha *= Scale;
            };
        }

        private static float Scale => ContentDb.Float(ContentDb.Obj(ContentDb.Game, "voidSea"), "depthsFilter", 0.2f);

        private static float Amount(Room r) => r?.roomSettings?.GetEffectAmount(RoomSettings.RoomEffect.Type.VoidMelt) ?? 0f;

        private static float Map(float raw, float s) => raw > MeltFloor ? MeltFloor + (raw - MeltFloor) * s : raw * s;

        private static readonly ConditionalWeakTable<RoomCamera, float[]> Filtered = new ConditionalWeakTable<RoomCamera, float[]>();
    }
}
