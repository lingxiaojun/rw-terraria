using RWCustom;

namespace RwTerraria.Creatures
{
    // 拟态草：玩家碰到杆身任一节即被定为猎物（雨世界要猎物贴杆粘上才会醒来，泰拉移动粘不住），之后走雨世界逻辑；抓取不出伤，拖拽与吞食见 RwHolds。
    [CreatureBehavior("PoleMimic")]
    internal sealed class PoleMimicBehavior : CreatureBehavior
    {
        internal override CreatureAttack OnGrab(Creature attacker, Player p) => null;

        internal override void PostUpdate()
        {
            if (!(Body is PoleMimic m) || !m.Consious || m.room == null || m.huntCounter > 100) return;
            foreach (AbstractCreature ac in m.room.game.Players)
            {
                if (!(ac.realizedCreature is Player p) || p.room != m.room || p.dead) continue;
                if (!Touches(m, p)) continue;
                m.huntChunk = p.mainBodyChunk;
                m.huntCounter = UnityEngine.Random.Range(110, 190);
                return;
            }
        }

        private static bool Touches(PoleMimic m, Player p)
        {
            foreach (BodyChunk pc in p.bodyChunks)
                foreach (Tentacle.TentacleChunk tc in m.tentacle.tChunks)
                    if (Custom.DistLess(pc.pos, tc.pos, pc.rad + tc.rad + 4f)) return true;
            return false;
        }
    }
}
