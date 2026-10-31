using System;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 坐骑的自动测试步骤：骑乘状态断言、落踩。
    internal static class MountSteps
    {
        private static Player P => Runner.Player;

        internal static void Register()
        {
            // playerAt tile：碰撞箱底边中点放到该格底边中点（不找可站处）
            Steps.Register("playerAt", a =>
            {
                RWCustom.IntVector2 t = a.Tile("tile");
                PlaceFeet(new Vector2(t.x * 20f + 10f, t.y * 20f));
                Runner.Write($"playerAt {t}");
                return () => true;
            });

        }

        internal static void PlaceFeet(Vector2 feet)
        {
            BodyChunk low = P.bodyChunks[1];
            P.bodyChunks[0].HardSetPosition(feet + new Vector2(0f, 20f));
            low.HardSetPosition(feet + new Vector2(0f, low.rad));
            foreach (BodyChunk ch in P.bodyChunks) ch.vel = Vector2.zero;
            TerraBody.Of(P)?.RequestResync();
        }

        private static Creature Find(string name)
        {
            foreach (AbstractCreature ac in Runner.Room.abstractRoom.creatures)
                if (ac.realizedCreature != null && !ac.realizedCreature.dead
                    && (string.Equals(ac.creatureTemplate.type.value, name, StringComparison.OrdinalIgnoreCase) || Creatures.Monsters.Of(ac) == name))
                    return ac.realizedCreature;
            return null;
        }
    }
}
