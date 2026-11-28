using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RwTerraria.Core
{
    // mod 自己的设置文件，每次修改即写盘；FilePath 为 null 时只在内存里。
    internal static class TerraSettings
    {
        internal static bool PauseOnFocusLoss = true;

        internal static bool DeveloperEnabled;
        internal static float DeveloperX = 16f, DeveloperY = 90f;

        /// <summary>0 不显示，1 小地图，2 覆盖地图。</summary>
        internal static int MapStyle = 1;

        internal static bool SmartStack;
        internal static bool CraftFromNearbyChests = true;

        internal static bool CraftingModern = true;

        internal static readonly HashSet<int> HiddenInfo = new HashSet<int>();

        internal static string FilePath { get; private set; }

        internal static string DefaultPath => Path.Combine(Path.Combine(Application.persistentDataPath, "rwterraria"), "settings.json");

        internal static void Load(string path)
        {
            FilePath = path;
            PauseOnFocusLoss = true;
            DeveloperEnabled = false;
            DeveloperX = 16f; DeveloperY = 90f;
            MapStyle = 1;
            SmartStack = false;
            CraftFromNearbyChests = true;
            CraftingModern = true;
            HiddenInfo.Clear();
            ResetBindings();
            if (path == null || !File.Exists(path)) return;
            try
            {
                var root = Json.Deserialize(File.ReadAllText(path)) as Dictionary<string, object>;
                if (root == null) return;
                if (root.TryGetValue("developerEnabled", out object de)) DeveloperEnabled = Convert.ToBoolean(de);
                if (root.TryGetValue("developerX", out object dx)) DeveloperX = Convert.ToSingle(dx);
                if (root.TryGetValue("developerY", out object dy)) DeveloperY = Convert.ToSingle(dy);
                if (root.TryGetValue("pauseOnFocusLoss", out object f)) PauseOnFocusLoss = Convert.ToBoolean(f);
                if (root.TryGetValue("mapStyle", out object ms)) MapStyle = Mathf.Clamp(Convert.ToInt32(ms), 0, 2);
                if (root.TryGetValue("smartStack", out object ss)) SmartStack = Convert.ToBoolean(ss);
                if (root.TryGetValue("craftFromNearbyChests", out object cn)) CraftFromNearbyChests = Convert.ToBoolean(cn);
                if (root.TryGetValue("craftingModern", out object cm)) CraftingModern = Convert.ToBoolean(cm);
                if (root.TryGetValue("hideInfo", out object hi) && hi is List<object> hidden)
                    foreach (object o in hidden) HiddenInfo.Add(Convert.ToInt32(o));
                if (root.TryGetValue("bindings", out object b) && b is Dictionary<string, object> binds)
                {
                    var saved = new HashSet<TerraAction>();
                    foreach (var kv in binds)
                    {
                        if (!TryParse(kv.Key, out TerraAction action) || !(kv.Value is List<object> list)) continue;
                        var keys = new List<KeyCode>();
                        foreach (object o in list)
                            if (TryParse(Convert.ToString(o), out KeyCode k)) keys.Add(k);
                        if (keys.Count == 0) continue;
                        TerraInput.Bindings[action] = keys.ToArray();
                        saved.Add(action);
                    }
                    TerraInput.SettleNew(saved);
                }
                Log.Info($"settings loaded from {path}");
            }
            catch (Exception e)
            {
                Log.Error($"settings: bad file {path}: {e.Message}");
            }
        }

        internal static void Save()
        {
            if (FilePath == null) return;
            var binds = new Dictionary<string, object>();
            foreach (var kv in TerraInput.Bindings)
            {
                var keys = new List<object>();
                foreach (KeyCode k in kv.Value) keys.Add(k.ToString());
                binds[kv.Key.ToString()] = keys;
            }
            var hide = new List<object>();
            foreach (int i in HiddenInfo) hide.Add(i);
            var root = new Dictionary<string, object> { ["pauseOnFocusLoss"] = PauseOnFocusLoss, ["mapStyle"] = MapStyle, ["smartStack"] = SmartStack, ["craftFromNearbyChests"] = CraftFromNearbyChests, ["craftingModern"] = CraftingModern, ["hideInfo"] = hide, ["bindings"] = binds };
            root["developerEnabled"] = DeveloperEnabled;
            root["developerX"] = DeveloperX; root["developerY"] = DeveloperY;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, Json.Serialize(root));
            }
            catch (Exception e)
            {
                Log.Error($"settings: cannot write {FilePath}: {e.Message}");
            }
        }

        internal static void ResetBindings()
        {
            foreach (var kv in TerraInput.DefaultBindings()) TerraInput.Bindings[kv.Key] = kv.Value;
        }

        private static bool TryParse<T>(string s, out T value) where T : struct
        {
            try
            {
                value = (T)Enum.Parse(typeof(T), s, true);
                return Enum.IsDefined(typeof(T), value);
            }
            catch (ArgumentException)
            {
                value = default;
                return false;
            }
        }
    }
}
