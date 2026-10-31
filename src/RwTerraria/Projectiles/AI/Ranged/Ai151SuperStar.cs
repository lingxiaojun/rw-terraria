using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>超级星星炮的星：每命中一只生物就召来一道星斩。</summary>
    [AiStyle(151)]
    internal sealed class Ai151SuperStar : ProjAi
    {
        internal override void AI(Proj p)
        {
            p.Alpha = Mathf.Max(100, p.Alpha - 10);
            if (p.SoundDelay == 0)
            {
                p.SoundDelay = 20 + Random.Range(0, 40);
                ProjSound.Item(p, 9, p.Position);
            }
            p.Rotation += (Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y)) * 0.005f * p.Direction;
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 2; i++)
            {
                if (Random.Range(0, 8) != 0) continue;
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 228, 0f, 0f, 127);
                d.Velocity *= 0.25f;
                d.Scale = 1.3f;
                d.NoGravity = true;
                d.Velocity += Geom.Rotate(p.Velocity, Mathf.PI / 8f * (1f - 2 * i)) * 0.2f;
            }
        }

        internal override void OnHit(Proj p, Creature c)
        {
            Vector2 target = p.Host.CreatureCenter(c);
            float a = Random.value * Mathf.PI * 2f;
            Vector2 v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 200f;
            if (v.y < 0f) v.y *= -1f;
            v.y += 100f;
            Vector2 dir = Proj.SafeNormalize(v, Vector2.up) * 6f;
            p.NewChild(729, target - dir * 20f, dir, (int)(p.Damage * 0.75), 0f, 0f, target.y);
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < 7; i++) fx.NewDustDirect(p.Position, p.Width, p.Height, 58, p.Velocity.x * 0.1f, p.Velocity.y * 0.1f, 150, default, 0.8f);
            for (float k = 0f; k < 1f; k += 0.125f)
                fx.NewDustPerfect(p.Center, 278, Geom.Rotate(Vector2.up, k * Mathf.PI * 2f + Random.value * 0.5f) * (4f + Random.value * 4f), 150, new Color(0.39f, 0.58f, 0.93f)).NoGravity = true;
            for (float k = 0f; k < 1f; k += 0.25f)
                fx.NewDustPerfect(p.Center, 278, Geom.Rotate(Vector2.up, k * Mathf.PI * 2f + Random.value * 0.5f) * (2f + Random.value * 3f), 150, new Color(1f, 0.84f, 0f)).NoGravity = true;
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p), true);
    }
}
