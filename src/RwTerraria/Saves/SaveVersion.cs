using System;
using System.IO;
using RwTerraria.Core;

namespace RwTerraria.Saves
{
    // 存档的版本即写入它的 mod 版本（modinfo.json 的 version，形如 1.2.3）。没有版本的存档按 Baseline。
    // 写盘记 Stamp：未发布的 next 段有 n 条时为“版本+n”，表示 next 的前 n 条已执行；next 只追加，发布时整段定名为新版本，前 n 条照样跳过。
    internal static class SaveVersion
    {
        internal const string Baseline = "0.0.1";
        internal const string Next = "next";

        private static string _current;

        internal static string Current
        {
            get
            {
                if (_current != null) return _current;
                string path = Path.Combine(Path.GetDirectoryName(ContentDb.Dir) ?? "", "modinfo.json");
                try { _current = ContentDb.Str(Json.Deserialize(File.ReadAllText(path)) as System.Collections.Generic.Dictionary<string, object>, "version", null); }
                catch (Exception e) { Log.Error($"modinfo.json: {e.Message}"); }
                return _current = _current ?? Baseline;
            }
        }

        internal static string Stamp
        {
            get
            {
                int n = Migrations.NextCount;
                return n > 0 ? Current + "+" + n : Current;
            }
        }

        internal static string Base(string v, out int applied)
        {
            applied = 0;
            v = v ?? Baseline;
            int i = v.IndexOf('+');
            if (i < 0) return v;
            int.TryParse(v.Substring(i + 1), out applied);
            return v.Substring(0, i);
        }

        internal static int Compare(string a, string b)
        {
            if (a == b) return 0;
            if (a == Next) return 1;
            if (b == Next) return -1;
            string[] x = Base(a, out int na).Split('.'), y = Base(b, out int nb).Split('.');
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int p = i < x.Length && int.TryParse(x[i], out int u) ? u : 0, q = i < y.Length && int.TryParse(y[i], out int v) ? v : 0;
                if (p != q) return p.CompareTo(q);
            }
            return na.CompareTo(nb);
        }

        internal static bool TooNew(string v) => v != null && Compare(v, Stamp) > 0;

        internal static string Newer(string a, string b) => a == null ? b : b == null ? a : Compare(a, b) >= 0 ? a : b;

        internal static string Older(string a, string b) => a == null ? b : b == null ? a : Compare(a, b) <= 0 ? a : b;
    }
}
