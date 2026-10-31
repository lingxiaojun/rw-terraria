using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>血蝙蝠：待命时贴在玩家身边，有目标时攻击。</summary>
    [AiStyle(156)]
    internal sealed class Ai156BatOfLight : ProjAi
    {
        internal override bool AutoDirection => false;

        internal override void AI(Proj p)
        {
            var owner = p.Host.Owner;
            if (++p.FrameCounter >= 6)
            {
                p.FrameCounter = 0;
                if (++p.Frame >= p.Def.Frames - 1) p.Frame = 0;
            }
            p.SpriteDirection = p.Velocity.x != 0f ? (int)Mathf.Sign(p.Velocity.x) : owner.Direction;
            Think(p);
        }

        internal override void AfterMove(Proj p)
        {
            p.Direction = p.Velocity.x < 0f ? -1 : 1;
        }

        private static void Think(Proj p)
        {
            const int num = 66, num2 = 59;
            var owner = p.Host.Owner;
            if (Vector2.Distance(owner.Center, p.Center) > 2000f)
            {
                p.Ai[0] = 0f;
                p.Ai[1] = 0f;
            }
            if (p.Ai[0] == 0f)
            {
                Minions.GroupIndex(p, out int index, out int total);
                p.Velocity = Vector2.zero;
                p.Center = MinionMath.SmoothStep(p.Center, IdlePosition(p, index, total), 0.45f);
                if (Random.Range(0, 20) == 0)
                {
                    Creature t = TryAttacking(p);
                    if (t != null) StartAttack(p, t, num);
                }
                return;
            }
            Creature target = MinionMath.Target(p);
            if (!p.Host.Chaseable(target))
            {
                p.Ai[0] = 0f;
                return;
            }
            p.Ai[0] -= 1f;
            if (p.Ai[0] >= num2)
            {
                p.Velocity *= 0.8f;
                if (p.Ai[0] == num2)
                {
                    p.LocalAi[0] = p.Center.x;
                    p.LocalAi[1] = p.Center.y;
                }
                return;
            }
            float lerp = MinionMath.GetLerpValue(num2, 0f, p.Ai[0], true);
            Vector2 from = new Vector2(p.LocalAi[0], p.LocalAi[1]);
            if (lerp >= 0.5f) from = owner.Center;
            Vector2 tc = Minions.Center(p.Host, target);
            float dirRot = MinionMath.ToRotation(tc - from);
            float start = tc.x > from.x ? -Mathf.PI : Mathf.PI;
            float arc = start + -start * lerp * 2f;
            Vector2 sp = MinionMath.ToRotationVector2(arc);
            sp.y *= Mathf.Sin(p.Serial * 2.3f) * 0.5f;
            sp = Geom.Rotate(sp, dirRot);
            float radius = (tc - from).magnitude / 2f;
            p.Center = Vector2.Lerp(from, tc, 0.5f) + sp * radius;
            p.Velocity = MinionMath.ToRotationVector2(MinionMath.WrapAngle(dirRot + arc)) * 10f;
            p.Position -= p.Velocity;
            if (p.Ai[0] == 0f)
            {
                Creature next = TryAttacking(p);
                if (next != null)
                {
                    StartAttack(p, next, num);
                    return;
                }
                p.Ai[1] = 0f;
            }
        }

        private static void StartAttack(Proj p, Creature t, int timer)
        {
            p.LocalImmune.Clear();
            p.Ai[0] = timer;
            p.Ai[1] = 1f;
            MinionMath.SetTarget(p, t);
        }

        private static Creature TryAttacking(Proj p)
        {
            ProjectileHost host = p.Host;
            Vector2 center = host.OwnerBody.Center;
            Creature ot = host.MinionTarget;
            if (host.Chaseable(ot) && Vector2.Distance(Minions.Center(host, ot), center) <= 1000f && Minions.CanHitWithOwnBody(p, ot)) return ot;
            Creature best = null;
            float bestD = -1f;
            foreach (Creature c in ItemUser.Targets(p.Room))
            {
                if (!host.Chaseable(c)) continue;
                float d = Vector2.Distance(Minions.Center(host, c), center);
                if (d > 1000f || (d > bestD && bestD != -1f) || !Minions.CanHitWithOwnBody(p, c)) continue;
                bestD = d;
                best = c;
            }
            return best;
        }

        private static Vector2 IdlePosition(Proj p, int index, int total)
        {
            float mid = (total - 1f) / 2f;
            return p.Host.Owner.Center - Geom.Rotate(new Vector2(0f, 1f), 4.3982296f / total * (index - mid)) * 40f;
        }

        // 待命（ai0 = 0）不伤害
        internal override bool CanDamage(Proj p) => p.Ai[0] != 0f;

        internal override void Draw(Proj p, ProjDraw g)
        {
            g.Centered(p, ProjDraw.Opacity(p));
        }
    }
}
