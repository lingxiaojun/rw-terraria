using System;
using System.Collections.Generic;
using System.Reflection;

static partial class Program
{
    /// <summary>
    /// mounts：Mount.Initialize 建出的各坐骑数值（MountData 的数值、布尔与数组字段，按坐骑号）；mountSets：MountID.Sets 的布尔表。
    /// 以服务器模式初始化，跳过贴图（贴图路径由 mod 的 content 给出）。
    /// </summary>
    static void DumpMounts(Dictionary<string, object> doc)
    {
        Type main = T("Terraria.Main"), mountT = T("Terraria.Mount");
        object netMode = Get(main, "netMode"), dedServ = Get(main, "dedServ");
        var rows = new List<object>();
        Try("mounts", () =>
        {
            Set(main, "netMode", 2);
            Set(main, "dedServ", true);
            try { Call(mountT, "Initialize"); }
            finally
            {
                Set(main, "netMode", netMode);
                Set(main, "dedServ", dedServ);
            }
            var mounts = (Array)Get(mountT, "mounts");
            for (int id = 0; id < mounts.Length; id++)
            {
                object m = mounts.GetValue(id);
                if (m == null) continue;
                var row = new Dictionary<string, object> { ["id"] = id };
                foreach (FieldInfo f in m.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    object v = f.GetValue(m);
                    if (v is int i) { if (i != 0) row[f.Name] = i; }
                    else if (v is float fl) { if (fl != 0f) row[f.Name] = Math.Round(fl, 4); }
                    else if (v is bool b) { if (b) row[f.Name] = true; }
                    else if (v is int[] arr) row[f.Name] = arr;
                }
                rows.Add(row);
            }
        });
        doc["mounts"] = rows;

        var sets = new Dictionary<string, object>();
        Try("mount sets", () =>
        {
            foreach (FieldInfo f in T("Terraria.ID.MountID+Sets").GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!(f.GetValue(null) is bool[] arr)) continue;
                var ids = new List<int>();
                for (int i = 0; i < arr.Length; i++) if (arr[i]) ids.Add(i);
                sets[f.Name] = ids;
            }
        });
        doc["mountSets"] = sets;
        Console.WriteLine($"mounts {rows.Count}");
    }
}
