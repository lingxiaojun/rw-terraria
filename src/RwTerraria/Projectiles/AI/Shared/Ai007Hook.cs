using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    [AiStyle(7)]
    internal sealed class Ai007Hook : ProjAi
    {
        internal override bool AutoDirection => false;

        internal override void AI(Proj p)
        {
            ProjectileHost host = p.Host;
            Vector2 owner = host.OwnerBody.Center;
            Vector2 d = owner - p.Center;
            float dist = d.magnitude;
            p.Rotation = Mathf.Atan2(d.y, d.x) - 1.57f;
            if (dist > 2500f) { p.Kill(); return; }
            if (p.Def.Frames > 1 && ++p.FrameCounter >= 7)
            {
                p.FrameCounter = 0;
                if (++p.Frame >= p.Def.Frames) p.Frame = 0;
            }
            GrappleSpec spec = GrappleSpec.ForProj(p.Type);
            if (spec != null && spec.Rope && p.Rope == null)
            {
                p.Rope = new RotRope(p);
                p.Room.AddObject(p.Rope);
            }
            if (p.Ai[0] == 0f)
            {
                if (dist > (spec?.Reach ?? 300f)) p.Ai[0] = 1f;
                TryLatch(p, spec);
            }
            else if (p.Ai[0] == 1f)
            {
                if (dist < 24f) { p.Kill(); return; }
                p.Velocity = d * ((spec?.Retract ?? 11f) / dist);
            }
            else if (p.Ai[0] == 2f)
            {
                Vector2 c = p.Center;
                if (!CanLatch(p, Mathf.FloorToInt(c.x / 16f), Mathf.FloorToInt(c.y / 16f))) p.Ai[0] = 1f;
            }
        }

        private static void TryLatch(Proj p, GrappleSpec spec)
        {
            Vector2 a = p.Center - new Vector2(5f, 5f);
            int i0 = Mathf.FloorToInt((a.x - 16f) / 16f), i1 = Mathf.FloorToInt((a.x + 10f + 32f) / 16f);
            int j0 = Mathf.FloorToInt((a.y - 16f) / 16f), j1 = Mathf.FloorToInt((a.y + 10f + 32f) / 16f);
            for (int i = i0; i < i1; i++)
                for (int j = j0; j < j1; j++)
                {
                    float tx = i * 16f, ty = j * 16f;
                    if (!(a.x + 10f > tx && a.x < tx + 16f && a.y + 10f > ty && a.y < ty + 16f)) continue;
                    if (!CanLatch(p, i, j)) continue;
                    Latch(p, spec, i, j);
                    return;
                }
        }

        private static void Latch(Proj p, GrappleSpec spec, int i, int j)
        {
            int max = spec?.MaxLatched ?? 3, n = 0;
            Proj oldest = null;
            foreach (Proj h in p.Host.All)
            {
                if (!h.Active || h.Def.AiStyle != 7 || (h.Ai[0] != 2f && h != p)) continue;
                n++;
                if (oldest == null || h.TimeLeft < oldest.TimeLeft) oldest = h;
            }
            if (n > max) oldest.Kill();
            p.Velocity = Vector2.zero;
            p.Ai[0] = 2f;
            p.Center = new Vector2(i * 16f + 8f, j * 16f + 8f);
            p.Damage = 0;
            if (p.Rope != null)
            {
                p.Rope.Length = Mathf.Clamp(Vector2.Distance(p.Host.OwnerBody.Center, p.Center) * 0.8f, 40f, spec.Reach);
                p.Rope.Init(p.Center, p.Host.OwnerBody.Center);
            }
            ProjSound.Play(p, Audio.TerraSoundID.Dig, new Vector2(i * 16f, j * 16f));
            AutoTest.Runner.Trace($"hook {p.Type} latched at tile ({i},{j})");
        }

        internal static bool CanLatch(Proj p, int i, int j)
        {
            FineGrid g = FineGrid.For(p.Room);
            int sx = i, sy = g.Height - 1 - j;
            if (sx < 0 || sy < 0 || sx >= g.Width || sy >= g.Height) return false;
            if (!g.Solid(sx, sy) && !g.Platform(sx, sy)) return false;
            Room.Tile t = p.Room.GetTile(sx >> 1, sy >> 1);
            return t.Terrain != Room.Tile.TerrainType.ShortcutEntrance && t.shortCut == 0;
        }

        internal override bool Anchored(Proj p) => p.Ai[0] == 2f;

        internal override bool CanDamage(Proj p) => false;

        internal override void Draw(Proj p, ProjDraw g)
        {
            if (p.Rope != null) return;
            GrappleSpec spec = GrappleSpec.ForProj(p.Type);
            string chain = spec?.Chain ?? "Images/Chain";
            float step = spec != null && spec.ChainStep > 0f ? spec.ChainStep : RwTerraria.Core.Textures.Size(chain).y;
            Vector2 owner = p.Host.OwnerBody.Center;
            Vector2 n = (owner - p.Center).normalized, c = p.Center + n * (spec?.ChainStart ?? 0f);
            g.Chain(chain, c + n * step, owner, step, (spec?.ChainStop ?? 25f) - step, ProjDraw.Opacity(p));
            g.Generic(p);
        }
    }
}
