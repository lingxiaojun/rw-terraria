using BepInEx;

namespace RwTerraria.Core
{
    [BepInPlugin("rwterraria", "RW Terraria", BuildInfo.Version)]
    public class Plugin : BaseUnityPlugin
    {
        private bool _loggedInit;

        private void OnEnable()
        {
            Log.Source = Logger;
            VanillaDataSys.VanillaData.StartDumpIfMissing();
            On.RainWorld.OnModsInit += RainWorld_OnModsInit;
            Core.CoreModule.Enable();
            Audio.TerraSound.Enable();
            Saves.SavesModule.Enable();
            Creatures.TerraTemplate.EnableGlobal();
            PlayerSys.VultureSocial.EnableGlobal();
            UI.TerraMenu.Enable();
            using (GameplayHooks.Capture()) EnableGameplay();
            AutoTest.Runner.Enable();
        }

        private static void EnableGameplay()
        {
            Core.CoreModule.EnableGameplay();
            Saves.TmlRenders.Enable();
            Developer.DeveloperModule.Enable();
            WorldSys.TerrainModule.Enable();
            WorldSys.WorldFeaturesModule.Enable();
            City.CityDecor.Enable();
            City.Residents.Enable();
            City.Workers.Enable();
            City.Duty.Enable();
            City.WorkerView.Enable();
            City.Plaza.Enable();
            City.Settlement.Enable();
            Tribes.Slugcats.Enable();
            Tribes.SlugcatCombat.Enable();
            Tribes.NpcDeeds.Enable();
            Tribes.Clans.Enable();
            Tribes.CatRoute.Enable();
            Tribes.CatBrain.Enable();
            Creatures.CreaturesModule.Enable();
            Combat.CombatModule.Enable();
            PlayerSys.VisualModule.Enable();
            PlayerSys.MovementModule.Enable();
            Items.ItemUseModule.Enable();
            PlayerSys.InteractModule.Enable();
            UI.UiModule.Enable();
            Items.CraftingModule.Enable();
            Progression.ProgressionModule.Enable();
            Bosses.BossModule.Enable();
            Bosses.BossProxy.Enable();
            Npcs.NpcModule.Enable();
            Progression.IteratorModule.Enable();
            PlayerSys.TerraDeath.Enable();
        }

        private void RainWorld_OnModsInit(On.RainWorld.orig_OnModsInit orig, RainWorld self)
        {
            orig(self);
            if (_loggedInit) return;
            _loggedInit = true;
            Online.OnlineModule.Init();
            Log.Info("RwTerraria loaded");
        }
    }
}
