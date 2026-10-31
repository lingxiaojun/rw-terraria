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
            // 全局：输入、设置、音效、存档会话、泰拉怪模板、主菜单入口与自动测试；其余玩法模块的钩子只在泰拉会话中生效
            Core.CoreModule.Enable();
            Audio.TerraSound.Enable();
            Saves.SavesModule.Enable();
            Creatures.TerraTemplate.EnableGlobal();
            UI.TerraMenu.Enable();
            using (GameplayHooks.Capture()) EnableGameplay();
            AutoTest.Runner.Enable();
        }

        private static void EnableGameplay()
        {
            Core.CoreModule.EnableGameplay();
            Developer.DeveloperModule.Enable();
            WorldSys.TerrainModule.Enable();
            WorldSys.WorldFeaturesModule.Enable();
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
            AutoTest.BestiaryRecorder.Enable();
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
