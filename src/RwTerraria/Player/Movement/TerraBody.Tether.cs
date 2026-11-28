using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 拴住：碰撞箱中心超出绳长就拉回圈上。
    internal sealed partial class TerraBody
    {
        private void ApplyTether()
        {
            PlayerHold h = PlayerHold.For(_p);
            if (!h.Tethered) return;
            Vector2 a = TerraScale.ToTerra(h.TetherAnchor, _t.HeightPx * TerraScale.Px), c = _pos + new Vector2(W * 0.5f, H * 0.5f), d = c - a;
            float len = h.TetherLength / TerraScale.Px, dist = d.magnitude;
            if (dist <= len || dist < 0.01f) return;
            Vector2 n = -d / dist;
            MoveStepped(n * (dist - len));
            RopeVelocity(n, 0f);
            _fallStart = TerraCollision.Cell(_pos.y);
        }

        /// <summary>朝锚点的速度只取不叠，绳子不会越拉越快。</summary>
        private void RopeVelocity(Vector2 n, float rate)
        {
            float inward = Vector2.Dot(_vel, n);
            if (inward < rate) _vel += n * (rate - inward);
        }
    }
}
