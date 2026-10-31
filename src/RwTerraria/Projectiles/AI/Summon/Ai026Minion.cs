using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>地面随从（史莱姆、蜘蛛）：跟随主人、索敌与攻击，过远则飞回。</summary>
    [AiStyle(26)]
    internal sealed class Ai026Minion : ProjAi
    {
        internal override bool AutoDirection => false;

        private static bool IsSpider(Proj p) => p.Type >= 390 && p.Type <= 392;

        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            var o = host.Owner;
            bool spider = IsSpider(p);
            bool left = false, right = false;

            if (p.Type == 380) { FlyingPet(p); return; }

            const float slack = 10f;
            float offset = 40 * (p.MinionPos + 1) * o.Direction;
            if (o.Center.x < p.Center.x - slack + offset) left = true;
            else if (o.Center.x > p.Center.x + slack + offset) right = true;

            if (p.Ai[1] == 0f)
            {
                float range = 500f + 40 * p.MinionPos;
                if (p.LocalAi[0] > 0f)
                {
                    range += 500f;
                    if (!spider) range += 100f;
                    if (spider) range += 400f;
                }
                float dx = o.Center.x - p.Center.x, dy = o.Center.y - p.Center.y;
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                bool fly = false;
                if (dist > 2000f) p.Center = o.Center;
                else if (dist > range || (Mathf.Abs(dy) > 300f && !(p.LocalAi[0] > 0f)))
                {
                    if (dy > 0f && p.Velocity.y < 0f) p.Velocity.y = 0f;
                    if (dy < 0f && p.Velocity.y > 0f) p.Velocity.y = 0f;
                    fly = true;
                }
                if (fly) p.Ai[0] = 1f;
            }

            if (p.Ai[0] != 0f) Fly(p, spider);
            else Walk(p, left, right, spider);
        }

        private static void FlyingPet(Proj p)
        {
            var o = p.Host.Owner;
            p.TileCollide = false;
            float accel = 0.3f;
            const float near = 50f, warpRange = 2000f, speed = 6f;
            Vector2 c = p.Center;
            float dx = o.Center.x - c.x - 60 * o.Direction, dy = o.Center.y - c.y - 60f;
            dx += Random.Range(-10, 21);
            dy += Random.Range(-10, 21);
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            bool warp = false;
            if (dist < 100f && o.Velocity.y == 0f && p.Position.y + p.Height <= o.TopLeft.y + TerraScale.PlayerH && !p.Host.SolidCollision(p.Position, p.Width, p.Height))
            {
                p.Ai[0] = 0f;
                if (p.Velocity.y < -6f) p.Velocity.y = -6f;
            }
            if (dist < near)
            {
                if (Mathf.Abs(p.Velocity.x) > 2f || Mathf.Abs(p.Velocity.y) > 2f) p.Velocity *= 0.99f;
                accel = 0.01f;
            }
            else
            {
                if (dist < 100f) accel = 0.1f;
                if (dist > 300f) accel = 0.4f;
                if (dist > warpRange) warp = true;
                dist = speed / dist;
                dx *= dist;
                dy *= dist;
            }
            bool hard = accel > 0.05f;
            if (p.Velocity.x < dx) { p.Velocity.x += accel; if (hard && p.Velocity.x < 0f) p.Velocity.x += accel; }
            if (p.Velocity.x > dx) { p.Velocity.x -= accel; if (hard && p.Velocity.x > 0f) p.Velocity.x -= accel; }
            if (p.Velocity.y < dy) { p.Velocity.y += accel; if (hard && p.Velocity.y < 0f) p.Velocity.y += accel * 2f; }
            if (p.Velocity.y > dy) { p.Velocity.y -= accel; if (hard && p.Velocity.y > 0f) p.Velocity.y -= accel * 2f; }
            if (p.Velocity.x > 0.25f) p.Direction = -1;
            else if (p.Velocity.x < -0.25f) p.Direction = 1;
            p.SpriteDirection = p.Direction;
            p.Rotation = p.Velocity.x * 0.05f;
            if (warp)
            {
                var fx = Items.TileFeedback.For(p.Room);
                for (int i = 0; i < 12; i++)
                {
                    Items.TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 33, 1f - Random.value * 2f, 1f - Random.value * 2f, 0, default, 1f);
                    d.NoLightEmittance = d.NoGravity = true;
                }
                p.Center = o.Center;
                p.Velocity = Vector2.zero;
            }
            if (++p.FrameCounter >= 6)
            {
                p.FrameCounter = 0;
                if (++p.Frame > 3) p.Frame = 0;
            }
        }

        private static void Fly(Proj p, bool spider)
        {
            ProjectileHost host = p.Host;
            var o = host.Owner;
            const float accel = 0.2f, landRange = 200f, seek = 700f, speed = 10f;
            p.TileCollide = false;
            Vector2 c = p.Center;
            float dx = o.Center.x - c.x - 40 * o.Direction;
            bool found = false, visible = false;
            foreach (Creature cr in Items.ItemUser.Targets(p.Room))
            {
                if (!host.Chaseable(cr)) continue;
                Vector2 tc = Minions.Center(host, cr);
                if (Mathf.Abs(o.Center.x - tc.x) + Mathf.Abs(o.Center.y - tc.y) < seek)
                {
                    if (host.CanHitLine(c, tc)) visible = true;
                    found = true;
                    break;
                }
            }
            if (!found) dx -= 40 * p.MinionPos * o.Direction;
            if (visible) p.Ai[0] = 0f;
            float dy = o.Center.y - c.y;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            if (dist < landRange && o.Velocity.y == 0f && p.Position.y + p.Height <= o.TopLeft.y + TerraScale.PlayerH && !host.SolidCollision(p.Position, p.Width, p.Height))
            {
                p.Ai[0] = 0f;
                if (p.Velocity.y < -6f) p.Velocity.y = -6f;
            }
            if (dist < 60f)
            {
                dx = p.Velocity.x;
                dy = p.Velocity.y;
            }
            else
            {
                dist = speed / dist;
                dx *= dist;
                dy *= dist;
            }
            if (p.Velocity.x < dx) { p.Velocity.x += accel; if (p.Velocity.x < 0f) p.Velocity.x += accel * 1.5f; }
            if (p.Velocity.x > dx) { p.Velocity.x -= accel; if (p.Velocity.x > 0f) p.Velocity.x -= accel * 1.5f; }
            if (p.Velocity.y < dy) { p.Velocity.y += accel; if (p.Velocity.y < 0f) p.Velocity.y += accel * 1.5f; }
            if (p.Velocity.y > dy) { p.Velocity.y -= accel; if (p.Velocity.y > 0f) p.Velocity.y -= accel * 1.5f; }

            if (p.Velocity.x > 0.5f) p.SpriteDirection = -1;
            else if (p.Velocity.x < -0.5f) p.SpriteDirection = 1;

            if (spider)
            {
                if (WallAt(p, Mathf.FloorToInt(p.Center.x / 16f), Mathf.FloorToInt(p.Center.y / 16f)))
                {
                    p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + Mathf.PI / 2f;
                    p.FrameCounter += (int)(Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y));
                    if (p.FrameCounter > 5) { p.Frame++; p.FrameCounter = 0; }
                    if (p.Frame > 7) p.Frame = 4;
                    if (p.Frame < 4) p.Frame = 7;
                }
                else
                {
                    if (++p.FrameCounter > 2) { p.Frame++; p.FrameCounter = 0; }
                    if (p.Frame < 8 || p.Frame > 10) p.Frame = 8;
                    p.Rotation = p.Velocity.x * 0.1f;
                }
            }
            else
            {
                if (++p.FrameCounter > 5) { p.Frame++; p.FrameCounter = 0; }
                if (p.Frame < 8 || p.Frame >= p.Def.Frames) p.Frame = 8;
                p.Rotation = p.Velocity.x * 0.1f;
            }
        }

        private static void Walk(Proj p, bool left, bool right, bool spider)
        {
            ProjectileHost host = p.Host;
            var o = host.Owner;
            bool hasTarget = false, cling = false;
            Vector2 toTarget = Vector2.zero;
            if (p.Type == 266 || spider)
            {
                float extra = 40 * p.MinionPos;
                const int busy = 60;
                p.LocalAi[0] -= 1f;
                if (p.LocalAi[0] < 0f) p.LocalAi[0] = 0f;
                if (p.Ai[1] > 0f) p.Ai[1] -= 1f;
                else
                {
                    Creature target = Seek(p, out float d, out Vector2 at);
                    if (spider && !host.SolidCollision(p.Position, p.Width, p.Height)) p.TileCollide = true;
                    if (target != null)
                    {
                        hasTarget = true;
                        toTarget = at - p.Center;
                        if (spider) cling = SpiderCling(p, target);
                    }
                    float near = spider ? 500f : 300f;
                    if (d < near + extra && target == null)
                    {
                        float ddx = at.x - p.Center.x;
                        if (ddx < -5f) { left = true; right = false; }
                        else if (ddx > 5f) { right = true; left = false; }
                    }
                    bool recoil = false;
                    if (spider && p.LocalAi[1] > 0f)
                    {
                        recoil = true;
                        p.LocalAi[1] -= 1f;
                    }
                    if (target != null && d < 800f + extra)
                    {
                        p.Friendly = true;
                        p.LocalAi[0] = busy;
                        float ddx = at.x - p.Center.x;
                        if (ddx < -10f) { left = true; right = false; }
                        else if (ddx > 10f) { right = true; left = false; }
                        if (at.y < p.Center.y - 100f && ddx > -50f && ddx < 50f && p.Velocity.y == 0f) Leap(p, Mathf.Abs(at.y - p.Center.y));
                        if (recoil)
                        {
                            p.Friendly = false;
                            if (p.Velocity.x < 0f) left = true;
                            else if (p.Velocity.x > 0f) right = true;
                        }
                    }
                    else p.Friendly = false;
                }
            }

            if (p.Ai[1] != 0f) left = right = false;
            if (!cling) p.Rotation = 0f;
            if (!spider) p.TileCollide = true;

            float max = 6f, acc = 0.2f;
            float ov = Mathf.Abs(o.Velocity.x) + Mathf.Abs(o.Velocity.y);
            if (max < ov)
            {
                max = ov;
                acc = 0.3f;
            }
            if (spider) acc *= 2f;
            if (left) p.Velocity.x -= p.Velocity.x > -3.5f ? acc : acc * 0.25f;
            else if (right) p.Velocity.x += p.Velocity.x < 3.5f ? acc : acc * 0.25f;
            else
            {
                p.Velocity.x *= 0.9f;
                if (p.Velocity.x >= -acc && p.Velocity.x <= acc) p.Velocity.x = 0f;
            }

            var t = new TerraTiles(FineGrid.For(p.Room));
            bool wallAhead = false;
            if (left || right)
            {
                int i = (int)(p.Position.x + p.Width / 2) / 16, j = (int)(p.Position.y + p.Height / 2) / 16;
                if (left) i--;
                if (right) i++;
                i += (int)p.Velocity.x;
                if (t.Solid(i, j)) wallAhead = true;
            }
            float stepSpeed = 1f, gfxOffY = 0f;
            TerraCollision.StepUp(t, ref p.Position, p.Velocity, p.Width, p.Height, ref stepSpeed, ref gfxOffY, false);
            if (p.Velocity.y == 0f)
            {
                if (wallAhead)
                {
                    int i = (int)(p.Position.x + p.Width / 2) / 16, j = (int)(p.Position.y + p.Height) / 16;
                    if (t.Solid(i, j) || t.Platform(i, j))
                    {
                        i = (int)(p.Position.x + p.Width / 2) / 16;
                        j = (int)(p.Position.y + p.Height / 2) / 16;
                        if (left) i--;
                        if (right) i++;
                        i += (int)p.Velocity.x;
                        if (!t.Solid(i, j - 1) && !t.Solid(i, j - 2)) p.Velocity.y = -5.1f;
                        else if (!t.Solid(i, j - 2)) p.Velocity.y = -7.1f;
                        else if (t.Solid(i, j - 5)) p.Velocity.y = -11.1f;
                        else if (t.Solid(i, j - 4)) p.Velocity.y = -10.1f;
                        else p.Velocity.y = -9.1f;
                    }
                }
                else if (p.Type == 266 && (left || right)) p.Velocity.y -= 6f;
            }
            if (p.Velocity.x > max) p.Velocity.x = max;
            if (p.Velocity.x < -max) p.Velocity.x = -max;
            if (p.Velocity.x < 0f) p.Direction = -1;
            if (p.Velocity.x > 0f) p.Direction = 1;
            if (p.Velocity.x > acc && right) p.Direction = 1;
            if (p.Velocity.x < -acc && left) p.Direction = -1;
            p.SpriteDirection = -p.Direction;

            bool still = p.Position.x - p.OldPosition.x == 0f;
            if (spider) AnimateSpider(p, still, hasTarget, toTarget, cling);
            else AnimateSlime(p, still);
        }

        private static Creature Seek(Proj p, out float dist, out Vector2 at)
        {
            ProjectileHost host = p.Host;
            Vector2 c = p.Center;
            at = p.Position;
            float best = 100000f, seen = best;
            Creature hit = null;
            Creature forced = host.MinionTarget;
            if (forced != null && host.Chaseable(forced)) Consider(host, c, forced, Minions.Center(host, forced), ref best, ref seen, ref hit, ref at);
            if (hit == null)
                foreach (Creature cr in Items.ItemUser.Targets(p.Room))
                {
                    if (!host.Chaseable(cr)) continue;
                    Consider(host, c, cr, Minions.Center(host, cr), ref best, ref seen, ref hit, ref at);
                }
            if (hit == null && seen < best) best = seen;
            dist = best;
            return hit;
        }

        private static void Consider(ProjectileHost host, Vector2 c, Creature cr, Vector2 tc, ref float best, ref float seen, ref Creature hit, ref Vector2 at)
        {
            Rect r = host.CreatureRect(cr);
            float d = Mathf.Abs(c.x - r.center.x) + Mathf.Abs(c.y - r.center.y);
            if (!(d < best)) return;
            if (hit == null && d <= seen)
            {
                seen = d;
                at = tc;
            }
            if (host.CanHitLine(c, r.center))
            {
                best = d;
                at = tc;
                hit = cr;
            }
        }

        private static void Leap(Proj p, float h)
        {
            if (h < 120f) p.Velocity.y = -10f;
            else if (h < 210f) p.Velocity.y = -13f;
            else if (h < 270f) p.Velocity.y = -15f;
            else if (h < 310f) p.Velocity.y = -17f;
            else if (h < 380f) p.Velocity.y = -18f;
        }

        private static bool SpiderCling(Proj p, Creature target)
        {
            ProjectileHost host = p.Host;
            Rect tr = host.CreatureRect(target);
            var t = new TerraTiles(FineGrid.For(p.Room));
            if (tr.y > p.Position.y + p.Height)
            {
                int i = Mathf.FloorToInt(p.Center.x / 16f), j = Mathf.FloorToInt((p.Position.y + p.Height + 1f) / 16f);
                if (t.Platform(i, j)) p.TileCollide = false;
            }
            const float pad = 10f;
            var grown = new Rect(Mathf.Floor(tr.x) - pad, Mathf.Floor(tr.y) - pad, Mathf.Floor(tr.width) + pad * 2, Mathf.Floor(tr.height) + pad * 2);
            if (!new Rect(Mathf.Floor(p.Position.x), Mathf.Floor(p.Position.y), p.Width, p.Height).Overlaps(grown)) return false;
            Vector2 d = tr.center - p.Center;
            if (p.Velocity.y > 0f && d.y < 0f) p.Velocity.y *= 0.5f;
            if (p.Velocity.y < 0f && d.y > 0f) p.Velocity.y *= 0.5f;
            if (p.Velocity.x > 0f && d.x < 0f) p.Velocity.x *= 0.5f;
            if (p.Velocity.x < 0f && d.x > 0f) p.Velocity.x *= 0.5f;
            if (d.magnitude > 14f) d = d.normalized * 14f;
            p.Rotation = (p.Rotation * 5f + Mathf.Atan2(d.y, d.x) + Mathf.PI / 2f) / 6f;
            p.Velocity = (p.Velocity * 9f + d) / 10f;
            foreach (Proj q in host.All)
            {
                if (q == p || !q.Active || !IsSpider(q) || (q.Center - p.Center).magnitude >= 15f) continue;
                const float push = 0.5f;
                if (p.Center.y > q.Center.y) { q.Velocity.y -= push; p.Velocity.y += push; }
                else { q.Velocity.y += push; p.Velocity.y -= push; }
                if (p.Center.x > q.Center.x) { p.Velocity.x += push; q.Velocity.x -= push; }
                else { p.Velocity.x -= push; q.Velocity.y += push; }
            }
            return true;
        }

        private static bool WallAt(Proj p, int i, int j)
        {
            FineGrid g = FineGrid.For(p.Room);
            return g != null && g.WallBehind(i, g.Height - 1 - j);
        }

        private static void Fall(Proj p)
        {
            p.Velocity.y += 0.4f;
            if (p.Velocity.y > 10f) p.Velocity.y = 10f;
        }

        private static void AnimateSpider(Proj p, bool still, bool hasTarget, Vector2 toTarget, bool cling)
        {
            int i = Mathf.FloorToInt(p.Center.x / 16f), j = Mathf.FloorToInt(p.Center.y / 16f);
            int walls = (WallAt(p, i, j) ? 1 : 0) + (WallAt(p, i, j - 1) ? 1 : 0) + (WallAt(p, i, j + 1) ? 1 : 0);
            Vector2 toOwner = p.Host.OwnerBody.Center - p.Center;
            if (walls > 1)
            {
                const float speed = 9f;
                float stop = 40 * (p.MinionPos + 1);
                Vector2 v = toOwner;
                if (hasTarget)
                {
                    v = toTarget;
                    stop = 10f;
                }
                if (v.magnitude < stop)
                {
                    p.Velocity *= 0.9f;
                    if (Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y) < 0.1f) p.Velocity = Vector2.zero;
                }
                else if (v.magnitude < 800f || !hasTarget) p.Velocity = (p.Velocity * 9f + Proj.SafeNormalize(v, Vector2.zero) * speed) / 10f;
                if (v.magnitude >= stop)
                {
                    p.SpriteDirection = p.Direction;
                    p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + Mathf.PI / 2f;
                }
                else p.Rotation = Mathf.Atan2(v.y, v.x) + Mathf.PI / 2f;
                p.FrameCounter += (int)(Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y));
                if (p.FrameCounter > 8) { p.Frame++; p.FrameCounter = 0; }
                if (p.Frame > 7) p.Frame = 4;
                if (p.Frame < 4) p.Frame = 7;
                return;
            }
            if (!cling) p.Rotation = 0f;
            p.SpriteDirection = -p.Direction;
            if (!cling && p.Frame >= 4 && p.Frame <= 7)
            {
                Vector2 v = hasTarget ? toTarget : toOwner;
                if (!(v.y > 0f)) Leap(p, -v.y);
            }
            if (cling)
            {
                if (++p.FrameCounter > 4) { p.Frame++; p.FrameCounter = 0; }
                if (p.Frame >= 8) p.Frame = 4;
                if (p.Frame <= 3) p.Frame = 7;
            }
            else if (p.Velocity.y >= 0f && p.Velocity.y <= 0.8f)
            {
                if (still) { p.Frame = 0; p.FrameCounter = 0; }
                else if (p.Velocity.x < -0.8f || p.Velocity.x > 0.8f)
                {
                    p.FrameCounter += (int)Mathf.Abs(p.Velocity.x);
                    if (++p.FrameCounter > 8) { p.Frame++; p.FrameCounter = 0; }
                    if (p.Frame > 2) p.Frame = 0;
                }
                else { p.Frame = 0; p.FrameCounter = 0; }
            }
            else { p.FrameCounter = 0; p.Frame = 3; }
            Fall(p);
        }

        private static void AnimateSlime(Proj p, bool still)
        {
            if (p.Velocity.y != 0f)
            {
                if (++p.FrameCounter > 4) { p.FrameCounter = 0; p.Frame++; }
                if (p.Frame == 0 || p.Frame >= 8) p.Frame = 1;
            }
            else
            {
                if (still) p.SpriteDirection = p.Host.OwnerBody.Center.x < p.Center.x ? 1 : -1;
                if (++p.FrameCounter > 7)
                {
                    p.FrameCounter = 0;
                    p.Frame++;
                    if (p.Frame == 1) p.Frame = 5;
                }
                if ((p.Frame >= 1 && p.Frame <= 4) || p.Frame >= 8) p.Frame = 0;
            }
            var o = p.Host.Owner;
            if (p.Wet && o.TopLeft.y + TerraScale.PlayerH < p.Position.y + p.Height && p.LocalAi[0] == 0f)
            {
                if (p.Velocity.y > -4f) p.Velocity.y -= 0.2f;
                if (p.Velocity.y > 0f) p.Velocity.y *= 0.95f;
            }
            else p.Velocity.y += 0.4f;
            if (p.Velocity.y > 10f) p.Velocity.y = 10f;
        }

        internal override bool FallThrough(Proj p) => p.Host.OwnerBody.TopLeft.y + TerraScale.PlayerH - 12f > p.Position.y + p.Height;

        internal override bool OnTileCollide(Proj p, Vector2 last) => false;

        internal override void OnHit(Proj p, Creature c)
        {
            if (!IsSpider(p)) return;
            p.LocalAi[1] = 20f;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            if (IsSpider(p)) g.Generic(p, 4 * p.Direction, 0f);
            else if (p.Type == 266) g.Generic(p, -13f, 6f);
            else g.Generic(p);
        }

    }
}
