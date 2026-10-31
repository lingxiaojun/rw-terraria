using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>随从的直线弹（音波）：直飞、撞墙消失。</summary>
    [AiType(967)]
    internal sealed class Ai028Shot : ProjAi
    {
        internal override void AI(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            p.LocalAi[0]++;
            if (p.LocalAi[0] >= 5f && p.TimeLeft % 3 == 0)
            {
                p.LocalAi[0] = 5f;
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 219, p.Velocity.x, p.Velocity.y, 0, default, 0.35f + Random.Range(-5, 5) * 0.01f);
                d.NoGravity = true;
                d.Velocity = p.Velocity * 1.5f;
            }
            if (++p.FrameCounter > 6)
            {
                p.FrameCounter = 0;
                if (++p.Frame >= p.Def.Frames) p.Frame = 0;
            }
            if (p.Ai[1] != 0f) return;
            p.Ai[1] = 1f;
            for (int i = 0; i < 10; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 219, p.Velocity.x, p.Velocity.y, 0, default, 0.4f + Random.Range(-20, 40) * 0.01f);
                d.NoGravity = true;
                d.Velocity = Geom.Rotate(p.Velocity * 0.5f, Random.Range(-0.5f, 0.5f));
            }
            ProjSound.Item(p, 60, p.Position);
        }

        internal override Rect DamageHitbox(Proj p)
        {
            Rect r = p.Box;
            return new Rect(r.x - 10f, r.y - 10f, r.width + 20f, r.height + 20f);
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 20; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 219, p.Velocity.x, p.Velocity.y, 0, default, 0.5f + Random.Range(-20, 40) * 0.01f);
                d.NoGravity = true;
                d.Velocity = Random.insideUnitCircle * 6f;
            }
        }
    }
}
