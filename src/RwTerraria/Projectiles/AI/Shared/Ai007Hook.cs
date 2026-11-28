using RwTerraria.WorldSys;
using UnityEngine;
using RwTerraria.PlayerSys;

namespace RwTerraria.Projectiles
{
    [AiStyle(7)]
    internal sealed class Ai007Hook : ProjAi
    {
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
                if (!TryFruit(p)) TryLatch(p, spec);
            }
            else if (p.Ai[0] == 1f)
            {
                if (p.Carried != null && (p.Carried.slatedForDeletetion || p.Carried.room != p.Room)) p.Carried = null;
                if (dist < 24f)
                {
                    if (p.Carried != null) RwPickup.Pickup(host.Player, p.Carried);
                    p.Kill();
                    return;
                }
                p.Velocity = d * ((spec?.Retract ?? 11f) / dist);
                if (p.Carried != null)
                {
                    p.Carried.firstChunk.HardSetPosition(host.ToRoom(p.Center));
                    p.Carried.firstChunk.vel = Vector2.zero;
                }
            }
            else if (p.Ai[0] == 2f)
            {
                Vector2 c = p.Center;
                if (!CanLatch(p, Mathf.FloorToInt(c.x / TerraTiles.Tile), Mathf.FloorToInt(c.y / TerraTiles.Tile))) p.Ai[0] = 1f;
            }
        }

        private static bool TryFruit(Proj p)
        {
            if (p.RemoteSerial != 0) return false;
            Vector2 at = p.Host.ToRoom(p.Center);
            foreach (var layer in p.Room.physicalObjects)
                foreach (PhysicalObject o in layer)
                {
                    if (!(o is DangleFruit f) || o.grabbedBy.Count > 0 || o.slatedForDeletetion
                        || !RWCustom.Custom.DistLess(at, o.firstChunk.pos, o.firstChunk.rad + 10f)) continue;
                    if (f.stalk?.fruit == f)
                    {
                        f.AbstrConsumable.Consume();
                        f.stalk.fruit = null;
                    }
                    p.Carried = f;
                    p.Ai[0] = 1f;
                    return true;
                }
            return false;
        }

        private static void TryLatch(Proj p, GrappleSpec spec)
        {
            Vector2 a = p.Center - new Vector2(5f, 5f);
            int i0 = Mathf.FloorToInt((a.x - 16f) / TerraTiles.Tile), i1 = Mathf.FloorToInt((a.x + 10f + 32f) / TerraTiles.Tile);
            int j0 = Mathf.FloorToInt((a.y - 16f) / TerraTiles.Tile), j1 = Mathf.FloorToInt((a.y + 10f + 32f) / TerraTiles.Tile);
            for (int i = i0; i < i1; i++)
                for (int j = j0; j < j1; j++)
                {
                    float tx = i * TerraTiles.Tile, ty = j * TerraTiles.Tile;
                    if (!(a.x + 10f > tx && a.x < tx + TerraTiles.Tile && a.y + 10f > ty && a.y < ty + TerraTiles.Tile)) continue;
                    if (!CanLatch(p, i, j) || p.Host.NoLatch.Contains((i, j))) continue;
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
            FineGrid g = FineGrid.For(p.Room);
            float x = g.Pole(i, g.Height - 1 - j) && !g.Platform(i, g.Height - 1 - j) ? TerraTiles.RopeCenterX(i) : i * TerraTiles.Tile + 8f;
            p.Center = new Vector2(x, j * TerraTiles.Tile + 8f);
            p.Damage = 0;
            BlockNear(p.Host, false);
            if (p.Rope != null)
            {
                p.Rope.Length = Mathf.Clamp(Vector2.Distance(p.Host.OwnerBody.Center, p.Center) * 0.8f, 40f, spec.Reach);
                p.Rope.Init(p.Center, p.Host.OwnerBody.Center);
            }
            ProjSound.Play(p, Audio.TerraSoundID.Dig, new Vector2(i * TerraTiles.Tile, j * TerraTiles.Tile));
        }

        // 已钩住点周围 3×3 的平台、杆子不再钩；发射时身体压着的也算，免得跳开一点再发又钩回原处。
        internal static void BlockNear(ProjectileHost host, bool launch)
        {
            if (launch) host.NoLatch.Clear();
            if (host.Player.room == null) return;
            FineGrid g = FineGrid.For(host.Player.room);
            foreach (Proj h in host.All)
            {
                if (!h.Active || h.Def.AiStyle != 7 || h.Ai[0] != 2f) continue;
                int ci = Mathf.FloorToInt(h.Center.x / TerraTiles.Tile), cj = Mathf.FloorToInt(h.Center.y / TerraTiles.Tile);
                for (int i = ci - 1; i <= ci + 1; i++)
                    for (int j = cj - 1; j <= cj + 1; j++) Block(g, host, i, j);
            }
            if (!launch) return;
            Rect b = host.OwnerBody.Body;
            for (int i = Mathf.FloorToInt(b.xMin / TerraTiles.Tile); i <= Mathf.FloorToInt((b.xMax - 0.01f) / TerraTiles.Tile); i++)
                for (int j = Mathf.FloorToInt(b.yMin / TerraTiles.Tile); j <= Mathf.FloorToInt((b.yMax - 0.01f) / TerraTiles.Tile); j++) Block(g, host, i, j);
        }

        private static void Block(FineGrid g, ProjectileHost host, int i, int j)
        {
            int sx = i, sy = g.Height - 1 - j;
            if (sx < 0 || sy < 0 || sx >= g.Width || sy >= g.Height || g.Solid(sx, sy)) return;
            if (g.Platform(sx, sy) || g.Pole(sx, sy)) host.NoLatch.Add((i, j));
        }

        internal static bool CanLatch(Proj p, int i, int j)
        {
            FineGrid g = FineGrid.For(p.Room);
            int sx = i, sy = g.Height - 1 - j;
            if (sx < 0 || sy < 0 || sx >= g.Width || sy >= g.Height) return false;
            return g.Solid(sx, sy) || g.Platform(sx, sy) || g.Pole(sx, sy);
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
            Vector2 n = (owner - p.Center).normalized;
            g.Chain(chain, p.Center + n * step, owner, step, 25f - step, ProjDraw.Opacity(p));
            g.Generic(p);
        }
    }
}
