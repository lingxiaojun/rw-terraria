using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(99)]
    internal sealed class Ai099Yoyo : ProjAi
    {
        internal override bool AutoDirection => false;

        private static bool HasOlder(Proj p)
        {
            foreach (Proj o in p.Host.All)
            {
                if (o == p) return false;
                if (o.Active && o.Type == p.Type) return true;
            }
            return false;
        }

        internal override void AI(Proj p)
        {
            var owner = p.Host.Owner;
            PlayerStats st = owner.Stats;
            Vector2 pc = owner.Center;
            float melee = st.MeleeSpeed;
            bool older = HasOlder(p);
            p.LocalAi[0] += 1f;
            if (older) p.LocalAi[0] += Random.Range(10, 31) * 0.1f;
            float life = p.LocalAi[0] / 60f / ((1f + melee) / 2f);
            float limit = p.Def.YoyoLife;
            if (st.Flag("yoyoString") && limit > 0f) limit *= 1.5f;
            if (limit != -1f && life > limit)
            {
                foreach (Proj o in p.Host.All)
                    if (o.Active && o.Def.AiStyle == 99 && o.Ai[0] >= 0f) o.Ai[0] = -1f;
                p.Ai[0] = -1f;
            }
            if (owner.Player.dead) { p.Kill(); return; }
            if (!older)
            {
                owner.SetDummyItemTime(2);
                if (p.Center.x > pc.x + 2f) { owner.ChangeDir(1); p.Direction = 1; }
                else if (p.Center.x < pc.x - 2f) { owner.ChangeDir(-1); p.Direction = -1; }
            }
            p.TimeLeft = 6;
            float range = p.Def.YoyoRange, top = p.Def.YoyoSpeed;
            var fx = TileFeedback.For(p.Room);
            if (p.Type == 545 && Random.Range(0, 6) == 0) fx.NewDustDirect(p.Position, p.Width, p.Height, 6).NoGravity = true;
            if (st.Flag("yoyoString")) range = range * 1.25f + 30f;
            range /= (1f + melee * 3f) / 4f;
            top /= (1f + melee * 3f) / 4f;
            float inertia = Mathf.Max(1f, 14f - top / 2f);
            float near = 5f + top / 2f;
            if (older) near += 20f;
            if (p.Ai[0] >= 0f)
            {
                if (p.Velocity.magnitude > top) p.Velocity *= 0.98f;
                bool far = false, tooFar = false;
                Vector2 toOwner = pc - p.Center;
                if (toOwner.magnitude > range)
                {
                    far = true;
                    if (toOwner.magnitude > range * 1.3f) tooFar = true;
                }
                if (!owner.Channel || (st.CCed && !st.Flag("webbed")))
                {
                    p.Ai[0] = -1f;
                    p.Ai[1] = 0f;
                }
                else
                {
                    Vector2 target = owner.MouseWorld - pc;
                    if (target.magnitude > range) target = target.normalized * range;
                    target += pc;
                    if (p.Ai[0] != target.x || p.Ai[1] != target.y)
                    {
                        Vector2 v = target - pc;
                        if (v.magnitude > range - 1f) target = pc + v.normalized * (range - 1f);
                        p.Ai[0] = target.x;
                        p.Ai[1] = target.y;
                    }
                }
                if (tooFar) p.Ai[0] = -1f;
                if (p.Ai[0] >= 0f)
                {
                    if (far)
                    {
                        inertia /= 2f;
                        top *= 2f;
                        if (p.Center.x > pc.x && p.Velocity.x > 0f) p.Velocity.x *= 0.5f;
                        if (p.Center.y > pc.y && p.Velocity.y > 0f) p.Velocity.y *= 0.5f;
                        if (p.Center.x < pc.x && p.Velocity.x < 0f) p.Velocity.x *= 0.5f;
                        if (p.Center.y < pc.y && p.Velocity.y < 0f) p.Velocity.y *= 0.5f;
                    }
                    Vector2 to = new Vector2(p.Ai[0], p.Ai[1]) - p.Center;
                    if (far) inertia = 1f;
                    float d = to.magnitude;
                    if (d > near)
                    {
                        float sp = Mathf.Min(d / 2f, top);
                        if (far) sp = Mathf.Min(sp, top / 2f);
                        p.Velocity = (p.Velocity * (inertia - 1f) + to.normalized * sp) / inertia;
                    }
                    else if (older)
                    {
                        if (p.Velocity.magnitude < top * 0.6f)
                            p.Velocity = (p.Velocity * (inertia - 1f) + Proj.SafeNormalize(p.Velocity, Vector2.zero) * top * 0.6f) / inertia;
                    }
                    else p.Velocity *= 0.8f;
                    if (older && !far && p.Velocity.magnitude < top * 0.6f) p.Velocity = Proj.SafeNormalize(p.Velocity, Vector2.zero) * top * 0.6f;
                }
            }
            if (p.Ai[0] < 0f)
            {
                inertia = (int)(inertia * 0.8f);
                top *= 1.5f;
                p.TileCollide = false;
                Vector2 to = pc - p.Center;
                float d = to.magnitude;
                if (d < top + 10f || d == 0f || d > 2000f) { p.Kill(); return; }
                p.Velocity = (p.Velocity * (inertia - 1f) + to / d * top) / Mathf.Max(1f, inertia);
            }
            p.Rotation += 0.45f;
            owner.FaceTowards(p.Center);
        }

        internal override bool OnTileCollide(Proj p, Vector2 last) => false;

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            ProjectileHost host = p.Host;
            Vector2 cc = host.CreatureCenter(c);
            hitDirection = cc.x < host.OwnerBody.Center.x ? -1 : 1;
            if (p.Ai[0] < 0f) return;
            Vector2 away = Proj.SafeNormalize(p.Center - cc, Vector2.zero);
            p.Velocity = p.Velocity * -0.5f + away * 16f;
            p.LocalAi[0] += 20f;
            if (!host.CanHitLine(p.Center, host.OwnerBody.Center))
            {
                p.LocalAi[0] += 40f;
                damage = (int)(damage * 0.75);
            }
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (p.Type != 999 || Random.Range(0, 3) != 0) return;
            Vector2 v = Proj.SafeNormalize(p.Center - p.Host.CreatureCenter(c), Vector2.zero) * 0.25f;
            MeleeBees(p, v);
        }

        private static void MeleeBees(Proj p, Vector2 v) => Combat.MeleeProcs.SpawnBee(p.Host.Player, p.Center, v, p.Damage / 2, p.KnockBack, p.Item, true);

        internal override void Draw(Proj p, ProjDraw g)
        {
            DrawString(p, g);
            g.Centered(p, ProjDraw.Opacity(p));
        }

        private static Color StringColor(Player pl)
        {
            PlayerInventory inv = PlayerInventory.For(pl);
            int sc = 0;
            for (int i = 0; i < inv.Accessories.Length; i++)
            {
                ItemDef d = inv.Accessories[i]?.Def;
                if (d == null || !PlayerStats.AccessorySlotUsable(pl, i)) continue;
                if (d.StringColor > 0) sc = d.StringColor;
            }
            if (sc <= 0) return new Color(0.5f, 0.5f, 0.5f, 0.2f);
            Color32 c;
            switch (sc)
            {
                case 13: c = new Color32(20, 20, 20, 255); break;
                case 0: case 14: c = new Color32(200, 200, 200, 255); break;
                case 28: c = new Color32(163, 116, 91, 255); break;
                case 27: c = Color.HSVToRGB(Time.time * 0.5f % 1f, 1f, 1f); break;
                case 30: c = new Color32(226, 228, 142, 255); break;
                default:
                    c = Paint(sc);
                    c.r = (byte)Mathf.Max(75, c.r);
                    c.g = (byte)Mathf.Max(75, c.g);
                    c.b = (byte)Mathf.Max(75, c.b);
                    break;
            }
            return new Color(c.r / 255f * 0.5f, c.g / 255f * 0.5f, c.b / 255f * 0.5f, 0.2f);
        }

        private static Color32 Paint(int color)
        {
            switch (color)
            {
                case 1: case 13: return new Color32(255, 0, 0, 255);
                case 2: case 14: return new Color32(255, 127, 0, 255);
                case 3: case 15: return new Color32(255, 255, 0, 255);
                case 4: case 16: return new Color32(127, 255, 0, 255);
                case 5: case 17: return new Color32(0, 255, 0, 255);
                case 6: case 18: return new Color32(0, 255, 127, 255);
                case 7: case 19: return new Color32(0, 255, 255, 255);
                case 8: case 20: return new Color32(0, 127, 255, 255);
                case 9: case 21: return new Color32(0, 0, 255, 255);
                case 10: case 22: return new Color32(127, 0, 255, 255);
                case 11: case 23: return new Color32(255, 0, 255, 255);
                case 12: case 24: return new Color32(255, 0, 127, 255);
                case 25: return new Color32(75, 75, 75, 255);
                case 26: return new Color32(255, 255, 255, 255);
                case 27: return new Color32(175, 175, 175, 255);
                case 28: return new Color32(255, 178, 125, 255);
                case 29: return new Color32(25, 25, 25, 255);
                case 30: return new Color32(200, 200, 200, 150);
                default: return new Color32(255, 255, 255, 255);
            }
        }

        private static void DrawString(Proj p, ProjDraw g)
        {
            Vector2 pos = p.Host.OwnerBody.Center;
            Vector2 c = p.Center;
            Vector2 d = c - pos;
            if (d.sqrMagnitude < 1e-4f) return;
            d = d.normalized * 12f;
            pos -= d * 0.1f;
            d = c - pos;
            Color col = StringColor(p.Host.Player);
            bool first = true;
            for (int k = 0; k < 200; k++)
            {
                float seg = 12f, len = d.magnitude, lenAll = len;
                bool last = false;
                if (len < 20f)
                {
                    seg = len - 8f;
                    last = true;
                }
                d *= 12f / Mathf.Max(len, 1e-4f);
                if (first) first = false;
                else pos += d;
                d = new Vector2(c.x - pos.x, p.Position.y + p.Height * 0.1f - pos.y);
                if (lenAll > 12f)
                {
                    float sag = 0.3f;
                    float speed = Mathf.Min(16f, Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y));
                    sag *= 1f - speed / 16f;
                    float dist = Mathf.Min(1f, lenAll / 80f);
                    sag *= dist;
                    sag = Mathf.Max(0f, sag) * dist * 0.5f;
                    if (d.y > 0f)
                    {
                        d.y *= 1f + sag;
                        d.x *= 1f - sag;
                    }
                    else
                    {
                        float k2 = Mathf.Min(1f, Mathf.Abs(p.Velocity.x) / 3f) - 0.5f;
                        sag *= k2;
                        if (sag > 0f) sag *= 2f;
                        d.y *= 1f + sag;
                        d.x *= 1f - sag;
                    }
                }
                if (seg > 0f) g.Line("Images/FishingLine", pos, pos + Proj.SafeNormalize(d, Vector2.down) * seg, col);
                if (last) break;
            }
        }
    }
}
