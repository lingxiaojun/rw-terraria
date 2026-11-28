using System;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>随从 AI 的角度与插值计算（泰拉 px，y 向下）。</summary>
    internal static class MinionMath
    {
        internal const float Pi = Mathf.PI, TwoPi = Mathf.PI * 2f;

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
    }
}
