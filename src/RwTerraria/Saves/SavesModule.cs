namespace RwTerraria.Saves
{
    internal static class SavesModule
    {
        internal static void Enable()
        {
            CharacterStore.Enable();
            GameLauncher.Enable();
            Suspend.Enable();
            On.SaveState.LoadGame += (orig, self, str, game) =>
            {
                orig(self, str, game);
                if (TerraSession.Active) Migrations.World(self, string.IsNullOrEmpty(str));
            };
        }
    }
}
