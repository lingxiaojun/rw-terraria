using RwTerraria.Audio;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(15)]
    internal sealed class Ai015Flail : ProjAi
    {
        internal override bool AutoDirection => false;

        private struct Stats
        {
            internal int Num, HitCD, SpinCD, ThrowCD, Num14, SpinRadius;
            internal float Launch, MaxDist, Accel, Retract, Num6, Num7, Num8, Num9, Num17, Num18;
            internal int Num10;
        }

        private static Stats For(Proj p)
        {
            var s = new Stats
            {
                Num = 10, Launch = 24f, MaxDist = 800f, Accel = 3f, Retract = 16f, Num6 = 6f, Num7 = 48f, Num8 = 1f, Num9 = 14f,
                Num10 = 60, HitCD = 10, SpinCD = 15, ThrowCD = 10, SpinRadius = 30,
            };
            switch (p.Type)
            {
                case 947: case 948: s.Num = 13; s.Launch = 12f; s.Retract = 8f; s.Num7 = 13f; break;
                case 26: s.Num = 15; s.Launch = 16f; s.Retract = 13f; s.Num7 = 17f; s.SpinRadius = 32; break;
                case 35: s.Num = 15; s.Launch = 17f; s.Retract = 14f; s.Num7 = 18f; s.SpinRadius = 37; break;
            }
            s.Num14 = s.Num + 5;
            float k = 1f / p.Host.Owner.Stats.MeleeSpeed;
            s.Launch *= k; s.Num8 *= k; s.Num9 *= k; s.Accel *= k; s.Retract *= k; s.Num6 *= k; s.Num7 *= k;
            s.Num17 = s.Launch * s.Num;
            s.Num18 = s.Num17 + 160f;
            return s;
        }

        internal override void AI(Proj p)
        {
            var owner = p.Host.Owner;
            Vector2 mc = owner.Center;
            if (owner.Player.dead || Vector2.Distance(p.Center, mc) > 900f * (1f / owner.Stats.MeleeSpeed)) { p.Kill(); return; }
            if (p.Type == 948 && p.Wet) p.ChangeType(947);
            Stats s = For(p);
            bool spinning = false, fastDust = false;
            p.LocalCooldown = s.HitCD;
            switch ((int)p.Ai[0])
            {
                case 0:
                {
                    spinning = true;
                    Vector2 toMouse = Proj.SafeNormalize(owner.MouseWorld - mc, new Vector2(owner.Direction, 0f));
                    bool offhand = IsOffhand(p);
                    owner.ChangeDir(offhand ? (toMouse.x < 0f ? 1 : -1) : (toMouse.x > 0f ? 1 : -1));
                    if (!owner.Channel)
                    {
                        p.Ai[0] = 1f;
                        p.Ai[1] = 0f;
                        p.Velocity = toMouse * s.Launch + owner.Velocity;
                        if (offhand) p.Velocity.x *= -1f;
                        p.Center = mc;
                        p.LocalImmune.Clear();
                        p.LocalCooldown = s.ThrowCD;
                        break;
                    }
                    p.LocalAi[1] += 1f;
                    float ang = Mathf.PI * 10f * (p.LocalAi[1] / 60f) * owner.Direction;
                    Vector2 v = Geom.Rotate(new Vector2(owner.Direction, owner.Direction), ang);
                    v.y *= 0.8f;
                    if (v.y > 0f) v.y *= 0.5f;
                    p.Center = mc + v * s.SpinRadius;
                    p.Velocity = Vector2.zero;
                    p.LocalCooldown = s.SpinCD;
                    break;
                }
                case 1:
                {
                    fastDust = true;
                    bool back = p.Ai[1]++ >= s.Num || p.Distance(mc) >= s.MaxDist;
                    if (owner.ControlUseItem)
                    {
                        p.Ai[0] = 6f;
                        p.Ai[1] = 0f;
                        p.Velocity *= 0.2f;
                        break;
                    }
                    if (back)
                    {
                        p.Ai[0] = 2f;
                        p.Ai[1] = 0f;
                        p.Velocity *= 0.3f;
                    }
                    owner.ChangeDir(mc.x < p.Center.x ? 1 : -1);
                    p.LocalCooldown = s.ThrowCD;
                    break;
                }
                case 2:
                {
                    Vector2 dir = Proj.SafeNormalize(mc - p.Center, Vector2.zero);
                    if (p.Distance(mc) <= s.Retract) { p.Kill(); return; }
                    if (owner.ControlUseItem)
                    {
                        p.Ai[0] = 6f;
                        p.Ai[1] = 0f;
                        p.Velocity *= 0.2f;
                    }
                    else
                    {
                        p.Velocity *= 0.98f;
                        p.Velocity = MoveTowards(p.Velocity, dir * s.Retract, s.Accel);
                        owner.ChangeDir(mc.x < p.Center.x ? 1 : -1);
                    }
                    break;
                }
                case 3:
                {
                    if (!owner.ControlUseItem) { p.Ai[0] = 4f; p.Ai[1] = 0f; break; }
                    float dist = p.Distance(mc);
                    p.TileCollide = dist <= s.Num17;
                    p.Ai[1] = p.TileCollide ? 1f : 0f;
                    if (dist > s.Num10)
                    {
                        Vector2 dir = Proj.SafeNormalize(mc - p.Center, Vector2.zero);
                        if (dist >= s.Num17)
                        {
                            p.Velocity *= 0.5f;
                            p.Velocity = MoveTowards(p.Velocity, dir * s.Num9, s.Num9);
                        }
                        p.Velocity *= 0.98f;
                        p.Velocity = MoveTowards(p.Velocity, dir * s.Num9, s.Num8);
                    }
                    else
                    {
                        if (p.Velocity.magnitude < 6f)
                        {
                            p.Velocity.x *= 0.96f;
                            p.Velocity.y += 0.2f;
                        }
                        if (owner.Velocity.x == 0f) p.Velocity.x *= 0.96f;
                    }
                    owner.ChangeDir(mc.x < p.Center.x ? 1 : -1);
                    break;
                }
                case 4:
                {
                    p.TileCollide = false;
                    Vector2 dir = Proj.SafeNormalize(mc - p.Center, Vector2.zero);
                    if (p.Distance(mc) <= s.Num7) { p.Kill(); return; }
                    p.Velocity *= 0.98f;
                    p.Velocity = MoveTowards(p.Velocity, dir * s.Num7, s.Num6);
                    Vector2 next = p.Center + p.Velocity;
                    if (Vector2.Dot(dir, Proj.SafeNormalize(mc - next, Vector2.zero)) < 0f) { p.Kill(); return; }
                    owner.ChangeDir(mc.x < p.Center.x ? 1 : -1);
                    break;
                }
                case 5:
                    if (p.Ai[1]++ >= s.Num14)
                    {
                        p.Ai[0] = 6f;
                        p.Ai[1] = 0f;
                    }
                    else
                    {
                        p.LocalCooldown = s.ThrowCD;
                        p.Velocity.y += 0.6f;
                        p.Velocity.x *= 0.95f;
                        owner.ChangeDir(mc.x < p.Center.x ? 1 : -1);
                    }
                    break;
                case 6:
                    if (!owner.ControlUseItem || p.Distance(mc) > s.Num18)
                    {
                        p.Ai[0] = 4f;
                        p.Ai[1] = 0f;
                        break;
                    }
                    p.Velocity.y += 0.8f;
                    p.Velocity.x *= 0.95f;
                    owner.ChangeDir(mc.x < p.Center.x ? 1 : -1);
                    break;
            }
            p.Direction = p.Velocity.x > 0f ? 1 : -1;
            p.SpriteDirection = p.Direction;
            p.OwnerHitCheck = spinning;
            if (p.Velocity.magnitude > 1f) p.Rotation = Mathf.Atan2(p.Velocity.y, p.Velocity.x) + p.Velocity.x * 0.1f;
            else p.Rotation += p.Velocity.x * 0.1f;
            p.TimeLeft = 2;
            owner.SetDummyItemTime(2);
            Vector2 from = p.Center - mc;
            float rot = Mathf.Atan2(from.y, from.x);
            if (p.Center.x < mc.x) rot += Mathf.PI;
            owner.ItemRotation = Mathf.Repeat(rot + Mathf.PI, Mathf.PI * 2f) - Mathf.PI;
            Dust(p, fastDust);
        }

        private static bool IsOffhand(Proj p)
        {
            if (p.Type != 26 && p.Type != 35) return false;
            if (Items.PlayerInventory.For(p.Host.Player).Held?.Def?.Shoot == p.Type) return false;
            return p.Host.Count(p.Type == 26 ? 35 : 26) > 0;
        }

        private static void Dust(Proj p, bool fast)
        {
            var fx = TileFeedback.For(p.Room);
            switch (p.Type)
            {
                case 26:
                {
                    TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 172, p.Velocity.x * 0.4f, p.Velocity.y * 0.4f, 100, default, 1.5f);
                    d.NoGravity = true;
                    d.Velocity /= 2f;
                    break;
                }
                case 948:
                    if (!p.Wet)
                    {
                        TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, p.Velocity.x * 0.4f, p.Velocity.y * 0.4f, 100, default, 1.2f);
                        d.NoGravity = true;
                        d.Velocity = (d.Velocity * 4f + p.Velocity) / 2f;
                    }
                    break;
                case 35:
                {
                    TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, p.Velocity.x * 0.4f, p.Velocity.y * 0.4f, 100, default, 3f);
                    d.NoGravity = true;
                    d.Velocity *= 2f;
                    break;
                }
            }
        }

        private static Vector2 MoveTowards(Vector2 cur, Vector2 target, float maxDelta)
        {
            Vector2 d = target - cur;
            float len = d.magnitude;
            return len <= maxDelta || len < 1e-6f ? target : cur + d / len * maxDelta;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            float bounce = p.Ai[0] == 1f || p.Ai[0] == 5f ? 0.4f : p.Ai[0] == 6f ? 0f : 0.2f;
            bool loud = false;
            if (last.x != p.Velocity.x)
            {
                loud |= Mathf.Abs(last.x) > 4f;
                p.Velocity.x = -last.x * bounce;
                p.LocalAi[0] += 1f;
            }
            if (last.y != p.Velocity.y)
            {
                loud |= Mathf.Abs(last.y) > 4f;
                p.Velocity.y = -last.y * bounce;
                p.LocalAi[0] += 1f;
            }
            if (p.Ai[0] == 1f)
            {
                p.Ai[0] = 5f;
                p.LocalCooldown = 10;
                ImpactExplosion(p, last);
                p.Position -= last;
                loud = true;
            }
            if (loud) ProjSound.Play(p, TerraSoundID.Dig, p.Position);
            if (p.Ai[0] != 3f && p.Ai[0] != 0f && p.Ai[0] != 5f && p.Ai[0] != 6f && p.LocalAi[0] >= 10f) p.Ai[0] = 4f;
            return false;
        }

        private static void ImpactExplosion(Proj p, Vector2 last)
        {
            var fx = TileFeedback.For(p.Room);
            Vector2 origin = p.Center;
            bool shock = false;
            for (int i = (int)(p.Position.x / 16f); i <= (int)((p.Position.x + p.Width) / 16f); i++)
                for (int j = (int)(p.Position.y / 16f); j <= (int)((p.Position.y + p.Height) / 16f); j++)
                {
                    var tile = new Vector2(i * 16f, j * 16f);
                    if (Vector2.Distance(origin, tile) > p.Width) continue;
                    if (!p.SolidAt(tile + new Vector2(8f, 8f)) || p.SolidAt(tile + new Vector2(8f, -8f))) continue;
                    shock = true;
                    for (int k = 0; k < 6; k++)
                    {
                        TerraDust d = fx.NewDustDirect(tile, 16, 16, 1);
                        d.Velocity.y = (d.Velocity.y - 9f) * Random.value;
                        d.Scale += 0.12f;
                    }
                    for (int k = 0; k < 5; k++)
                    {
                        TerraDust d = fx.NewDustDirect(tile, 16, 16, 1);
                        d.Velocity.y = (d.Velocity.y - 5f) * Random.value;
                    }
                }
            Vector2 dir = Proj.SafeNormalize(last, Vector2.zero);
            for (int ring = 0; ring < (shock ? 1 : 2); ring++)
                for (int n = 0; n < 8; n++)
                {
                    Vector2 off = Geom.Rotate(new Vector2(7f, 0f), n * Mathf.PI * 2f / 8f);
                    off.y *= 0.7f;
                    TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 31);
                    d.Alpha = ring == 1 ? 100 : shock ? 0 : 50;
                    d.Color = new Color(0.5f, 0.5f, 0.5f, 0.5f);
                    d.Position = origin + off;
                    d.Velocity.y -= ring == 1 ? 1f : 0.8f;
                    d.Velocity.x *= ring == 1 ? 0.4f : 0.8f;
                    d.FadeIn = 0.3f + Random.value * 0.4f;
                    d.Scale = 0.4f;
                    d.NoLight = true;
                    d.Velocity += dir * (ring == 1 ? 1.5f : 2f);
                }
        }

        internal override bool CanDamage(Proj p) => !(p.Ai[0] == 0f && p.LocalAi[1] <= 12f);

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            if (p.Ai[0] != 0f) return null;
            Vector2 mc = p.Host.OwnerBody.Center;
            Rect r = p.Host.CreatureRect(c);
            Vector2 v = new Vector2(Mathf.Clamp(mc.x, r.xMin, r.xMax), Mathf.Clamp(mc.y, r.yMin, r.yMax)) - mc;
            v.y /= 0.8f;
            return v.magnitude <= 55f;
        }

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            float mult = 1f;
            if (p.Ai[0] == 0f)
            {
                mult = 1.2f;
                if ((p.Type == 26 || p.Type == 35) && p.Host.Count(p.Type == 26 ? 35 : 26) > 0) mult *= 0.8f;
            }
            else if (p.Ai[0] == 1f || p.Ai[0] == 2f) mult = 2f;
            damage = (int)(damage * mult);
            hitDirection = p.Host.OwnerBody.Center.x < p.Host.CreatureCenter(c).x ? 1 : -1;
            if (p.Ai[0] == 0f) knockBack *= 0.35f;
            if (p.Ai[0] == 6f) knockBack *= 0.5f;
        }

        private static string ChainOf(int type)
        {
            switch (type)
            {
                case 35: return "Images/Chain6";
                case 947: return "Images/Chain41";
                case 948: return "Images/Chain43";
                default: return "Images/Chain3";
            }
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string chain = ChainOf(p.Type);
            float step = RwTerraria.Core.Textures.Size(chain).y;
            Vector2 c = p.Center;
            Vector2 start = Vector2.MoveTowards(p.Host.Owner.ArmPosition, c, 4f);
            Vector2 n = Proj.SafeNormalize(start - c, Vector2.zero);
            float len = (start - c).magnitude + step / 2f;
            float rot = Mathf.Atan2(n.y, n.x) + Mathf.PI / 2f;
            int i = 0;
            for (Vector2 at = c; len > 0f && i < 400; len -= step, at += n * step, i++)
            {
                string tex = chain;
                bool bright = false;
                if (p.Type == 948)
                {
                    if (i >= 6) tex = "Images/Chain41";
                    else if (i >= 4) tex = "Images/Chain42";
                    else bright = true;
                }
                string el = RwTerraria.Core.Textures.Element(tex);
                Vector2 sz = RwTerraria.Core.Textures.Size(tex);
                g.Sprite(el, at, sz, sz * 0.5f, rot, 1f, false, Color.white, bright);
            }
            bool big = p.Type == 947 || p.Type == 948;
            g.Generic(p, big ? -4f : 0f, big ? 4f : 0f);
        }
    }
}
