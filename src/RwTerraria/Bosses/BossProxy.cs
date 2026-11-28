using UnityEngine;

namespace RwTerraria.Bosses
{
    // 非生物 Boss 的受击替身：一只隐形生物，每 tick 摆到要打的位置。
    internal static class BossProxy
    {
        private static readonly GameTable<Creature, object> All = new GameTable<Creature, object>();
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
            Hide(c);
            c.abstractCreature.saveCreature = false;
            foreach (BodyChunk ch in c.bodyChunks) ch.rad = radius;
            Place(c, pos, pos);
            return c;
        }

        internal static void Hide(Creature c)
        {
            if (Is(c) || c.room == null) return;
            All.Add(c, null);
            foreach (var layer in c.room.physicalObjects) layer.Remove(c);
            if (c.graphicsModule == null) return;
            foreach (RoomCamera cam in c.room.game.cameras)
                foreach (RoomCamera.SpriteLeaser sl in cam.spriteLeasers)
                    if (sl.drawableObject == c.graphicsModule) sl.CleanSpritesAndRemove();
            c.room.drawableObjects.Remove(c.graphicsModule);
            c.graphicsModule = null;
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
            // 爆炸只扫 physicalObjects，结算时把交战中的替身临时放回去
            On.Explosion.Update += (orig, self, eu) =>
            {
                Room room = self.room;
                var added = new System.Collections.Generic.List<Creature>();
                if (room != null)
                    foreach (AbstractCreature ac in room.abstractRoom.creatures)
                        if (ac.realizedCreature is Creature c && Is(c) && BossDirector.Fighting(c) && c.room == room)
                        {
                            room.physicalObjects[c.collisionLayer].Add(c);
                            added.Add(c);
                        }
                try { orig(self, eu); }
                finally { foreach (Creature c in added) room.physicalObjects[c.collisionLayer].Remove(c); }
            };
        }
    }
}
