using System.Collections.Generic;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>鞭子甩动时的粉尘：多数在鞭梢 30×30 内，按甩动强度（0.1–0.7 渐入、0.7–0.9 渐出）决定出现概率。</summary>
    internal static class WhipDust
    {
        internal static void Emit(Proj p, float fly)
        {
            float t = p.Ai[0] / fly;
            float k = Mathf.InverseLerp(0.1f, 0.7f, t) * Mathf.InverseLerp(0.9f, 0.7f, t);
            TileFeedback fx = TileFeedback.For(p.Room);
            ItemUser owner = p.Owner;
            if (p.Type == 1104 && p.Ai[0] == (int)(fly / 3f) * 2) SlimeBurst(p, fx);
            switch (p.Type)
            {
                case 848:
                    if (k > 0.1f && Random.value < k / 2f)
                    {
                        TerraDust d = InTip(fx, Points(p), 30f, 172, 100, default, 1.5f);
                        d.NoGravity = true;
                        d.Velocity /= 2f;
                    }
                    break;
                case 847:
                    if (k > 0.5f && Random.Range(0, 3) != 0)
                    {
                        List<Vector2> pts = Points(p);
                        int i = Random.Range(pts.Count - 10, pts.Count);
                        int type = Random.Range(0, 3) == 0 ? 43 : 57;
                        TerraDust d = fx.NewDustDirect(pts[i] - Vector2.one * 15f, 30, 30, type, 0f, 0f, 100, Color.white, 1f);
                        d.Position = pts[i];
                        d.FadeIn = 0.3f;
                        d.NoGravity = true;
                        d.Velocity *= 0.5f;
                        float turn = owner.Direction * Mathf.PI / 2f;
                        d.Velocity += Geom.Rotate(pts[i] - pts[i - 1], turn);
                        d.Velocity *= 0.5f;
                    }
                    break;
                case 914:
                    if (k > 0.1f && Random.value < k / 2f)
                    {
                        List<Vector2> pts = Points(p);
                        TerraDust d = InTip(fx, pts, 30f, 39, 0, default, 1.2f);
                        d.NoGravity = Random.Range(0, 3) == 0;
                        d.Velocity += TipDir(pts) * 2f;
                    }
                    break;
                case 952:
                case 1028:
                    if (k > 0.15f && Random.value < k && (p.Type == 952 || Random.Range(0, 2) == 0))
                    {
                        List<Vector2> pts = Points(p);
                        TerraDust d = InTip(fx, pts, 30f, p.Type == 952 ? 26 : 30, 0, default, 0.7f);
                        d.NoGravity = Random.Range(0, 3) == 0;
                        if (d.NoGravity) d.Scale += p.Type == 952 ? 0.4f : 0.3f;
                        d.Velocity += TipDir(pts) * 2f;
                    }
                    break;
                case 913:
                case 1031:
                    if (k > 0.1f && Random.value < k)
                    {
                        List<Vector2> pts = Points(p);
                        Vector2 dir = TipDir(pts);
                        if (p.Type == 913) Firecracker(fx, pts, dir);
                        else
                            for (int n = 0; n < 4; n++)
                            {
                                if (Random.Range(0, 3) != 0) continue;
                                TerraDust d = InTip(fx, pts, 20f, 6, 0, default, 1f);
                                d.Velocity += dir * 1.5f;
                                if (Random.Range(0, 3) == 0) continue;
                                d.Velocity += dir;
                                d.FadeIn = 0.7f + Random.value * 0.9f;
                                d.Scale = 0.7f;
                                d.NoGravity = true;
                            }
                    }
                    break;
                case 1029:
                    if (k > 0.6f && Random.Range(0, 2) == 0)
                    {
                        List<Vector2> pts = Points(p);
                        for (int n = 0; n < 2; n++)
                        {
                            int type = Random.Range(0, 2) == 0 ? 18 : 184;
                            TerraDust d = InTip(fx, pts, 30f, type, 0, default, 0.7f);
                            d.NoGravity = type == 184 || Random.Range(0, 3) == 0;
                            if (d.NoGravity) d.Scale += 0.3f;
                            d.Velocity += TipDir(pts) * 2f;
                        }
                    }
                    break;
                case 1104:
                    if (k > 0.15f && Random.value < k && Random.Range(0, 2) == 0)
                    {
                        List<Vector2> pts = Points(p);
                        for (int n = pts.Count - 1; n >= 1; n -= 3)
                        {
                            if (n != pts.Count - 1 && Random.Range(0, 20) != 0) continue;
                            Vector2 dir = Proj.SafeNormalize(pts[n] - pts[n - 1], Vector2.zero);
                            TerraDust d = fx.NewDustDirect(pts[n] - Vector2.one * 15f, 30, 30, 4, 0f, 0f, 84, new Color(78 / 255f, 136 / 255f, 1f, 0.5f));
                            d.Scale = 1f + Random.value * 0.3f;
                            d.Velocity += dir * Random.value * 5f;
                            if (Random.Range(0, 4) == 0) d.NoGravity = true;
                            else
                            {
                                d.Velocity *= 0.3f;
                                d.Scale -= 0.4f;
                                d.Velocity += p.Velocity * 0.5f;
                            }
                        }
                    }
                    break;
            }
        }

        private static void Firecracker(TileFeedback fx, List<Vector2> pts, Vector2 dir)
        {
            for (int n = 0; n < 3; n++)
            {
                if (Random.Range(0, 3) != 0) continue;
                if (Random.Range(0, 7) == 0)
                {
                    TerraDust s = InTip(fx, pts, 20f, 31, 0, default, 1f);
                    s.Velocity /= 2f;
                    s.Velocity += dir * 2f;
                    s.FadeIn = 1f + Random.value * 0.6f;
                    s.NoGravity = true;
                    continue;
                }
                TerraDust d = InTip(fx, pts, 20f, 6, 0, default, 1.2f);
                d.Velocity += dir * 2f;
                if (Random.Range(0, 3) == 0) continue;
                d.FadeIn = 0.7f + Random.value * 0.9f;
                d.Scale = 0.6f;
                d.NoGravity = true;
            }
        }

        private static void SlimeBurst(Proj p, TileFeedback fx)
        {
            List<Vector2> pts = Points(p);
            Vector2 tip = pts[pts.Count - 1];
            for (int i = 0; i < 15; i++)
            {
                TerraDust d = fx.NewDustPerfect(tip, 6, Circular(4f));
                d.Scale = 1f + Random.value;
                if (Random.Range(0, 15) != 0) d.NoLightEmittance = true;
                else d.Scale *= 0.4f;
                if (Random.Range(0, 2) == 0) d.NoGravity = true;
                else
                {
                    d.Velocity *= 0.3f;
                    d.Scale -= 0.5f;
                }
                d.Velocity += p.Velocity * 0.7f;
                d.Position -= d.Velocity * 2f;
            }
            for (int j = 0; j < 6; j++)
            {
                TerraDust d = fx.NewDustPerfect(tip, 31, Circular(4f));
                d.Scale = 0.3f + 0.3f * Random.value;
                if (Random.Range(0, 2) == 0) d.NoGravity = true;
                else d.Velocity = d.Velocity * 0.3f + p.Velocity * 0.6f;
            }
        }

        private static List<Vector2> Points(Proj p) => Ai165Whip.Points(p, false);

        private static TerraDust InTip(TileFeedback fx, List<Vector2> pts, float size, int type, int alpha, Color color, float scale) =>
            fx.NewDustDirect(pts[pts.Count - 1] - Vector2.one * (size / 2f), (int)size, (int)size, type, 0f, 0f, alpha, color, scale);

        private static Vector2 TipDir(List<Vector2> pts) => Proj.SafeNormalize(pts[pts.Count - 1] - pts[pts.Count - 2], Vector2.zero);

        private static Vector2 Circular(float r) => Random.insideUnitCircle * r;
    }
}
