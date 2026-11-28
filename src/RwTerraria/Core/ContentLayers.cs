using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace RwTerraria.Core
{
    /// <summary>读 content/ 下各文件，怪物按区域覆盖逐键合并；结果有缓存，调用方只读。</summary>
    internal sealed class ContentLayers
    {
        private readonly string _root;
        private readonly Func<string, object> _parse;
        private readonly Action<string> _error;
        private readonly Dictionary<string, Dictionary<string, object>> _files = new Dictionary<string, Dictionary<string, object>>();
        private readonly Dictionary<string, Dictionary<string, object>> _merged = new Dictionary<string, Dictionary<string, object>>();

        internal Action<string, Dictionary<string, object>> Normalize = null;

        internal ContentLayers(string root, Func<string, object> parse, Action<string> error)
        {
            _root = root;
            _parse = parse;
            _error = error;
        }

        internal string PathOf(string rel) => Path.Combine(_root, rel.Replace('/', Path.DirectorySeparatorChar));

        internal Dictionary<string, object> ReadFresh(string rel)
        {
            string path = PathOf(rel);
            if (!File.Exists(path)) return null;
            try
            {
                if (_parse(File.ReadAllText(path)) is Dictionary<string, object> d)
                {
                    Normalize?.Invoke(rel, d);
                    return d;
                }
                _error($"content: {rel} is not a JSON object");
            }
            catch (Exception e) { _error($"content: {rel}: {e.Message}"); }
            return null;
        }

        private Dictionary<string, object> Raw(string rel)
        {
            if (!_files.TryGetValue(rel, out Dictionary<string, object> d)) _files[rel] = d = ReadFresh(rel);
            return d;
        }

        internal Dictionary<string, object> Game => Raw("game.json");

        /// <summary>顺序即图鉴里的区域顺序。</summary>
        internal List<string> RegionCodes() => Strings(Game, "regions");

        internal Dictionary<string, object> Region(string code) => Raw("regions/" + code + ".json");

        internal static string MonsterDir(string id) => "monsters/" + id;

        internal Dictionary<string, object> Monster(string id, string region)
        {
            Dictionary<string, object> b = Raw(MonsterDir(id) + "/monster.json");
            Dictionary<string, object> o = string.IsNullOrEmpty(region) ? null : Obj(Obj(b, "regions"), region);
            if (o == null) return b;
            string key = id + ":" + region;
            if (_merged.TryGetValue(key, out Dictionary<string, object> d)) return d;
            d = new Dictionary<string, object>();
            Merge(d, b);
            Merge(d, o);
            return _merged[key] = d;
        }

        internal List<string> MonsterIds()
        {
            var r = new List<string>();
            string dir = PathOf("monsters");
            if (Directory.Exists(dir))
                foreach (string f in Directory.GetDirectories(dir))
                    if (File.Exists(Path.Combine(f, "monster.json"))) r.Add(Path.GetFileName(f));
            r.Sort(StringComparer.Ordinal);
            return r;
        }

        internal Dictionary<string, object> Npc(string id) => Raw("npcs/" + id + ".json");

        internal List<string> BossIds() => MonsterIds().FindAll(id => File.Exists(PathOf(MonsterDir(id) + "/boss.json")));

        internal Dictionary<string, object> Boss(string id) => Raw(MonsterDir(id) + "/boss.json");

        internal static void Merge(Dictionary<string, object> dst, Dictionary<string, object> src)
        {
            if (src == null) return;
            foreach (KeyValuePair<string, object> kv in src)
            {
                if (kv.Value is Dictionary<string, object> sd)
                {
                    if (!(dst.TryGetValue(kv.Key, out object cur) && cur is Dictionary<string, object> dd)) dst[kv.Key] = dd = new Dictionary<string, object>();
                    Merge(dd, sd);
                }
                else dst[kv.Key] = Clone(kv.Value);
            }
        }

        private static string Text(object v) => v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);

        internal static object Clone(object v)
        {
            if (v is Dictionary<string, object> d)
            {
                var r = new Dictionary<string, object>(d.Count);
                foreach (KeyValuePair<string, object> kv in d) r[kv.Key] = Clone(kv.Value);
                return r;
            }
            if (v is List<object> l)
            {
                var r = new List<object>(l.Count);
                foreach (object o in l) r.Add(Clone(o));
                return r;
            }
            return v;
        }

        private static Dictionary<string, object> Obj(Dictionary<string, object> d, string key) =>
            d != null && d.TryGetValue(key, out object v) ? v as Dictionary<string, object> : null;

        private static List<string> Strings(Dictionary<string, object> d, string key)
        {
            var r = new List<string>();
            if (d != null && d.TryGetValue(key, out object v) && v is List<object> l)
                foreach (object o in l) r.Add(Text(o));
            return r;
        }
    }
}
