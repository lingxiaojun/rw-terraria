
namespace RwTerraria.WorldSys
{
    // 生命水晶、生命果、晶塔、陨石，蜂巢、蛛网、坠落之星与腐化。须在 TerrainModule 之后启用（房间加载时细网格已建好）。
    internal static class WorldFeaturesModule
    {
        internal static void Enable()
        {
            RegionWarp.Enable();
            WorldGen.Enable();
            Meteorites.Enable();
            Hives.Enable();
            Cobwebs.Enable();
            FallenStars.Enable();
            RotGrowth.Enable();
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
                LifeFruits.OnRoomLoaded(self);
            };
            On.Player.Update += (orig, self, eu) =>
            {
                orig(self, eu);
                if (self.room == null || PlayerSys.TerraBody.Of(self) == null) return;
                LifeCrystals.Tick(self);
                LifeFruits.Tick(self);
                Meteorites.Tick(self);
                Pylons.Visit(self);
                Pylons.Tick(self);
            };
            // Commit after all room/AI updates. Switching inside Player.Update leaves old-room
            // trackers running against the player's new-world room indices for the rest of that tick.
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
