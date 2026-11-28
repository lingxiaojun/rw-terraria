using System.Collections.Generic;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal static class WhipDust
    {
        internal static void Emit(Proj p, float fly)
        {
            float t = p.Ai[0] / fly;
            float k = Mathf.InverseLerp(0.1f, 0.7f, t) * Mathf.InverseLerp(0.9f, 0.7f, t);
            TileFeedback fx = TileFeedback.For(p.Room);
            switch (p.Type)
            {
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
                case 1031:
                    if (k > 0.1f && Random.value < k)
                    {
                        List<Vector2> pts = Points(p);
                        Vector2 dir = TipDir(pts);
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
            }
        }

        private static List<Vector2> Points(Proj p) => Ai165Whip.Points(p, false);

        private static TerraDust InTip(TileFeedback fx, List<Vector2> pts, float size, int type, int alpha, Color color, float scale) =>
            fx.NewDustDirect(pts[pts.Count - 1] - Vector2.one * (size / 2f), (int)size, (int)size, type, 0f, 0f, alpha, color, scale);

        private static Vector2 TipDir(List<Vector2> pts) => Proj.SafeNormalize(pts[pts.Count - 1] - pts[pts.Count - 2], Vector2.zero);
    }
}
