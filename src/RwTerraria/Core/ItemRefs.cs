using System;
using System.Collections.Generic;
using System.Globalization;

namespace RwTerraria.Core
{
    // 内容里引用物品的位置可写物品名（泰拉 ItemID 常量名、自定义物品 rw:<名>），读文件后在此换成编号。
    // 只依赖 BCL：游戏与离线工具共用本文件。
    internal static class ItemRefs
    {
        /// <summary>迁移表里有已删除的物品，永远写编号，不处理。</summary>
        internal const string Skip = "base/migrations.json";

        /// <summary>值是物品。</summary>
        private static readonly HashSet<string> Values = new HashSet<string> { "item", "alt", "bag", "potion", "give", "take", "has", "summonItem", "hard", "before" };
        /// <summary>数组的字符串元素是物品。</summary>
        private static readonly HashSet<string> Lists = new HashSet<string> { "items", "oneOf", "melee", "ranged", "magic", "summon", "shop", "has" };
        /// <summary>数组的每个子数组全是物品。</summary>
        private static readonly HashSet<string> Pairs = new HashSet<string> { "keep", "route" };
        /// <summary>顶层键是物品。</summary>
        private static readonly HashSet<string> KeyedFiles = new HashSet<string> { "base/items/hooks.json", "base/items/whips.json", "base/items/bait.json" };

        /// <summary>resolve 取名字的编号（不认得为 null）；不认得的名字报 error 并作 0（键则删掉该项），只有 before 与 "键-" 里的原样保留（可能是别的标识）。</summary>
        internal static void Normalize(string rel, Dictionary<string, object> root, Func<string, int?> resolve, Action<string> error)
        {
            if (root == null || rel == Skip) return;
            var w = new Walker { Rel = rel, Resolve = resolve, Error = error };
            if (KeyedFiles.Contains(rel)) w.Keys(root);
            if (rel == "base/items/crates.json" && root.TryGetValue("crates", out object c) && c is Dictionary<string, object> crates) w.Keys(crates);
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
                    if (key == "textures") continue;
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
                    else if (name == "req" && v is List<object> req)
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
