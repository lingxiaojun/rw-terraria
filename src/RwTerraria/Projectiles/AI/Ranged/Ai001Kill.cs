using RwTerraria.Items;
using UnityEngine;
using RwTerraria.PlayerSys;

namespace RwTerraria.Projectiles
{
    internal sealed partial class Ai001Arrow
    {
        private static void HitTiles(Proj p)
        {
            Vector2 at = p.Position + p.Velocity;
            int x0 = (int)(p.Position.x / TerraTiles.Tile) - 1, x1 = (int)((p.Position.x + p.Width) / TerraTiles.Tile) + 2;
            int y0 = (int)(p.Position.y / TerraTiles.Tile) - 1, y1 = (int)((p.Position.y + p.Height) / TerraTiles.Tile) + 2;
            for (int i = x0; i < x1; i++)
                for (int j = y0; j < y1; j++)
                {
                    var tile = new Vector2(i * TerraTiles.Tile, j * TerraTiles.Tile);
                    if (!p.SolidAt(tile + new Vector2(8f, 8f))) continue;
                    if (at.x + p.Width < tile.x || at.x > tile.x + TerraTiles.Tile || at.y + p.Height < tile.y || at.y > tile.y + TerraTiles.Tile) continue;
                    for (int k = 0; k < 3; k++) Fx(p).NewDustDirect(tile, TerraTiles.Tile, TerraTiles.Tile, 1);
                }
        }

        internal override bool OnTileCollide(Proj p, Vector2 last)
        {
            if (p.Type != 36 || p.Penetrate <= 1) return true;
            HitTiles(p);
            ProjSound.Item(p, 10, p.Position);
            p.Penetrate--;
            Bounce(p, last, 1f);
            return false;
        }

        private static void Bounce(Proj p, Vector2 last, float k)
        {
            if (p.Velocity.x != last.x) p.Velocity.x = -last.x * k;
            if (p.Velocity.y != last.y) p.Velocity.y = -last.y * k;
        }

        internal override void OnKill(Proj p)
        {
            int t = p.Type;
            switch (t)
            {
                case 158: case 159: case 160: case 161:
                    for (int i = 0; i < 10; i++)
                    {
                        TerraDust d = Fx(p).NewDustDirect(p.Position, p.Width, p.Height, t == 158 ? 9 : t == 160 ? 19 : 11);
                        d.NoGravity = true;
                        d.Velocity -= p.Velocity * 0.5f;
                    }
                    return;
                case 14: case 20: case 36: case 981:
                    HitTiles(p);
                    return;
            }
        }
    }
}
