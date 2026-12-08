
namespace RwTerraria.WorldSys
{
    internal static class TerrainModule
    {
        internal static void Enable()
        {
            On.Room.Loaded += (orig, self) =>
            {
                orig(self);
                FineGrid.For(self);
                if (self.game == null) return;
                AimapSync.KeepOriginal(self);
                WorldRefresh.OnLoaded(self);
                OreView.Ensure(self);
            };
            // 门开关会改 Room.Tile，泰拉人物只认细网格，所以每 tick 先同步
            On.Room.Update += (orig, self) =>
            {
                if (self.regionGate != null || self.shelterDoor != null) FineGrid.For(self).SyncVanilla();
                orig(self);
            };
            LevelPainter.Enable();
            LevelPreload.Enable();
            Decorations.Enable();
            OreMap.Enable();
            OreView.Enable();
            RopeView.Enable();
            AimapSync.Enable();
            WorldRefresh.Enable();
            RainTerrain.Enable();
            ConstructionUnits.Enable();
        }
    }
}
