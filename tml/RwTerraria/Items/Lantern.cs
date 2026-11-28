using Microsoft.Xna.Framework;
using Terraria;

namespace RwTerraria.Items
{
    // 提灯发雨世界提灯的闪烁红橙光。
    public class Lantern() : RwItem
    {
        private float _flicker = 1f, _flickerTarget = 1f;

        public override bool Carried => true;

        public override void HoldItem(Player player) => Glow(player.Center + new Vector2(9f * player.direction, 0f));

        public override void PostUpdate() => Glow(Item.Center);

        private void Glow(Vector2 at)
        {
            static float Kick(float size) => (float)System.Math.Pow(Main.rand.NextFloat(), 3) * size * (Main.rand.NextBool() ? -1f : 1f);
            float f = MathHelper.Lerp(_flicker + Kick(0.1f), _flickerTarget, 0.05f);
            _flicker = f < _flickerTarget ? System.Math.Min(f + 1f / 30f, _flickerTarget) : System.Math.Max(f - 1f / 30f, _flickerTarget);
            if (Main.rand.NextFloat() < 0.2f) _flickerTarget = 1f + Kick(0.2f);
            _flickerTarget = MathHelper.Lerp(_flickerTarget, 1f, 0.01f);
            Lighting.AddLight(at, new Vector3(1f, 0.2f, 0f) * 2.5f * _flicker);
        }
    }
}
