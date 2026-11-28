using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(3)]
    internal sealed class Ai003Boomerang : ProjAi
    {
        internal static bool IsPhaseblade(int type) => type >= 1059 && type <= 1064;

        private static readonly int[] StarDust = { 15, 57, 58 };

        internal override void AI(Proj p)
        {
            bool phase = IsPhaseblade(p.Type);
            if (!phase && p.SoundDelay == 0)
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
            if (!phase) p.Rotation += 0.4f * p.Direction;
        }

        private static void Dust(Proj p)
        {
            Vector2 v = p.Velocity;
            if (p.Type == 6 && Random.Range(0, 5) == 0) TileFeedback.For(p.Room).NewDustDirect(p.Position, p.Width, p.Height, StarDust[Random.Range(0, 3)], v.x * 0.25f, v.y * 0.25f, 150, default, 0.7f);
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
            p.Ai[1] += 1f;
            if (phase) PhaseFlight(p);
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
                PhaseSpinSound(p);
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
                PhaseSpinSound(p);
            }
        }

        private static void PhaseSpinSound(Proj p)
        {
            if (p.SoundDelay != 0) return;
            ProjSound.Item(p, 15, p.Position);
            p.SoundDelay = 14;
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
            float speed = phase ? 40f : 9f, accel = phase ? 3f : 0.4f;
            Vector2 to = owner.Center - p.Center;
            float dist = to.magnitude;
            if (phase)
            {
                p.ExtraUpdates = Mathf.Min(20, (int)(dist / 3000f));
            }
            else if (dist > 3000f) { p.Kill(); return; }
            Vector2 want = to * (speed / Mathf.Max(dist, 1e-4f));
            p.Velocity.x = Toward2(p.Velocity.x, want.x, accel);
            p.Velocity.y = Toward2(p.Velocity.y, want.y, accel);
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

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (IsPhaseblade(p.Type))
            {
                p.Ai[0] = 2f;
                if (last.x == p.Velocity.x && last.y > 0f) PhaseLandingDust(p);
                return false;
            }
            p.Ai[0] = 1f;
            p.Velocity = -last;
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
            return IsPhaseblade(p.Type) && p.Ai[0] == 2f ? Geom.Inflate(r, -14f, 0f) : r;
        }

        internal override void ModifyHit(Proj p, Creature c, ref int damage, ref float knockBack, ref int hitDirection)
        {
            if (!IsPhaseblade(p.Type) || p.Ai[0] != 2f) return;
            damage = (int)(damage * 0.6);
            knockBack *= 0.6f;
            hitDirection = p.Host.CreatureCenter(c).x < p.Host.OwnerBody.Center.x ? -1 : 1;
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (IsPhaseblade(p.Type)) return;
            if (p.Ai[0] == 0f) p.Velocity = -p.Velocity;
            p.Ai[0] = 1f;
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            if (IsPhaseblade(p.Type)) g.Centered(p, Color.white);
            else g.Generic(p);
        }
    }
}
