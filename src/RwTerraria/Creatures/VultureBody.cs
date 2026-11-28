using UnityEngine;

namespace RwTerraria.Creatures
{
    // 秃鹫啄击：泰拉移动每 tick 重摆玩家身体块，物理碰撞常碰不上，改为头离玩家够近就按碰撞处理。
    internal static class VultureBody
    {
        private const float Slack = 8f;

        internal static void Enable()
        {
            On.Vulture.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.IsMiros || !self.Snapping || self.grasps[0] != null || self.room == null || !self.Consious) return;
                BodyChunk head = self.bodyChunks[4];
                foreach (AbstractCreature ac in self.room.game.Players)
                {
                    if (!(ac.realizedCreature is Player p) || p.room != self.room || p.dead || !PlayerSys.TerraPlayerState.For(p).DrivenByTerraMovement) continue;
                    foreach (BodyChunk ch in p.bodyChunks)
                        if (Vector2.Distance(head.pos, ch.pos) <= head.rad + Mathf.Max(8f, ch.rad) + Slack)
                        {
                            self.Collide(p, 4, ch.index);
                            return;
                        }
                }
            };
        }
    }
}
