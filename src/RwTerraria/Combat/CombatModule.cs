using RwTerraria.PlayerSys;

namespace RwTerraria.Combat
{
    internal static class CombatModule
    {
        internal static void Enable()
        {
            PlayerHooks.Enable();
            PlayerConcealment.Enable();
            DischargeRing.Enable();
            Projectiles.Blowgun.Enable();
            CreatureHooks.Enable();
            CreatureRain.Enable();
            MeleeProcs.Register();
            CreatureHealthBars.Enable();
        }
    }
}
