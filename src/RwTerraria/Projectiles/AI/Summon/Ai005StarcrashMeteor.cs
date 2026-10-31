using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>星坠流星：落到目标高度后才碰撞，消失时爆炸再结算一次。</summary>
    [AiType(1037)]
    internal sealed class Ai005StarcrashMeteor : ProjAi
    {
        internal override void AI(Proj p)
        {
            p.TileCollide = p.Position.y + p.Height >= p.Ai[1];
            p.Alpha = Mathf.Max(0, p.Alpha - 10);
            p.LocalAi[0] += (Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y)) * 0.01f * p.Direction;
            p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) - Mathf.PI / 2f;
            Trail(p);
        }

        private static void Trail(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            Vector2 nose = p.Center + Proj.SafeNormalize(p.Velocity, Vector2.zero) * 10f;
            for (int side = 1; side >= -1; side -= 2)
            {
                if (Random.Range(0, 2) != 0) continue;
                Vector2 perp = new Vector2(-p.Velocity.y, p.Velocity.x) * side;
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, Random.Range(0, 4) == 0 ? 6 : 31);
                d.Position = nose + perp;
                d.Velocity = (perp * 0.25f + p.Velocity / 3f) * 0.9f * Random.value;
                d.Scale *= 0.3f + 0.9f * Random.value;
                d.NoGravity = true;
            }
            if (!p.Wet)
            {
                TerraDust d = fx.NewDustPerfect(p.Center + Random.insideUnitCircle * 25f, 6);
                d.Velocity *= 0.5f;
                d.Scale *= 1.3f;
                d.FadeIn = 1f;
                d.NoGravity = true;
            }
        }

        internal override bool FallThrough(Proj p) => false;

        internal override void OnKill(Proj p)
        {
            Vector2 c = p.Center;
            p.Width = p.Height = 64;
            p.Center = c;
            p.Penetrate = -1;
            p.Explode(p.Box);
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 6; i++) fx.NewDustDirect(p.Position, p.Width, p.Height, 31, 0f, 0f, 100, default, 1.5f);
            if (p.Wet) return;
            for (int i = 0; i < 24; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 100, default, 2.5f);
                d.NoGravity = true;
                d.Velocity *= 3f;
                d = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 100, default, 1.5f);
                d.Velocity *= 2f;
                d.NoGravity = true;
            }
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p), true);
    }
}
