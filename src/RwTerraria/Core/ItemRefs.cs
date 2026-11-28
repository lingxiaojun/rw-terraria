using System;
using System.Collections.Generic;
using System.Globalization;

namespace RwTerraria.Core
{
    // 把内容里写的物品名换成编号；只依赖 BCL，游戏与离线工具共用。
    internal static class ItemRefs
    {
        /// <summary>不处理：迁移表（有已删物品，永远写编号）、城市装饰的 item（雨世界类型名）、items.json 的键。</summary>
        internal static bool Skips(string rel) => rel == "migrations.json" || rel == "items/items.json" || rel.StartsWith("city/");

        private static readonly HashSet<string> Values = new HashSet<string> { "item", "bag", "relic", "give", "take", "has", "owned", "before" };
        private static readonly HashSet<string> Lists = new HashSet<string> { "items", "shop", "has", "owned" };
        private static readonly HashSet<string> Pairs = new HashSet<string> { "keep" };
        private static readonly HashSet<string> KeyedFiles = new HashSet<string> { "items/hooks.json", "items/whips.json" };

        internal static void Normalize(string rel, Dictionary<string, object> root, Func<string, int?> resolve, Action<string> error)
        {
            if (root == null || Skips(rel)) return;
            var w = new Walker { Rel = rel, Resolve = resolve, Error = error };
            if (KeyedFiles.Contains(rel)) w.Keys(root);
            if (rel == "items/crates.json" && root.TryGetValue("crates", out object c) && c is Dictionary<string, object> crates) w.Keys(crates);
            w.Walk(root);
        }

        private sealed class Walker
        {
            internal string Rel;
            internal Func<string, int?> Resolve;
            internal Action<string> Error;

            internal void Walk(Dictionary<string, object> d)
            {
                foreach (string key in new List<string>(d.Keys))
                {
                    if (key.StartsWith("_")) continue;
                    char op = key.Length > 1 ? key[key.Length - 1] : ' ';
                    bool removal = op == '-';
                    string name = op == '+' || op == '-' ? key.Substring(0, key.Length - 1) : key;
                    object v = d[key];
                    if (Values.Contains(name) && v is string s) d[key] = One(s, removal || name == "before");
                    else if (Lists.Contains(name) && v is List<object> l)
                    {
                        for (int i = 0; i < l.Count; i++)
                            if (l[i] is string e) l[i] = One(e, removal);
                    }
                    else if (name == "items" && v is Dictionary<string, object> keyed) Keys(keyed);
                    else if ((name == "req" || name == "ownedUnder") && v is List<object> req)
                    {
                        foreach (object q in req)
                            if (q is List<object> pair && pair.Count > 0 && pair[0] is string e) pair[0] = One(e, false);
                    }
                    else if (Pairs.Contains(name) && v is List<object> pairs)
                    {
                        foreach (object q in pairs)
                            if (q is List<object> pair)
                                for (int i = 0; i < pair.Count; i++)
                                    if (pair[i] is string e) pair[i] = One(e, false);
                    }
                    Recurse(d[key]);
                }
            }

            private void Recurse(object v)
            {
                if (v is Dictionary<string, object> d) Walk(d);
                else if (v is List<object> l)
                    foreach (object o in l) Recurse(o);
            }

            internal void Keys(Dictionary<string, object> d)
            {
                foreach (string key in new List<string>(d.Keys))
                {
                    if (key.StartsWith("_") || IsNumber(key)) continue;
                    object v = d[key];
                    d.Remove(key);
                    int? n = Resolve(key);
                    if (n == null) Error($"{Rel}: unknown item '{key}'");
                    else d[n.Value.ToString(CultureInfo.InvariantCulture)] = v;
                }
            }

            private object One(string s, bool keepUnknown)
            {
                if (IsNumber(s)) return s;
                int? n = Resolve(s);
                if (n != null) return (long)n.Value;
                if (keepUnknown) return s;
                Error($"{Rel}: unknown item '{s}'");
                return 0L;
            }
        }

        private static bool IsNumber(string s) => long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
    }
}
