using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>寒冰魔杖：ai0/ai1 为目标格，飞到或越过目标格时在那里放一块魔法冰块（ai0 改为 −1 停在格上、不再伤害）。</summary>
    [AiStyle(22)]
    internal sealed class Ai022IceRod : ProjAi
    {
        internal const int IceTile = 127;

        internal override void AI(Proj p)
        {
            if (p.Velocity == Vector2.zero) p.Alpha = 255;
            FineGrid g = FineGrid.For(p.Room);
            if (p.Ai[1] < 0f)
            {
                if (p.TimeLeft > 60) p.TimeLeft = 60;
                p.Rotation += p.Velocity.x > 0f ? 0.3f : -0.3f;
                if (TouchesSolid(p, g)) { p.Kill(); return; }
                Spark(p);
                return;
            }
            if (p.Ai[0] < 0f)
            {
                if (p.Ai[0] == -1f)
                    for (int i = 0; i < 10; i++)
                    {
                        var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 67, 0f, 0f, 0, default, 1.1f);
                        d.NoGravity = true;
                        d.Velocity *= 1.3f;
                    }
                else if (Random.Range(0, 30) == 0) MagicFx.Dust(p, p.Position, p.Width, p.Height, 67, 0f, 0f, 100).Velocity *= 0.2f;
                int ti = (int)p.Position.x / 16, tj = (int)p.Position.y / 16;
                if (!IsIce(g, ti, tj)) { p.Kill(); return; }
                p.Ai[0] -= 1f;
                if (p.Ai[0] <= -900f) p.Kill();
                return;
            }
            if (TouchesSolid(p, g)) { p.Kill(); return; }
            Spark(p);
            int x = (int)p.Ai[0], y = (int)p.Ai[1];
            if (SolidTile(g, x, y))
            {
                if (Mathf.Abs(p.Velocity.x) > Mathf.Abs(p.Velocity.y))
                {
                    if (p.Center.y < y * 16 + 8 && !SolidTile(g, x, y - 1)) y--;
                    else if (!SolidTile(g, x, y + 1)) y++;
                    else if (!SolidTile(g, x, y - 1)) y--;
                    else if (p.Center.x < x * 16 + 8 && !SolidTile(g, x - 1, y)) x--;
                    else if (!SolidTile(g, x + 1, y)) x++;
                    else if (!SolidTile(g, x - 1, y)) x--;
                }
                else if (p.Center.x < x * 16 + 8 && !SolidTile(g, x - 1, y)) x--;
                else if (!SolidTile(g, x + 1, y)) x++;
                else if (!SolidTile(g, x - 1, y)) x--;
                else if (p.Center.y < y * 16 + 8 && !SolidTile(g, x, y - 1)) y--;
                else if (!SolidTile(g, x, y + 1)) y++;
                else if (!SolidTile(g, x, y - 1)) y--;
            }
            p.Rotation += p.Velocity.x > 0f ? 0.3f : -0.3f;
            int cx = (int)(p.Center.x / 16f), cy = (int)(p.Center.y / 16f);
            bool reached = cx == x && cy == y;
            if (((p.Velocity.x <= 0f && cx <= x) || (p.Velocity.x >= 0f && cx >= x)) && ((p.Velocity.y <= 0f && cy <= y) || (p.Velocity.y >= 0f && cy >= y))) reached = true;
            if (!reached) return;
            if (PlaceIce(p, g, x, y))
            {
                p.Damage = 0;
                p.Ai[0] = -1f;
                p.Velocity = Vector2.zero;
                p.Alpha = 255;
                p.Position = new Vector2(x * 16, y * 16);
                ProjSound.Item(p, 30, p.Position);
            }
            else p.Ai[1] = -1f;
        }

        private static void Spark(Proj p)
        {
            var d = MagicFx.Dust(p, p.Position, p.Width, p.Height, 67);
            d.NoGravity = true;
            d.Velocity *= 0.3f;
        }

        private static bool InGrid(FineGrid g, int i, int j) => i >= 0 && j >= 0 && i < g.Width && j < g.Height;

        private static bool IsIce(FineGrid g, int i, int j)
        {
            if (!InGrid(g, i, j)) return false;
            int sy = g.Height - 1 - j;
            return g.Solid(i, sy) && g.Placed.TryGetValue(g.SubIndex(i, sy), out int k) && k == IceTile;
        }

        private static bool SolidTile(FineGrid g, int i, int j) => InGrid(g, i, j) && g.Solid(i, g.Height - 1 - j);

        private static bool TouchesSolid(Proj p, FineGrid g)
        {
            int x0 = (int)(p.Position.x / 16f) - 1, x1 = (int)((p.Position.x + p.Width) / 16f) + 2;
            int y0 = (int)(p.Position.y / 16f) - 1, y1 = (int)((p.Position.y + p.Height) / 16f) + 2;
            int px = (int)p.Position.x + 4, py = (int)p.Position.y + 4;
            for (int i = x0; i < x1; i++)
                for (int j = y0; j < y1; j++)
                {
                    if (!SolidTile(g, i, j) || IsIce(g, i, j)) continue;
                    float tx = i * 16, ty = j * 16;
                    if (px + 8 > tx && px < tx + 16f && py + 8 > ty && py < ty + 16f) return true;
                }
            return false;
        }

        private static bool PlaceIce(Proj p, FineGrid g, int i, int j)
        {
            if (!InGrid(g, i, j)) return false;
            int sy = g.Height - 1 - j;
            if (g.Solid(i, sy) || g.Rope(i, sy) || g.IsProtected(i, sy) || g.NearDen(i, sy)) return false;
            var cell = new Rect(i * 16, j * 16, 16, 16);
            Items.ItemUser u = p.Owner;
            if (cell.Overlaps(new Rect(u.TopLeft.x, u.TopLeft.y, TerraScale.PlayerW, TerraScale.PlayerH))) return false;
            foreach (AbstractCreature ac in p.Room.abstractRoom.creatures)
                if (ac.realizedCreature is Creature c && c.room == p.Room && !c.dead && !(c is Player) && p.Host.CreatureRect(c).Overlaps(cell)) return false;
            if (Items.Stations.At(p.Room, i, j) != null) return false;
            if (g.Place(i, sy) != EditResult.Changed) return false;
            g.Placed[g.SubIndex(i, sy)] = IceTile;
            return true;
        }

        internal override void OnKill(Proj p)
        {
            if (p.Ai[0] >= 0f)
            {
                for (int i = 0; i < 10; i++) MagicFx.Dust(p, p.Position, p.Width, p.Height, 67);
            }
            FineGrid g = FineGrid.For(p.Room);
            int ti = (int)p.Position.x / 16, tj = (int)p.Position.y / 16;
            if (g == null || !IsIce(g, ti, tj)) return;
            g.Force(ti, g.Height - 1 - tj, false);
            ProjSound.Item(p, 27, new Vector2(ti * 16, tj * 16));
            for (int i = 0; i < 6; i++) MagicFx.Dust(p, p.Position, 16, 16, 67);
        }
    }
}
