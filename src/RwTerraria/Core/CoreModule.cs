using MonoMod.Cil;
using RwTerraria.PlayerSys;

namespace RwTerraria.Core
{
    internal static class CoreModule
    {
        internal static void Enable()
        {
            TerraSettings.Load(TerraSettings.DefaultPath);
            GameTable.Enable();
            On.RainWorld.Update += (orig, self) =>
            {
                TerraInput.Poll();
                orig(self);
            };
            // 渲染层键里图集序号满 1000 会串层，所以放大面片类型位。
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
            TerraScale.Enable();
            JitWarmup.Start();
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
