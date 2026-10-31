using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>蜘蛛卵：破裂后孵出小蜘蛛。</summary>
    [AiType(378)]
    internal sealed class Ai014Ball : ProjAi
    {
        internal override bool FallThrough(Proj p) => false;

        internal override bool CanDamage(Proj p) => false;

        internal override void AI(Proj p)
        {
            if (p.LocalAi[0] == 0f) ProjSound.Item(p, 17, p.Position);
            p.LocalAi[0] = 1f;
            ProjectileHost host = p.Host;
            foreach (Creature c in ItemUser.Targets(p.Room))
                if (host.Chaseable(c) && host.CreatureRect(c).Overlaps(p.Box))
                {
                    p.Kill();
                    return;
                }
            p.Ai[0] += 1f;
            if (p.Ai[0] > 10f)
            {
                p.Ai[0] = 90f;
                if (p.Velocity.y == 0f && p.Velocity.x != 0f)
                {
                    p.Velocity.x *= 0.96f;
                    if (p.Velocity.x > -0.01f && p.Velocity.x < 0.01f) p.Kill();
                }
                p.Velocity.y += 0.2f;
            }
            p.Rotation += p.Velocity.x * 0.1f;
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (p.Velocity.x != last.x) p.Velocity.x = last.x * -0.5f;
            if (p.Velocity.y != last.y && last.y > 1f) p.Velocity.y = last.y * -0.5f;
            return false;
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 10; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 30);
                if (Random.Range(0, 2) == 0) d.NoGravity = true;
            }
            int n = Random.Range(2, 4);
            if (Random.Range(0, 5) == 0) n++;
            for (int i = 0; i < n; i++)
            {
                float x = p.Velocity.x * (1f + Random.Range(-20, 21) * 0.01f);
                float y = p.Velocity.y * (1f + Random.Range(-20, 21) * 0.01f);
                p.Host.Spawn(379, p.Center, new Vector2(x, y), p.Damage, p.KnockBack, 0, p.Item);
            }
        }
    }
}
