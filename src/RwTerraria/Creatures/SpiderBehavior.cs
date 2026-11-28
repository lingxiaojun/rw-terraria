using UnityEngine;

namespace RwTerraria.Creatures
{
    [CreatureBehavior("Spider")]
    internal sealed class SpiderBehavior : CreatureBehavior
    {
        private const int KnockOffStun = 40;

        internal override CreatureAttack OnGrab(Creature attacker, Player p) => null;

        internal static bool Latched(Creature c, Player p) => c is Spider s && !s.dead && s.grasps[0]?.grabbed == p;

        internal static float SwarmPerSecond(Player p)
        {
            float sum = 0f;
            foreach (Creature.Grasp g in p.grabbedBy)
                if (g.grabber is Spider s && Latched(s, p) && s.Consious)
                    sum += Mathf.Max(0f, Combat.DamageTable.Rate(s, "swarm"));
            return sum;
        }

        internal static bool KnockOff(Player p, Creature c, int dir)
        {
            if (!Latched(c, p)) return false;
            c.LoseAllGrasps();
            c.mainBodyChunk.vel = new Vector2((dir == 0 ? (Random.value < 0.5f ? -1 : 1) : dir) * Random.Range(7f, 10f), Random.Range(5f, 8f));
            c.Stun(KnockOffStun);
            return true;
        }
    }
}
