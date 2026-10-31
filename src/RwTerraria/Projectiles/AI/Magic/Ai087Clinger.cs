using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>爬藤法杖的咒火墙：竖直固定在 ai0（顶边 y）、高 ai1，只冒咒焰粉尘（数量按面积）。</summary>
    [AiStyle(87)]
    internal sealed class Ai087Clinger : ProjAi
    {
        internal static bool Place(ProjectileHost host, Vector2 from, Vector2 step, out Vector2 at, out float top, out float height)
        {
            ItemUser u = host.Owner;
            Vector2 mouse = u.MouseWorld;
            at = from;
            top = height = 0f;
            if (step.sqrMagnitude < 1e-4f) return false;
            for (int n = 0; n < 400 && host.CanHitLine(u.Center, at) && !host.SolidAt(at); n++)
            {
                at += step;
                if ((at - mouse).magnitude < 20f + Mathf.Abs(step.x) + Mathf.Abs(step.y)) { at = mouse; break; }
            }
            var t = new TerraTiles(FineGrid.For(host.Player.room));
            int i = Mathf.FloorToInt(at.x / 16f), j0 = Mathf.FloorToInt(at.y / 16f), j = j0;
            while (j - j0 < 30 && !t.Solid(i, j) && !t.Platform(i, j)) j++;
            if (!t.Solid(i, j) && !t.Platform(i, j)) return false;
            float bottom = j * 16;
            j = j0;
            while (j > 0 && j0 - j < 30 && !t.Solid(i, j)) j--;
            float ceil = j * 16 + 16;
            height = Mathf.Min(bottom - ceil, 16 * 15);
            top = bottom - height;
            at.x = (int)(at.x / 16f) * 16;
            return height > 0f;
        }

        internal override void OnSpawn(Proj p)
        {
            if (p.Ai[1] != 0f) return;
            if (!Place(p.Host, p.Center, p.Velocity, out Vector2 at, out float top, out float h)) { p.Kill(); return; }
            p.Position = new Vector2(at.x - p.Width * 0.5f, top);
            p.Velocity = Vector2.zero;
            p.Ai[0] = top;
            p.Ai[1] = h;
        }

        internal override void AI(Proj p)
        {
            p.Position.y = p.Ai[0];
            p.Height = (int)p.Ai[1];
            p.Direction = p.Center.x > p.OwnerBody.Center.x ? 1 : -1;
            p.Velocity.x = p.Direction * 1E-06f;
            foreach (Proj o in p.Host.All)
                if (o != p && o.Active && o.Type == p.Type && o.TimeLeft > p.TimeLeft) { p.Kill(); return; }
            float n = p.Width * p.Height * 0.0045f;
            TileFeedback fx = TileFeedback.For(p.Room);
            for (int i = 0; i < n; i++)
            {
                TerraDust d = fx.NewDustDirect(p.Position, p.Width, p.Height, 75, 0f, 0f, 100);
                d.NoGravity = true;
                d.Velocity *= 0.5f;
                d.Velocity.y -= 0.5f;
                d.Scale = 1.4f;
                d.Position.x += 6f;
                d.Position.y -= 2f;
            }
        }

        internal override void Draw(Proj p, ProjDraw g) { }
    }
}
