using System.Collections.Generic;
using RwTerraria.PlayerSys;

namespace RwTerraria.AutoTest
{
    // 骑乘与跟随的测试步骤
    internal static class RideSteps
    {
        internal static void Register()
        {
            Steps.Register("whistle", a =>
            {
                Whistles.Blow(Runner.Player, Items.RwItems.Whistle);
                var company = new List<AbstractCreature>();
                Followers.Company(Runner.Player, company);
                Runner.Write("company: " + string.Join(", ", company.ConvertAll(ac => ac.creatureTemplate.type.value + "@" + ac.Room?.name)));
                return () => true;
            });
        }
    }
}
