using System.Collections.Generic;
using MonoMod.Cil;
using RwTerraria.Core;
using VoidSea;

namespace RwTerraria.Progression
{
    // 虚空之海：拦截结局演出，身处流体每秒失去最大生命。
    internal static class VoidSeaSys
    {
        internal const string DeathSource = "VoidSea";

        private static readonly HashSet<string> Logged = new HashSet<string>();

        private static Dictionary<string, object> Cfg => ContentDb.Obj(ContentDb.Game, "voidSea");

        internal static void Enable()
        {
            On.VoidSea.VoidWorm.MainWormBehavior.Update += (orig, self) =>
            {
                orig(self);
                if (self.phase != VoidWorm.MainWormBehavior.Phase.Idle)
                {
                    Blocked("main worm " + self.phase.value);
                    self.phase = VoidWorm.MainWormBehavior.Phase.Idle;
                    self.timeInPhase = 0;
                }
            };
            On.VoidSea.VoidSeaScene.Update += (orig, self, eu) =>
            {
                RainWorld rw = self.room.game.rainWorld;
                bool skip = rw.skipVoidSea;
                rw.skipVoidSea = false;
                try { orig(self, eu); }
                finally { rw.skipVoidSea = skip; }
            };
            On.RainWorldGame.ExitToVoidSeaSlideShow += (orig, self) => Blocked("ExitToVoidSeaSlideShow");
            IL.RainWorldGame.RawUpdate += il =>
            {
                var c = new ILCursor(il);
                for (int i = 0; i < 2; i++)
                    if (!c.TryGotoNext(MoveType.After, x => x.MatchCallOrCallvirt<RoomSettings>(nameof(RoomSettings.GetEffectAmount)))) { Log.Warn("void sea: no melt slowdown in RawUpdate"); return; }
                if (!c.TryGotoPrev(x => x.MatchLdcR4(15f))) { Log.Warn("void sea: no melt fps floor in RawUpdate"); return; }
                c.Next.Operand = ContentDb.Float(Cfg, "minFps", 30f);
            };
        }

        internal static bool IsVoidSea(Room room) => room?.roomSettings?.GetEffect(RoomSettings.RoomEffect.Type.VoidSea) != null;

        internal static float LifeLossPerSecond(Player p) =>
            p.Submersion > 0f && IsVoidSea(p.room) ? ContentDb.Float(Cfg, "lifePerSecond", 0.05f) : 0f;

        private static void Blocked(string what)
        {
            if (Logged.Add(what)) Log.Info("void sea: blocked ending " + what);
        }
    }
}
