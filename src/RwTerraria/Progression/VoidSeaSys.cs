using System.Collections.Generic;
using RwTerraria.Core;
using VoidSea;

namespace RwTerraria.Progression
{
    // 虚空之海（带 VoidSea 效果的房间，配置在 game.json 的 voidSea）：拦截结局演出，身处流体每秒按 lifePerSecond 失去最大生命，无视防御。
    // 结局的源头拦在主蠕虫离开 Idle 与 skipVoidSea 的直接结算，ExitToVoidSeaSlideShow 再兜底。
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
