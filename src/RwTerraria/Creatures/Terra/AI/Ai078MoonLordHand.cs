using RwTerraria.Combat;
using RwTerraria.Projectiles;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 月亮领主手：按攻击表循环招式，眼睛毁掉后只跟着心脏并生成真眼。
    [NpcAiStyle(78)]
    internal sealed class Ai078MoonLordHand : NpcAi
    {
        private static readonly Vector2 Eye = new Vector2(30f, 66f);

        internal override void OnSpawn(TerraCreature n)
        {
            MoonLordParts.Setup(n);
            MoonLordParts.SetEyelessDamage(n);
        }

        internal override void AI(TerraCreature n)
        {
            TerraCreature core = MoonLordParts.CoreOf(n);
            if (core == null) { n.Die(); return; }
            float[] ai = n.AiState, local = n.LocalAi;
            CreatureHealth h = CreatureHealth.For(n);
            bool left = ai[2] == 0f;
            float s = left ? -1f : 1f;
            n.SpriteDirection = (int)s;
            h.LifeFloor = 1;
            if (ai[0] != -2f && h.Life <= 1) Destroyed(n, core);
            h.DontTakeDamage = n.FrameCounter >= 21.0;
            n.HitKey = ai[0] == -2f ? "eyeless" : "hit";
            float t = 0f, len = 0f;
            int lid = 0;
            if (ai[0] != -2f)
            {
                ai[1]++;
                ai[0] = MoonLordParts.Schedule(MoonLordParts.Moves[left ? 0 : 1], MoonLordParts.Lengths[left ? 0 : 1], ref ai[1], out t, out len);
            }
            Vector2 cc = core.Center;
            if (ai[0] == -2f)
            {
                h.DontTakeDamage = true;
                ai[1]++;
                if (ai[1] >= 32f || ai[1] < 0f) ai[1] = 0f;
                Hover(n, cc, s);
            }
            else if (ai[0] == 0f)
            {
                lid = 3;
                local[1] = Mathf.Max(0f, local[1] - 0.05f);
                Hover(n, cc, s);
            }
            else if (ai[0] == 1f) Eyes(n, t, s);
            else if (ai[0] == 2f) lid = Spheres(n, cc, t, s);
            else if (ai[0] == 3f) Bolts(n, t, len);
            Confine(n, cc, s);
            int want = lid * 7;
            if (want > n.FrameCounter) n.FrameCounter++;
            if (want < n.FrameCounter) n.FrameCounter--;
            n.FrameCounter = Mathf.Clamp((float)n.FrameCounter, 0f, 21f);
        }

        private static void Destroyed(TerraCreature n, TerraCreature core)
        {
            CreatureHealth h = CreatureHealth.For(n);
            n.AiState[0] = -2f;
            n.AiState[1] = 0f;
            h.Life = h.LifeMax;
            h.DontTakeDamage = true;
            TerraCreature eye = MoonLordParts.Spawn(n, Core.ContentDb.Str(core.AiData, "eye", ""), n.Center, core);
            AutoTest.Runner.Trace($"moon lord: hand {(int)n.AiState[2]} eye destroyed, true eye {(eye != null ? "spawned" : "missing")}");
        }

        private static void Hover(TerraCreature n, Vector2 cc, float s)
        {
            Vector2 d = cc + new Vector2(350f * s, -100f) - n.Center;
            if (d.magnitude <= 20f) return;
            Vector2 old = n.Velocity;
            MoonLordParts.Fly(n, d.normalized * 6f, 0.3f);
            n.Velocity = Vector2.Lerp(old, n.Velocity, 0.5f);
        }

        private static void Eyes(TerraCreature n, float t, float s)
        {
            float[] local = n.LocalAi;
            const int step = 4, cycle = 7 * step;
            if (t >= cycle * 2)
            {
                local[1] = Mathf.Max(0f, local[1] - 0.07f);
                return;
            }
            local[1] = Mathf.Min(0.75f, local[1] + (t >= cycle ? 0.05f : 0.02f));
            float a = Mathf.PI * 2f * (t % cycle) / cycle - Mathf.PI / 2f;
            local[0] = Geom.Angle(new Vector2(Mathf.Cos(a) * Eye.x, Mathf.Sin(a) * Eye.y));
            if (t < cycle || t % step != 0f || n.Target == null) return;
            Vector2 e = MoonLordParts.Elipse(local[0], Eye * local[1]);
            Vector2 at = n.Center + e.normalized * Eye.magnitude * 0.4f + new Vector2(-s, 3f);
            float spin = (Mathf.PI * 2f * Random.value - Mathf.PI) / 30f + Mathf.PI / 180f * s;
            MoonLordParts.Shoot(n, null, "phantasmalEye", MoonLordParts.EyeShot, at, e.normalized * 8f, 30, 0f, spin);
        }

        private static int Spheres(TerraCreature n, Vector2 cc, float t, float s)
        {
            n.LocalAi[1] = Mathf.Max(0f, n.LocalAi[1] - 0.05f);
            Vector2 a = cc + new Vector2(220f * s, -60f) + new Vector2(s * 100f, -50f), span = new Vector2(400f * s, -60f);
            if (t < 30f)
            {
                Approach(n, a, 8f, 0.2f, true);
                return 0;
            }
            if (t < 210f)
            {
                int k = (int)t - 30;
                if (k % 30 == 0 && n.Target != null)
                {
                    int i = k / 30;
                    Vector2 v = new Vector2(5f * s + (i - 3.5f) * s * 3f, -8f + (i - 4.5f)) * 1.2f;
                    MoonLordParts.Shoot(n, null, "phantasmalSphere", MoonLordParts.Sphere, n.Center, v, 40);
                }
                Approach(n, MoonLordParts.SmoothStep(a, a + span, (t - 30f) / 180f), 20f, 0.5f, false);
                return 1;
            }
            if (t < 282f) { n.Velocity *= 0.9f; return 0; }
            if (t < 287f) { n.Velocity *= 0.9f; return 1; }
            if (t < 292f) { n.Velocity *= 0.9f; return 2; }
            if (t < 300f)
            {
                if (t == 292f) Release(n);
                Approach(n, MoonLordParts.SmoothStep(a, a + span, 1f - (t - 270f) / 30f), 14f, 0.1f, false);
                return 3;
            }
            Approach(n, a, 8f, 0.2f, true);
            return 3;
        }

        private static void Release(TerraCreature n)
        {
            if (n.Target == null) return;
            Vector2 d = MoonLordParts.Center(n.Target) - (n.Center + Vector2.up * -350f);
            Vector2 v = d.sqrMagnitude > 0f ? d.normalized * 12f : Vector2.up * 12f;
            foreach (Proj p in MoonLordParts.Shots(n.room, MoonLordParts.Sphere))
            {
                if (MoonLordParts.ShooterOf(p) != n || p.Ai[0] == -1f) continue;
                p.Ai[0] = -1f;
                p.Velocity = v;
            }
        }

        private static void Approach(TerraCreature n, Vector2 to, float max, float k, bool smooth)
        {
            Vector2 d = to - n.Center;
            if (d == Vector2.zero) return;
            Vector2 want = d.normalized * Mathf.Min(max, d.magnitude);
            n.Velocity = smooth ? MoonLordParts.SmoothStep(n.Velocity, want, k) : Vector2.Lerp(n.Velocity, want, k);
        }

        private static void Bolts(TerraCreature n, float t, float len)
        {
            float[] local = n.LocalAi;
            if (t == 0f) n.TargetClosest(false);
            if (n.Target == null) return;
            Vector2 v = MoonLordParts.Lead(n.Target) - n.Center;
            local[0] = MinionMath.AngleLerp(local[0], Geom.Angle(v), 0.5f);
            local[1] = Mathf.Min(1f, local[1] + 0.05f);
            if (t == len - 35f) n.PlaySound(4, 6);
            if (t != len - 14f && t != len - 7f && t != len) return;
            Vector2 e = MoonLordParts.Elipse(local[0], Eye * local[1]);
            MoonLordParts.Shoot(n, null, "phantasmalBolt", MoonLordParts.Bolt, n.Center + e, v.normalized * 8f, 30);
        }

        private static void Confine(TerraCreature n, Vector2 cc, float s)
        {
            Vector2 a = cc + new Vector2(220f * s, -60f) + new Vector2(s * 110f, -150f), b = a + new Vector2(s * 370f, 150f);
            Vector2 min = Vector2.Min(a, b), max = Vector2.Max(a, b);
            Vector2 next = n.Center + n.Velocity, clamped = Vector2.Max(min, Vector2.Min(max, next));
            if (clamped != next) n.Position += clamped - n.Velocity - n.Center;
        }

        internal override void FindFrame(TerraCreature n) => n.Frame = Mathf.Clamp((int)n.FrameCounter / 7, 0, 3);

        internal override bool FellOut(TerraCreature n) => true;
    }
}
