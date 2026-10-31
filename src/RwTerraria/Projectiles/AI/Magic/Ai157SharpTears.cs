using RwTerraria.Audio;
using RwTerraria.Items;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>血荆棘（756）：从光标下方的地面朝光标长出的尖刺，不移动。</summary>
    [AiStyle(157)]
    internal sealed class Ai157SharpTears : ProjAi
    {
        internal override bool Anchored(Proj p) => true;

        internal override void OnSpawn(Proj p)
        {
            if (p.Item?.Type != 4270 || p.Ai[1] != 0f) return;
            Vector2 aim = p.Owner.MouseWorld + new Vector2(Random.Range(-8f, 8f), Random.Range(-8f, 8f));
            Vector2Int t = FindSpot(p, aim);
            Vector2 from = new Vector2(t.x * 16f + Random.Range(0, 17), t.y * 16f + Random.Range(0, 17));
            p.Center = from;
            p.Velocity = Proj.SafeNormalize(aim - from, new Vector2(0f, -1f)) * 16f;
            p.Ai[1] = Random.value * 0.5f + 0.6f;
        }

        private static bool Solid(Proj p, int i, int j) => p.SolidAt(new Vector2(i * 16f + 8f, j * 16f + 8f));

        private static Vector2Int FindSpot(Proj p, Vector2 target)
        {
            Vector2 center = p.OwnerBody.Center, d = target - center;
            Vector2 dir = Proj.SafeNormalize(d, Vector2.zero);
            target = center + dir * HeldMath.LaserScan(p, center, dir, d.magnitude);
            int px = Mathf.FloorToInt(target.x / 16f), py = Mathf.FloorToInt(target.y / 16f);
            var open = new System.Collections.Generic.List<Vector2Int>();
            var closed = new System.Collections.Generic.List<Vector2Int>();
            for (int j = px - 6; j <= px + 7; j++)
                for (int k = py - 16; k <= py + 17; k++)
                {
                    if (!Solid(p, j, k) || Vector2.Distance(target, new Vector2(j * 16 + 8, k * 16 + 8)) > 200f) continue;
                    bool opening = (j > px && !Solid(p, j - 1, k)) || (j < px && !Solid(p, j + 1, k)) || (k > py && !Solid(p, j, k - 1)) || (k < py && !Solid(p, j, k + 1));
                    (opening ? open : closed).Add(new Vector2Int(j, k));
                }
            if (open.Count == 0 && closed.Count == 0)
                open.Add(new Vector2Int(Mathf.FloorToInt(center.x / 16f) + Random.Range(-2, 3), Mathf.FloorToInt(center.y / 16f) + Random.Range(-2, 3)));
            var list = open.Count > 0 ? open : closed;
            return list[Random.Range(0, list.Count)];
        }

        internal override void AI(Proj p)
        {
            const int dust = 5, fadeInEnd = 20, fadeOutStart = 30, die = 35, frames = 6;
            const float dustSpeed = 1f;
            bool fadeIn = p.Ai[0] < fadeInEnd && p.Ai[0] >= 0f, fadeOut = p.Ai[0] >= fadeOutStart, dead = p.Ai[0] >= die;
            p.Ai[0] += 1f;
            if (p.Ai[0] < 0f)
            {
                p.Alpha = 255;
                p.Scale = 0.1f * p.Ai[1];
            }
            TileFeedback fx = TileFeedback.For(p.Room);
            if (p.LocalAi[0] == 0f && p.Ai[0] >= 0f)
            {
                p.LocalAi[0] = 1f;
                p.Rotation = HeldMath.ToRotation(p.Velocity);
                p.Frame = Random.Range(0, frames);
                for (int i = 0; i < 60; i++)
                {
                    Vector2 pos = p.Center + new Vector2(Random.Range(-24f, 24f), Random.Range(-24f, 24f));
                    TerraDust d = fx.NewDustPerfect(pos, dust, (i < 30 ? Vector2.zero : new Vector2(Random.Range(-2f, 2f), Random.Range(-2f, 2f))) + p.Velocity * dustSpeed * Mathf.Lerp(0.2f, i < 30 ? 0.7f : 0.5f, Random.value));
                    d.Velocity += new Vector2(Random.Range(-0.5f, 0.5f), Random.Range(-0.5f, 0.5f));
                    d.Scale = 0.8f + Random.value * 0.5f;
                    if (i >= 30) d.FadeIn = 1f;
                }
                ProjSound.Play(p, TerraSoundID.ItemN(60), p.Center);
            }
            if (fadeIn)
            {
                LateFx.SetOpacity(p, LateFx.Opacity(p) + 0.1f);
                p.Scale = LateFx.Opacity(p) * p.Ai[1];
                Shed(fx, p, dust, dustSpeed);
            }
            if (fadeOut)
            {
                LateFx.SetOpacity(p, LateFx.Opacity(p) - 0.2f);
                Shed(fx, p, dust, dustSpeed);
            }
            if (dead) p.Kill();
            TerraLights.Add(p.Room, p.Center, 0.5f * p.Scale, 0.1f * p.Scale, 0.1f * p.Scale);
        }

        private static void Shed(TileFeedback fx, Proj p, int type, float speed)
        {
            for (int k = 0; k < 2; k++)
            {
                Vector2 pos = p.Center + new Vector2(Random.Range(-16f, 16f), Random.Range(-16f, 16f));
                TerraDust d = fx.NewDustPerfect(pos, type, p.Velocity * speed * Mathf.Lerp(0.2f, 0.5f, Random.value));
                d.Velocity += new Vector2(Random.Range(-0.5f, 0.5f), Random.Range(-0.5f, 0.5f));
                d.Velocity *= 0.5f;
                d.Scale = 0.8f + Random.value * 0.5f;
            }
        }

        private static Vector2 Tip(Proj p) => p.Center + Proj.SafeNormalize(p.Velocity, new Vector2(0f, -1f)) * 200f * p.Scale;

        internal override bool? Colliding(Proj p, Creature c, Rect box)
        {
            if (p.Ai[0] < 0f) return false;
            if (p.Host.Overlaps(c, box)) return true;
            return HeldMath.LineHits(p, c, p.Center, Tip(p), 22f * p.Scale);
        }

        internal override void OnHit(Proj p, Creature c)
        {
            if (p.Penetrate != 1) return;
            p.Damage = 0;
            p.Penetrate = -1;
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            Vector2 dir = Proj.SafeNormalize(p.Velocity, new Vector2(0f, 1f));
            for (float t = 0f; t < 1f; t += 0.025f)
            {
                TerraDust d = fx.NewDustPerfect(p.Center + new Vector2(Random.Range(-16f, 16f), Random.Range(-16f, 16f)) * p.Scale + dir * t * 200f * p.Scale, 5, new Vector2(Random.Range(-3f, 3f), Random.Range(-3f, 3f)));
                d.Velocity.y += -0.3f;
                d.Velocity += p.Velocity * 0.2f;
                d.Scale = 1f;
                d.Alpha = 100;
            }
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            string el = ProjDraw.FrameElement(p.Def.Texture, p.Frame, 6, out Vector2 size);
            float thin = Mathf.Clamp01(Mathf.InverseLerp(35f, 30f, p.Ai[0]));
            g.Sprite(el, p.Center, size, new Vector2(16f, size.y * 0.5f), p.Rotation, new Vector2(p.Scale, p.Scale * thin), false, ProjDraw.Opacity(p));
        }
    }
}
