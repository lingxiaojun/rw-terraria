using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 粘着（只有蛛网）：碰到蛛网时速度被钳住、跳跃中断、不算摔落；移动中累计，超过 20~100 帧就把它扯掉。
    // 镜像时在镜像空间里照常规重力算，查蛛网用真实位置。
    internal sealed partial class TerraBody
    {
        private int _stickyBreak;

        private void StickyMovement()
        {
            Vector2 real = RealPos;
            if (!Cobwebs.Touching(_p.room, new Rect(real.x, real.y - 0.01f, W, H), out int sx, out int sy)) return;
            if (_vel != Vector2.zero && ++_stickyBreak > Random.Range(20, 100))
            {
                _stickyBreak = 0;
                Cobwebs.Break(_p.room, sx, sy);
            }
            _fallStart = TerraCollision.Cell(_pos.y);
            _jump = 0;
            _vel.x = Mathf.Clamp(_vel.x, -1f, 1f);
            _vel.x *= Mathf.Abs(_vel.x) > 0.75f ? 0.85f : 0.6f;
            _vel.y = Mathf.Clamp(_vel.y, -5f, 1f);
            _vel.y *= _vel.y < 0f ? 0.96f : 0.3f;
        }
    }
}
