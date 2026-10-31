namespace RwTerraria.Saves
{
    internal static class SavesModule
    {
        internal static void Enable()
        {
            TerraSession.Enable();
            CharacterStore.Enable();
            GameLauncher.Enable();
            On.SaveState.LoadGame += (orig, self, str, game) =>
            {
                orig(self, str, game);
                if (TerraSession.Active) Migrations.World(self, string.IsNullOrEmpty(str));
            };
        }
    }
}
