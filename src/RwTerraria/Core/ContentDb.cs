using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace RwTerraria.Core
{
    // 内容的唯一入口。目录结构与合并规则见 ContentLayers；读取失败只记日志并返回 null，调用方用代码默认值。
    internal static class ContentDb
    {
        private static string _dir;
        private static ContentLayers _layers;

        /// <summary>mod 目录下的 content/（插件 dll 在 plugins/ 里）。</summary>
        internal static string Dir
        {
            get
            {
                if (_dir != null) return _dir;
                string plugins = Path.GetDirectoryName(typeof(ContentDb).Assembly.Location) ?? "";
                return _dir = Path.Combine(Path.GetDirectoryName(plugins) ?? plugins, "content");
            }
        }

        internal static ContentLayers Layers => _layers ?? (_layers = new ContentLayers(Dir, s => Json.Deserialize(s), m => Log.Error(m))
        {
            Normalize = (rel, d) => ItemRefs.Normalize(rel, d, Items.ItemNames.Resolve, Items.ItemNames.Error),
        });

        internal static string PathOf(string rel) => Layers.PathOf(rel);

        internal static Dictionary<string, object> Read(string rel) => Layers.ReadFresh(rel);

        internal static Dictionary<string, Dictionary<string, object>> ReadAll(string relDir)
        {
            var r = new Dictionary<string, Dictionary<string, object>>();
            string dir = PathOf(relDir);
            if (!Directory.Exists(dir)) return r;
            foreach (string f in Directory.GetFiles(dir, "*.json"))
            {
                Dictionary<string, object> d = Read(relDir + "/" + Path.GetFileName(f));
                if (d != null) r[Path.GetFileNameWithoutExtension(f)] = d;
            }
            return r;
        }

        internal static Dictionary<string, object> Game => Layers.Game ?? new Dictionary<string, object>();
        internal static Dictionary<string, object> StageRaw(int n, string rel) => Layers.StageRaw(n, rel);
        internal static Dictionary<string, object> Layered(string rel, int stage) => Layers.Layered(rel, stage);

        internal static bool Has(Dictionary<string, object> d, string key) => d != null && d.TryGetValue(key, out object v) && v != null;
        internal static int Int(Dictionary<string, object> d, string key, int def) => Has(d, key) ? Convert.ToInt32(d[key], CultureInfo.InvariantCulture) : def;
        internal static float Float(Dictionary<string, object> d, string key, float def) => Has(d, key) ? Convert.ToSingle(d[key], CultureInfo.InvariantCulture) : def;
        internal static bool Bool(Dictionary<string, object> d, string key, bool def = false) => Has(d, key) ? Convert.ToBoolean(d[key]) : def;
        internal static string Str(Dictionary<string, object> d, string key, string def = null) => Has(d, key) ? Convert.ToString(d[key], CultureInfo.InvariantCulture) : def;
        internal static Dictionary<string, object> Obj(Dictionary<string, object> d, string key) => Has(d, key) ? d[key] as Dictionary<string, object> : null;
        internal static List<object> List(Dictionary<string, object> d, string key) => Has(d, key) && d[key] is List<object> l ? l : new List<object>();

        internal static int[] Ints(Dictionary<string, object> d, string key)
        {
            List<object> l = List(d, key);
            var r = new int[l.Count];
            for (int i = 0; i < l.Count; i++) r[i] = Convert.ToInt32(l[i], CultureInfo.InvariantCulture);
            return r;
        }

        internal static float[] Floats(Dictionary<string, object> d, string key)
        {
            List<object> l = List(d, key);
            var r = new float[l.Count];
            for (int i = 0; i < l.Count; i++) r[i] = Convert.ToSingle(l[i], CultureInfo.InvariantCulture);
            return r;
        }

        internal static string[] Strs(Dictionary<string, object> d, string key)
        {
            List<object> l = List(d, key);
            var r = new string[l.Count];
            for (int i = 0; i < l.Count; i++) r[i] = Convert.ToString(l[i], CultureInfo.InvariantCulture);
            return r;
        }
    }
}
