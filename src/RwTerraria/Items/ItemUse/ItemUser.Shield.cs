using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Items
{
    internal sealed partial class ItemUser
    {
        private int _shieldPressTick = -1;
        private bool _shieldReleaseUse = true;

        private void ShieldFrame(PlayerInventory inv)
        {
            PlayerShield sh = PlayerShield.For(_p);
            bool pressed = TerraInput.Pressed(TerraAction.Interact) && _shieldPressTick != TerraInput.Ticks;
            _shieldPressTick = TerraInput.Ticks;
            bool general = inv.Mouse == null && TerraInput.IsHeld(TerraAction.Interact) && _shieldReleaseUse && !_control && !TerraInput.UiCapturesMouse
                && !PlayerStats.Of(_p).CCed && !(pressed && UI.NpcUi.Hovered != null);
            _shieldReleaseUse = !_control;
            ItemDef held = inv.Held?.Def;
            bool skull = PlayerStats.Of(_p).Flag("skullShield") && !HasRightClick(held) && !(pressed && RightClickTaken());
            bool guard = general && skull && PlayerShield.HasRaisable(_p) && TerraBody.Of(_p)?.Crawling != true && (_itemAnimation == 0 || pressed);
            sh.Frame(_p);
            ToggleShield(guard);
            PublishShield();
        }

        private static bool HasRightClick(ItemDef d) =>
            d != null && (d.Type == RwItems.QuakeHammer || d.Type == RwItems.SpiderFangDagger || TargetsMinions(d));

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
