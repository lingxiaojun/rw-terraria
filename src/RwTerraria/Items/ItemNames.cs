using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Items
{
    // 物品名 → 编号，供 Core.ItemRefs 换算内容里的物品名：泰拉物品取导出的 ItemID 常量名，自定义物品为 rw:<名>。
    // 第一次遇到名字时才建表（取原版导出，可能等待导出完成）；不经 ItemDef，避免与其注册过程互相依赖。
    internal static class ItemNames
    {
        internal const string Prefix = "rw:";

        internal static readonly List<string> Errors = new List<string>();

        private static Dictionary<string, int> _map;

        internal static int? Resolve(string name)
        {
            if (_map == null) Build();
            return _map.TryGetValue(name, out int t) ? t : (int?)null;
        }

        internal static void Error(string msg)
        {
            Errors.Add(msg);
            Log.Error("content: " + msg);
        }

        private static void Build()
        {
            _map = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> kv in RwItems.Keys) _map[Prefix + kv.Key] = kv.Value;
            foreach (KeyValuePair<string, int> kv in CritterItems.Keys) _map[Prefix + kv.Key] = kv.Value;
            List<object> items = VanillaData.List("items");
            if (items == null) Log.Warn("item names: vanilla data unavailable, only rw: names resolve");
            else
                foreach (object o in items)
                    if (o is Dictionary<string, object> r && VanillaData.Str(r, "name") is string n) _map[n] = VanillaData.Int(r, "id");
            Log.Info($"item names: {_map.Count} names");
        }
    }
}
