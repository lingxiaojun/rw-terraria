using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 拴住（PlayerHold.Tether）：每个泰拉帧移动后，碰撞箱中心超出绳长就带碰撞拉回圈上，并去掉向外的速度；圈内照常移动。
    internal sealed partial class TerraBody
    {
        private void ApplyTether()
        {
            PlayerHold h = PlayerHold.For(_p);
            if (!h.Tethered) return;
            Vector2 a = TerraScale.ToTerra(h.TetherAnchor, _t.HeightPx * TerraScale.Px), c = _pos + new Vector2(W * 0.5f, H * 0.5f), d = c - a;
            float len = h.TetherLength / TerraScale.Px, dist = d.magnitude;
            if (dist <= len || dist < 0.01f) return;
            Vector2 n = d / dist, move = -n * (dist - len);
            int steps = Mathf.Min(64, Mathf.CeilToInt(move.magnitude / 8f));
            for (int i = 0; i < steps; i++)
            {
                Vector2 r = TerraCollision.TileCollision(_t, _pos, move / steps, W, H, false, false, out _, out float? floorY, out float? wallX);
                _pos += r;
                if (floorY.HasValue) _pos.y = floorY.Value - H;
                if (wallX.HasValue) _pos.x = wallX.Value;
            }
            float outward = Vector2.Dot(_vel, n);
            if (outward > 0f) _vel -= n * outward;
            _fallStart = TerraCollision.Cell(_pos.y);
        }
    }
}
