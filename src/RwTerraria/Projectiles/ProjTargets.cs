using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal static class ProjTargets
    {
        private static bool Free(Proj p, Creature c) => !p.LocalImmune.TryGetValue(c, out int t) || t == 0;

        internal static Creature WithinRange(Proj p, float range, bool checkCanHit = false)
        {
            Creature best = null;
            float bestD = range;
            foreach (Creature c in ItemUser.Targets(p.Room))
            {
                if (!p.Host.Chaseable(c) || !Free(p, c)) continue;
                Vector2 tc = Minions.Center(p.Host, c);
                if (checkCanHit && !p.Host.CanHitLine(p.Center, tc)) continue;
                float d = p.Distance(tc);
                if (d < bestD)
                {
                    bestD = d;
                    best = c;
                }
            }
            return best;
        }

        internal static Creature WithLineOfSight(Proj p, float range = 800f) => WithinRange(p, range, true);
    }
}
