using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>随从 AI 用到的角度与插值计算，坐标为泰拉 px（y 向下）。</summary>
    internal static class MinionMath
    {
        internal const float Pi = Mathf.PI, TwoPi = Mathf.PI * 2f;

        internal static float ToRotation(Vector2 v) => Mathf.Atan2(v.y, v.x);

        internal static Vector2 ToRotationVector2(float a) => new Vector2(Mathf.Cos(a), Mathf.Sin(a));

        internal static float WrapAngle(float a)
        {
            a = (float)Math.IEEERemainder(a, TwoPi);
            if (a <= -Pi) a += TwoPi;
            else if (a > Pi) a -= TwoPi;
            return a;
        }

        internal static float AngleLerp(float cur, float target, float amount)
        {
            float angle;
            if (target < cur)
            {
                float t2 = target + TwoPi;
                angle = t2 - cur > cur - target ? Mathf.LerpUnclamped(cur, target, amount) : Mathf.LerpUnclamped(cur, t2, amount);
            }
            else
            {
                if (!(target > cur)) return cur;
                float t2 = target - TwoPi;
                angle = target - cur > cur - t2 ? Mathf.LerpUnclamped(cur, t2, amount) : Mathf.LerpUnclamped(cur, target, amount);
            }
            return WrapAngle(angle);
        }

        internal static float AngleTowards(float cur, float target, float maxChange)
        {
            cur = WrapAngle(cur);
            target = WrapAngle(target);
            if (cur < target) { if (target - cur > Pi) cur += TwoPi; }
            else if (cur - target > Pi) cur -= TwoPi;
            cur += Mathf.Clamp(target - cur, -maxChange, maxChange);
            return WrapAngle(cur);
        }

        internal static float GetLerpValue(float from, float to, float t, bool clamped)
        {
            if (clamped)
            {
                if (from < to) { if (t < from) return 0f; if (t > to) return 1f; }
                else { if (t < to) return 1f; if (t > from) return 0f; }
            }
            return (t - from) / (to - from);
        }

        internal static Vector2 SmoothStep(Vector2 a, Vector2 b, float amount)
        {
            float t = Mathf.Clamp01(amount);
            t = t * t * (3f - 2f * t);
            return a + (b - a) * t;
        }

        internal static void Separate(Proj p, float push, float range, Func<Proj, bool> same)
        {
            foreach (Proj o in p.Host.All)
            {
                if (o == p || !o.Active || !same(o)) continue;
                if (Mathf.Abs(p.Position.x - o.Position.x) + Mathf.Abs(p.Position.y - o.Position.y) >= range) continue;
                p.Velocity.x += p.Position.x < o.Position.x ? -push : push;
                p.Velocity.y += p.Position.y < o.Position.y ? -push : push;
            }
        }

        private sealed class Ref { internal Creature Target; }
        private static readonly ConditionalWeakTable<Proj, Ref> Refs = new ConditionalWeakTable<Proj, Ref>();

        internal static Creature Target(Proj p) => Refs.TryGetValue(p, out Ref r) ? r.Target : null;

        internal static void SetTarget(Proj p, Creature c) => Refs.GetOrCreateValue(p).Target = c;
    }
}
