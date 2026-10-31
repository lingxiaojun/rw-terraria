using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 泰拉翅膀粒子：按住跳跃滑翔时、以及 WingFrame 里随动画帧生成的。
    internal sealed partial class TerraBody
    {
        private void GlideWingDust()
        {
            if (_visWings == 4)
            {
                WingRocketSound(13, 60);
                Vector2 p = RealPos;
                float x = p.x + W / 2 + (_dir > 0 ? -26f : 16f), y = p.y + H - 18f;
                if (Random.Range(0, 2) == 1)
                {
                    x = p.x + W / 2 + (_dir > 0 ? -20f : 8f);
                    y += 6f;
                }
                TerraDust d = Fx.NewDustDirect(new Vector2(x, y), 8, 8, 6, 0f, 0f, 100, default, 1.5f);
                d.Velocity.x *= 0.3f;
                d.Velocity.y += 10f;
                d.NoGravity = true;
                d.NoLightEmittance = NoWingLight;
            }
        }

        private void JetpackWingDust(bool hoverUp)
        {
            Vector2 p = RealPos, v = RealVel;
            int n = hoverUp ? 4 : 2;
            for (int i = 0; i < n; i++)
            {
                float x = p.x + W / 2 + (_dir > 0 ? -26f : 16f), y = p.y + H - 18f;
                if (i == 1 || i == 3)
                {
                    x = p.x + W / 2 + (_dir > 0 ? -20f : 8f);
                    y += 6f;
                }
                if (i > 1) y += v.y;
                TerraDust d = Fx.NewDustDirect(new Vector2(x, y), 8, 8, 6, 0f, 0f, 100, default, 1.75f);
                d.Velocity.x *= 0.1f;
                d.Velocity.y = d.Velocity.y + 2f * _gravDir - v.y * 0.3f;
                d.NoGravity = true;
                d.NoLightEmittance = NoWingLight;
                if (n == 4) d.Velocity.y += 6f;
            }
        }
    }
}
