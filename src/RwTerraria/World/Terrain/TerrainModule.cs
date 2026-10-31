
namespace RwTerraria.WorldSys
{
    internal static class TerrainModule
    {
        internal static void Enable()
        {
            // 先按原始 Tile 建细网格快照，再恢复房间记录
            On.Room.Loaded += (orig, self) =>
            {
                orig(self);
                FineGrid.For(self);
                if (self.game == null) return;
                WorldRefresh.OnLoaded(self);
                OreView.Ensure(self);
            };
            // 门开关会改 Room.Tile，泰拉人物只认细网格，故每 tick 先同步
            On.Room.Update += (orig, self) =>
            {
                if (self.regionGate != null || self.shelterDoor != null) FineGrid.For(self).SyncVanilla();
                orig(self);
            };
            LevelPainter.Enable();
            Decorations.Enable();
            OreMap.Enable();
            OreView.Enable();
            RopeView.Enable();
            AimapSync.Enable();
            WorldRefresh.Enable();
        }
    }
}
