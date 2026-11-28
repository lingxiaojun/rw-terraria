using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(67)]
    internal sealed class Ai067Pirates : ProjAi
    {
        private sealed class State
        {
            internal bool FallThrough;
            internal float StepSpeed, GfxOffY;
        }

        private static readonly GameTable<Proj, State> States = new GameTable<Proj, State>();

        private static State S(Proj p) => States.GetValue(p, x => new State());

        internal override bool FallThrough(Proj p) => S(p).FallThrough;

        internal override bool OnTileCollide(Proj p, Vector2 lastVelocity) => false;

        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            var owner = host.Owner;
            State st = S(p);
            DecayGfxOffY(p, st);
            if (host.Player.dead) { p.Kill(); return; }
            if (owner.Stats.Flag("cobWhipBuff")) p.TimeLeft = 2;
            const int range = 450;
            Vector2 home = owner.Center;
            st.FallThrough = owner.TopLeft.y + TerraScale.PlayerH - 12f > p.Position.y + p.Height;
            p.Friendly = true;
            Creature target = Minions.FindTarget(p, range, true, false);
            if (target != null)
            {
                Vector2 c = host.CreatureRect(target).center;
                home = c;
                if (Minions.IsInRangeOfMeOrMyOwner(p, target, range, out _, out _, out _)) TryJumpingToTarget(p, c);
            }
            Walk(p, st, home, target);
        }

        private static void Walk(Proj p, State st, Vector2 home, Creature target)
        {
            const float maxDist = 500f, maxDistY = 300f, gravity = 0.4f;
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
                if (p.Distance(home) < 32f)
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
            }
            else
            {
                p.Velocity.x *= 0.9f;
                if (Mathf.Abs(p.Velocity.x) < accel * 2f) p.Velocity.x = 0f;
            }
            bool wallCheck = Mathf.Abs(v13.x) >= 64f || (v13.y <= -48f && Mathf.Abs(v13.x) >= 8f);
            if (moveDir != 0 && wallCheck)
            {
                int tx = (int)(p.Position.x + p.Width / 2) / TerraTiles.Tile + moveDir + (int)p.Velocity.x;
                int ty = (int)p.Position.y / TerraTiles.Tile;
                for (int k = ty; k < ty + p.Height / TerraTiles.Tile + 1; k++)
                    if (tiles.Solid(tx, k)) jump = true;
            }
            if (p.Velocity.x != 0f) jump = true;
            TerraCollision.StepUp(tiles, ref p.Position, p.Velocity, p.Width, p.Height, ref st.StepSpeed, ref st.GfxOffY, false);
            float lift = Geom.LerpValue(0f, 100f, v13.y) * Geom.LerpValue(-2f, -6f, p.Velocity.y);
            if (p.Velocity.y == 0f && jump)
            {
                for (int l = 0; l < 3; l++)
                {
                    int x = (int)(p.Position.x + p.Width / 2) / TerraTiles.Tile;
                    if (l == 0) x = (int)p.Position.x / TerraTiles.Tile;
                    if (l == 2) x = (int)(p.Position.x + p.Width) / TerraTiles.Tile;
                    int y = (int)(p.Position.y + p.Height) / TerraTiles.Tile;
                    if (!tiles.Solid(x, y) && !tiles.Platform(x, y)) continue;
                    x = (int)(p.Position.x + p.Width / 2) / TerraTiles.Tile + moveDir + (int)p.Velocity.x;
                    y = (int)(p.Position.y + p.Height / 2) / TerraTiles.Tile;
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
            if (p.Velocity.x < 0f) p.Direction = -1;
            if (p.Velocity.x > 0f) p.Direction = 1;
            if (p.Velocity.x == 0f) p.Direction = oc.x > p.Center.x ? 1 : -1;
            if (p.Velocity.x > accel && moveDir == 1) p.Direction = 1;
            if (p.Velocity.x < -accel && moveDir == -1) p.Direction = -1;
            Animate(p);
            p.Velocity.y += gravity + lift;
            if (p.Velocity.y > 10f) p.Velocity.y = 10f;
        }

        private static void Animate(Proj p)
        {
            p.SpriteDirection = -p.Direction;
            p.Rotation = 0f;
            if (p.Velocity.y == 0f)
            {
                if (p.Velocity.x == 0f) { p.FrameCounter = 0; p.Frame = 0; }
                else
                {
                    if (++p.FrameCounter > 4) { p.FrameCounter = 0; p.Frame++; }
                    if (p.Frame >= p.Def.Frames) p.Frame = 0;
                }
            }
            else { p.FrameCounter = 0; p.Frame = 1; }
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

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, p.Frame, p.Def.Frames, out Vector2 size);
            Color col = ProjDraw.Opacity(p);
            bool flip = p.SpriteDirection == -1;
            Vector2 pos = p.Center + new Vector2(0f, S(p).GfxOffY - 2f);
            g.Sprite(el, pos, size, size * 0.5f, p.Rotation, p.Scale, flip, col);
        }
    }
}
