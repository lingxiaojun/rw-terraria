using System.Runtime.CompilerServices;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>地面随从（吸血蛙、雪怪、小玉米）：跟随主人、冲向目标并攻击。</summary>
    [AiStyle(67)]
    internal sealed class Ai067Pirates : ProjAi
    {
        private sealed class State
        {
            internal bool FallThrough;
            internal float StepSpeed, GfxOffY;
        }

        private static readonly ConditionalWeakTable<Proj, State> States = new ConditionalWeakTable<Proj, State>();

        private static State S(Proj p) => States.GetValue(p, x => new State());

        internal override bool AutoDirection => false;

        internal override bool FallThrough(Proj p) => S(p).FallThrough;

        internal override bool OnTileCollide(Proj p, Vector2 lastVelocity) => false;

        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            var owner = host.Owner;
            Player pl = host.Player;
            State st = S(p);
            DecayGfxOffY(p, st);
            int type = p.Type;
            bool frog = type == 758;
            bool flinx = type == 951;
            bool cob = type == 1036;
            const float gravity = 0.4f;
            if (cob)
            {
                if (pl.dead) { p.Kill(); return; }
                if (owner.Stats.Flag("cobWhipBuff")) p.TimeLeft = 2;
            }
            int range = 450;
            const float maxDist = 500f, maxDistY = 300f;
            if (flinx || frog) range = 800;
            Vector2 home = owner.Center;
            int halfW = TerraScale.PlayerW / 2, dir = owner.Direction;
            if (flinx) home.x -= (45 + halfW) * dir + p.MinionPos * 30 * dir;
            else if (frog) home.x -= (35 + halfW) * dir + p.MinionPos * 40 * dir;

            st.FallThrough = owner.TopLeft.y + TerraScale.PlayerH - 12f > p.Position.y + p.Height;
            p.Friendly = false;
            int restTime = 0, attackTime = 15;
            Creature target = null;
            bool melee = true;
            if (cob) { attackTime = 5; restTime = 0; melee = false; p.Friendly = true; }
            if (flinx) { melee = false; p.Friendly = true; }
            if (frog) { p.Friendly = true; attackTime = 20; restTime = 60; }
            if (p.Ai[0] == 0f) target = Minions.FindTarget(p, range, true, !cob);
            if (p.Ai[0] == 1f) FlyBack(p, frog, flinx);
            if (p.Ai[0] == 2f && p.Ai[1] < 0f)
            {
                p.Friendly = false;
                p.Ai[1] += 1f;
                if (attackTime >= 0)
                {
                    p.Ai[1] = 0f;
                    p.Ai[0] = 0f;
                    return;
                }
            }
            else if (p.Ai[0] == 2f)
            {
                p.SpriteDirection = p.Direction;
                p.Rotation = 0f;
                if (frog)
                {
                    float t = (attackTime - p.Ai[1]) / attackTime;
                    if (t > 0.25f && t < 0.75f) p.Friendly = true;
                    int f = (int)(t * 5f);
                    if (f > 2) f = 4 - f;
                    p.Frame = p.Velocity.y != 0f ? 21 + f : 18 + f;
                    if (p.Velocity.y == 0f) p.Velocity.x *= 0.8f;
                }
                p.Velocity.y += 0.4f;
                if (p.Velocity.y > 10f) p.Velocity.y = 10f;
                p.Ai[1] -= 1f;
                if (p.Ai[1] <= 0f)
                {
                    if (restTime <= 0)
                    {
                        p.Ai[1] = 0f;
                        p.Ai[0] = 0f;
                        return;
                    }
                    p.Ai[1] = -restTime;
                }
            }
            Rect targetRect = default;
            if (target != null)
            {
                float reach = frog ? 50f : 20f;
                targetRect = host.CreatureRect(target);
                Vector2 c = targetRect.center;
                home = c;
                if (Minions.IsInRangeOfMeOrMyOwner(p, target, range, out _, out _, out _))
                {
                    TryJumpingToTarget(p, c);
                    if (melee && Vector2.Distance(p.Center, home) < reach)
                    {
                        if (p.Velocity.magnitude > 10f) p.Velocity /= p.Velocity.magnitude / 10f;
                        p.Ai[0] = 2f;
                        p.Ai[1] = attackTime;
                        p.Direction = c.x - p.Center.x > 0f ? 1 : -1;
                    }
                }
                if (frog) home.x += 20 * -(c.x - p.Center.x < 0f ? -1 : 1);
            }
            if (p.Ai[0] == 0f && target == null && !cob)
            {
                bool fly = false;
                Vector2 v = owner.Center - p.Center;
                if (v.magnitude > 2000f) p.Position = owner.Center - new Vector2(p.Width, p.Height) / 2f;
                else if (v.magnitude > maxDist || Mathf.Abs(v.y) > maxDistY)
                {
                    fly = true;
                    if (p.Velocity.y > 0f && v.y < 0f) p.Velocity.y = 0f;
                    if (p.Velocity.y < 0f && v.y > 0f) p.Velocity.y = 0f;
                }
                if (fly) p.Ai[0] = 1f;
            }
            if (p.Ai[0] == 0f || p.Ai[0] == 3f)
                Walk(p, st, home, target, targetRect, frog, flinx, cob, maxDist, maxDistY, gravity);
        }

        private static void FlyBack(Proj p, bool frog, bool flinx)
        {
            var owner = p.Host.Owner;
            Vector2 pv = owner.Velocity;
            p.TileCollide = false;
            const float accel = 0.2f;
            float speed = 10f;
            const int near = 200;
            if (speed < Mathf.Abs(pv.x) + Mathf.Abs(pv.y)) speed = Mathf.Abs(pv.x) + Mathf.Abs(pv.y);
            Vector2 to = owner.Center - p.Center;
            float d = to.magnitude;
            if (d > 2000f) p.Position = owner.Center - new Vector2(p.Width, p.Height) / 2f;
            if (d < near && pv.y == 0f && p.Position.y + p.Height <= owner.TopLeft.y + TerraScale.PlayerH && !p.Host.SolidCollision(p.Position, p.Width, p.Height))
            {
                p.Ai[0] = 0f;
                if (p.Velocity.y < -6f) p.Velocity.y = -6f;
            }
            if (d < 60f) p.LocalAi[0] = 0f;
            else
            {
                to = to.normalized * speed;
                if (p.Velocity.x < to.x) { p.Velocity.x += accel; if (p.Velocity.x < 0f) p.Velocity.x += accel * 1.5f; }
                if (p.Velocity.x > to.x) { p.Velocity.x -= accel; if (p.Velocity.x > 0f) p.Velocity.x -= accel * 1.5f; }
                if (p.Velocity.y < to.y) { p.Velocity.y += accel; if (p.Velocity.y < 0f) p.Velocity.y += accel * 1.5f; }
                if (p.Velocity.y > to.y) { p.Velocity.y -= accel; if (p.Velocity.y > 0f) p.Velocity.y -= accel * 1.5f; }
            }
            if (p.Velocity.x != 0f) p.SpriteDirection = (int)Mathf.Sign(p.Velocity.x);
            if (flinx)
            {
                if (++p.FrameCounter > 3) { p.Frame++; p.FrameCounter = 0; }
                if (p.Frame < 2 || p.Frame >= p.Def.Frames) p.Frame = 2;
                p.Rotation = AngleTowards(p.Rotation, p.Rotation + 0.25f * p.SpriteDirection, 0.25f);
            }
            if (frog)
            {
                const int rate = 3;
                if (++p.FrameCounter >= rate * 4) p.FrameCounter = 0;
                p.Frame = 14 + p.FrameCounter / rate;
                p.Rotation = p.Velocity.x * 0.15f;
            }
        }

        private static void Walk(Proj p, State st, Vector2 home, Creature target, Rect targetRect, bool frog, bool flinx, bool cob, float maxDist, float maxDistY, float gravity)
        {
            ProjectileHost host = p.Host;
            var owner = host.Owner;
            Vector2 oc = owner.Center, pv = owner.Velocity, size = new Vector2(p.Width, p.Height);
            var tiles = new TerraTiles(FineGrid.For(p.Room));
            if (target == null)
            {
                if (p.Distance(oc) > 60f && p.Distance(home) > 60f && Mathf.Sign(home.x - oc.x) != Mathf.Sign(p.Center.x - oc.x)) home = oc;
                Vector2 r = CenteredTopLeft(home, size);
                for (int j = 0; j < 20; j++)
                {
                    if (host.SolidCollision(r, p.Width, p.Height)) break;
                    r.y += 16f;
                    home.y += 16f;
                }
                Vector2 v8 = TerraCollision.TileCollision(tiles, oc - size / 2f, home - oc, p.Width, p.Height, false, false, out _, out _, out _);
                home = oc - size / 2f + v8 + size / 2f;
                if (p.Distance(home) < 32f && p.Ai[0] != 3f)
                {
                    if (Vector2.Distance(oc, p.Center) < Vector2.Distance(oc, home)) home = p.Center;
                }
                Vector2 v9 = oc - home;
                if (v9.magnitude > maxDist || Mathf.Abs(v9.y) > maxDistY)
                {
                    Vector2 r2 = CenteredTopLeft(oc, size), v10 = home - oc, last = r2;
                    for (float t = 0f; t < 1f; t += 0.05f)
                    {
                        Vector2 at = r2 + v10 * t;
                        if (host.SolidCollision(at, p.Width, p.Height)) break;
                        last = at;
                    }
                    home = last + size / 2f;
                }
            }
            p.TileCollide = true;
            float accel = 0.5f, maxV = 4f, cap = 4f;
            const float accelSlow = 0.1f;
            bool hasTarget = target != null;
            if (flinx && hasTarget) { accel = 0.65f; maxV = 5.5f; cap = 5.5f; }
            if (frog && hasTarget) { accel = 0.7f; maxV = 6f; cap = 6f; }
            if (cap < Mathf.Abs(pv.x) + Mathf.Abs(pv.y))
            {
                cap = Mathf.Abs(pv.x) + Mathf.Abs(pv.y);
                accel = 0.7f;
            }
            int moveDir = 0;
            bool jump = false;
            float dx = home.x - p.Center.x;
            Vector2 v13 = home - p.Center;
            if (Mathf.Abs(dx) > 5f)
            {
                if (dx < 0f)
                {
                    moveDir = -1;
                    p.Velocity.x -= p.Velocity.x > -maxV ? accel : accelSlow;
                }
                else
                {
                    moveDir = 1;
                    p.Velocity.x += p.Velocity.x < maxV ? accel : accelSlow;
                }
                bool jumpy = !cob;
                if (frog && !hasTarget) jumpy = false;
                if (flinx) jumpy = hasTarget && targetRect.Overlaps(p.Box);
                if (jumpy) jump = true;
            }
            else
            {
                p.Velocity.x *= 0.9f;
                if (Mathf.Abs(p.Velocity.x) < accel * 2f) p.Velocity.x = 0f;
            }
            bool wallCheck = Mathf.Abs(v13.x) >= 64f || (v13.y <= -48f && Mathf.Abs(v13.x) >= 8f);
            if (moveDir != 0 && wallCheck)
            {
                int tx = (int)(p.Position.x + p.Width / 2) / 16 + moveDir + (int)p.Velocity.x;
                int ty = (int)p.Position.y / 16;
                for (int k = ty; k < ty + p.Height / 16 + 1; k++)
                    if (tiles.Solid(tx, k)) jump = true;
            }
            if (cob && p.Velocity.x != 0f) jump = true;
            TerraCollision.StepUp(tiles, ref p.Position, p.Velocity, p.Width, p.Height, ref st.StepSpeed, ref st.GfxOffY, false);
            float lift = Geom.LerpValue(0f, 100f, v13.y) * Geom.LerpValue(-2f, -6f, p.Velocity.y);
            if (p.Velocity.y == 0f && jump)
            {
                for (int l = 0; l < 3; l++)
                {
                    int x = (int)(p.Position.x + p.Width / 2) / 16;
                    if (l == 0) x = (int)p.Position.x / 16;
                    if (l == 2) x = (int)(p.Position.x + p.Width) / 16;
                    int y = (int)(p.Position.y + p.Height) / 16;
                    if (!tiles.Solid(x, y) && !tiles.Platform(x, y)) continue;
                    x = (int)(p.Position.x + p.Width / 2) / 16 + moveDir + (int)p.Velocity.x;
                    y = (int)(p.Position.y + p.Height / 2) / 16;
                    if (!tiles.Solid(x, y - 1) && !tiles.Solid(x, y - 2)) p.Velocity.y = -5.1f;
                    else if (!tiles.Solid(x, y - 2)) p.Velocity.y = -7.1f;
                    else if (tiles.Solid(x, y - 5)) p.Velocity.y = -11.1f;
                    else if (tiles.Solid(x, y - 4)) p.Velocity.y = -10.1f;
                    else p.Velocity.y = -9.1f;
                }
                if (home.y - p.Center.y < -48f)
                {
                    float h = -(home.y - p.Center.y);
                    p.Velocity.y = h < 60f ? -6f : h < 80f ? -7f : h < 100f ? -8f : h < 120f ? -9f : h < 140f ? -10f : h < 160f ? -11f
                        : h < 190f ? -12f : h < 210f ? -13f : h < 270f ? -14f : h < 310f ? -15f : -16f;
                }
                if (p.Wet && lift == 0f) p.Velocity.y *= 2f;
            }
            p.Velocity.x = Mathf.Clamp(p.Velocity.x, -cap, cap);
            if (p.Ai[0] != 2f)
            {
                if (p.Velocity.x < 0f) p.Direction = -1;
                if (p.Velocity.x > 0f) p.Direction = 1;
                if (p.Velocity.x == 0f) p.Direction = oc.x > p.Center.x ? 1 : -1;
                if (p.Velocity.x > accel && moveDir == 1) p.Direction = 1;
                if (p.Velocity.x < -accel && moveDir == -1) p.Direction = -1;
            }
            p.SpriteDirection = p.Direction;
            Animate(p, frog, flinx, cob);
            p.Velocity.y += gravity + lift;
            if (p.Velocity.y > 10f) p.Velocity.y = 10f;
        }

        private static void Animate(Proj p, bool frog, bool flinx, bool cob)
        {
            float vx = p.Velocity.x, vy = p.Velocity.y;
            if (cob)
            {
                p.SpriteDirection = -p.Direction;
                p.Rotation = 0f;
                if (vy == 0f)
                {
                    if (vx == 0f) { p.FrameCounter = 0; p.Frame = 0; }
                    else
                    {
                        if (++p.FrameCounter > 4) { p.FrameCounter = 0; p.Frame++; }
                        if (p.Frame >= p.Def.Frames) p.Frame = 0;
                    }
                }
                else { p.FrameCounter = 0; p.Frame = 1; }
            }
            if (flinx)
            {
                if (vy == 0f)
                {
                    p.Rotation = AngleTowards(p.Rotation, 0f, 0.3f);
                    Run(p, 2, p.Def.Frames - 1, true);
                }
                else
                {
                    p.Rotation = Mathf.Min(4f, vy) * -0.1f;
                    if (p.SpriteDirection == -1) p.Rotation -= Mathf.PI * 2f;
                    p.FrameCounter = 0;
                    p.Frame = 1;
                }
            }
            if (frog)
            {
                p.Rotation = 0f;
                if (vy == 0f)
                {
                    if (vx == 0f)
                    {
                        const int rate = 4;
                        if (++p.FrameCounter >= 7 * rate && Random.Range(0, 50) == 0) p.FrameCounter = 0;
                        int f = p.FrameCounter / rate;
                        if (f >= 4) f = 6 - f;
                        if (f < 0) f = 0;
                        p.Frame = 1 + f;
                    }
                    else if (Mathf.Abs(vx) >= 0.5f)
                    {
                        p.FrameCounter += (int)Mathf.Abs(vx) + 1;
                        const int rate = 15, count = 8;
                        if (p.FrameCounter >= count * rate) p.FrameCounter = 0;
                        p.Frame = p.FrameCounter / rate + 5;
                    }
                    else { p.Frame = 0; p.FrameCounter = 0; }
                }
                else if (vy < 0f)
                {
                    if (p.Frame > 9 || p.Frame < 5) { p.Frame = 5; p.FrameCounter = 0; }
                    if (++p.FrameCounter >= 1 && p.Frame < 9) { p.Frame++; p.FrameCounter = 0; }
                }
                else
                {
                    if (p.Frame > 13 || p.Frame < 9) { p.Frame = 9; p.FrameCounter = 0; }
                    if (++p.FrameCounter >= 2 && p.Frame < 11) { p.Frame++; p.FrameCounter = 0; }
                }
            }
        }

        private static void Run(Proj p, int first, int last, bool wrapToFirst)
        {
            float vx = p.Velocity.x;
            if (vx == 0f || Mathf.Abs(vx) < 0.5f)
            {
                p.Frame = 0;
                p.FrameCounter = 0;
                return;
            }
            p.FrameCounter += (int)Mathf.Abs(vx) + 1;
            if (p.FrameCounter > 10) { p.Frame++; p.FrameCounter = 0; }
            if (p.Frame > last || p.Frame < first) p.Frame = wrapToFirst ? first : 0;
        }

        private static void TryJumpingToTarget(Proj p, Vector2 toTarget)
        {
            State st = S(p);
            st.FallThrough = toTarget.y > p.Position.y + p.Height;
            bool grounded = p.Velocity.y == 0f;
            if (p.Wet && p.Velocity.y > 0f && !st.FallThrough) grounded = true;
            const int minRise = 30;
            if (toTarget.y < p.Center.y - minRise && grounded)
            {
                float h = -(toTarget.y - p.Center.y);
                p.Velocity.y = -Mathf.Min(Mathf.Sqrt(h * 2f * 0.4f), 26f);
            }
        }

        private static void DecayGfxOffY(Proj p, State st)
        {
            float k = (1f + Mathf.Abs(p.Velocity.x) / 3f) * st.StepSpeed;
            if (st.GfxOffY > 0f) st.GfxOffY = Mathf.Max(0f, st.GfxOffY - k);
            else if (st.GfxOffY < 0f) st.GfxOffY = Mathf.Min(0f, st.GfxOffY + k);
            st.GfxOffY = Mathf.Clamp(st.GfxOffY, -16f, 16f);
        }

        private static Vector2 CenteredTopLeft(Vector2 c, Vector2 size) => new Vector2((int)(c.x - size.x / 2f), (int)(c.y - size.y / 2f));

        internal static float WrapAngle(float a)
        {
            a = Mathf.Repeat(a + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
            return a;
        }

        internal static float AngleTowards(float cur, float target, float max)
        {
            cur = WrapAngle(cur);
            target = WrapAngle(target);
            if (cur < target) { if (target - cur > Mathf.PI) cur += Mathf.PI * 2f; }
            else if (cur - target > Mathf.PI) cur -= Mathf.PI * 2f;
            cur += Mathf.Clamp(target - cur, -max, max);
            return WrapAngle(cur);
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            if (p.Ai[0] == 2f && p.Type == 758)
            {
                Vector2 at = p.Center + new Vector2(p.SpriteDirection * 30, 0f);
                Vector2 sz = new Vector2(50f, 20f);
                if (p.Host.Overlaps(c, new Rect(at - sz / 2f, sz))) return true;
            }
            return null;
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (p.Type != 951) return;
            Vector2 d = Proj.SafeNormalize(Minions.Center(p.Host, c) - p.Center, Vector2.zero);
            p.Velocity = new Vector2(d.x + (-0.5f + Random.value) * 13f, -5f);
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, p.Frame, p.Def.Frames, out Vector2 size);
            Color col = ProjDraw.Opacity(p);
            bool flip = p.SpriteDirection == -1;
            Vector2 pos = p.Center;
            Vector2 origin = size * 0.5f;
            int t = p.Type;
            if (t == 758)
            {
                pos.y += p.Height / 2;
                origin = new Vector2(size.x * 0.5f, size.y - 4f);
            }
            else if (t == 951) pos.y += p.Height / 2 - size.y * 0.5f + 4f;
            else pos.y -= 2f;
            pos.y += S(p).GfxOffY;
            g.Sprite(el, pos, size, origin, p.Rotation, p.Scale, flip, col);
        }
    }
}
