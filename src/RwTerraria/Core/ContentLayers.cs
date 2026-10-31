using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace RwTerraria.Core
{
    /// <summary>
    /// 分层内容：base/ 为全局默认，stages/&lt;n&gt;/ 按阶段号升序叠加，阶段 n 取 base 与 1..n 各层的合并。
    /// 合并：对象逐键递归，其余值（含数组）整体替换；"键+" 把条目追加到继承来的数组（条目带 "before": 标识时插到该条目之前），
    /// "键-" 按标识删除继承来的条目。条目标识依次取 item、tile、id、bossDrops。
    /// 游戏与离线工具共用本文件；返回的合并结果有缓存，调用方只读。
    /// </summary>
    internal sealed class ContentLayers
    {
        private static readonly string[] KeyFields = { "item", "tile", "id", "bossDrops" };

        private readonly string _root;
        private readonly Func<string, object> _parse;
        private readonly Action<string> _error;
        private readonly Dictionary<string, Dictionary<string, object>> _files = new Dictionary<string, Dictionary<string, object>>();
        private readonly Dictionary<string, Dictionary<string, object>> _merged = new Dictionary<string, Dictionary<string, object>>();
        private int[] _stages;

        /// <summary>每个文件解析后调用（游戏里把物品名换成编号）；不设则原样。</summary>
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

        internal int[] Stages
        {
            get
            {
                if (_stages != null) return _stages;
                var l = new List<int>();
                string dir = PathOf("stages");
                if (Directory.Exists(dir))
                    foreach (string d in Directory.GetDirectories(dir))
                        if (int.TryParse(Path.GetFileName(d), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 0) l.Add(n);
                l.Sort();
                return _stages = l.ToArray();
            }
        }

        internal static string StageDir(int n) => "stages/" + n.ToString(CultureInfo.InvariantCulture);

        internal Dictionary<string, object> StageRaw(int n, string rel) => Raw(StageDir(n) + "/" + rel);

        internal Dictionary<string, object> Game => Raw("base/game.json");
        internal int DefaultTier => Int(Game, "defaultTier", 6);
        internal int MaxCap => Math.Min(10, Math.Max(1, Int(Game, "maxCap", 10)));
        internal int MaxStage => Stages.Length > 0 ? Stages[Stages.Length - 1] : Math.Max(1, Int(Game, "maxStage", 6));

        /// <summary>base/rel 叠加 stages/1..stage/rel；都不存在时为空对象。</summary>
        internal Dictionary<string, object> Layered(string rel, int stage)
        {
            string key = rel + "@" + stage.ToString(CultureInfo.InvariantCulture);
            if (_merged.TryGetValue(key, out Dictionary<string, object> d)) return d;
            d = new Dictionary<string, object>();
            Merge(d, Raw("base/" + rel));
            foreach (int n in Stages)
                if (n <= stage) Merge(d, StageRaw(n, rel));
            return _merged[key] = d;
        }

        /// <summary>stage.json 的 regions 列出该区域的阶段；都没列时为 defaultTier。</summary>
        internal int RegionTier(string code)
        {
            foreach (int n in Stages)
                if (Strings(StageRaw(n, "stage.json"), "regions").Contains(code ?? "")) return n;
            return DefaultTier;
        }

        internal List<string> RegionCodes()
        {
            var r = new List<string>();
            foreach (int n in Stages)
                foreach (string c in Strings(StageRaw(n, "stage.json"), "regions"))
                    if (!r.Contains(c)) r.Add(c);
            return r;
        }

        /// <summary>stage.json 的 gates（{区域: [门]}）：经这些门进入该区域需要本阶段；没列出时为区域阶段。</summary>
        internal int EntryTier(string region, string gate)
        {
            foreach (int n in Stages)
                if (Strings(Obj(StageRaw(n, "stage.json"), "gates"), region ?? "").Contains(gate ?? "")) return n;
            return RegionTier(region);
        }

        /// <summary>区域从它的阶段起存在：低于该阶段时按该阶段取。</summary>
        internal Dictionary<string, object> Region(string code, int stage)
        {
            string key = "region:" + code + "@" + stage;
            if (_merged.TryGetValue(key, out Dictionary<string, object> cached)) return cached;
            var d = Layered("regions/" + code + ".json", Math.Max(stage, RegionTier(code)));
            var hard = Obj(Game, "hardmodeOres");
            if (stage >= MaxStage && Strings(hard, "regions").Contains(code))
            {
                d = (Dictionary<string, object>)Clone(d);
                var ores = d.TryGetValue("ores", out object current) && current is List<object> l ? l : new List<object>();
                d["ores"] = ores;
                double weight = 0, hardWeight = 0;
                double Weight(object o)
                {
                    var entry = (Dictionary<string, object>)o;
                    return entry.TryGetValue("weight", out object w) ? Convert.ToDouble(w, CultureInfo.InvariantCulture) : 1;
                }
                foreach (object ore in ores) weight += Weight(ore);
                var additions = (List<object>)Clone(hard["ores"]);
                foreach (object ore in additions) hardWeight += Weight(ore);
                double share = Convert.ToDouble(hard["share"], CultureInfo.InvariantCulture);
                if (weight == 0)
                {
                    d["oreVeinSpacing"] = Int(hard, "oreVeinSpacing", 330);
                    d["oreVeinChance"] = share;
                }
                else
                    foreach (object ore in additions)
                        ((Dictionary<string, object>)ore)["weight"] = Weight(ore) * weight * share / ((1 - share) * hardWeight);
                ores.AddRange(additions);
            }
            return _merged[key] = d;
        }

        internal static string MonsterDir(string id) => "base/monsters/" + id;

        /// <summary>base/monsters/id/monster.json，再叠 1..stage 各层 monsters.json 的 "default"，最后叠该区域的；都没有为 null。</summary>
        internal Dictionary<string, object> Monster(string id, int stage, string region)
        {
            string key = "monster:" + id + "@" + stage.ToString(CultureInfo.InvariantCulture) + ":" + region;
            if (_merged.TryGetValue(key, out Dictionary<string, object> d)) return d;
            Dictionary<string, object> b = Raw(MonsterDir(id) + "/monster.json");
            bool any = b != null;
            d = new Dictionary<string, object>();
            Merge(d, b);
            foreach (string layer in new[] { "default", region })
            {
                if (string.IsNullOrEmpty(layer)) continue;
                foreach (int n in Stages)
                {
                    if (n > stage) break;
                    Dictionary<string, object> o = Obj(Obj(StageRaw(n, "monsters.json"), layer), id);
                    if (o == null) continue;
                    Merge(d, o);
                    any = true;
                }
            }
            return _merged[key] = any ? d : null;
        }

        /// <summary>base/monsters/ 下的目录与各层 monsters.json 里出现过的怪 id，按序号排序。</summary>
        internal List<string> MonsterIds()
        {
            var r = new List<string>();
            string dir = PathOf("base/monsters");
            if (Directory.Exists(dir))
                foreach (string f in Directory.GetDirectories(dir))
                    if (File.Exists(Path.Combine(f, "monster.json"))) r.Add(Path.GetFileName(f));
            foreach (int n in Stages)
            {
                Dictionary<string, object> c = StageRaw(n, "monsters.json");
                if (c == null) continue;
                foreach (object layer in c.Values)
                    if (layer is Dictionary<string, object> l)
                        foreach (string t in l.Keys) if (!r.Contains(t)) r.Add(t);
            }
            r.Sort(StringComparer.Ordinal);
            return r;
        }

        /// <summary>base/npcs/id.json 叠 1..stage 各层 npcs.json 里的同名对象；base 不存在为 null。</summary>
        internal Dictionary<string, object> Npc(string id, int stage)
        {
            string key = "npc:" + id + "@" + stage.ToString(CultureInfo.InvariantCulture);
            if (_merged.TryGetValue(key, out Dictionary<string, object> d)) return d;
            Dictionary<string, object> b = Raw("base/npcs/" + id + ".json");
            if (b == null) return null;
            d = new Dictionary<string, object>();
            Merge(d, b);
            foreach (int n in Stages)
                if (n <= stage) Merge(d, Obj(StageRaw(n, "npcs.json"), id));
            return _merged[key] = d;
        }

        /// <summary>npcs.json 的 moveIn 最早列出它的阶段；没列出为 0。</summary>
        internal int MoveInStage(string id)
        {
            foreach (int n in Stages)
                if (Strings(StageRaw(n, "npcs.json"), "moveIn").Contains(id)) return n;
            return 0;
        }

        internal static string BossDir(string id) => "base/bosses/" + id;

        internal List<string> BossIds()
        {
            var r = new List<string>();
            string dir = PathOf("base/bosses");
            if (Directory.Exists(dir))
                foreach (string d in Directory.GetDirectories(dir))
                    if (File.Exists(Path.Combine(d, "boss.json"))) r.Add(Path.GetFileName(d));
            r.Sort(StringComparer.Ordinal);
            return r;
        }

        internal Dictionary<string, object> Boss(string id) => Raw(BossDir(id) + "/boss.json");

        internal static void Merge(Dictionary<string, object> dst, Dictionary<string, object> src)
        {
            if (src == null) return;
            foreach (KeyValuePair<string, object> kv in src)
            {
                string k = kv.Key;
                char op = k.Length > 1 ? k[k.Length - 1] : ' ';
                if (op == '+' || op == '-')
                {
                    string name = k.Substring(0, k.Length - 1);
                    List<object> list = dst.TryGetValue(name, out object cur) && cur is List<object> l ? l : new List<object>();
                    dst[name] = list;
                    if (!(kv.Value is List<object> items)) continue;
                    if (op == '+')
                        foreach (object e in items) Insert(list, Clone(e));
                    else
                    {
                        var drop = new HashSet<string>();
                        foreach (object e in items) drop.Add(KeyOf(e));
                        list.RemoveAll(e => drop.Contains(KeyOf(e)));
                    }
                    continue;
                }
                if (kv.Value is Dictionary<string, object> sd)
                {
                    if (!(dst.TryGetValue(k, out object cur) && cur is Dictionary<string, object> dd)) dst[k] = dd = new Dictionary<string, object>();
                    Merge(dd, sd);
                }
                else dst[k] = Clone(kv.Value);
            }
        }

        private static void Insert(List<object> list, object e)
        {
            if (e is Dictionary<string, object> d && d.TryGetValue("before", out object b))
            {
                d.Remove("before");
                string target = Text(b);
                int i = list.FindIndex(x => KeyOf(x) == target);
                if (i >= 0) { list.Insert(i, e); return; }
            }
            list.Add(e);
        }

        internal static string KeyOf(object e)
        {
            if (e is Dictionary<string, object> d)
            {
                foreach (string f in KeyFields)
                    if (d.TryGetValue(f, out object v) && v != null) return Text(v);
                return null;
            }
            return Text(e);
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

        private static int Int(Dictionary<string, object> d, string key, int def) =>
            d != null && d.TryGetValue(key, out object v) && v != null ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : def;

        private static List<string> Strings(Dictionary<string, object> d, string key)
        {
            var r = new List<string>();
            if (d != null && d.TryGetValue(key, out object v) && v is List<object> l)
                foreach (object o in l) r.Add(Text(o));
            return r;
        }
    }
}
