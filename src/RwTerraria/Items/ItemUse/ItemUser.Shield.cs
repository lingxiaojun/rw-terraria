using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;

namespace RwTerraria.Items
{
    internal sealed partial class ItemUser
    {
        private int _shieldPressTick = -1;
        private bool _shieldReleaseUse = true;

        private void ShieldFrame(PlayerInventory inv)
        {
            PlayerShield sh = PlayerShield.For(_p);
            MountDef mount = PlayerMount.For(_p).Def;
            bool pressed = TerraInput.Pressed(TerraAction.Interact) && _shieldPressTick != TerraInput.Ticks;
            _shieldPressTick = TerraInput.Ticks;
            bool general = inv.Mouse == null && TerraInput.IsHeld(TerraAction.Interact) && _shieldReleaseUse && !_control && !TerraInput.UiCapturesMouse
                && !PlayerStats.Of(_p).CCed && !(pressed && UI.NpcUi.Hovered != null);
            _shieldReleaseUse = !_control;
            bool guard = general && PlayerShield.IsShieldWeapon(inv.Held?.Type ?? 0) && PlayerShield.HasRaisable(_p) && mount == null && (_itemAnimation == 0 || pressed);
            sh.Frame(_p);
            ToggleShield(guard);
            PublishShield();
        }

        private void ToggleShield(bool guard)
        {
            PlayerShield sh = PlayerShield.For(_p);
            if (guard == sh.Raised) return;
            sh.Raised = guard;
            if (guard)
            {
                if (sh.ParryCooldown == 0) sh.ParryTimeLeft = 1;
                _itemAnimation = _itemTime = _reuseDelay = 0;
            }
            else
            {
                sh.ParryCooldown = PlayerShield.LowerCooldown;
                sh.ParryTimeLeft = 0;
                if (_attackCD < PlayerShield.LowerAttackCooldown) _attackCD = PlayerShield.LowerAttackCooldown;
            }
            PublishShield();
            AutoTest.Runner.Trace($"shield {(guard ? "raised" : "lowered")}");
        }

        private void PublishShield()
        {
            PlayerShield sh = PlayerShield.For(_p);
            TerraPlayerState s = TerraPlayerState.For(_p);
            s.ShieldRaised = sh.Raised;
            s.ShieldParryTimeLeft = sh.ParryTimeLeft;
        }
    }
}
