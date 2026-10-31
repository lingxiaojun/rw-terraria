using BepInEx.Logging;

namespace RwTerraria.Core
{
    internal static class Log
    {
        internal static ManualLogSource Source;

        internal static void Info(object msg) => Source?.LogInfo(msg);
        internal static void Warn(object msg) => Source?.LogWarning(msg);
        internal static void Error(object msg) => Source?.LogError(msg);
    }
}
