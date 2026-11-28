using RWCustom;
using UnityEngine;

namespace RwTerraria.City
{
    // 广场：开张的广场给拾荒者挑闲逛点时加分。
    internal static class Plaza
    {
        private static System.Collections.Generic.Dictionary<string, object> Cfg => Core.ContentDb.Obj(Core.ContentDb.Game, "scavCity");

        private static bool Inside(BuildingItem b, IntVector2 t) => t.x >= b.X && t.x < b.X + b.W && Mathf.Abs(t.y - b.Y) <= 1;

        internal static void Enable()
        {
            On.ScavengerAI.IdleScore += (orig, self, pos) =>
            {
                float score = orig(self, pos);
                Room room = self.scavenger.room;
                if (room == null || score == float.MinValue || !CityDecor.TryGet(room, out CityDecor.RoomDecor d)) return score;
                foreach (BuildingItem b in d.Ready)
                {
                    if (b.Kind != "plaza" || !Inside(b, pos.Tile)) continue;
                    int here = 0;
                    foreach (AbstractCreature ac in room.abstractRoom.creatures)
                        if (ac != self.creature && ac.realizedCreature is Scavenger s && Inside(b, room.GetTilePosition(s.mainBodyChunk.pos))) here++;
                    float capacity = Mathf.Max(1f, b.W / Core.ContentDb.Float(Cfg, "plazaTilesPer", 3f));
                    return score + Core.ContentDb.Float(Cfg, "plazaPull", 150f) * Mathf.Max(0f, 1f - here / capacity);
                }
                return score;
            };
            On.ScavengerAI.Update += (orig, self) =>
            {
                orig(self);
                Scavenger s = self.scavenger;
                if (s.room == null || Workers.Is(self.creature) || Residents.RoleOf(self.creature) != null || self.behavior != ScavengerAI.Behavior.Idle || s.moving || s.animation != null || !CityDecor.TryGet(s.room, out CityDecor.RoomDecor d)) return;
                foreach (BuildingItem b in d.Ready)
                    if (b.Kind == "plaza" && Inside(b, s.room.GetTilePosition(s.mainBodyChunk.pos)))
                        s.animation = new Scavenger.LookAnimation(s, null, b.Foot + new Vector2(Random.Range(-20f, 20f), 0f), 0.2f, false);
            };
        }
    }
}
