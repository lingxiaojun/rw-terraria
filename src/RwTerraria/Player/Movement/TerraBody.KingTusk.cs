using RwTerraria.Core;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 王秃鹫鱼叉钩的线。
    internal sealed partial class TerraBody
    {
        private void SolveTusks(in Controls c)
        {
            TerraTiles t = RealTiles;
            Vector2 half = new Vector2(W * 0.5f, H * 0.5f);
            foreach (Proj p in ProjectileHost.For(_p).All)
            {
                KingTusk k = p.Tusk;
                if (k == null || !p.Active || p.Room != _p.room || p.Ai[0] < 2f) continue;
                BodyChunk chunk = p.Ai[0] == 3f ? k.Chunk : null;
                if (p.Ai[0] == 3f && chunk == null) continue;
                Vector2 player = Mir(_pos + half), anchor = chunk != null ? p.Host.ToTerra(chunk.pos) : p.Center;
                k.Rope.Update(t, player, anchor);
                bool payOut = k.Reel(c.Up, c.Down);
                float excess = k.Rope.TotalLength - k.Length;
                if (excess <= 0f) continue;
                k.Strain();
                float playerShare = chunk == null ? 1f : chunk.mass / (chunk.mass + _p.TotalMass);
                if (chunk != null)
                {
                    Vector2 v = (k.Rope.BConnect - anchor).normalized * (excess * (1f - playerShare) * k.Elasticity);
                    Vector2 r = new Vector2(v.x, -v.y) * TerraScale.Px;
                    chunk.pos += r;
                    chunk.vel += r;
                }
                Vector2 n = (k.Rope.AConnect - player).normalized;
                if (_mirrored) n.y = -n.y;
                Vector2 moved = MoveStepped(n * Mathf.Min(excess * playerShare * k.Elasticity, MaxRopePull));
                RopeVelocity(n, payOut ? -KingTusk.ReelSpeed : Vector2.Dot(moved, n));
                _vel = Vector2.ClampMagnitude(_vel, RotMaxSpeed);
                _fallStart = TerraCollision.Cell(_pos.y);
            }
        }
    }
}
