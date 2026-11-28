using RwTerraria.PlayerSys;

namespace RwTerraria.Combat
{
    internal static class CombatModule
    {
        internal static void Enable()
        {
            PlayerHooks.Enable();
            PlayerConcealment.Enable();
            CentiArmor.Enable();
            Projectiles.PoisonNeedle.Enable();
            Projectiles.SwarmSpiders.Enable();
            CreatureHooks.Enable();
            CreatureRain.Enable();
            CreatureFights.Enable();
            CreatureHealthBars.Enable();
        }
    }
}
