using RwTerraria.Core;
using RwTerraria.PlayerSys;

namespace RwTerraria.Developer
{
    internal static class DeveloperModule
    {
        internal static RainWorldGame Game { get; private set; }
        internal static Player Player => TerraPlayers.Local(Game);
        internal static bool Visible { get; private set; }
        internal static bool Invincible { get; private set; }
        private static DeveloperHud _hud;
        internal static DeveloperHud Hud => _hud;
        private static Player _protected;
        private static int _inputTick = -1;

        internal static void Enable()
        {
            WorldControl.Enable();
            DeveloperSpawns.Enable();
            On.RainWorldGame.Update += (orig, game) =>
            {
                if (Game != game) { Reset(); Game = game; }
                if (!TerraSettings.DeveloperEnabled && (Visible || Invincible || Progression.Stages.HasOverride(game) || WorldControl.Active)) ResetControls();
                SetProtection(Player);
                orig(game);
                if (!Saves.TerraSession.Active || !TerraSettings.DeveloperEnabled || game.GamePaused) return;
                Player p = Player;
                if (p?.room == null) return;
                if (_inputTick != TerraInput.Ticks)
                {
                    _inputTick = TerraInput.Ticks;
                    if (TerraInput.Pressed(TerraAction.Developer))
                    {
                        TerraInput.Consume(TerraAction.Developer);
                        Toggle();
                    }
                }
                HUD.HUD hud = game.cameras[0].hud;
                if (hud != null && (_hud == null || _hud.hud != hud))
                {
                    _hud?.ClearSprites();
                    _hud = new DeveloperHud(hud);
                    hud.AddPart(_hud);
                }
                DeveloperTravel.Tick(p);
                SetProtection(p);
                DeveloperSpawns.Prune();
            };
        }

        internal static void Toggle()
        {
            Visible = !Visible;
            if (!Visible) _hud?.Hide();
        }

        internal static void Open()
        {
            TerraSettings.DeveloperEnabled = true;
            Visible = true;
        }

        internal static void SetInvincible(bool on)
        {
            Invincible = on;
            SetProtection(Player);
        }

        private static void SetProtection(Player p)
        {
            if (_protected != p && _protected != null) PlayerHealth.For(_protected).Invulnerable = false;
            _protected = p;
            if (p != null) PlayerHealth.For(p).Invulnerable = Invincible && TerraSettings.DeveloperEnabled;
        }

        private static void ResetControls()
        {
            DeveloperTravel.Reset();
            Visible = false;
            Invincible = false;
            SetProtection(null);
            _hud?.Hide();
            WorldControl.Reset();
            if (Game != null) StageControl.Set(Game, 0);
        }

        internal static void Disable() => ResetControls();

        internal static void Reset()
        {
            ResetControls();
            _hud?.ClearSprites();
            _hud = null;
            DeveloperSpawns.Reset();
            Game = null;
            _inputTick = -1;
        }
    }
}
