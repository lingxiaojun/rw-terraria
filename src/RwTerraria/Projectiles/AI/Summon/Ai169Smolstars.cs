using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>刃杖小剑：待命时在玩家头顶排开，有目标时冲刺攻击。</summary>
    [AiStyle(169)]
    internal sealed class Ai169Smolstars : ProjAi
    {
        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            var owner = host.Owner;
            Vector2 home = new Vector2(owner.Center.x, owner.TopLeft.y) + new Vector2(0f, -30f);
            if (p.Type == 864 && p.Ai[0] == 0f)
            {
                Minions.GroupIndex(p, out int index, out int total);
                float step = MinionMath.TwoPi / total, period = total * 0.66f;
                Vector2 radius = new Vector2(30f, 6f) / 5f * (total - 1);
                float time = ProjectileHost.FrameCount / 60f % 3600f;
                Vector2 dir = Geom.Rotate(new Vector2(0f, 1f), step * index + time % period / period * MinionMath.TwoPi);
                home += Vector2.Scale(dir, radius);
                home = new Vector2(Mathf.Floor(home.x), Mathf.Floor(home.y));
            }
            if (p.Ai[0] == 0f)
            {
                Vector2 d = home - p.Center;
                float max = 10f + MinionMath.GetLerpValue(200f, 600f, d.magnitude, true) * 30f;
                if (d.magnitude >= 3000f) p.Center = home;
                p.Velocity = d;
                if (p.Velocity.magnitude > max) p.Velocity *= max / p.Velocity.magnitude;
                Creature t = Minions.FindTarget(p, 800f);
                if (t != null)
                {
                    p.Ai[0] = 60f;
                    p.Ai[1] = 1f;
                    MinionMath.SetTarget(p, t);
                }
                float angle = MinionMath.ToRotation(Proj.SafeNormalize(p.Velocity, new Vector2(0f, 1f))) + Mathf.PI / 2f;
                if (d.magnitude < 40f) angle = Mathf.PI / 2f + Mathf.PI / 2f;
                p.Rotation = MinionMath.AngleLerp(p.Rotation, angle, 0.2f);
                return;
            }
            if (p.Ai[0] == -1f)
            {
                if (p.Ai[1] == 0f)
                {
                    ProjSound.Play(p, Audio.TerraSoundID.Dig, p.Position);
                    p.Velocity += Random.insideUnitCircle.normalized * 4f;
                }
                p.Ai[1] += 1f;
                p.Rotation += p.Velocity.x * 0.1f + p.Velocity.y * 0.05f;
                p.Velocity *= 0.92f;
                if (p.Ai[1] >= 9f)
                {
                    p.Ai[0] = 0f;
                    p.Ai[1] = 0f;
                }
                return;
            }
            Creature target = MinionMath.Target(p);
            if (!host.Chaseable(target))
            {
                p.Ai[0] = -1f;
                p.Ai[1] = 0f;
            }
            else if (Vector2.Distance(owner.Center, Minions.Center(host, target)) >= 900f)
            {
                p.Ai[0] = 0f;
                p.Ai[1] = 0f;
            }
            else
            {
                p.Velocity = Minions.Center(host, target) - p.Center;
                if (p.Velocity.magnitude > 16f) p.Velocity *= 16f / p.Velocity.magnitude;
                float angle = MinionMath.ToRotation(Proj.SafeNormalize(p.Velocity, new Vector2(0f, 1f))) + Mathf.PI / 2f;
                p.Rotation = MinionMath.AngleLerp(p.Rotation, angle, 0.4f);
            }
            MinionMath.Separate(p, 0.1f, p.Width * 5, o => o.Type == p.Type);
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (p.Type == 864 && p.Ai[0] > 0f)
            {
                p.Ai[0] = -1f;
                p.Ai[1] = 0f;
            }
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p));
    }
}
