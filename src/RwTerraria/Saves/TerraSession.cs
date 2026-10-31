using System.IO;
using UnityEngine;

namespace RwTerraria.Saves
{
    // 泰拉会话：选定的角色 + 世界。会话期间雨世界存档文件指向该世界的 sav，雨世界存档槽不读不写。
    internal static class TerraSession
    {
        internal const string DefaultRootName = "rwterraria";

        internal static string RootName = DefaultRootName;
        internal static string Root => Path.Combine(Application.persistentDataPath, RootName);

        internal static WorldInfo World { get; private set; }
        internal static bool Active => World != null;

        internal static string SaveFileName => RootName + "/worlds/" + World.Id + "/" + WorldInfo.SaveFile;

        internal static void Enable()
        {
            On.Options.GetSaveFileName_SavOrExp += (orig, self) => Active ? SaveFileName : orig(self);
        }

        internal static void Begin(CharacterData c, WorldInfo w)
        {
            CharacterStore.Use(c);
            World = w;
            Progression.WorldOptions.Pending = w.Options;
            Core.GameplayHooks.Apply();
            Core.Log.Info($"session: character '{c.Name}' ({c.Id}), world '{w.Name}' ({w.Id})");
        }

        internal static void End()
        {
            Developer.DeveloperModule.Reset();
            World = null;
            CharacterStore.Use(null);
            Core.GameplayHooks.Undo();
        }
    }
}
