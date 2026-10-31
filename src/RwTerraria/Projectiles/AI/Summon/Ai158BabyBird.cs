using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>小雀随从：待命时停在玩家头饰上，有目标时追击。</summary>
    [AiStyle(158)]
    internal sealed class Ai158BabyBird : ProjAi
    {
        internal override bool AutoDirection => false;

        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            var owner = host.Owner;
            if (p.Type == 759 && ++p.FrameCounter >= 6)
            {
                p.FrameCounter = 0;
                if (++p.Frame >= p.Def.Frames - 1) p.Frame = 0;
            }
            const float speed = 6f, maxSpeed = 8f, attackRange = 800f, closeRange = 150f;
            Creature target = Minions.FindTarget(p, attackRange);
            if (target != null && Vector2.Distance(owner.Center, Minions.Center(host, target)) > attackRange) target = null;
            if (target != null)
            {
                if (!host.SolidCollision(p.Position, p.Width, p.Height)) p.TileCollide = true;
                Vector2 tc = Minions.Center(host, target);
                float dist = p.Distance(tc);
                if (host.Overlaps(target, p.Box))
                {
                    p.TileCollide = false;
                    if (Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y) < maxSpeed) p.Velocity *= 1.1f;
                    if (p.Velocity.magnitude > maxSpeed) p.Velocity *= maxSpeed / p.Velocity.magnitude;
                }
                else if (dist > closeRange)
                {
                    p.Velocity = Vector2.Lerp(p.Velocity, p.DirectionTo(tc) * speed, 0.15f);
                }
                else
                {
                    p.TileCollide = false;
                    Vector2 dir = p.DirectionTo(tc);
                    p.Velocity += new Vector2(Mathf.Sign(dir.x), Mathf.Sign(dir.y)) * 0.35f;
                    if (p.Velocity.magnitude > maxSpeed) p.Velocity *= maxSpeed / p.Velocity.magnitude;
                }
                Separate(p, 0.025f, p.Width * 3);
                p.Rotation = p.Velocity.x * 0.1f;
                p.Direction = p.SpriteDirection = p.Velocity.x > 0f ? 1 : -1;
                return;
            }
            p.TileCollide = false;
            Minions.GroupIndex(p, out int index, out _, o => o.Type != 759 || Perched(o));
            p.LocalAi[0] = index;
            Vector2 home = Home(p, index);
            float d = p.Distance(home);
            if (d > 2000f) Perch(p, home);
            else if (d > 40f)
            {
                float s = speed + d * 0.006f;
                Vector2 dir = p.DirectionTo(home) * Mathf.Lerp(1f, 5f, Mathf.InverseLerp(40f, 800f, d));
                p.Velocity = Vector2.Lerp(p.Velocity, dir * s, 0.025f);
                if (p.Velocity.magnitude > s) p.Velocity *= s / p.Velocity.magnitude;
                Separate(p, 0.05f, p.Width);
                p.Rotation = p.Velocity.x * 0.04f;
                p.Direction = p.SpriteDirection = p.Velocity.x > 0f ? 1 : -1;
            }
            else if (d > 8f + owner.Velocity.magnitude)
            {
                Vector2 dir = p.DirectionTo(home);
                p.Velocity += new Vector2(Mathf.Sign(dir.x), Mathf.Sign(dir.y)) * 0.05f;
                if (p.Velocity.magnitude > speed) p.Velocity *= speed / p.Velocity.magnitude;
                p.Rotation = p.Velocity.x * 0.1f;
                p.Direction = p.SpriteDirection = p.Velocity.x > 0f ? 1 : -1;
            }
            else if (Upright(host.Player)) Perch(p, home);
        }

        private static bool Perched(Proj p) => p.Frame == p.Def.Frames - 1;

        private static bool Upright(Player pl) => !pl.dead && pl.grabbedBy.Count == 0 && TerraPlayerState.For(pl).DrivenByTerraMovement;

        private static void Perch(Proj p, Vector2 home)
        {
            p.Center = home;
            p.Frame = p.Def.Frames - 1;
            p.FrameCounter = 0;
            p.Velocity = Vector2.zero;
            p.Direction = p.SpriteDirection = p.Host.Owner.Direction;
            p.Rotation = 0f;
        }

        private static void Separate(Proj p, float push, float range)
        {
            foreach (Proj o in p.Host.All)
            {
                if (o == p || !o.Active || o.Type != p.Type) continue;
                if (Mathf.Abs(p.Position.x - o.Position.x) + Mathf.Abs(p.Position.y - o.Position.y) >= range) continue;
                p.Velocity.x += p.Position.x < o.Position.x ? -push : push;
                p.Velocity.y += p.Position.y < o.Position.y ? -push : push;
            }
        }

        private static float HeadgearY(int frame) => (frame >= 7 && frame <= 9) || (frame >= 14 && frame <= 16) ? 0f : 2f;

        private static Vector2 Home(Proj p, int index)
        {
            var owner = p.Host.Owner;
            TerraPlayerState s = TerraPlayerState.For(p.Host.Player);
            int dir = owner.Direction;
            Vector2 pos = new Vector2(0f, HeadgearY(s.BodyFrame) - 2f);
            switch (index % 6)
            {
                case 1: pos += new Vector2(dir * 8, -2f); break;
                case 2: pos += new Vector2(dir * -10, -2f); break;
                case 3: pos += new Vector2(0f, -10f); break;
                case 4: pos += new Vector2(dir * 10, -10f); break;
                case 5: pos += new Vector2(dir * -12, -10f); break;
            }
            pos += new Vector2(0f, -16f) * (index / 6);
            Vector2 r = owner.Center + new Vector2(0f, -s.StepOffsetY / TerraScale.Px - 21f) + pos;
            return new Vector2(Mathf.Floor(r.x), Mathf.Floor(r.y));
        }

        internal override bool OnTileCollide(Proj p, Vector2 last) => false;

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            hitDirection = p.Host.OwnerBody.Center.x < Minions.Center(p.Host, c).x ? 1 : -1;
        }

        internal override void Draw(Proj p, ProjDraw g) => g.Centered(p, ProjDraw.Opacity(p));
    }
}
