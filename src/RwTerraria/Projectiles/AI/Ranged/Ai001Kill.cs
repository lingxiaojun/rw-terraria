using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal sealed partial class Ai001Arrow
    {
        private static void HitTiles(Proj p)
        {
            Vector2 at = p.Position + p.Velocity;
            int x0 = (int)(p.Position.x / 16f) - 1, x1 = (int)((p.Position.x + p.Width) / 16f) + 2;
            int y0 = (int)(p.Position.y / 16f) - 1, y1 = (int)((p.Position.y + p.Height) / 16f) + 2;
            for (int i = x0; i < x1; i++)
                for (int j = y0; j < y1; j++)
                {
                    var tile = new Vector2(i * 16f, j * 16f);
                    if (!p.SolidAt(tile + new Vector2(8f, 8f))) continue;
                    if (at.x + p.Width < tile.x || at.x > tile.x + 16f || at.y + p.Height < tile.y || at.y > tile.y + 16f) continue;
                    for (int k = 0; k < 3; k++) Fx(p).NewDustDirect(tile, 16, 16, 1);
                }
        }

        private static void Blast(Proj p, int size, int penetrate, int maxPenetrate)
        {
            p.Resize(size, size);
            p.Penetrate = penetrate;
            p.MaxPenetrate = maxPenetrate;
            p.Explode(p.Box);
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
            TileFeedback fx = Fx(p);
            Vector2 pos = p.Position, ov = p.OldVelocity;
            int w = p.Width, h = p.Height, t = p.Type;
            if (t == 1)
            {
                for (int i = 0; i < 10; i++) fx.NewDustDirect(pos, w, h, 7);
                return;
            }
            switch (t)
            {
                case 2:
                    for (int i = 0; i < 10; i++) fx.NewDustDirect(pos, w, h, 6, 0f, 0f, 100);
                    return;
                case 4:
                    for (int i = 0; i < 10; i++) fx.NewDustDirect(pos, w, h, 14, 0f, 0f, 150, default, 1.1f);
                    return;
                case 5:
                    for (int i = 0; i < 60; i++) fx.NewDustDirect(pos, w, h, R(3) == 0 ? 15 : R(2) == 0 ? 57 : 58, p.Velocity.x * 0.5f, p.Velocity.y * 0.5f, 150, default, 1.5f);
                    return;
                case 41:
                    for (int i = 0; i < 10; i++) fx.NewDustDirect(pos, w, h, 31, 0f, 0f, 100, default, 1.5f);
                    FireBurst(p, 5, 3f);
                    Blast(p, 64, -1, p.MaxPenetrate);
                    return;
                case 267:
                    for (int i = 0; i < 5; i++) fx.NewDustDirect(pos, w, h, 0, 0f, 0f, 0, default, 0.7f);
                    return;
                case 158: case 159: case 160: case 161:
                    for (int i = 0; i < 10; i++)
                    {
                        TerraDust d = fx.NewDustDirect(pos, w, h, t == 158 ? 9 : t == 160 ? 19 : 11);
                        d.NoGravity = true;
                        d.Velocity -= p.Velocity * 0.5f;
                    }
                    return;
                case 265:
                    for (int i = 0; i < 15; i++)
                    {
                        TerraDust d = fx.NewDustDirect(pos, w, h, 163, 0f, 0f, 100, default, 1.2f);
                        d.NoGravity = true;
                        d.Velocity = d.Velocity * 1.2f - ov * 0.3f;
                    }
                    return;
                case 286:
                    for (int i = 0; i < 7; i++) fx.NewDustDirect(pos, w, h, 31, 0f, 0f, 100, default, 1.5f);
                    FireBurst(p, 3, 2f);
                    p.LocalAi[1] = -1f;
                    Blast(p, 80, p.Penetrate, 0);
                    return;
                case 469:
                    BeeSwarm(p);
                    return;
                case 485:
                    for (int i = 0; i < 15; i++)
                    {
                        TerraDust d = fx.NewDustDirect(pos, w, h, 6);
                        d.NoGravity = true;
                        d.Velocity -= ov * (R(20, 60) * 0.01f);
                    }
                    return;
                case 837:
                    for (int i = 0; i < 20; i++)
                    {
                        TerraDust d = fx.NewDustDirect(pos, w, h, 26, 0f, 0f, 100);
                        d.NoGravity = true;
                        d.Scale = 1.3f;
                        d.Velocity = d.Velocity * 1.2f - ov * 0.3f;
                        TerraDust e = fx.NewDustDirect(pos + new Vector2(4f, 4f), w - 8, h - 8, 6, 0f, 0f, 100, default, 2f);
                        e.NoGravity = true;
                        e.Velocity *= 3f;
                    }
                    return;
                case 14: case 20: case 88: case 36: case 242: case 287: case 981:
                    HitTiles(p);
                    return;
            }
            if (p.Def.Arrow)
            {
                for (int i = 0; i < 10; i++) fx.NewDustDirect(pos, w, h, 7);
            }
        }

        private static void FireBurst(Proj p, int n, float k)
        {
            for (int i = 0; i < n; i++)
            {
                TerraDust d = Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 100, default, 2.5f);
                d.NoGravity = true;
                d.Velocity *= k;
                Fx(p).NewDustDirect(p.Position, p.Width, p.Height, 6, 0f, 0f, 100, default, 1.5f).Velocity *= k - 1f;
            }
        }

        private static void BeeSwarm(Proj p)
        {
            PlayerSys.PlayerStats st = p.Owner.Stats;
            Vector2 back = p.OldVelocity.normalized * 8f;
            for (int i = 0; i < 6; i++)
            {
                if (i % 2 == 1 && R(3) != 0) continue;
                Vector2 at = p.Position - back * i;
                var v = new Vector2(R(-35, 36) * 0.01f + p.OldVelocity.x / 6f, R(-35, 36) * 0.01f + p.OldVelocity.y / 6f);
                bool strong = st.Flag("strongBees") && R(2) == 0;
                int dmg = p.Damage / 3 + (strong ? R(1, 4) : R(2));
                Proj b = p.NewChild(strong ? 566 : 181, at, v, dmg, strong ? 0.5f : 0f);
                if (b == null) continue;
                b.Magic = false;
                b.Ranged = true;
                b.Penetrate = 2;
            }
        }
    }
}
