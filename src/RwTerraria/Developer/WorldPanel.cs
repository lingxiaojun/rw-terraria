using System;

namespace RwTerraria.Developer
{
    internal sealed class WorldPanel
    {
        internal void Draw(DeveloperHud h, ref float y)
        {
            h.LineLabel("weather", DeveloperHud.L("world.weather"), ref y);
            h.Buttons(ref y, new[] { "natural", "dry", "rain" },
                new[] { DeveloperHud.L("world.natural"), DeveloperHud.L("world.dry"), DeveloperHud.L("world.rain") },
                new Action[] { () => WorldControl.SetWeather(WeatherControl.Natural), () => WorldControl.SetWeather(WeatherControl.Dry), () => WorldControl.SetWeather(WeatherControl.Rain) }, (int)WorldControl.Weather);
            y += 10f;
            h.Buttons(ref y, new[] { "cyclePause" }, new[] { DeveloperHud.L(WorldControl.Paused ? "world.resume" : "world.pause") }, new Action[] { WorldControl.TogglePause });
            int seconds = Math.Max(0, h.Owner.room.world.rainCycle.TimeUntilRain / 40);
            h.LineLabel("cycleTime", Core.Lang.Get("developer.world.time", "time", seconds), ref y);
            h.Buttons(ref y, new[] { "gcProbe" }, new[] { DeveloperHud.L("world.gcProbe") }, new Action[] { () => { h.Message(GcProbe.Snapshot()); GcProbe.TraceAllocations(30f); } });
        }
    }
}
