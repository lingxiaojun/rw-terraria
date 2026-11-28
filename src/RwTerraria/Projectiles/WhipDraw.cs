using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal static class WhipDraw
    {
        internal static void Draw(Proj p, ProjDraw g, List<Vector2> pts)
        {
            if (p.Type == Items.RwItems.KelpWhip) { Kelp(p, g, pts); return; }
            DrawString(p, g, pts);
            switch (p.Type)
            {
                case 952: Cyclic(p, g, pts); break;
                case 1028: Generic(p, g, pts); break;
                case 1031: Sparse(p, g, pts); break;
            }
        }

        private static void DrawString(Proj p, ProjDraw g, List<Vector2> pts)
        {
            Color color = Color.white;
            bool skipLast = false;
            switch (p.Type)
            {
                case 952: color = new Color32(210, 180, 140, 255); break;
                case 1028: skipLast = true; color = Color.gray; break;
                case 1031: skipLast = true; color = new Color32(88, 85, 155, 255); break;
            }
            string el = Core.Textures.Element("Images/FishingLine");
            if (el == null) return;
            Vector2 size = Core.Textures.Size("Images/FishingLine");
            int n = pts.Count - 1 - (skipLast ? 1 : 0);
            Vector2 at = pts[0];
            for (int i = 0; i < n; i++)
            {
                Vector2 d = pts[i + 1] - pts[i];
                g.Sprite(el, at, size, new Vector2(size.x / 2f, 2f), Angle(d), new Vector2(1f, (d.magnitude + 2f) / Mathf.Max(1f, size.y)), false, color);
                at += d;
            }
        }

        private struct Sheet
        {
            internal string Tex;
            internal int Width, Height;

            internal Vector2 Size => new Vector2(Width, Height - 2);

            internal string Frame(int y) => Core.Textures.Element(Tex, new RectInt(0, Height * y, Width, Height - 2));
        }

        private static Sheet SheetOf(Proj p, int frames)
        {
            Vector2 full = Core.Textures.Size(p.Def.Texture);
            return new Sheet { Tex = p.Def.Texture, Width = (int)full.x, Height = (int)full.y / frames };
        }

        private static float Angle(Vector2 d) => Mathf.Atan2(d.y, d.x) - Mathf.PI / 2f;

        private static void Cyclic(Proj p, ProjDraw g, List<Vector2> pts)
        {
            Sheet s = SheetOf(p, 5);
            Vector2 at = pts[0];
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector2 origin = s.Size / 2f;
                int frame = i == 0 ? 0 : i == 19 ? 4 : 1 + i % 3;
                if (i == 0) origin.y -= 4f;
                Vector2 d = pts[i + 1] - pts[i];
                g.Sprite(s.Frame(frame), at, s.Size, origin, Angle(d), 1f, false, Color.white);
                at += d;
            }
        }

        private static void Generic(Proj p, ProjDraw g, List<Vector2> pts)
        {
            const int segmentCount = 6;
            Sheet s = SheetOf(p, segmentCount);
            int body = Mathf.Max(1, segmentCount - 1) - 1, last = pts.Count - 1, frame = 0;
            for (int i = 0; i < last; i++)
            {
                if (i == 1) continue;
                Vector2 origin = s.Size / 2f;
                if (i == 0) origin.y -= 4f;
                else if (i == last - 1) frame = segmentCount - 1;
                else frame = 1 + i % body;
                g.Sprite(s.Frame(frame), pts[i], s.Size, origin, Angle(pts[i + 1] - pts[i]), 1f, false, Color.white);
            }
        }

        private static void Sparse(Proj p, ProjDraw g, List<Vector2> pts)
        {
            const int frames = 6;
            Sheet s = SheetOf(p, frames);
            int hi = Mathf.Max(1, frames - 2), last = pts.Count - 1, frame;
            Vector2 at = pts[0];
            for (int i = 0; i < last; i++)
            {
                bool draw = true;
                if (i == 0) frame = 0;
                else if (i == last - 1) frame = frames - 1;
                else
                {
                    frame = Mathf.RoundToInt(Mathf.Lerp(1, hi, (i - 1f) / (last - 2f)));
                    draw = i % 3 == 0;
                }
                Vector2 d = pts[i + 1] - pts[i];
                if (draw) g.Sprite(s.Frame(frame), at, s.Size, s.Size / 2f, Angle(d), 1f, false, Color.white, true);
                at += d;
            }
        }
            // 红带鞭：鞭身由粗到细，细须按运动学拖动（不存状态）
        private static readonly Color32[] KelpTendril = { new Color32(90, 10, 42, 255), new Color32(168, 20, 60, 255), new Color32(232, 40, 60, 255), new Color32(255, 106, 106, 255) };

        private static float KelpRad(float f) => 1f + 7f * Mathf.Max(1f - f, Mathf.Sin(Mathf.PI * Mathf.Clamp01((f - 0.7f) / 0.3f)));

        private static float Hash(int i, int k) => ((i * 73856093L) ^ (k * 19349663L)) % 1000 / 1000f;

        private static void Kelp(Proj p, ProjDraw g, List<Vector2> pts)
        {
            string tex = p.Def.Texture;
            int last = pts.Count - 1;
            for (int i = 0; i < last; i++)
            {
                Vector2 d = pts[i + 1] - pts[i];
                float w = KelpRad((float)i / last);
                int frame = i == 0 ? 0 : i == last - 1 ? 5 : w >= 6.8f ? 1 : w >= 5f ? 2 : w >= 3.2f ? 3 : 4;
                g.Sprite(Core.Textures.Element(tex, new RectInt(0, 16 * frame, 16, 16)), pts[i], new Vector2(16f, 16f), new Vector2(8f, 0f), Angle(d), new Vector2(1f, (d.magnitude + 1.5f) / 16f), false, Color.white);
            }

            float ai = p.Ai[0];
            p.Ai[0] = Mathf.Max(0f, ai - 1f);
            List<Vector2> prev = Ai165Whip.Points(p, false);
            p.Ai[0] = ai;
            for (int k = 0; k < 30; k++)
            {
                float f = 0.2f + 0.8f * Mathf.Pow(Hash(k, 11), 0.6f);
                int i = Mathf.Min(last - 1, Mathf.Max(2, (int)(f * last)));
                float side = Hash(k, 13) < 0.5f ? 1f : -1f;
                int n = k < 12 ? (int)(6 + 8 * Hash(k, 5)) : (int)(3 + 3 * Hash(k, 5));
                Vector2 Outward(List<Vector2> l) { Vector2 d = (l[i + 1] - l[i]).normalized; return new Vector2(-d.y, d.x) * side; }
                Vector2 outward = Outward(pts);
                Vector2 at = pts[i] - outward * (KelpRad(f) * 0.5f);
                Vector2 move = at - (prev[i] - Outward(prev) * (KelpRad(f) * 0.5f));
                Vector2 trail = move.sqrMagnitude > 1e-6f ? -move.normalized * Mathf.Min(1f, move.magnitude / 6f) * 1.4f : Vector2.zero;
                Vector2 end = (trail + new Vector2(0f, 0.7f)).normalized;
                float wobble = (Hash(k, 17) - 0.5f) * 0.5f, tint = 0.5f + 0.5f * f;
                for (int j = 1; j < n; j++)
                {
                    Vector2 step = Vector2.Lerp(outward, end, Mathf.Min(1f, j / 3f));
                    float a = wobble * j / n;
                    step = new Vector2(step.x * Mathf.Cos(a) - step.y * Mathf.Sin(a), step.x * Mathf.Sin(a) + step.y * Mathf.Cos(a)).normalized * 2.6f;
                    float t = (j - 1f) / Mathf.Max(1, n - 2);
                    Color c = (Color)KelpTendril[t < 0.25f ? 0 : t < 0.55f ? 1 : t < 0.85f ? 2 : 3] * tint;
                    c.a = 1f;
                    for (int s = 0; s < 3; s++)
                    {
                        Vector2 b = at + step * (s / 3f);
                        g.Sprite("pixel", new Vector2(Mathf.Floor(b.x / 2f) * 2f, Mathf.Floor(b.y / 2f) * 2f), Vector2.one, Vector2.zero, 0f, 2f, false, c);
                    }
                    at += step;
                }
            }
        }
    }
}
