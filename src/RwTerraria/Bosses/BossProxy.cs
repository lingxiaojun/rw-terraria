using System.Runtime.CompilerServices;
using UnityEngine;

namespace RwTerraria.Bosses
{
    // 非生物 Boss 的受击替身：一只不更新、不绘制、不碰撞的生物，每 tick 摆到要打的位置。
    internal static class BossProxy
    {
        private static readonly ConditionalWeakTable<Creature, object> All = new ConditionalWeakTable<Creature, object>();
        private static bool _spawning;

        internal static bool Is(Creature c) => c != null && All.TryGetValue(c, out _);

        internal static Creature Spawn(Room room, Vector2 pos, float radius)
        {
            Creature c;
            _spawning = true;
            try
            {
                var ac = new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(CreatureTemplate.Type.TubeWorm), null, room.GetWorldCoordinate(pos), room.game.GetNewID());
                room.abstractRoom.AddEntity(ac);
                ac.RealizeInRoom();
                c = ac.realizedCreature;
            }
            finally { _spawning = false; }
            if (c == null) return null;
            All.Add(c, null);
            c.abstractCreature.saveCreature = false;
            foreach (var layer in room.physicalObjects) layer.Remove(c);
            if (c.graphicsModule != null) { room.drawableObjects.Remove(c.graphicsModule); c.graphicsModule = null; }
            foreach (BodyChunk ch in c.bodyChunks) ch.rad = radius;
            Place(c, pos, pos);
            return c;
        }

        internal static void Place(Creature c, Vector2 a, Vector2 b)
        {
            for (int i = 0; i < c.bodyChunks.Length; i++)
            {
                BodyChunk ch = c.bodyChunks[i];
                ch.pos = ch.lastPos = ch.lastLastPos = i == 0 ? a : b;
                ch.vel = Vector2.zero;
            }
        }

        // 挂 TubeWorm 钩：代打用 TubeWorm 做身体，拦住它的更新与绘制。会话内挂，随会话摘。
        internal static void Enable()
        {
            On.TubeWorm.Update += (orig, self, eu) =>
            {
                if (Is(self)) return;
                orig(self, eu);
            };
            On.TubeWorm.InitiateGraphicsModule += (orig, self) =>
            {
                if (_spawning || Is(self)) return;
                orig(self);
            };
        }
    }
}
