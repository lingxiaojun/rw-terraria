using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>回旋镖：ai0 = 0 飞出，1 返回（不碰地形，按类型的速度与加速度飞回玩家），光剑类另有 2 = 落地插着。</summary>
    [AiStyle(3)]
    internal sealed class Ai003Boomerang : ProjAi
    {
        internal static bool IsPhaseblade(int type) => type >= 1059 && type <= 1064;

        private static readonly int[] StarDust = { 15, 57, 58 };

        internal override void CollisionSize(Proj p, out int w, out int h)
        {
            switch (p.Type)
            {
                case 6: case 19: case 52: case 272:
                    w = h = 10;
                    return;
                case 33: case 866:
                    w = p.Width - 20;
                    h = p.Height - 20;
                    return;
            }
            if (IsPhaseblade(p.Type)) { w = h = 10; return; }
            w = p.Width;
            h = p.Height;
        }

        internal override void AI(Proj p)
        {
            bool phase = IsPhaseblade(p.Type);
            if (p.Type != 383 && !phase && p.SoundDelay == 0)
            {
                p.SoundDelay = 8 * p.MaxUpdates;
                ProjSound.Play(p, TerraSoundID.ItemN(7), p.Position, 0f);
            }
            Dust(p);
            if (phase) PhaseUpkeep(p);
            if (p.Ai[0] == 0f) Outbound(p, phase);
            else if (phase && p.Ai[0] == 2f) Landed(p);
            else Return(p, phase);
            if (!p.Active) return;
            if (p.Type == 866)
            {
                p.Rotation = Geom.Angle(p.Velocity);
                if (Random.Range(0, 2) == 0)
                {
                    TerraDust d = TileFeedback.For(p.Room).NewDustDirect(p.Position, p.Width, p.Height, 212);
                    d.Velocity *= 0.1f;
                    d.NoGravity = true;
                }
            }
            else if (p.Type == 383)
            {
                Vector2 v = p.Ai[0] == 0f ? Proj.SafeNormalize(p.Velocity, Vector2.zero) : Proj.SafeNormalize(p.Center - p.Host.OwnerBody.Center, Vector2.zero);
                p.Rotation = Geom.Angle(v) + 1.57f;
            }
            else if (!phase) p.Rotation += 0.4f * p.Direction;
        }

        private static void Dust(Proj p)
        {
            var fx = TileFeedback.For(p.Room);
            Vector2 v = p.Velocity;
            switch (p.Type)
            {
                case 19:
                    for (int i = 0; i < 2; i++)
                    {
                        TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 6, v.x * 0.2f, v.y * 0.2f, 100, default, 2f);
                        d.NoGravity = true;
                        d.Velocity *= 0.3f;
                    }
                    break;
                case 33:
                    fx.NewDustDirect(p.Position, p.Width, p.Height, 40, v.x * 0.25f, v.y * 0.25f, 0, default, 1.4f).NoGravity = true;
                    break;
                case 6:
                    if (Random.Range(0, 5) == 0) fx.NewDustDirect(p.Position, p.Width, p.Height, StarDust[Random.Range(0, 3)], v.x * 0.25f, v.y * 0.25f, 150, default, 0.7f);
                    break;
            }
        }

        private static void PhaseUpkeep(Proj p)
        {
            ItemUser owner = p.Host.Owner;
            if (p.Ai[0] != 1f && !p.Host.RoomBounds.Contains(p.Center)) p.Ai[0] = 1f;
            if (p.TimeLeft < 5 && !owner.Player.dead)
            {
                p.TimeLeft = 5;
                if (p.Ai[0] != 1f) p.Ai[0] = 1f;
            }
            p.Rotation = Mathf.Repeat(p.Rotation + Mathf.PI * 2f, Mathf.PI * 4f) - Mathf.PI * 2f;
            VanillaDataSys.ItemDef held = Items.PlayerInventory.For(owner.Player).Held?.Def;
            if (held != null && IsPhaseblade(held.Shoot) && p.Ai[0] != 1f && owner.ControlUseItem) p.Ai[0] = 1f;
            Color c = owner.PhaseColor(p.Type) * 0.5f;
            TerraLights.Add(p.Room, p.Center, c.r, c.g, c.b);
            TerraLights.Add(p.Room, p.Center - new Vector2(0f, 16f), c.r, c.g, c.b);
        }

        private static void Outbound(Proj p, bool phase)
        {
            ItemUser owner = p.Host.Owner;
            if (p.Type != 866) p.Ai[1] += 1f;
            if (phase) PhaseFlight(p);
            else if (p.Type == 383)
            {
                if (p.Ai[1] >= 10f)
                {
                    p.Velocity.y += 0.5f;
                    if (p.Velocity.y < 0f) p.Velocity.y += 0.35f;
                    p.Velocity.x *= 0.95f;
                    if (p.Velocity.y > 16f) p.Velocity.y = 16f;
                    if (Vector2.Distance(p.Center, owner.Center) > 800f) p.Ai[0] = 1f;
                }
            }
            else if (p.Type == 866) ShieldSeek(p);
            else if (p.Ai[1] >= 30f)
            {
                p.Ai[0] = 1f;
                p.Ai[1] = 0f;
            }
        }

        private static void PhaseFlight(Proj p)
        {
            if (p.Ai[1] < 30f)
            {
                p.Rotation += 0.4f * p.Direction;
                PhaseSpinSound(p, true);
                return;
            }
            p.Velocity.y = Mathf.Min(16f, p.Velocity.y + 1f);
            p.Velocity.x *= 0.96f;
            if (p.Velocity.y > 0f)
            {
                if (p.Direction > 0) p.Rotation = p.Rotation <= 2.335f ? (p.Rotation * 4f + 2.335f) / 5f : (p.Rotation * 9f + 2.335f + Mathf.PI * 2f) / 10f;
                else p.Rotation = p.Rotation >= -3.948f ? (p.Rotation * 4f - 3.948f) / 5f : (p.Rotation * 9f - 3.948f - Mathf.PI * 2f) / 10f;
            }
            else
            {
                p.Rotation += 0.4f * p.Direction;
                PhaseSpinSound(p, false);
            }
        }

        private static void PhaseSpinSound(Proj p, bool early)
        {
            if (p.SoundDelay != 0) return;
            ProjSound.Item(p, 15, p.Position);
            p.SoundDelay = 14;
        }

        private static void ShieldSeek(Proj p)
        {
            Creature c = null;
            if (p.LocalAi[0] >= 10f && p.LocalAi[0] <= 360f && p.Damage > 0) c = ShieldTarget(p, null);
            p.LocalAi[0] += 1f;
            Vector2 target;
            if (c != null) target = p.Host.CreatureCenter(c);
            else
            {
                target = p.Center + p.Velocity * 100f;
                if (p.LocalAi[0] >= 30f)
                {
                    p.Ai[0] = 1f;
                    p.Ai[1] = 0f;
                }
            }
            Steer(p, target, 12f, 0.25f);
        }

        private static Creature ShieldTarget(Proj p, Creature exclude)
        {
            Creature best = null;
            float bestD = 800f;
            foreach (Creature c in Targeting.Hostiles(p.Room))
            {
                if (c == exclude || !p.Host.Chaseable(c) || (p.LocalImmune.TryGetValue(c, out int cd) && cd != 0)) continue;
                Vector2 cc = p.Host.CreatureCenter(c);
                float d = Vector2.Distance(p.Center, cc);
                if (d >= bestD || !p.Host.CanHitLine(p.Center, cc)) continue;
                bestD = d;
                best = c;
            }
            return best;
        }

        private static void Steer(Proj p, Vector2 target, float speed, float accel)
        {
            Vector2 d = target - p.Center;
            float len = d.magnitude;
            Vector2 want = len < 1e-4f ? Vector2.zero : d * (speed / len);
            p.Velocity.x = Toward3(p.Velocity.x, want.x, accel);
            p.Velocity.y = Toward3(p.Velocity.y, want.y, accel);
        }

        private static void Landed(Proj p)
        {
            if (p.Velocity.y < 0f) p.Velocity.y *= 0.5f;
            p.Rotation = 2.335f;
            p.Velocity.x = 0f;
            p.Velocity.y += 1f;
            if (p.LocalAi[1] != 0f) return;
            ProjSound.Item(p, 15, p.Position);
            p.LocalAi[1] = 1f;
        }

        private static void ReturnSpeed(int type, bool phase, out float speed, out float accel)
        {
            speed = 9f;
            accel = 0.4f;
            if (phase) { speed = 40f; accel = 3f; return; }
            switch (type)
            {
                case 19: speed = 20f; accel = 1.5f; break;
                case 33: case 866: speed = type == 33 ? 18f : 16f; accel = 1.2f; break;
                case 272: speed = 20f; accel = 1.5f; break;
                case 383: speed = 16f; accel = 4f; break;
            }
        }

        private static void Return(Proj p, bool phase)
        {
            ItemUser owner = p.Host.Owner;
            if (phase)
            {
                p.Direction = p.Center.x < owner.Center.x ? -1 : 1;
                p.Rotation = Geom.Angle(p.Velocity) - 2.335f;
                if (p.LocalAi[0] <= 0f)
                {
                    ProjSound.Item(p, 15, p.Position);
                    p.LocalAi[0] = 1f;
                }
            }
            p.TileCollide = false;
            ReturnSpeed(p.Type, phase, out float speed, out float accel);
            Vector2 to = owner.Center - p.Center;
            float dist = to.magnitude;
            if (phase)
            {
                p.ExtraUpdates = Mathf.Min(20, (int)(dist / 3000f));
            }
            else if (dist > 3000f) { p.Kill(); return; }
            Vector2 want = to * (speed / Mathf.Max(dist, 1e-4f));
            if (p.Type == 383)
            {
                Vector2 dv = want - p.Velocity;
                if (dv != Vector2.zero) p.Velocity += dv.normalized * Mathf.Min(accel, dv.magnitude);
            }
            else
            {
                p.Velocity.x = Toward2(p.Velocity.x, want.x, accel);
                p.Velocity.y = Toward2(p.Velocity.y, want.y, accel);
            }
            Vector2 tl = owner.TopLeft;
            if (p.Box.Overlaps(new Rect(tl.x, tl.y, TerraScale.PlayerW, TerraScale.PlayerH))) p.Kill();
        }

        private static float Toward2(float v, float target, float a)
        {
            if (v < target)
            {
                v += a;
                if (v < 0f && target > 0f) v += a;
            }
            else if (v > target)
            {
                v -= a;
                if (v > 0f && target < 0f) v -= a;
            }
            return v;
        }

        private static float Toward3(float v, float target, float a)
        {
            if (v < target)
            {
                v += a;
                if (v < 0f && target > 0f) v += a * 2f;
            }
            else if (v > target)
            {
                v -= a;
                if (v > 0f && target < 0f) v -= a * 2f;
            }
            return v;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (IsPhaseblade(p.Type))
            {
                p.Ai[0] = 2f;
                if (last.x == p.Velocity.x && last.y > 0f) PhaseLandingDust(p);
                return false;
            }
            if (p.Type == 383 && p.Ai[1] >= 10f)
            {
                p.LocalAi[0] = 300f;
                ProjSound.Item(p, 14, p.Position);
            }
            if (p.Type == 33 || p.Type == 866)
            {
                if (p.Velocity.x != last.x) p.Velocity.x = -last.x;
                if (p.Velocity.y != last.y) p.Velocity.y = -last.y;
            }
            else
            {
                p.Ai[0] = 1f;
                if (p.Type != 383) p.Velocity = -last;
            }
            ProjSound.Play(p, TerraSoundID.Dig, p.Position);
            return false;
        }

        private static void PhaseLandingDust(Proj p)
        {
            var fx = TileFeedback.For(p.Room);
            int dust;
            switch (p.Type)
            {
                case 1059: dust = 88; break;
                case 1060: dust = 90; break;
                case 1061: dust = 89; break;
                case 1062: dust = 86; break;
                case 1064: dust = 87; break;
                case 1063: default: dust = 91; break;
            }
            for (int i = 0; i < 5; i++)
            {
                TerraDust d = fx.NewDustPerfect(p.Center, dust, null, 0, Color.white);
                if (Random.Range(0, 10) == 0)
                {
                    d.Scale *= 0.45f;
                    d.Velocity = new Vector2(d.Velocity.x * 0.84f, d.Velocity.y * 0.7f - 3.5f);
                }
                else
                {
                    d.Velocity *= 0.3f;
                    d.Scale *= 0.7f;
                    d.NoGravity = true;
                    d.Velocity.y -= 0.5f;
                }
                d.Position.x += Random.Range(-2, 4) + 1f;
                d.Position.y += 6f + Random.Range(0, p.Height < 42 ? 240 : 320) * 0.1f;
            }
        }

        internal override Rect DamageHitbox(Proj p)
        {
            Rect r = p.Box;
            p.LocalAi[2] = 0f;
            if (IsPhaseblade(p.Type) && p.Ai[0] == 2f) return Geom.Inflate(r, -14f, 0f);
            if (p.Type == 383 && p.LocalAi[0] > 0f)
            {
                float k = p.LocalAi[0] / 2f;
                r = Geom.Centered(r.center, new Vector2(k * 2f, k * 2f));
                p.LocalAi[0] = -1f;
                p.LocalAi[2] = 1f;
            }
            return r;
        }

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            Vector2 owner = p.Host.OwnerBody.Center, cc = p.Host.CreatureCenter(c);
            if (IsPhaseblade(p.Type) && p.Ai[0] == 2f)
            {
                damage = (int)(damage * 0.6);
                knockBack *= 0.6f;
                hitDirection = cc.x < owner.x ? -1 : 1;
            }
            if (p.Type == 383)
            {
                if (p.LocalAi[2] == 1f)
                {
                    knockBack *= 1.5f;
                    damage = (int)(damage * 0.6f);
                }
                hitDirection = cc.x < owner.x ? -1 : 1;
            }
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (p.Type == 866)
            {
                ShieldRicochet(p, c);
                return;
            }
            if (IsPhaseblade(p.Type)) return;
            if (p.Ai[0] == 0f) p.Velocity = -p.Velocity;
            p.Ai[0] = 1f;
        }

        private static void ShieldRicochet(Proj p, Creature hit)
        {
            p.Penetrate--;
            if (p.Penetrate == 0)
            {
                p.Penetrate = 1;
                p.Damage = 0;
                p.Ai[1] = -1f;
            }
            else
            {
                Creature next = ShieldTarget(p, hit);
                if (next != null) p.Velocity = p.Velocity.magnitude * Proj.SafeNormalize(p.Host.CreatureCenter(next) - p.Center, Vector2.zero);
            }
            p.Penetrate++;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            if (IsPhaseblade(p.Type)) g.Centered(p, Color.white);
            else g.Generic(p);
        }
    }
}
