using RwTerraria.Combat;
using RwTerraria.Progression;

namespace RwTerraria.Developer
{
    internal static class StageControl
    {
        internal static void Set(RainWorldGame game, int stage)
        {
            if (game == null) return;
            Stages.SetOverride(game, stage);
            UI.NpcUi.RefreshShop(game);
            // Health can also exist on abstract creatures. Refresh the loaded world, including dens.
            if (game.world?.abstractRooms == null) return;
            foreach (AbstractRoom room in game.world.abstractRooms)
            {
                foreach (AbstractCreature ac in room.creatures) Refresh(ac);
                foreach (AbstractWorldEntity entity in room.entitiesInDens)
                    if (entity is AbstractCreature ac) Refresh(ac);
            }
        }

        private static void Refresh(AbstractCreature ac)
        {
            if (!(ac.realizedCreature is Player) && CreatureHealth.TryGet(ac, out CreatureHealth h)) h.RefreshStage();
        }
    }
}
