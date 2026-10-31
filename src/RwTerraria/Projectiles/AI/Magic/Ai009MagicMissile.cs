using System.Runtime.CompilerServices;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>光标操控法弹（魔法导弹、烈焰火鞭）：按住使用时 ai0/ai1 记光标，以至多 32 的速度插值飞向光标，64 px 内减速贴近。</summary>
    [AiStyle(9)]
    internal sealed class Ai009MagicMissile : ProjAi
    {
        private const float Speed = 32f;
        private const float Band = 65536f;

        private static readonly ConditionalWeakTable<Proj, Creature> Targets = new ConditionalWeakTable<Proj, Creature>();

        private static void SetTarget(Proj p, Creature c)
        {
            Targets.Remove(p);
            if (c != null) Targets.Add(p, c);
            p.Ai[1] = c != null ? 0f : -1f;
        }

        internal override void AI(Proj p)
        {
            Items.ItemUser player = p.Owner;
            int band = p.Ai[0] >= 0f ? (int)(p.Ai[1] / Band) : 0;
            bool homing = p.Ai[0] == -1f || p.Ai[0] == -2f;
            if (p.Type == 34)
            {
                if (p.FrameCounter++ >= 4)
                {
                    p.FrameCounter = 0;
                    if (++p.Frame >= p.Def.Frames) p.Frame = 0;
                }
                if (p.Penetrate == 1 && p.Ai[0] >= 0f && band == 0)
                {
                    p.Ai[1] += Band;
                    band = 1;
                }
                if (p.Penetrate == 1 && p.Ai[0] == -1f) p.Ai[0] = -2f;
                if (band > 0 || p.Ai[0] == -2f) p.LocalAi[0] += 1f;
            }
            if (p.Ai[0] >= 0f)
            {
                ItemDef held = PlayerInventory.For(player.Player).Held?.Def;
                if (player.Channel && held != null && held.Shoot == p.Type)
                {
                    Vector2 m = player.LimitToReach(player.MouseWorld);
                    p.Ai[0] = m.x;
                    p.Ai[1] = m.y + Band * band;
                }
                else
                {
                    p.Ai[0] = -1f;
                    SetTarget(p, ProjTargets.WithLineOfSight(p));
                    if (p.Ai[1] < 0f)
                    {
                        if (p.Velocity.magnitude < 2f) p.Velocity = Proj.SafeNormalize(p.Center - player.Center, Vector2.zero) * Speed;
                        else p.Velocity = Proj.SafeNormalize(p.Velocity, Vector2.zero) * Speed;
                    }
                }
            }
            if (homing && p.Ai[1] == -1f) SetTarget(p, ProjTargets.WithLineOfSight(p));

            Vector2? goal = null;
            float amount = 1f;
            if (p.Ai[0] > 0f && p.Ai[1] > 0f) goal = new Vector2(p.Ai[0], p.Ai[1] % Band);
            if (homing && p.Ai[1] >= 0f)
            {
                if (Targets.TryGetValue(p, out Creature c) && p.Host.Chaseable(c))
                {
                    goal = p.Host.CreatureCenter(c);
                    float dist = p.Distance(goal.Value);
                    float w = MagicFx.Lerp01(0f, 100f, dist) * MagicFx.Lerp01(600f, 400f, dist);
                    amount = Mathf.Lerp(0f, 0.2f, MagicFx.Lerp01(200f, 20f, 1f - w));
                }
                else SetTarget(p, null);
            }
            bool turning = homing;
            if (goal.HasValue)
            {
                Vector2 g = goal.Value;
                if (p.Distance(g) >= 64f)
                {
                    turning = true;
                    Vector2 to = g - p.Center;
                    Vector2 want = Proj.SafeNormalize(to, Vector2.zero) * Mathf.Min(Speed, to.magnitude);
                    if (p.Velocity.magnitude < 4f)
                        p.Velocity += Proj.SafeNormalize(Geom.Rotate(Proj.SafeNormalize(p.Velocity, Vector2.zero), Mathf.PI / 4f), Vector2.zero) * 4f;
                    if (float.IsNaN(p.Velocity.x) || float.IsNaN(p.Velocity.y)) { p.Kill(); return; }
                    p.Velocity = Vector2.Lerp(p.Velocity, want, amount);
                }
                else
                {
                    p.Velocity *= 0.3f;
                    p.Velocity += (g - p.Center) * 0.3f;
                    turning = p.Velocity.magnitude >= 2f;
                }
                if (p.TimeLeft < 60) p.TimeLeft = 60;
            }
            if (homing && p.Ai[1] < 0f)
            {
                if (p.Velocity.magnitude != Speed) p.Velocity = Vector2.MoveTowards(p.Velocity, Proj.SafeNormalize(p.Velocity, Vector2.up) * Speed, 4f);
                if (p.TimeLeft > 300) p.TimeLeft = 300;
            }
            if (turning && p.Velocity != Vector2.zero) p.Rotation = AngleTowards(p.Rotation, Mathf.Atan2(p.Velocity.y, p.Velocity.x), Mathf.PI / 4f);
            else p.Rotation = Mathf.LerpAngle(p.Rotation * Mathf.Rad2Deg, 0f, 0.2f) * Mathf.Deg2Rad;
            bool sharp = p.Velocity.magnitude > 0.1f && Vector2.Dot(Proj.SafeNormalize(p.OldVelocity, Vector2.zero), Proj.SafeNormalize(p.Velocity, Vector2.zero)) < 0.2f;
            if (p.Type == 16) MissileDust(p, sharp);
            else if (p.Type == 34) FlamelashDust(p, sharp);
        }

        private static float AngleTowards(float cur, float target, float max)
        {
            float d = Mathf.DeltaAngle(cur * Mathf.Rad2Deg, target * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            return cur + Mathf.Clamp(d, -max, max);
        }

        private static void MissileDust(Proj p, bool sharp)
        {
            if (p.SoundDelay == 0 && Mathf.Abs(p.Velocity.x) + Mathf.Abs(p.Velocity.y) > 2f)
            {
                p.SoundDelay = 10;
                ProjSound.Item(p, 9, p.Position);
            }
            if (Random.Range(0, 9) == 0)
            {
                var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 15, 0f, 0f, 100, default, 2f);
                d.Velocity *= 0.3f;
                d.Position = new Vector2(p.Position.x + p.Width / 2 + 4f + Random.Range(-4, 5), p.Position.y + p.Height / 2 + Random.Range(-4, 5));
                d.NoGravity = true;
                d.Velocity += MagicFx.Circular(2f, 2f);
            }
            if (!sharp) return;
            int n = Random.Range(2, 5);
            for (int i = 0; i < n; i++)
            {
                var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 15, 0f, 0f, 100, default, 1.5f);
                d.Velocity *= 0.3f;
                d.Position = p.Center;
                d.NoGravity = true;
                d.Velocity += MagicFx.Circular(0.5f, 0.5f);
                d.FadeIn = 2.2f;
            }
        }

        private static void FlamelashDust(Proj p, bool sharp)
        {
            float glow = MagicFx.Lerp01(0f, 10f, p.LocalAi[0]);
            Color c = Color.Lerp(Color.clear, new Color(220f / 255f, 20f / 255f, 60f / 255f), glow);
            if (Random.Range(0, 6) == 0)
            {
                var d = MagicFx.Dust(p, p.Center, 0, 0, 6, p.Velocity.x * 0.2f, p.Velocity.y * 0.2f, 100, c, 3.5f);
                d.NoGravity = true;
                d.Velocity *= 1.4f;
                d.Velocity += MagicFx.Circular(1f, 1f) + p.Velocity * 0.15f;
            }
            if (Random.Range(0, 12) == 0)
            {
                var d = MagicFx.Dust(p, p.Center, 0, 0, 6, p.Velocity.x * 0.2f, p.Velocity.y * 0.2f, 100, c, 1.5f);
                d.Velocity += MagicFx.Circular(1f, 1f) + p.Velocity * 0.15f;
            }
            if (!sharp) return;
            int n = Random.Range(2, 5 + (int)(glow * 4f));
            for (int i = 0; i < n; i++)
            {
                var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 6, 0f, 0f, 100, c, 1.5f);
                d.Velocity *= 0.3f;
                d.Position = p.Center;
                d.NoGravity = true;
                d.Velocity += MagicFx.Circular(0.5f, 0.5f);
                d.FadeIn = 2.2f;
                d.Position += (d.Position - p.Center) * glow * 10f;
            }
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (p.Type == 34 && p.Ai[0] == -1f) SetTarget(p, null);
        }

        internal override void OnKill(Proj p)
        {
            if (p.Type != 16 && p.Type != 34) return;
            int w = p.Width, h = p.Height, size = p.Type == 34 ? 96 : 128;
            p.Resize(size, size);
            p.MaxPenetrate = p.Penetrate = -1;
            p.Explode(p.Box);
            p.Resize(w, h);
            Burst(p);
        }

        private static void Burst(Proj p)
        {
            int dust = p.Type == 34 ? 6 : 15;
            Vector2 to = p.Center;
            int len = p.OldPos.Length;
            for (int i = 0; i < len; i++)
            {
                Vector2 at = p.OldPos[i];
                if (at == Vector2.zero) break;
                float t = MagicFx.Lerp01(len, 0f, i), fade = Mathf.Lerp(0.3f, 1f, t);
                int n = Random.Range(1, 4);
                if (i >= len * 0.3f) n--;
                if (i >= len * 0.7f) n -= 2;
                Vector2 dir = Proj.SafeNormalize(to - at, Vector2.zero);
                to = at;
                Color col = p.Type == 16 ? MagicFx.Hsl(4f / 9f + Random.value * (2f / 9f), 1f, 0.65f) : MagicFx.Hsl(Random.value / 9f, 1f, 0.5f);
                for (int k = 0; k < n; k++)
                {
                    var d = MagicFx.Dust(p, at, p.Width, p.Height, 267, 0f, 0f, 0, col);
                    d.Velocity *= Random.value * 0.8f;
                    d.NoGravity = true;
                    d.Scale = (0.9f + Random.value * 1.2f) * fade;
                    d.FadeIn = Random.value * 1.2f * fade;
                    d.Velocity += dir * 6f;
                }
            }
            for (int i = 0; i < 20; i++)
            {
                var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, dust, -p.Velocity.x * 0.2f, -p.Velocity.y * 0.2f, 100, default, 1.4f);
                d.NoGravity = true;
                d.Velocity = MagicFx.Circular(1f, 1f) * (p.Type == 34 ? 6f : 1.5f) + p.Velocity * 0.05f;
            }
        }
    }
}
