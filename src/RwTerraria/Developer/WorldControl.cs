
namespace RwTerraria.Developer
{
    internal enum WeatherControl { Natural, Dry, Rain }

    internal static class WorldControl
    {
        internal static WeatherControl Weather { get; private set; }
        internal static bool Paused { get; private set; }
        internal static bool Active => Weather != WeatherControl.Natural || Paused;
        private static RainCycle _cycle;
        private static GlobalRain _rain;
        private static GlobalRain.DeathRain _death;
        private static int _timer, _preTimer;
        private static bool _deathHit;
        private static float _intensity, _flood, _floodSpeed;

        internal static void Enable()
        {
            On.RainCycle.Update += (orig, cycle) =>
            {
                if (!Controls(cycle.world.game)) { orig(cycle); return; }
                Bind(cycle);
                int before = cycle.timer, pre = cycle.preTimer;
                ApplyCycle(cycle);
                orig(cycle);
                if (Paused) { cycle.timer = before; cycle.preTimer = pre; }
                ApplyCycle(cycle);
            };
            On.GlobalRain.Update += (orig, rain) =>
            {
                if (!Controls(rain.game)) { orig(rain); return; }
                Bind(rain.game.world.rainCycle);
                if (Weather == WeatherControl.Natural) { orig(rain); return; }
                if (Weather == WeatherControl.Dry)
                {
                    rain.deathRain = null;
                    rain.Intensity = rain.ScreenShake = rain.MicroScreenShake = rain.RumbleSound = rain.bulletRainDensity = 0f;
                    rain.ShaderLight = -1f;
                    rain.flood = rain.floodSpeed = 0f;
                }
                else
                {
                    if (rain.deathRain == null) rain.InitDeathRain();
                    rain.deathRain.deathRainMode = GlobalRain.DeathRain.DeathRainMode.Mayhem;
                    rain.Intensity = 1f;
                    rain.RumbleSound = 1f;
                    rain.bulletRainDensity = 1f;
                }
            };
        }

        private static bool Controls(RainWorldGame game) => Active && Core.TerraSettings.DeveloperEnabled && DeveloperModule.Game == game;

        private static void Bind(RainCycle cycle)
        {
            if (_cycle == cycle) return;
            // 强制天气中换了世界：新周期里拷来的是强制值，自然值沿用已记下的
            bool carried = _cycle != null && Weather != WeatherControl.Natural;
            Restore();
            _cycle = cycle;
            _rain = cycle.world.game.globalRain;
            if (!carried) { _timer = cycle.timer; _preTimer = cycle.preTimer; _deathHit = cycle.deathRainHasHit; }
            _death = _rain.deathRain;
            _intensity = _rain.Intensity; _flood = _rain.flood; _floodSpeed = _rain.floodSpeed;
            // The saved death-rain object must not be mutated by the forced weather.
            if (Weather != WeatherControl.Natural) _rain.deathRain = null;
        }

        private static void ApplyCycle(RainCycle cycle)
        {
            if (Weather == WeatherControl.Dry)
            {
                cycle.timer = System.Math.Min(cycle.timer, System.Math.Max(0, cycle.cycleLength - 2000));
                cycle.preTimer = 0;
                cycle.deathRainHasHit = false;
            }
            else if (Weather == WeatherControl.Rain)
            {
                cycle.timer = cycle.cycleLength + 10;
                cycle.preTimer = 0;
                cycle.deathRainHasHit = true;
            }
        }

        internal static void SetWeather(WeatherControl weather)
        {
            bool pause = Paused;
            Restore();
            Weather = weather; Paused = pause;
        }

        internal static void TogglePause() => Paused = !Paused;

        private static void Restore()
        {
            if (_cycle != null && Weather != WeatherControl.Natural)
            {
                _cycle.timer = _timer; _cycle.preTimer = _preTimer; _cycle.deathRainHasHit = _deathHit;
                _rain.deathRain = _death;
                _rain.Intensity = _intensity; _rain.flood = _flood; _rain.floodSpeed = _floodSpeed;
                _rain.ScreenShake = _rain.MicroScreenShake = _rain.RumbleSound = _rain.bulletRainDensity = 0f;
            }
            _cycle = null; _rain = null; _death = null;
        }

        internal static void Reset() { Restore(); Weather = WeatherControl.Natural; Paused = false; }
    }
}
