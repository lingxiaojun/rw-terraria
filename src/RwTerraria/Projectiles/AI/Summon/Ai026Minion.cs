using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(26)]
    internal sealed class Ai026Minion : ProjAi
    {
        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            var o = host.Owner;
            bool left = false, right = false;

            const float slack = 10f;
            float offset = 40 * (p.MinionPos + 1) * o.Direction;
            if (o.Center.x < p.Center.x - slack + offset) left = true;
            else if (o.Center.x > p.Center.x + slack + offset) right = true;

            if (p.Ai[1] == 0f)
            {
                float range = 500f + 40 * p.MinionPos;
                if (p.LocalAi[0] > 0f) range += 600f;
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

            if (p.Ai[0] != 0f) Fly(p);
            else Walk(p, left, right);
        }

        private static void Fly(Proj p)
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

            if (++p.FrameCounter > 5) { p.Frame++; p.FrameCounter = 0; }
            if (p.Frame < 8 || p.Frame >= p.Def.Frames) p.Frame = 8;
            p.Rotation = p.Velocity.x * 0.1f;
        }

        private static void Walk(Proj p, bool left, bool right)
        {
            ProjectileHost host = p.Host;
            var o = host.Owner;
            float extra = 40 * p.MinionPos;
            const int busy = 60;
            p.LocalAi[0] -= 1f;
            if (p.LocalAi[0] < 0f) p.LocalAi[0] = 0f;
            if (p.Ai[1] > 0f) p.Ai[1] -= 1f;
            else
            {
                Creature target = Seek(p, out float d, out Vector2 at);
                if (d < 300f + extra && target == null)
                {
                    float ddx = at.x - p.Center.x;
                    if (ddx < -5f) { left = true; right = false; }
                    else if (ddx > 5f) { right = true; left = false; }
                }
                if (target != null && d < 800f + extra)
                {
                    p.Friendly = true;
                    p.LocalAi[0] = busy;
                    float ddx = at.x - p.Center.x;
                    if (ddx < -10f) { left = true; right = false; }
                    else if (ddx > 10f) { right = true; left = false; }
                    if (at.y < p.Center.y - 100f && ddx > -50f && ddx < 50f && p.Velocity.y == 0f) Leap(p, Mathf.Abs(at.y - p.Center.y));
                }
                else p.Friendly = false;
            }

            if (p.Ai[1] != 0f) left = right = false;
            p.Rotation = 0f;
            p.TileCollide = true;

            float max = 6f, acc = 0.2f;
            float ov = Mathf.Abs(o.Velocity.x) + Mathf.Abs(o.Velocity.y);
            if (max < ov)
            {
                max = ov;
                acc = 0.3f;
            }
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
                int i = (int)(p.Position.x + p.Width / 2) / TerraTiles.Tile, j = (int)(p.Position.y + p.Height / 2) / TerraTiles.Tile;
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
                    int i = (int)(p.Position.x + p.Width / 2) / TerraTiles.Tile, j = (int)(p.Position.y + p.Height) / TerraTiles.Tile;
                    if (t.Solid(i, j) || t.Platform(i, j))
                    {
                        i = (int)(p.Position.x + p.Width / 2) / TerraTiles.Tile;
                        j = (int)(p.Position.y + p.Height / 2) / TerraTiles.Tile;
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
                else if (left || right) p.Velocity.y -= 6f;
            }
            if (p.Velocity.x > max) p.Velocity.x = max;
            if (p.Velocity.x < -max) p.Velocity.x = -max;
            if (p.Velocity.x < 0f) p.Direction = -1;
            if (p.Velocity.x > 0f) p.Direction = 1;
            if (p.Velocity.x > acc && right) p.Direction = 1;
            if (p.Velocity.x < -acc && left) p.Direction = -1;
            p.SpriteDirection = -p.Direction;

            bool still = p.Position.x - p.OldPosition.x == 0f;
            AnimateSlime(p, still);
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

        internal override void Draw(Proj p, ProjDraw g) => g.Generic(p, -13f, 6f);
    }
}
