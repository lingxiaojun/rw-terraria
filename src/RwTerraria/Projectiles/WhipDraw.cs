using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>鞭子绘制：先沿控制点画一条按类型着色的鞭绳，再按类型画贴图。</summary>
    internal static class WhipDraw
    {
        internal static void Draw(Proj p, ProjDraw g, List<Vector2> pts)
        {
            DrawString(p, g, pts);
            switch (p.Type)
            {
                case 847: Stepped(p, g, pts, false); break;
                case 841: Lashing(p, g, pts, false, 1.5f); break;
                case 848: Lashing(p, g, pts, true, 2f); break;
                case 913: Stepped(p, g, pts, true); break;
                case 914: Cyclic(p, g, pts, 0.8f, 1.1f); break;
                case 952: Cyclic(p, g, pts, 1f, 1f); break;
                case 1028: Generic(p, g, pts, 6, 1f, 1f); break;
                case 1029: Generic(p, g, pts, 6, 0.5f, 1f); break;
                case 1031: Sparse(p, g, pts, 6, Color.white, true); break;
                case 1104: Sparse(p, g, pts, 5, new Color(1f, 1f, 1f, 0.5f), false); break;
                case Items.RwItems.KelpWhip: Generic(p, g, pts, 5, 1f, 0.6f); break;
            }
        }

        private static void DrawString(Proj p, ProjDraw g, List<Vector2> pts)
        {
            Color color = Color.white;
            bool skipLast = false;
            switch (p.Type)
            {
                case 847: color = new Color32(255, 69, 0, 255); break;
                case 848: color = new Color32(0, 0, 139, 255); break;
                case 913: color = new Color32(178, 34, 34, 255); break;
                case 914: color = new Color32(34, 139, 34, 255); break;
                case 952: color = new Color32(210, 180, 140, 255); break;
                case 1028: skipLast = true; color = Color.gray; break;
                case 1029: skipLast = true; color = new Color32(128, 0, 128, 255); break;
                case 1031: skipLast = true; color = new Color32(88, 85, 155, 255); break;
                case 1104: color = new Color(78 / 255f, 136 / 255f, 1f, 0.5f); break;
                case Items.RwItems.KelpWhip: skipLast = true; color = new Color32(26, 20, 28, 255); break;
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

        private static float Remap(float v, float a, float b, float c, float d) => Mathf.Lerp(c, d, Mathf.InverseLerp(a, b, v));

        private static float TipScale(Proj p, float max)
        {
            Ai165Whip.Settings(p, out float fly, out _, out _);
            float t = p.Ai[0] / fly;
            float amount = Mathf.InverseLerp(0.1f, 0.7f, t) * Mathf.InverseLerp(0.9f, 0.7f, t);
            return Mathf.Lerp(0.5f, max, amount);
        }

        private static void Lashing(Proj p, ProjDraw g, List<Vector2> pts, bool evenOnly, float tipMax)
        {
            Sheet s = SheetOf(p, 5);
            bool flip = p.SpriteDirection == 1;
            Vector2 at = pts[0];
            int frame = 0;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                bool draw = false;
                Vector2 origin = s.Size / 2f;
                float scale = 1f;
                if (i == 0)
                {
                    origin.y -= 4f;
                    draw = true;
                }
                else if (!evenOnly || i % 2 == 0)
                {
                    draw = true;
                    frame = i > 20 ? 3 : i > 10 ? 2 : 1;
                }
                if (i == pts.Count - 2)
                {
                    draw = true;
                    frame = 4;
                    scale = TipScale(p, tipMax);
                }
                Vector2 d = pts[i + 1] - pts[i];
                if (draw) g.Sprite(s.Frame(frame), at, s.Size, origin, Angle(d), scale, flip, Color.white);
                at += d;
            }
        }

        private static void Stepped(Proj p, ProjDraw g, List<Vector2> pts, bool alpha)
        {
            Sheet s = SheetOf(p, 5);
            Color color = alpha ? ProjDraw.Opacity(p) : Color.white;
            Vector2 at = pts[0];
            int frame = 0;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                bool draw = true;
                Vector2 origin = s.Size / 2f;
                switch (i)
                {
                    case 0: origin.y -= 4f; break;
                    case 3: case 5: case 7: frame = 1; break;
                    case 9: case 11: case 13: frame = 2; break;
                    case 15: case 17: frame = 3; break;
                    case 19: frame = 4; break;
                    default: draw = false; break;
                }
                Vector2 d = pts[i + 1] - pts[i];
                if (draw) g.Sprite(s.Frame(frame), at, s.Size, origin, Angle(d), 1f, false, color);
                at += d;
            }
        }

        private static void Cyclic(Proj p, ProjDraw g, List<Vector2> pts, float bodyScale, float tipScale)
        {
            Sheet s = SheetOf(p, 5);
            Vector2 at = pts[0];
            int frame = 0;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector2 origin = s.Size / 2f;
                float scale = 1f;
                if (i == 0) origin.y -= 4f;
                else if (i == 19)
                {
                    frame = 4;
                    scale = tipScale;
                }
                else
                {
                    frame = 1 + i % 3;
                    scale = bodyScale;
                }
                Vector2 d = pts[i + 1] - pts[i];
                g.Sprite(s.Frame(frame), at, s.Size, origin, Angle(d), scale, false, Color.white);
                at += d;
            }
        }

        private static void Generic(Proj p, ProjDraw g, List<Vector2> pts, int segmentCount, float startWidth, float endWidth)
        {
            Sheet s = SheetOf(p, segmentCount);
            int body = Mathf.Max(1, segmentCount - 1) - 1, last = pts.Count - 1, frame = 0;
            for (int i = 0; i < last; i++)
            {
                if (i == 1) continue;
                Vector2 origin = s.Size / 2f;
                if (i == 0) origin.y -= 4f;
                else if (i == last - 1) frame = segmentCount - 1;
                else frame = 1 + i % body;
                Vector2 scale = i == 0 ? Vector2.one : new Vector2(Remap(i, 5f, last * 0.75f, startWidth, endWidth), 1f);
                g.Sprite(s.Frame(frame), pts[i], s.Size, origin, Angle(pts[i + 1] - pts[i]), scale, false, Color.white);
            }
        }

        private static void Sparse(Proj p, ProjDraw g, List<Vector2> pts, int frames, Color color, bool bright)
        {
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
                if (draw) g.Sprite(s.Frame(frame), at, s.Size, s.Size / 2f, Angle(d), 1f, false, color, bright);
                at += d;
            }
        }
    }
}
