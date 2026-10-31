using MonoMod.Cil;
using RwTerraria.PlayerSys;

namespace RwTerraria.Core
{
    internal static class CoreModule
    {
        internal static void Enable()
        {
            TerraSettings.Load(TerraSettings.DefaultPath);
            On.RainWorld.Update += (orig, self) =>
            {
                TerraInput.Poll();
                orig(self);
            };
            // Futile 的渲染层键 = 面片类型×10^7 + 图集序号×10^4 + 着色器；图集序号只增不减，满 1000 后不同图集/面片类型的层互相串用（贴图错乱、四边形画成三角）。放大面片类型位，序号到 10 万前不撞。
            IL.FRenderer.GetFacetRenderLayer += WidenBatchIndex;
            IL.FFacetRenderLayer.ctor += WidenBatchIndex;
        }

        private static void WidenBatchIndex(ILContext il)
        {
            var c = new ILCursor(il);
            if (c.TryGotoNext(i => i.MatchLdcI4(10000000))) c.Next.Operand = 1000000000;
            else Log.Error("Futile batch index patch: constant not found in " + il.Method.Name);
        }

        internal static void EnableGameplay()
        {
            // 输入只随游戏 tick 采样一次，玩家暂不更新或重复更新都不会吞掉界面按键。
            On.RainWorldGame.Update += (orig, game) =>
            {
                TerraInput.BeginTick();
                orig(game);
            };
            On.Player.Update += (orig, self, eu) =>
            {
                TerraPlayerState.For(self).FromBodyChunks(self);
                orig(self, eu);
            };
        }
    }
}
