using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>鞭炮爆炸：原地的伤害框，每只生物只打一次。</summary>
    [AiStyle(178)]
    internal sealed class Ai178FireExplosion : ProjAi
    {
        internal override void AI(Proj p)
        {
            if (p.LocalAi[0] == 0f) Burst(p);
            p.LocalAi[0] += 1f;
            if (p.LocalAi[0] >= 10f) p.Kill();
        }

        private static void Burst(Proj p)
        {
            ProjSound.Item(p, 14, p.Position);
            TileFeedback fx = TileFeedback.For(p.Room);
            float r = p.Width / 2f;
            for (int i = 0; i < 4; i++) fx.NewDustDirect(p.Position, p.Width, p.Height, 31, 0f, 0f, 100, default, 1.5f).Position = p.Center + InDisk(r);
            for (int j = 0; j < 30; j++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 200, default, 3.7f);
                d.Position = p.Center + InDisk(r);
                d.NoGravity = true;
                d.Velocity *= 3f;
                d = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 100, default, 1.5f);
                d.Position = p.Center + InDisk(r);
                d.Velocity *= 2f;
                d.NoGravity = true;
                d.FadeIn = 2.5f;
            }
            for (int k = 0; k < 10; k++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 0, default, 2.7f);
                d.Position = p.Center + OnRing(r);
                d.NoGravity = true;
                d.Velocity *= 3f;
            }
            for (int l = 0; l < 10; l++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 31, 0f, 0f, 0, default, 1.5f);
                d.Position = p.Center + OnRing(r);
                d.NoGravity = true;
                d.Velocity *= 3f;
            }
        }

        private static Vector2 InDisk(float r)
        {
            float a = Random.Range(-Mathf.PI, Mathf.PI);
            return new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * Random.value * r;
        }

        private static Vector2 OnRing(float r)
        {
            float a = Random.Range(-Mathf.PI, Mathf.PI);
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }

        internal override void Draw(Proj p, ProjDraw g) { }
    }
}
