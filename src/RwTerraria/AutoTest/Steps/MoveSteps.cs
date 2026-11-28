using System;
using RWCustom;
using RwTerraria.PlayerSys;

namespace RwTerraria.AutoTest
{
    // 管道与记录类步骤。
    internal static class MoveSteps
    {
        private static IntVector2 _pipe, _pipeDir;

        internal static void Register()
        {



            Steps.Register("traceWait", a =>
            {
                string text = a.Str("text", "");
                int left = a.Int("ticks", 400);
                bool seen = false, inPipe = false;
                Action<string> on = msg => { if (!seen && msg.Contains(text)) { seen = true; inPipe = Runner.Player.inShortcut; } };
                Runner.Traced += on;
                return () =>
                {
                    if (!seen && --left > 0) return false;
                    Runner.Traced -= on;
                    bool ok = seen && (!a.Has("inPipe") || a.Bool("inPipe") == inPipe);
                    if (ok) Runner.Write($"PASS trace '{text}' (player in pipe: {inPipe})");
                    else Runner.Fail($"trace '{text}': seen {seen}, player in pipe {inPipe}");
                    return true;
                };
            });


            Steps.Register("traceAbsent", a =>
            {
                string text = a.Str("text", "");
                int left = a.Int("ticks", 80);
                bool seen = false;
                Action<string> on = msg => seen |= msg.Contains(text);
                Runner.Traced += on;
                return () =>
                {
                    if (!seen && --left > 0) return false;
                    Runner.Traced -= on;
                    if (seen) Runner.Fail($"unexpected trace '{text}'");
                    else Runner.Write($"PASS no trace '{text}'");
                    return true;
                };
            });
        }
    }
}
