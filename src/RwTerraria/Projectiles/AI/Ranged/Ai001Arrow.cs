using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>箭、子弹与各种直线弹的每帧飞行、追踪与拖尾；消失、撞墙、命中见 Ai001Kill.cs。</summary>
    [AiStyle(1)]
    internal sealed partial class Ai001Arrow : ProjAi
    {
        // 不累加 ai[0]（因而不下落）的类型
        private static readonly HashSet<int> NoCounter = new HashSet<int> { 5, 14, 20, 36, 38, 88, 158, 159, 160, 161, 242, 265, 286, 287, 462, 469, 472, 485, 876, 981 };
        private static readonly HashSet<int> FadeIn15 = new HashSet<int> { 14, 20, 36, 158, 159, 160, 161, 286, 287 };

        private sealed class Lock { internal Creature Target; }
        private static readonly ConditionalWeakTable<Proj, Lock> Locks = new ConditionalWeakTable<Proj, Lock>();

        private static TileFeedback Fx(Proj p) => TileFeedback.For(p.Room);
        private static int R(int n) => Random.Range(0, n);
        private static int R(int a, int b) => Random.Range(a, b);
        private static float ToRot(Vector2 v) => Mathf.Atan2(v.y, v.x);
        private static Rect Box(Proj p, Creature c) => p.Host.CreatureRect(c);

        internal override void AI(Proj p)
        {
            int t = p.Type;
            if (t == 469 && p.Wet)
            {
                p.Kill();
                return;
            }
            if (t == 88) GrowLaser(p);
            if (t == 20 && p.Scale < 3f) GrowSpaceGun(p);
            if (t == 469)
            {
                p.LocalAi[1] += 1f;
                if (p.LocalAi[1] > 2f) p.Alpha = Mathf.Max(0, p.Alpha - 50);
            }
            if (t == 41)
            {
                Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 31, 0f, 0f, 100, default, 1.6f).NoGravity = true;
                Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 100, default, 2f).NoGravity = true;
            }
            if (FadeIn15.Contains(t)) p.Alpha = Mathf.Max(0, p.Alpha - 15);
            if (t == 242)
            {
                if (p.Alpha > 0) p.Alpha -= (byte)(p.Velocity.magnitude * 0.9);
                if (p.Alpha < 0) p.Alpha = 0;
            }
            FirstFrameSound(p);
            if (t == 88) p.Alpha = Mathf.Max(0, p.Alpha - 10);
            if (!NoCounter.Contains(t)) p.Ai[0] += 1f;
            if (t == 837)
            {
                if (p.Alpha > 0) p.Alpha -= 50;
                if (p.Alpha < 0) p.Alpha = 0;
                if (++p.Frame > 2) p.Frame = 0;
                for (int i = 0; i < 2; i++)
                {
                    TerraDust d = Fx(p).NewDustDirect(p.Position + new Vector2(4f, 4f), p.Width - 8, p.Height - 8, 6, p.Velocity.x * 0.2f, p.Velocity.y * 0.2f, 100, default, 2f);
                    d.Position -= p.Velocity * 2f;
                    d.NoGravity = true;
                    d.Velocity *= 0.3f;
                }
            }
            if (t == 265)
            {
                if (p.Alpha > 0) p.Alpha -= 50;
                if (p.Alpha < 0) p.Alpha = 0;
                if (p.Alpha == 0)
                {
                    TerraDust d = Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 163, p.Velocity.x, p.Velocity.y, 100, default, 1.2f);
                    d.NoGravity = true;
                    d.Velocity = d.Velocity * 0.3f - p.Velocity * 0.4f;
                }
            }
            if (t == 981 && R(6) == 0)
            {
                TerraDust d = Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 279, p.Velocity.x, p.Velocity.y, 100, default, 1.2f);
                d.NoLightEmittance = true;
                d.NoGravity = true;
                d.Velocity *= 0.2f;
            }
            if (t == 837) Homing(p);
            else Gravity(p);
            Rotate(p);
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
        }

        private static void Gravity(Proj p)
        {
            if (p.Type == 267)
            {
                Dart(p);
                return;
            }
            if (p.Ai[0] >= 15f)
            {
                p.Ai[0] = 15f;
                p.Velocity.y += 0.1f;
            }
        }

        private static void Rotate(Proj p)
        {
            int t = p.Type;
            float r = ToRot(p.Velocity);
            switch (t)
            {
                case 837:
                    p.SpriteDirection = p.Direction;
                    p.Rotation = p.Direction < 0 ? Mathf.Atan2(-p.Velocity.y, -p.Velocity.x) : r;
                    return;
                case 469:
                    p.SpriteDirection = p.Velocity.x > 0f ? -1 : 1;
                    p.Rotation = r + 1.57f;
                    return;
                case 485:
                    Hellwing(p);
                    return;
            }
            p.Rotation = r + 1.57f;
        }

        // 激光步枪：ai[0] 为额外更新数；逐渐变大，每 8 帧加伤害与穿透
        private static void GrowLaser(Proj p)
        {
            if (p.Ai[0] != 0f) p.ExtraUpdates = (int)p.Ai[0];
            if (p.Scale >= 4f) return;
            p.Scale = Mathf.Min(4f, p.Scale + 0.053f);
            p.KnockBack *= 1.0045f;
            p.LocalAi[0] += 1f;
            if (p.LocalAi[0] < 8f) return;
            p.LocalAi[0] = 0f;
            p.Damage += R(1, 4);
            p.Penetrate += R(0, 2);
        }

        private static void GrowSpaceGun(Proj p)
        {
            p.Scale = Mathf.Min(3f, p.Scale + 0.0189f);
            p.KnockBack *= 1.0025f;
            p.LocalAi[0] += 1f;
            if (p.LocalAi[0] < 25f) return;
            p.LocalAi[0] = 0f;
            p.Damage += R(1, 3);
            p.Penetrate++;
        }

        private static Creature Nearest(Proj p, float range, bool manhattan, bool needLine = true)
        {
            Creature best = null;
            float bestD = range;
            Vector2 at = p.Center;
            foreach (Creature c in Targeting.Hostiles(p.Room))
            {
                if (!Targeting.CanBeChasedBy(c, p.Room)) continue;
                Vector2 cc = Box(p, c).center;
                float d = manhattan ? Mathf.Abs(at.x - cc.x) + Mathf.Abs(at.y - cc.y) : Vector2.Distance(at, cc);
                if (d >= bestD || (needLine && !p.Host.CanHitLine(at, cc))) continue;
                bestD = d;
                best = c;
            }
            return best;
        }

        private static void Homing(Proj p)
        {
            float speed = p.LocalAi[0];
            if (speed == 0f) p.LocalAi[0] = speed = p.Velocity.magnitude;
            p.Alpha = Mathf.Max(0, p.Alpha - 25);
            Lock l = Locks.GetOrCreateValue(p);
            if (l.Target == null) l.Target = Nearest(p, 300f, true);
            if (l.Target == null || !p.Friendly) return;
            Creature c = l.Target;
            if (c.dead || c.room != p.Room || !Targeting.CanBeChasedBy(c, p.Room)) { l.Target = null; return; }
            Vector2 tc = Box(p, c).center;
            if (Mathf.Abs(p.Center.x - tc.x) + Mathf.Abs(p.Center.y - tc.y) >= 1000f) return;
            Vector2 d = tc - p.Center;
            d *= speed / Mathf.Max(1e-4f, d.magnitude);
            p.Velocity = (p.Velocity * 31f + d) / 32f;
        }

        // 出膛第一帧的声音（ai[1] 置 1 只播一次）
        private static void FirstFrameSound(Proj p)
        {
            int t = p.Type;
            if (t == 472 && p.LocalAi[0] == 0f)
            {
                p.LocalAi[0] = 1f;
                ProjSound.Item(p, 17, p.Position);
                return;
            }
            if (t != 462 || p.Ai[1] != 0f) return;
            p.Ai[1] = 1f;
            ProjSound.Play(p, Audio.TerraSoundID.ItemN(R(2) == 0 ? 124 : 125), p.Position);
        }

        private static void Dart(Proj p)
        {
            p.LocalAi[0] += 1f;
            if (p.LocalAi[0] > 3f) p.Alpha = 0;
            if (p.Ai[0] >= 20f)
            {
                p.Ai[0] = 20f;
                p.Velocity.y += 0.075f;
            }
        }

        // 地狱蝙蝠：速度 1/40 插值到 (ai[0], ai[1])
        private static void Hellwing(Proj p)
        {
            if (p.Ai[0] == 0f && p.Ai[1] == 0f)
            {
                p.Ai[0] = p.Velocity.x;
                p.Ai[1] = p.Velocity.y;
            }
            p.Velocity = (p.Velocity * 39f + new Vector2(p.Ai[0], p.Ai[1])) / 40f;
            TerraDust d = Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 6);
            d.NoGravity = true;
            d.Velocity *= 0.2f;
            d.Position = (d.Position + p.Center) / 2f;
            if (++p.FrameCounter >= 2)
            {
                p.FrameCounter = 0;
                if (++p.Frame >= 5) p.Frame = 0;
            }
            if (p.Velocity.x < 0f)
            {
                p.SpriteDirection = -1;
                p.Rotation = Mathf.Atan2(-p.Velocity.y, -p.Velocity.x);
            }
            else
            {
                p.SpriteDirection = 1;
                p.Rotation = ToRot(p.Velocity);
            }
        }

        internal override void AfterMove(Proj p)
        {
            int t = p.Type;
            if (p.Friendly && p.Def.Arrow && p.ExtraUpdates < 1 && p.Owner.Stats.Flag("magicQuiver")) p.ExtraUpdates = 1;
            TileFeedback fx = Fx(p);
            switch (t)
            {
                case 2: fx.NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 100); break;
                case 4:
                    if (R(5) == 0) fx.NewDustDirect(p.Position, p.Width, p.Height, 14, 0f, 0f, 150, default, 1.1f);
                    break;
                case 5:
                    fx.NewDustDirect(p.Position, p.Width, p.Height, R(3) == 0 ? 15 : R(2) == 0 ? 57 : 58, p.Velocity.x * 0.5f, p.Velocity.y * 0.5f, 150, default, 1.2f);
                    break;
            }
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Generic(p, 0f, 0f, p.Type == 14 || p.Light > 0f);
    }
}
