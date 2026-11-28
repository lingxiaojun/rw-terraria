
namespace RwTerraria.WorldSys
{
    // 世界物件的入口，须在 TerrainModule 之后启用（房间加载时细网格已建好）。
    internal static class WorldFeaturesModule
    {
        internal static void Enable()
        {
            RegionWarp.Enable();
            WorldGen.Enable();
            Meteorites.Enable();
            Cobwebs.Enable();
            FallenStars.Enable();
            RotGrowth.Enable();
            On.HUD.HUD.InitSinglePlayerHud += (orig, self, cam) =>
            {
                orig(self, cam);
                if (self.owner is Player) self.AddPart(new UI.PylonTravelHud(self));
            };
            On.Room.Loaded += (orig, self) =>
            {
                orig(self);
                if (self.game == null) return;
                Pylons.OnRoomLoaded(self);
                Meteorites.OnRoomLoaded(self);
            };
            On.Room.ShortCutsReady += (orig, self) =>
            {
                orig(self);
                if (self.game == null) return;
                LifeCrystals.OnRoomLoaded(self);
            };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.room == null || PlayerSys.TerraBody.Of(self) == null) return;
                LifeCrystals.Tick(self);
                Meteorites.Tick(self);
                Pylons.Visit(self);
                Pylons.Tick(self);
            };
            // 在所有房间与 AI 更新后再换世界，否则旧房间的追踪器这一 tick 余下会对着新世界的房间号跑。
            On.RainWorldGame.Update += (orig, game) =>
            {
                orig(game);
                if (game.GamePaused) return;
                foreach (AbstractCreature ac in game.Players)
                    if (ac.realizedCreature is Player p && p.room != null)
                    { RoomWarp.Tick(p); RegionWarp.Tick(p); }
            };
        }
    }
}
