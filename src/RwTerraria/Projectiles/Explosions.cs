using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    /// <summary>爆炸共用：伤到主人与爆炸粉尘。</summary>
    internal static class Explosions
    {
        internal static void HurtOwner(Proj p)
        {
            Player pl = p.Host.Player;
            if (pl == null || pl.dead) return;
            ItemUser u = p.Owner;
            Rect body = u.Body;
            if (!p.Box.Overlaps(body)) return;
            int dir = u.Center.x < p.Center.x ? -1 : 1;
            PlayerHealth.For(pl).Hit("proj " + p.Type, p.Damage, dir);
        }

        internal static TerraDust Dust(Proj p, int type, float scale, float velMul, bool noGravity = false, int alpha = 100)
        {
            TerraDust d = TileFeedback.For(p.Room).NewDustDirect(p.Position, p.Width, p.Height, type, 0f, 0f, alpha, default, scale);
            d.Velocity *= velMul;
            d.NoGravity = noGravity;
            return d;
        }

        internal static void Burst(Proj p, int smoke, float smokeScale, float smokeVel, int fire, int fireType, float bigScale, float bigVel, float smallScale, float smallVel, bool smallNoGravity = false)
        {
            for (int i = 0; i < smoke; i++) Dust(p, 31, smokeScale, smokeVel);
            for (int i = 0; i < fire; i++)
            {
                Dust(p, fireType, bigScale, bigVel, true);
                Dust(p, fireType, smallScale, smallVel, smallNoGravity);
            }
        }
    }
}
