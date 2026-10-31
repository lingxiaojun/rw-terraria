using UnityEngine;

namespace RwTerraria.Creatures
{
    // 小蜘蛛群：抓住玩家即粘住不放，粘着的每只按 damage.swarm 持续扣血（见 PlayerHealth）；粘着时被玩家打中只被打落甩开、短暂眩晕。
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

        /// <summary>玩家打中粘在自己身上的蜘蛛：打落、沿 dir（-1/1）甩开，返回真时这次命中不结算。</summary>
        internal static bool KnockOff(Player p, Creature c, int dir)
        {
            if (!Latched(c, p)) return false;
            c.LoseAllGrasps();
            c.mainBodyChunk.vel = new Vector2((dir == 0 ? (Random.value < 0.5f ? -1 : 1) : dir) * Random.Range(7f, 10f), Random.Range(5f, 8f));
            c.Stun(KnockOffStun);
            AutoTest.Runner.Trace($"spider knocked off ({p.grabbedBy.Count} grasps left)");
            return true;
        }
    }
}
