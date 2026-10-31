using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>落地哨兵：落地后按冷却朝目标发射。</summary>
    [AiStyle(53)]
    internal sealed class Ai053Sentry : ProjAi
    {
        internal override bool FallThrough(Proj p) => false;

        internal override bool OnTileCollide(Proj p, Vector2 lastVelocity) => false;

        internal override bool CanDamage(Proj p) => false;

        internal override void AI(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            if (p.LocalAi[0] == 0f)
            {
                p.LocalAi[1] = 1f;
                p.LocalAi[0] = 1f;
                p.Ai[0] = 120f;
                ProjSound.Item(p, 46, p.Position);
                if (p.Type == 377)
                {
                    p.Frame = 4;
                    for (int i = 0; i < 40; i++)
                    {
                        TerraDust d = fx.NewDustDirect(p.Position + Vector2.up * 16f, p.Width, p.Height - 16, 171, 0f, 0f, 100);
                        d.Scale = Random.Range(1, 10) * 0.1f;
                        d.NoGravity = true;
                        d.FadeIn = 1.5f;
                        d.Velocity *= 0.75f;
                    }
                }
                if (p.Type == 966)
                {
                    p.Ai[1] = -1f;
                    p.Frame = 0;
                    for (int i = 0; i < 30; i++)
                    {
                        TerraDust d = fx.NewDustDirect(p.Center - new Vector2(25f, 30f), 50, 60, 219);
                        d.Velocity *= 2f;
                        d.NoGravity = true;
                        d.Scale *= 0.5f;
                    }
                }
            }
            p.Velocity.x = 0f;
            p.Velocity.y += 0.2f;
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
            Vector2 off = Vector2.zero;
            if (p.Type == 966) off.y -= 16f;
            if (FindSentryTarget(p, off, out Vector2 tc))
            {
                if (p.Type == 966)
                {
                    p.Ai[1] = 1f;
                    Vector2 eye = tc - (p.Center + new Vector2(0f, -30f));
                    p.LocalAi[2] = Mathf.Atan2(eye.y, eye.x);
                }
                float x = tc.x - p.Center.x, y = tc.y - p.Center.y;
                int aim = 0;
                if (p.Type != 966)
                {
                    if (p.FrameCounter > 0) p.FrameCounter--;
                    if (p.FrameCounter <= 0)
                    {
                        int oldDir = p.SpriteDirection;
                        p.SpriteDirection = x < 0f ? -1 : 1;
                        float ax = Mathf.Abs(x), ay = Mathf.Abs(y);
                        aim = y > 0f ? 0 : ay > ax * 3f ? 4 : ay > ax * 2f ? 3 : ax > ay * 3f ? 0 : ax > ay * 2f ? 1 : 2;
                        int oldFrame = p.Frame;
                        p.Frame = aim;
                        if (oldFrame != p.Frame || oldDir != p.SpriteDirection)
                        {
                            p.FrameCounter = 8;
                            if (p.Ai[0] <= 0f) p.FrameCounter = 4;
                        }
                    }
                }
                if (p.Ai[0] <= 0f)
                {
                    p.LocalAi[1] = 0f;
                    p.Ai[0] = p.Type == 966 ? 90f : 60f;
                    float speed = 9f;
                    int shot = 378;
                    if (p.Type == 966) { shot = 967; speed = 12.5f; }
                    if (p.Type != 966)
                    {
                        switch (aim)
                        {
                            case 0: off.y += 12f; off.x += 24 * p.SpriteDirection; break;
                            case 1: off.x += 24 * p.SpriteDirection; break;
                            case 2: off.y -= 2f; off.x += 24 * p.SpriteDirection; break;
                            case 3: off.y -= 6f; off.x += 14 * p.SpriteDirection; break;
                            case 4: off.y -= 14f; off.x += 2 * p.SpriteDirection; break;
                        }
                        if (p.SpriteDirection < 0) off.x += 10f;
                    }
                    Vector2 from = p.Center + off;
                    Vector2 v = tc - from;
                    v *= speed / v.magnitude;
                    p.Host.Spawn(shot, from, v, p.Damage, p.KnockBack, 0, p.Item);
                }
            }
            else
            {
                if (p.Type == 966) p.Ai[1] = -1f;
                if (p.Type != 966 && p.Ai[0] <= 60f && (p.Frame == 1 || p.Frame == 3 || p.Frame == 5 || p.Frame == 7 || p.Frame == 9)) p.Frame--;
            }
            if (p.Ai[0] > 0f) p.Ai[0]--;
        }

        internal static bool FindSentryTarget(Proj p, Vector2 firingOffset, out Vector2 at, float maxDistance = 1000f)
        {
            ProjectileHost host = p.Host;
            Vector2 from = p.Center + firingOffset;
            at = from;
            bool found = false;
            Creature mt = host.MinionTarget;
            if (mt != null && host.Chaseable(mt))
            {
                Vector2 c = Minions.Center(host, mt);
                float d = Mathf.Abs(from.x - c.x) + Mathf.Abs(from.y - c.y);
                if (d < maxDistance && host.CanHitLine(from, c))
                {
                    maxDistance = d;
                    at = c;
                    found = true;
                }
            }
            if (found) return true;
            foreach (Creature cr in ItemUser.Targets(p.Room))
            {
                if (!host.Chaseable(cr)) continue;
                Vector2 c = Minions.Center(host, cr);
                float d = Mathf.Abs(from.x - c.x) + Mathf.Abs(from.y - c.y);
                if (d < maxDistance && host.CanHitLine(from, c))
                {
                    maxDistance = d;
                    at = c;
                    found = true;
                }
            }
            return found;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            switch (p.Type)
            {
                case 377:
                    Frame(p, g, p.Frame, 0f, -6f, Vector2.zero, ProjDraw.Opacity(p));
                    break;
                case 966:
                {
                    Color col = ProjDraw.Opacity(p);
                    Frame(p, g, 0, -6f, -26f, Vector2.zero, col);
                    Vector2 head = new Vector2(0f, -30f - 1f + Mathf.Cos(p.Age / 120f * Mathf.PI * 2f) * 2f);
                    Vector2 look;
                    if (p.Ai[1] >= 0f) look = new Vector2(Mathf.Cos(p.LocalAi[2]), Mathf.Sin(p.LocalAi[2]));
                    else look = Proj.SafeNormalize(p.Host.OwnerBody.Center - (p.Center + head), Vector2.zero);
                    Frame(p, g, 1, -6f, -26f, head, col);
                    Frame(p, g, 2, -6f, -26f, head + new Vector2(-1f, -1f) + look * 3f, col);
                    break;
                }
                default:
                    g.Generic(p);
                    break;
            }
        }

        private static void Frame(Proj p, ProjDraw g, int frame, float offX, float offY, Vector2 extra, Color color)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, frame, p.Def.Frames, out Vector2 size);
            Vector2 pos = new Vector2(p.Position.x + size.x * 0.5f + offX, p.Position.y + p.Height * 0.5f) + extra;
            g.Sprite(el, pos, size, new Vector2(size.x * 0.5f, p.Height * 0.5f + offY), p.Rotation, p.Scale, p.SpriteDirection == -1, color);
        }
    }
}
