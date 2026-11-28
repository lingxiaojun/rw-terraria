using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

static partial class Program
{
    /// <summary>
    /// sortLayers：整理背包的分类层（按整理顺序，前四个武器层整理时再按玩家伤害加成重排）。
    /// 每层给出层内排好的 [物品号, 组号]，组号相同表示除数量外比较相等；stack 为该层同组时按数量从多到少。
    /// </summary>
    static void DumpSorting(Dictionary<string, object> doc, object[] itemObjs)
    {
        Try("sorting", () =>
        {
            Type sorting = T("Terraria.UI.ItemSorting"), itemT = T("Terraria.Item");
            // 比较器读 ContentSamples 的原始稀有度等，空物品（0 号）也要有样本
            ((IDictionary)Get(T("Terraria.ID.ContentSamples"), "ItemsByType"))[0] = Activator.CreateInstance(itemT);
            // 钩爪层看 Main.projHook，它在 Main.Initialize 里才按弹幕 aiStyle 7 填
            Type projT = T("Terraria.Projectile");
            MethodInfo projDefaults = projT.GetMethod("SetDefaults", new[] { typeof(int) });
            var hook = (bool[])Get(T("Terraria.Main"), "projHook");
            for (int id = 1; id < hook.Length; id++)
            {
                object p = Activator.CreateInstance(projT);
                try { projDefaults.Invoke(p, new object[] { id }); } catch (TargetInvocationException) { continue; }
                hook[id] = Convert.ToInt32(Get(p, "aiStyle")) == 7;
            }
            Call(sorting, "SetupWhiteLists");
            Call(sorting, "SetupSortingPriorities");
            var white = (IDictionary)Get(sorting, "_layerWhiteLists");
            MethodInfo clone = itemT.GetMethod("Clone", Type.EmptyTypes);
            FieldInfo stack = itemT.GetField("stack");
            var rows = new List<object>();
            foreach (object layer in (IList)Get(sorting, "_layerList"))
            {
                var method = (Delegate)Get(layer, "SortingMethod");
                Func<int, int, int, int, bool> firstWins = (a, sa, b, sb) =>
                {
                    Array inv = Array.CreateInstance(itemT, 2);
                    foreach (int k in new[] { 0, 1 })
                    {
                        object it = clone.Invoke(itemObjs[k == 0 ? a : b], null);
                        stack.SetValue(it, k == 0 ? sa : sb);
                        inv.SetValue(it, k);
                    }
                    var r = (List<int>)method.DynamicInvoke(layer, inv, new List<int> { 0, 1 });
                    return r.Count > 0 && r[0] == 0;
                };
                var seen = new HashSet<int>();
                var items = new List<int[]>();
                int group = 0, prev = -1;
                foreach (int type in (List<int>)white[(string)Get(layer, "Name")])
                {
                    if (type <= 0 || type >= itemObjs.Length || !seen.Add(type)) continue;
                    if (prev >= 0 && !(firstWins(prev, 1, type, 1) && firstWins(type, 1, prev, 1))) group++;
                    items.Add(new[] { type, group });
                    prev = type;
                }
                rows.Add(new Dictionary<string, object>
                {
                    ["name"] = Get(layer, "Name"),
                    ["stack"] = items.Count > 0 && !firstWins(items[0][0], 1, items[0][0], 2),
                    ["items"] = items,
                });
            }
            doc["sortLayers"] = rows;
        });
    }
}
