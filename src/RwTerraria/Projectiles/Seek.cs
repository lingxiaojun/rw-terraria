using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal static class Seek
    {
        internal static Creature Nearest(ProjectileHost host, Room room, Vector2 from, float maxDist, out Vector2 at)
        {
            at = Vector2.zero;
            Creature best = null;
            float bestD = maxDist;
            foreach (Creature c in Targeting.Hostiles(room))
            {
                if (!host.Chaseable(c)) continue;
                Vector2 cc = host.CreatureCenter(c);
                float d = Vector2.Distance(from, cc);
                if (d >= bestD) continue;
                bestD = d;
                best = c;
                at = cc;
            }
            return best;
        }
    }
}
