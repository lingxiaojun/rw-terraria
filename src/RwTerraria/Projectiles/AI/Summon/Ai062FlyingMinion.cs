using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>飞行射击随从：靠近目标并按冷却射弹，无目标则跟随主人。</summary>
    [AiStyle(62)]
    internal sealed class Ai062FlyingMinion : ProjAi
    {
        internal override bool AutoDirection => false;

        internal override bool OnTileCollide(Proj p, Vector2 last) => false;

        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            var owner = host.Owner;
            int type = p.Type;
            float num = 0f, num2 = 0f, num3 = 20f, num4 = 40f, num5 = 0.69f;
            if (type == 963)
            {
                p.OriginalDamage = Ai164StormTigerGem.HighestOriginalDamage(host, 970);
                num2 = host.Count(970) - 1;
                num3 = Mathf.Max(4f, 18f - num2 * 1.75f);
                num = 1.4f;
                num4 = Mathf.Max(5f, num4 - num2 * 4f);
                num5 = Mathf.Min(1f, num5 + num2 * 0.03f);
            }
            const float push = 0.05f;
            float range = p.Width;
            foreach (Proj o in host.All)
            {
                if (o == p || !o.Active || o.Type != type) continue;
                if (Mathf.Abs(p.Position.x - o.Position.x) + Mathf.Abs(p.Position.y - o.Position.y) >= range) continue;
                p.Velocity.x += p.Position.x < o.Position.x ? -push : push;
                p.Velocity.y += p.Position.y < o.Position.y ? -push : push;
            }

            Vector2 vector = p.Position;
            float num12 = type == 963 ? 700f : 2000f;
            bool flag = false;
            p.TileCollide = type != 963;
            Vector2 from = p.Center;
            Creature forced = host.MinionTarget;
            if (forced != null && host.Chaseable(forced))
            {
                Vector2 at = Minions.Center(host, forced);
                float d = Vector2.Distance(at, from);
                if (d < num12 * 3f && host.CanHitLine(p.Center, Minions.Center(host, forced)))
                {
                    num12 = d;
                    vector = at;
                    flag = true;
                }
            }
            if (!flag)
            {
                foreach (Creature c in Items.ItemUser.Targets(p.Room))
                {
                    if (!host.Chaseable(c)) continue;
                    Vector2 at = Minions.Center(host, c);
                    float d = Vector2.Distance(at, from);
                    if (d >= num12 || !host.CanHitLine(p.Center, Minions.Center(host, c))) continue;
                    num12 = d;
                    vector = at;
                    flag = true;
                }
            }

            int num21 = type == 963 ? 800 : 500;
            if (flag) num21 = 1000;
            float num22 = Vector2.Distance(owner.Center, p.Center);
            if (p.Ai[0] != 1f && num22 > num21) p.Ai[0] = 1f;
            if (p.Ai[0] == 1f) p.TileCollide = false;
            // 阿比盖尔的扑击进度（localAI[1]，-1 为不显示）
            bool flag4 = type == 963;
            if (flag4)
            {
                if (p.Ai[0] <= 1f && p.LocalAi[1] <= 0f) p.LocalAi[1] = -1f;
                else
                {
                    p.LocalAi[1] = Mathf.Clamp(p.LocalAi[1] + 0.05f, 0f, 1f);
                    if (p.LocalAi[1] == 1f) p.LocalAi[1] = -1f;
                }
            }
            if (type == 963 && p.Velocity.magnitude > 0.1f && Random.Range(0, 1500) == 0) ProjSound.Play(p, Audio.TerraSoundID.AbigailCry, p.Center);

            if (p.Ai[0] >= 2f)
            {
                if (p.Ai[0] == 2f && type == 963) ProjSound.Play(p, Audio.TerraSoundID.AbigailAttack, p.Center);
                p.Ai[0] += 1f;
                if (flag4) p.LocalAi[1] = p.Ai[0] / num4;
                if (!flag) p.Ai[0] += 1f;
                if (p.Ai[0] > num4)
                {
                    p.Ai[0] = 0f;
                    if (flag && type == 963 && (vector - p.Center).magnitude < 50f) p.Ai[0] = 2f;
                }
                p.Velocity *= num5;
            }
            else if (flag && p.Ai[0] == 0f)
            {
                Vector2 v = vector - p.Center;
                float num23 = v.magnitude;
                v = Proj.SafeNormalize(v, Vector2.zero);
                if (num23 > 200f)
                {
                    float num27 = 6f + num2 * num;
                    v *= num27;
                    float num28 = num3 * 2f;
                    p.Velocity.x = (p.Velocity.x * num28 + v.x) / (num28 + 1f);
                    p.Velocity.y = (p.Velocity.y * num28 + v.y) / (num28 + 1f);
                }
                else if (type == 963)
                {
                    if (num23 < 50f)
                    {
                        p.Velocity *= 0.5f;
                        p.Ai[0] = 2f;
                    }
                    else
                    {
                        v *= 4f + num2 * num;
                        p.Velocity = (p.Velocity * num3 + v) / (num3 + 1f);
                    }
                }
                else if (type == 375)
                {
                    if (num23 < 150f)
                    {
                        v *= -4f;
                        p.Velocity.x = (p.Velocity.x * 40f + v.x) / 41f;
                        p.Velocity.y = (p.Velocity.y * 40f + v.y) / 41f;
                    }
                    else p.Velocity *= 0.97f;
                }
                else if (p.Velocity.y > -1f) p.Velocity.y -= 0.1f;
            }
            else ReturnToOwner(p, host);

            Animate(p);
            if (p.Velocity.x > 0f) p.SpriteDirection = p.Direction = -1;
            else if (p.Velocity.x < 0f) p.SpriteDirection = p.Direction = 1;
            if (type == 963)
            {
                p.SpriteDirection = p.Direction = -p.Direction;
                if (!flag && Mathf.Abs(p.Velocity.x) < 0.1f) p.SpriteDirection = owner.Center.x > p.Center.x ? 1 : -1;
                return;
            }
            TickCooldown(p);
            if (p.Ai[0] != 0f) return;
            if (!flag) return;
            Shoot(p, host, vector);
        }

        private static void ReturnToOwner(Proj p, ProjectileHost host)
        {
            var owner = host.Owner;
            int type = p.Type;
            if (p.Ai[0] != 1f && type != 963 && !host.CanHitLine(p.Center, owner.Center)) p.Ai[0] = 1f;
            float num32 = p.Ai[0] == 1f ? 15f : 6f;
            if (type == 963) num32 *= 0.8f;
            Vector2 v2 = owner.Center - p.Center + new Vector2(0f, -60f);
            if (type == 963) v2 += new Vector2(-40 * owner.Direction, 40f);
            if (type == 375)
            {
                p.Ai[1] = 80f;
                v2 = owner.Center - p.Center;
                Minions.GroupIndex(p, out int before, out _);
                int num33 = before + 1;
                v2.x -= 10 * owner.Direction;
                v2.x -= num33 * 40 * owner.Direction;
                v2.y -= 10f;
            }
            float num35 = v2.magnitude;
            if (num35 > 200f && num32 < 9f) num32 = 9f;
            if (type == 375) num32 = (int)(num32 * 0.75);
            if (num35 < 100f && p.Ai[0] == 1f && !host.SolidCollision(p.Position, p.Width, p.Height)) p.Ai[0] = 0f;
            if (num35 > 2000f) p.Position = new Vector2(owner.Center.x - p.Width / 2, owner.Center.y - p.Width / 2);
            if (type == 375 || type == 963)
            {
                if (num35 > 10f)
                {
                    v2 = Proj.SafeNormalize(v2, Vector2.zero);
                    if (num35 < 50f) num32 /= 2f;
                    p.Velocity = (p.Velocity * 20f + v2 * num32) / 21f;
                }
                else
                {
                    p.Direction = owner.Direction;
                    p.Velocity *= 0.9f;
                }
            }
            else if (num35 > 70f)
            {
                v2 = Proj.SafeNormalize(v2, Vector2.zero) * num32;
                p.Velocity = (p.Velocity * 20f + v2) / 21f;
            }
            else Drift(p);
        }

        private static void Drift(Proj p)
        {
            if (p.Velocity.x == 0f && p.Velocity.y == 0f) p.Velocity = new Vector2(-0.15f, -0.05f);
            p.Velocity *= 1.01f;
        }

        private static void Animate(Proj p)
        {
            int type = p.Type;
            p.Rotation = p.Velocity.x * 0.05f;
            p.FrameCounter++;
            if (type == 373)
            {
                if (p.FrameCounter > 1)
                {
                    p.Frame++;
                    p.FrameCounter = 0;
                }
                if (p.Frame > 2) p.Frame = 0;
            }
            if (type == 963) AnimateAbigail(p);
            if (type == 375)
            {
                const int n = 5;
                if (p.FrameCounter >= 4 * n) p.FrameCounter = 0;
                p.Frame = p.FrameCounter / n;
                if (p.Ai[1] > 0f && p.Ai[1] < 24f) p.Frame += 4;
                if (Random.Range(0, 7) == 0) Fx(p).NewDust(p.Position, p.Width, p.Height, 6, Vector2.zero, 0, 2f, true, 0.3f);
            }
        }

        private static void AnimateAbigail(Proj p)
        {
            if (p.Ai[0] >= 2f)
            {
                const int n = 12;
                if (p.Frame < 8) p.FrameCounter = 0;
                p.FrameCounter++;
                p.Frame = p.FrameCounter / n;
                if (p.Frame > 6)
                {
                    p.FrameCounter = 0;
                    p.Frame = 5;
                }
                switch (p.Frame)
                {
                    case 0: case 1: case 2: p.Frame = 8 + p.Frame; break;
                    case 3: case 5: case 7: p.Frame = 11; break;
                    default: p.Frame = 12; break;
                }
                return;
            }
            if (p.Frame > 7)
            {
                p.Frame = 0;
                p.FrameCounter = 0;
            }
            if (p.FrameCounter > 6)
            {
                p.FrameCounter = 0;
                if (++p.Frame > 7) p.Frame = 0;
            }
        }

        internal override bool CanDamage(Proj p)
        {
            if (p.Type != 963) return true;
            int cap = 3 + Mathf.Max(0, p.Host.Count(970) - 1) / 2, n = 0;
            foreach (int t in p.LocalImmune.Values)
                if (t != 0 && ++n >= cap) return false;
            return true;
        }

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            if (p.Type != 963 || p.Ai[0] < 2f) return null;
            Rect r = p.Host.CreatureRect(c);
            r = new Rect(r.x - 30f, r.y - 30f, r.width + 60f, r.height + 60f);
            return box.Overlaps(r);
        }

        // ai[1] > 0 为射击冷却，涨过上限归零即可再射
        private static void TickCooldown(Proj p)
        {
            int type = p.Type;
            if (type == 373)
            {
                if (p.Ai[1] > 0f) p.Ai[1] += Random.Range(1, 4);
                if (p.Ai[1] > 90f) p.Ai[1] = 0f;
                return;
            }
            if (type != 375) return;
            if (p.Ai[1] > 0f)
            {
                p.Ai[1] += 1f;
                if (Random.Range(0, 3) == 0) p.Ai[1] += 1f;
            }
            if (p.Ai[1] > 90f) p.Ai[1] = 0f;
        }

        private static void Shoot(Proj p, ProjectileHost host, Vector2 vector)
        {
            int type = p.Type;
            float speed;
            int shot;
            switch (type)
            {
                case 373: speed = 10f; shot = 374; break;
                case 375: speed = 11f; shot = 376; break;
                default: return;
            }
            Vector2 to = vector - p.Center;
            if (type == 375)
            {
                if (to.x > 0f) p.SpriteDirection = p.Direction = -1;
                else if (to.x < 0f) p.SpriteDirection = p.Direction = 1;
            }
            if (p.Ai[1] != 0f) return;
            p.Ai[1] += 1f;
            Proj s = host.Spawn(shot, p.Center, Proj.SafeNormalize(to, Vector2.zero) * speed, p.Damage, p.KnockBack, 0, p.Item);
            if (s != null) s.TimeLeft = 300;
        }

        private static void DrawAbigail(Proj p, ProjDraw g)
        {
            Vector2 full = Core.Textures.Size(p.Def.Texture);
            int fw = (int)full.x / 4, fh = (int)full.y / Mathf.Max(1, p.Def.Frames);
            string el = Core.Textures.Element(p.Def.Texture, new RectInt(0, fh * Mathf.Clamp(p.Frame, 0, p.Def.Frames - 1), fw, fh));
            float bob = -2f + Mathf.Cos(Time.time * Mathf.PI * 2f) * 4f;
            float a = 0.85f * (255 - Mathf.Clamp(p.Alpha, 0, 255)) / 255f;
            Color col = p.Ai[0] >= 2f ? new Color(0.85f, 0.6f, 0.6f, a) : new Color(0.85f, 0.85f, 0.85f, a);
            Vector2 size = new Vector2(fw, fh);
            g.Sprite(el, p.Center + new Vector2(0f, bob), size, size * 0.5f, p.Rotation, p.Scale, p.SpriteDirection == -1, col);
        }

        private static Items.TileFeedback Fx(Proj p) => Items.TileFeedback.For(p.Room);

        internal override void Draw(Proj p, ProjDraw g)
        {
            switch (p.Type)
            {
                case 373: g.Generic(p, -10f, 6f); break;
                case 375: g.Generic(p, -11f, 12f); break;
                case 963: DrawAbigail(p, g); break;
                default: g.Generic(p); break;
            }
        }
    }
}
