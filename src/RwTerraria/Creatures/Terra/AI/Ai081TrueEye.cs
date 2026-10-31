using RwTerraria.Projectiles;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 克苏鲁真眼：月亮领主的手或头眼睛毁掉时生成，按攻击表循环招式。
    [NpcAiStyle(81)]
    internal sealed class Ai081TrueEye : NpcAi
    {
        private static readonly Vector2 Eye = new Vector2(30f, 30f);

        internal override void OnSpawn(TerraCreature n)
        {
            MoonLordParts.Setup(n);
            Combat.CreatureHealth.For(n).DontTakeDamage = true;
        }

        internal override void AI(TerraCreature n)
        {
            if (Random.Range(0, 420) == 0) n.PlaySound(29, 100);
            TerraCreature core = MoonLordParts.CoreOf(n);
            if (core == null) { n.Die(); return; }
            Combat.CreatureHealth.For(n).DontTakeDamage = true;
            float[] ai = n.AiState, local = n.LocalAi;
            ai[1]++;
            ai[0] = MoonLordParts.Schedule(MoonLordParts.EyeMoves, MoonLordParts.EyeLengths, ref ai[1], out float t, out float len);
            if (t == 0f || n.Target == null || n.Target.room != n.room) n.TargetClosest(false);
            if (n.Target == null)
            {
                n.Velocity *= 0.95f;
                return;
            }
            switch ((int)ai[0])
            {
                case 0: Chase(n); break;
                case 1: Bolts(n, t, len); break;
                case 2: Spheres(n, t); break;
                case 3: Spin(n, t); break;
                case 4: Deathray(n, t, len); break;
            }
        }

        private static void Chase(TerraCreature n)
        {
            float[] local = n.LocalAi;
            Vector2 lead = MoonLordParts.Lead(n.Target) - n.Center;
            local[0] = MinionMath.AngleLerp(local[0], Geom.Angle(lead), 0.5f);
            local[1] = Mathf.Min(0.7f, local[1] + 0.05f);
            local[2] = Mathf.Lerp(local[2], 1f, 0.2f);
            Vector2 want = (MoonLordParts.Center(n.Target) - n.Center - Vector2.up * 200f).normalized * 24f;
            n.Velocity = (n.Velocity * 29f + want) / 30f;
            foreach (TerraCreature o in MoonLordParts.Of(MoonLordParts.CoreOf(n), MoonLordParts.FreeEye))
            {
                if (o == n || Vector2.Distance(n.Center, o.Center) >= 150f) continue;
                n.Velocity.x += n.Position.x < o.Position.x ? -0.25f : 0.25f;
                n.Velocity.y += n.Position.y < o.Position.y ? -0.25f : 0.25f;
            }
        }

        private static void Bolts(TerraCreature n, float t, float len)
        {
            float[] local = n.LocalAi;
            n.Velocity *= 0.95f;
            if (n.Velocity.magnitude < 1f) n.Velocity = Vector2.zero;
            Vector2 v = MoonLordParts.Lead(n.Target) - n.Center;
            local[0] = MinionMath.AngleLerp(local[0], Geom.Angle(v), 0.5f);
            local[1] = Mathf.Min(1f, local[1] + 0.05f);
            local[2] = Mathf.Lerp(local[2], t < 20f ? 1.1f : 0.4f, 0.2f);
            if (t == len - 35f) n.PlaySound(4, 6);
            if (t != len - 14f && t != len - 7f && t != len) return;
            Vector2 e = MoonLordParts.Elipse(local[0], Eye * local[1]);
            MoonLordParts.Shoot(n, null, "phantasmalBolt", MoonLordParts.Bolt, n.Center + e, v.normalized * 8f, 35);
        }

        private static readonly int[] From = { 0, 2, 5, 3, 1, 4 }, To = { 2, 5, 3, 1, 4, 0 };

        private static void Spheres(TerraCreature n, float t)
        {
            float[] ai = n.AiState, local = n.LocalAi;
            if (t < 15f)
            {
                local[1] = Mathf.Max(0f, local[1] - 0.07f);
                local[2] = Mathf.Lerp(local[2], 0.4f, 0.2f);
                n.Velocity *= 0.8f;
                if (n.Velocity.magnitude < 1f) n.Velocity = Vector2.zero;
                return;
            }
            if (t < 75f)
            {
                float f = (t - 15f) / 10f;
                int k = Mathf.Min(5, (int)f);
                Vector2 up = Vector2.up * -30f;
                Vector2 point = Vector2.Lerp(Geom.Rotate(up, From[k] * Mathf.PI * 2f / 6f), Geom.Rotate(up, To[k] * Mathf.PI * 2f / 6f), f - (int)f);
                local[0] = Geom.Angle(point);
                local[1] = Mathf.Lerp(local[1], point.magnitude / 30f, 0.5f);
                TileFeedback fx = TileFeedback.For(n.room);
                for (int i = 0; i < 2; i++)
                {
                    TerraDust d = fx.NewDustDirect(n.Center + point - Vector2.one * 4f, 0, 0, 229);
                    d.Velocity += point / 15f;
                    d.NoGravity = true;
                }
                if ((t - 15f) % 10f == 0f)
                {
                    Vector2 v = point.sqrMagnitude > 0f ? point.normalized * 4f : Vector2.up * -4f;
                    MoonLordParts.Shoot(n, null, "phantasmalSphere", MoonLordParts.Sphere, n.Center + point, v, 40, 30f);
                }
                return;
            }
            if (t < 105f)
            {
                local[0] = MinionMath.AngleLerp(local[0], ai[2] - Mathf.PI / 2f, 0.2f);
                local[2] = Mathf.Lerp(local[2], 0.75f, 0.2f);
                if (t == 75f)
                {
                    n.TargetClosest(false);
                    n.Velocity = Vector2.up * -7f;
                    foreach (Proj p in MoonLordParts.Shots(n.room, MoonLordParts.Sphere))
                        if (MoonLordParts.ShooterOf(p) == n && p.Ai[0] != -1f) p.Velocity += n.Velocity;
                }
                n.Velocity.y *= 0.96f;
                if (n.Target != null) ai[2] = Geom.Angle(MoonLordParts.Center(n.Target) - n.Center) + Mathf.PI / 2f;
                n.Rotation = MinionMath.AngleTowards(n.Rotation, ai[2], Mathf.PI / 30f);
                return;
            }
            if (t < 120f)
            {
                if (t == 105f) n.PlaySound(29, 102);
                Vector2 dash = Geom.Dir(ai[2] - Mathf.PI / 2f) * 12f;
                n.Velocity = dash * 2f;
                foreach (Proj p in MoonLordParts.Shots(n.room, MoonLordParts.Sphere))
                {
                    if (MoonLordParts.ShooterOf(p) != n || p.Ai[0] == -1f) continue;
                    p.Ai[0] = -1f;
                    p.Velocity = dash;
                }
                return;
            }
            n.Velocity *= 0.92f;
            n.Rotation = MinionMath.AngleLerp(n.Rotation, 0f, 0.2f);
        }

        private static void Spin(TerraCreature n, float t)
        {
            float[] ai = n.AiState, local = n.LocalAi;
            if (t < 15f)
            {
                local[1] = Mathf.Max(0f, local[1] - 0.07f);
                local[2] = Mathf.Lerp(local[2], 0.4f, 0.2f);
                n.Velocity *= 0.9f;
                if (n.Velocity.magnitude < 1f) n.Velocity = Vector2.zero;
                return;
            }
            if (t < 45f)
            {
                local[0] = 0f;
                local[1] = Mathf.Sin((t - 15f) * Mathf.PI * 2f / 15f) * 0.5f;
                if (local[1] < 0f) local[0] = Mathf.PI;
                return;
            }
            if (t < 185f)
            {
                if (t == 45f) ai[2] = (Random.Range(0, 2) == 0 ? 1f : -1f) * Mathf.PI * 2f / 40f;
                if ((t - 45f) % 40f == 0f) ai[2] *= 0.95f;
                local[0] += ai[2];
                local[1] = Mathf.Min(1f, local[1] + 0.05f);
                Vector2 e = Vector2.Scale(Geom.Dir(local[0]), Eye) * local[1];
                float speed = Mathf.Lerp(8f, 20f, (t - 45f) / 140f);
                n.Velocity = e.normalized * speed;
                n.Rotation = MinionMath.AngleLerp(n.Rotation, Geom.Angle(n.Velocity) + Mathf.PI / 2f, 0.2f);
                if ((t - 45f) % 10f != 0f) return;
                Vector2 at = n.Center + e.normalized * Eye.magnitude * 0.4f;
                float spin = (Mathf.PI * 2f * Random.value - Mathf.PI) / 30f + Mathf.PI / 180f * ai[2];
                MoonLordParts.Shoot(n, null, "phantasmalEye", MoonLordParts.EyeShot, at, e.normalized * 8f, 35, 0f, spin);
                return;
            }
            n.Velocity *= 0.88f;
            n.Rotation = MinionMath.AngleLerp(n.Rotation, 0f, 0.2f);
            local[1] = Mathf.Max(0f, local[1] - 0.07f);
            local[2] = Mathf.Lerp(local[2], 1f, 0.2f);
        }

        private static void Deathray(TerraCreature n, float t, float len)
        {
            float[] ai = n.AiState, local = n.LocalAi;
            if (t < 180f)
            {
                local[2] = Mathf.Lerp(local[2], 1f, 0.2f);
                local[1] = Mathf.Max(0f, local[1] - 0.05f);
                n.Velocity *= 0.95f;
                if (n.Velocity.magnitude < 1f) n.Velocity = Vector2.zero;
                if (t >= 60f) Ai079MoonLordHead.Charge(n, t >= 120f ? 1 : 0);
                return;
            }
            if (t < len - 15f)
            {
                if (t == 180f)
                {
                    Vector2 d = (MoonLordParts.Center(n.Target) - n.Center).normalized;
                    float dir = d.x < 0f ? 1f : -1f;
                    d = Geom.Rotate(d, -dir * Mathf.PI * 2f / 6f);
                    MoonLordParts.Shoot(n, null, "deathray", MoonLordParts.Deathray, n.Center, d, 50, dir * Mathf.PI * 2f / 540f);
                    ai[2] = (Geom.Angle(d) + Mathf.PI * 3f) * dir;
                }
                local[1] = Mathf.Min(1f, local[1] + 0.05f);
                float sign = ai[2] >= 0f ? 1f : -1f, a = Mathf.Abs(ai[2]) - Mathf.PI * 3f + sign * Mathf.PI * 2f / 540f;
                local[0] = a;
                ai[2] = (a + Mathf.PI * 3f) * sign;
                return;
            }
            local[1] = Mathf.Max(0f, local[1] - 0.07f);
        }

        internal override void FindFrame(TerraCreature n)
        {
            n.FrameCounter += 1.0;
            if (n.AiState[0] == 0f || n.AiState[0] == 3f) n.FrameCounter += 1.0;
            if (n.FrameCounter >= 16.0) n.FrameCounter = 0.0;
            n.Frame = (int)n.FrameCounter % 16 / 4;
        }

        internal override bool FellOut(TerraCreature n) => true;
    }
}
