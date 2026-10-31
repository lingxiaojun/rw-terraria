using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>落地滚动的投掷物（尖刺球、荧光棒、蜜蜂手榴弹）。</summary>
    [AiStyle(14)]
    internal sealed class Ai014Bounce : ProjAi
    {
        internal override bool FallThrough(Proj p) => p.Type != 24;

        internal override void AI(Proj p)
        {
            int t = p.Type;
            if (t == 53 && StuckToTile(p)) p.Velocity = new Vector2(0f, -0.2f);
            p.Ai[0] += 1f;
            if (p.Ai[0] > 5f)
            {
                p.Ai[0] = 5f;
                Roll(p, 0.2f);
            }
            p.Rotation += p.Velocity.x * 0.1f;
            if (p.Velocity.y > 16f) p.Velocity.y = 16f;
        }

        private static void Roll(Proj p, float gravity)
        {
            if (p.Velocity.y == 0f && p.Velocity.x != 0f)
            {
                p.Velocity.x *= 0.97f;
                if (p.Velocity.x > -0.01f && p.Velocity.x < 0.01f) p.Velocity.x = 0f;
            }
            p.Velocity.y += gravity;
        }

        private static bool StuckToTile(Proj p)
        {
            var tiles = new TerraTiles(FineGrid.For(p.Room));
            int x0 = (int)(p.Position.x / 16f) - 1, x1 = (int)((p.Position.x + p.Width) / 16f) + 2;
            int y0 = (int)(p.Position.y / 16f) - 1, y1 = (int)((p.Position.y + p.Height) / 16f) + 2;
            for (int i = x0; i < x1; i++)
                for (int j = y0; j < y1; j++)
                {
                    if (!tiles.Solid(i, j)) continue;
                    float tx = i * 16f, ty = j * 16f;
                    if (p.Position.x + p.Width > tx && p.Position.x < tx + 16f && p.Position.y + p.Height > ty && p.Position.y < ty + 16f) return true;
                }
            return false;
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (p.Type == 50)
            {
                if (p.Velocity.x != last.x) p.Velocity.x = last.x * -0.2f;
                if (p.Velocity.y != last.y && last.y > 1.5f) p.Velocity.y = last.y * -0.2f;
            }
            else
            {
                if (p.Velocity.x != last.x) p.Velocity.x = last.x * -0.5f;
                if (p.Velocity.y != last.y && last.y > 1f) p.Velocity.y = last.y * -0.5f;
            }
            return false;
        }

        internal override void OnKill(Proj p)
        {
            TileFeedback fx = TileFeedback.For(p.Room);
            int t = p.Type;
            if (t == 183)
            {
                for (int i = 0; i < 20; i++) Explosions.Dust(p, 31, 1.5f, 1f);
                for (int n = Random.Range(15, 25), i = 0; i < n; i++)
                {
                    int bee = Ai036Bee.BeeType(p.Host.Player, out bool strong);
                    p.NewChild(bee, p.Position, new Vector2(Random.Range(-35, 36) * 0.02f, Random.Range(-35, 36) * 0.02f), Ai036Bee.BeeDamage(p.Damage, strong), Ai036Bee.BeeKB(0f, strong));
                }
            }
            else if (t == 24)
            {
                for (int i = 0; i < 10; i++) fx.NewDust(p.Position, p.Width, p.Height, 1, p.Velocity * 0.1f, 0, 0.75f);
            }
        }

        internal override void Draw(Proj p, ProjDraw g)
        {
            if (p.Alpha >= 255) return;
            int t = p.Type;
            g.Generic(p, t == 50 || t == 53 ? -8f : 0f, 0f);
        }
    }
}
