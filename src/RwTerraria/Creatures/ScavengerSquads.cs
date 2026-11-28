using System.Collections.Generic;

namespace RwTerraria.Creatures
{
    // 拾荒者编组：有任务在身的成员不会被世界 AI 拉去守哨站。
    internal static class ScavengerSquads
    {
        internal static IEnumerable<AbstractCreature> In(Room room)
        {
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
                if (ac.abstractAI is ScavengerAbstractAI && ac.realizedCreature != null && !ac.realizedCreature.dead) yield return ac;
        }

        internal static void Protect(AbstractCreature ac, AbstractCreature player)
        {
            if (!(ac.abstractAI is ScavengerAbstractAI ai)) return;
            var squads = ac.world.scavengersWorldAI.playerAssignedSquads;
            ScavengerAbstractAI.ScavengerSquad squad = squads.Find(s => s.targetCreature == player && s.missionType == ScavengerAbstractAI.ScavengerSquad.MissionID.ProtectCreature);
            if (squad == null)
            {
                ai.squad?.RemoveMember(ac);
                ai.squad = squad = new ScavengerAbstractAI.ScavengerSquad(ac) { missionType = ScavengerAbstractAI.ScavengerSquad.MissionID.ProtectCreature, targetCreature = player };
                squads.Add(squad);
            }
            else if (ai.squad != squad) { ai.squad?.RemoveMember(ac); squad.AddMember(ac); }
            ai.UpdateMissionAppropriateGear();
        }
    }
}
