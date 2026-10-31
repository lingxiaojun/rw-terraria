using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>分节随从（百足翼）：头、身、尾逐节相连跟随。</summary>
    internal static class Ai121StardustDragon
    {
        internal static int HeadOf(int type) => type >= RwItems.CentiwingMinion && type <= RwItems.CentiwingMinion + 3 ? RwItems.CentiwingMinion : 0;
        internal static bool IsDragon(int type) => HeadOf(type) != 0;
        internal static bool IsHead(int type) => IsDragon(type) && type == HeadOf(type);
        internal static bool IsTail(int type) => IsDragon(type) && type == HeadOf(type) + 3;
        internal static bool IsBody(int type) => IsDragon(type) && !IsHead(type) && !IsTail(type);

        internal static int LengthDamage(int damage, float behind) => (int)(damage * (1f + Mathf.Clamp(behind, 0f, 50f) * 0.23f));

        internal static Proj Link(Proj p)
        {
            ProjectileHost host = p.Host;
            if (p.Ai[1] == 1f) p.Ai[1] = 0f;
            Proj ahead = host.BySerial((int)p.Ai[0]);
            if (ahead == null || !ahead.Active || HeadOf(ahead.Type) != HeadOf(p.Type) || IsTail(ahead.Type))
            {
                foreach (Proj o in host.All)
                {
                    if (!o.Active || HeadOf(o.Type) != HeadOf(p.Type) || o.LocalAi[1] != p.Ai[0]) continue;
                    p.Ai[0] = o.Serial;
                    o.LocalAi[1] = p.Serial;
                }
                return null;
            }
            ahead.LocalAi[0] = p.LocalAi[0] + 1f;
            if (!IsHead(ahead.Type)) ahead.LocalAi[1] = p.Serial;
            if (IsTail(p.Type) && IsHead(ahead.Type))
            {
                ahead.Kill();
                p.Kill();
                return null;
            }
            return ahead;
        }

        internal static void Follow(Proj p, Proj ahead, int size)
        {
            Vector2 aheadCenter = ahead.Center;
            float aheadRot = ahead.Rotation, scale = Mathf.Clamp(ahead.Scale, 0f, 50f);
            p.Alpha = Mathf.Max(0, p.Alpha - 42);
            p.Velocity = Vector2.zero;
            Vector2 d = aheadCenter - p.Center;
            if (aheadRot != p.Rotation) d = Geom.Rotate(d, MinionMath.WrapAngle(aheadRot - p.Rotation) * 0.1f);
            p.Rotation = MinionMath.ToRotation(d) + Mathf.PI / 2f;
            Resize(p, scale, size);
            if (d != Vector2.zero) p.Center = aheadCenter - d.normalized * 16f * scale;
            p.SpriteDirection = d.x > 0f ? 1 : -1;
        }

        private static void Resize(Proj p, float scale, int size)
        {
            Vector2 c = p.Center;
            p.Scale = scale;
            p.Width = p.Height = (int)(size * scale);
            p.Center = c;
        }

        internal static Proj Head(Proj p)
        {
            int head = HeadOf(p.Type);
            foreach (Proj o in p.Host.All)
                if (o.Active && o.Type == head) return o;
            return null;
        }

        internal static void Unlink(Proj seg)
        {
            if (!IsBody(seg.Type)) return;
            Proj ahead = seg.Host.BySerial((int)seg.Ai[0]);
            if (ahead == null) return;
            if (!IsHead(ahead.Type)) ahead.LocalAi[1] = seg.LocalAi[1];
            Proj behind = seg.Host.BySerial((int)seg.LocalAi[1]);
            if (behind == null) return;
            behind.Ai[0] = seg.Ai[0];
            behind.Ai[1] = 1f;
        }

        internal static bool? SharedImmunity(Proj p, Creature c)
        {
            if (IsHead(p.Type)) return null;
            Proj head = Head(p);
            if (head != null && head.LocalImmune.TryGetValue(c, out int t) && t != 0) return false;
            return null;
        }

        internal static void ShareHit(Proj p, Creature c)
        {
            if (IsHead(p.Type)) return;
            Proj head = Head(p);
            if (head != null) head.LocalImmune[c] = p.LocalCooldown;
        }
    }
}
