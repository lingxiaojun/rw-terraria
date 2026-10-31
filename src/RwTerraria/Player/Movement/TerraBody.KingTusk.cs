using RwTerraria.Core;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 王秃鹫鱼叉钩的线，照雨世界 KingTusks：绕墙角的绳总长超过线长时，超出量 × 弹性分给两端——扎墙全给人物，扎生物按质量比（越重越不动）。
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
                k.Reel(c.Up, c.Down);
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
                Vector2 corr = (k.Rope.AConnect - player).normalized * (excess * playerShare * k.Elasticity);
                Vector2 moved = TerraCollision.TileCollision(_t, _pos, new Vector2(corr.x, _mirrored ? -corr.y : corr.y), W, H, false, false, out _, out _, out _);
                _pos += moved;
                _vel = Vector2.ClampMagnitude(_vel + moved, RotMaxSpeed);
                _fallStart = TerraCollision.Cell(_pos.y);
            }
        }
    }
}
