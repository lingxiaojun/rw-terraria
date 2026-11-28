using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Items
{
    // 物品名 → 编号；不经 ItemDef，避免与其注册互相依赖。
    internal static class ItemNames
    {
        internal const string Prefix = "rw:";

        internal static readonly List<string> Errors = new List<string>();

        private static Dictionary<string, int> _map;

        internal static int? Resolve(string name)
        {
            EnsureBuilt();
            return _map.TryGetValue(name, out int t) ? t : (int?)null;
        }

        internal static void Error(string msg)
        {
            Errors.Add(msg);
            Log.Error("content: " + msg);
        }

        // ItemDef 读完 items 会把它摘掉，所以要先建好名字表
        internal static void EnsureBuilt()
        {
            if (_map != null) return;
            _map = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> kv in RwItems.Keys) _map[Prefix + kv.Key] = kv.Value;
            List<object> items = VanillaData.List("items");
            if (items == null) Log.Warn("item names: vanilla data unavailable, only rw: names resolve");
            else
                foreach (object o in items)
                    if (o is Dictionary<string, object> r && VanillaData.Str(r, "name") is string n) _map[n] = VanillaData.Int(r, "id");
            Log.Info($"item names: {_map.Count} names");
        }
    }
}
