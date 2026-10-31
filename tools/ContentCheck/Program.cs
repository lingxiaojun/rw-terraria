using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Json.Schema;
using RwTerraria.Core;

// 不开游戏能查的内容问题：JSON 能解析、符合 schema/、引用存在、已发布的迁移段没改、物品名认得（本机有原版导出时）。
// 用法：dotnet run --project tools/ContentCheck [-- <仓库目录>]；有问题时每条一行“文件: 说明”，退出码 1。
internal static class Program
{
    private static string _repo, _content;
    private static readonly List<string> Problems = new List<string>();

    private static readonly (string pattern, string schema)[] Schemas =
    {
        (@"^base/monsters/[^/]+/monster\.json$", "monster"),
        (@"^base/bosses/[^/]+/boss\.json$", "boss"),
        (@"^stages/\d+/stage\.json$", "stage"),
        (@"^stages/\d+/regions/[^/]+\.json$", "region"),
        (@"^base/migrations\.json$", "migrations"),
        (@"^base/game\.json$", "game"),
        (@"^base/textures\.json$", "textures"),
        (@"^base/phenomena\.json$", "phenomena"),
        (@"^base/fishing\.json$", "fishing"),
        (@"^base/npcs/[^/]+\.json$", "npc"),
        (@"^base/dialogue/(fp|moon)\.json$", "oracle"),
        (@"^base/dialogue/(?!fp\.json$|moon\.json$)[^/]+\.json$", "dialogue"),
        (@"^base/items/(crates|hooks|whips|info|bait|mounts|recipes)\.json$", null),
        (@"^stages/\d+/npcs\.json$", "stage-npcs"),
        (@"^stages/\d+/fishing\.json$", "stage-fishing"),
        (@"^stages/\d+/monsters\.json$", "stage-monsters"),
        (@"^base/pools\.json$", "pools"),
        (@"^world/worldmap\.json$", "worldmap"),
    };

    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        _repo = Path.GetFullPath(args.Length > 0 ? args[0] : FindRepo());
        _content = Path.Combine(_repo, "content");
        var files = new SortedDictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (string f in Directory.GetFiles(_content, "*.json", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(_content, f).Replace('\\', '/');
            try { files[rel] = JsonNode.Parse(File.ReadAllText(f)); }
            catch (JsonException e) { Problem(rel, "JSON 解析失败：" + e.Message); }
        }
        CheckSchemas(files);
        CheckRefs(files);
        CheckImages(files);
        CheckMigrations(files);
        CheckItemNames(files);
        CheckStory(files);
        foreach (string p in Problems) Console.WriteLine(p);
        Console.WriteLine($"content check: {files.Count} files, {Problems.Count} problem(s)");
        return Problems.Count == 0 ? 0 : 1;
    }

    private static void Problem(string rel, string msg) => Problems.Add($"content/{rel}: {msg}");

    private static void CheckImages(SortedDictionary<string, JsonNode> files)
    {
        foreach (var file in files)
        {
            void Image(string reference)
            {
                if (reference == null || !reference.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return;
                string path = Path.GetFullPath(Path.Combine(_content, reference));
                if (!path.StartsWith(_content + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    Problem(file.Key, $"图片 '{reference}' 须位于 content 内");
                else if (!File.Exists(path)) Problem(file.Key, $"图片 '{reference}' 不存在");
            }
            void Walk(JsonNode node)
            {
                if (node is JsonObject obj)
                    foreach (var pair in obj)
                    {
                        if (pair.Key == "textures" && pair.Value is JsonObject textures)
                        {
                            foreach (var texture in textures)
                                if (!texture.Key.StartsWith("_") && texture.Value is JsonValue v && v.TryGetValue<string>(out var target)) Image(target);
                        }
                        else if (pair.Key == "sprite" && pair.Value is JsonValue value && value.TryGetValue<string>(out var sprite)) Image(sprite);
                        else Walk(pair.Value);
                    }
                else if (node is JsonArray array) foreach (var child in array) Walk(child);
            }
            if (file.Key == "base/textures.json" && file.Value is JsonObject global)
                foreach (var pair in global)
                    if (!pair.Key.StartsWith("_") && pair.Value is JsonValue v && v.TryGetValue<string>(out var target)) Image(target);
            Walk(file.Value);
        }
    }

    private static string FindRepo()
    {
        for (string d = Directory.GetCurrentDirectory(); d != null; d = Path.GetDirectoryName(d))
            if (Directory.Exists(Path.Combine(d, "content")) && Directory.Exists(Path.Combine(d, "schema"))) return d;
        throw new Exception("repo not found: run inside the repository or pass its path");
    }

    private static void CheckSchemas(SortedDictionary<string, JsonNode> files)
    {
        var options = new EvaluationOptions { OutputFormat = OutputFormat.Hierarchical };
        var loaded = new Dictionary<string, JsonSchema>();
        foreach (string f in Directory.GetFiles(Path.Combine(_repo, "schema"), "*.schema.json"))
        {
            JsonSchema s = JsonSchema.FromFile(f);
            options.SchemaRegistry.Register(s);
            loaded[Path.GetFileName(f).Replace(".schema.json", "")] = s;
        }
        foreach (var kv in files)
            foreach ((string pattern, string name) in Schemas)
            {
                Match m = Regex.Match(kv.Key, pattern);
                if (!m.Success) continue;
                // 名字为 null 时 schema 与文件同名
                string key = name ?? m.Groups[1].Value;
                if (!loaded.TryGetValue(key, out JsonSchema schema)) { Problem(kv.Key, $"缺 schema/{key}.schema.json"); continue; }
                Report(kv.Key, schema.Evaluate(kv.Value, options));
            }
        CheckBosses(files, loaded["boss"], options);
    }

    private static void CheckBosses(SortedDictionary<string, JsonNode> files, JsonSchema schema, EvaluationOptions options)
    {
        var layers = new ContentLayers(_content, s => Plain(JsonNode.Parse(s)), Problems.Add);
        var ids = new HashSet<string>(layers.BossIds());
        foreach (string id in ids)
        {
            string rel = ContentLayers.BossDir(id) + "/boss.json";
            if (!files.TryGetValue(rel, out JsonNode d) || !schema.Evaluate(d, options).IsValid || d is not JsonObject b) continue;
            if ((string)b["id"] != id) Problem(rel, "id 与目录名不同");
            if (int.TryParse(b["stage"]?.ToString(), out int first) && first > layers.MaxStage) Problem(rel, "stage 超出已定义阶段");
            string monster = (string)b["monster"] ?? id;
            if (!files.ContainsKey(ContentLayers.MonsterDir(monster) + "/monster.json")) Problem(rel, $"本体的怪 '{monster}' 不存在");
            if ((string)b["kind"] == "main" && int.TryParse(b["stage"]?.ToString(), out int intro) && int.TryParse(b["capAfter"]?.ToString(), out int cap) && cap != intro + 1)
                Problem(rel, $"capAfter {cap} 与出场阶段 {intro} 不一致（期望 {intro + 1}）");
        }
    }

    // 只沿不通过的节点往下找：oneOf 里落选的分支在通过的父节点下，不报
    private static void Report(string rel, EvaluationResults r)
    {
        if (r.IsValid) return;
        if (r.Errors != null)
            foreach (var e in r.Errors) Problem(rel, $"{r.InstanceLocation} {e.Value}");
        if (r.HasDetails)
            foreach (EvaluationResults d in r.Details) Report(rel, d);
    }

    private static void CheckRefs(SortedDictionary<string, JsonNode> files)
    {
        var regions = new HashSet<string>();
        foreach (var kv in files)
        {
            Match m = Regex.Match(kv.Key, @"^stages/\d+/regions/([^/]+)\.json$");
            if (m.Success) regions.Add(m.Groups[1].Value);
            if (Regex.IsMatch(kv.Key, @"^stages/\d+/stage\.json$") && kv.Value?["regions"] is JsonArray rs)
                foreach (JsonNode r in rs) regions.Add((string)r);
        }
        var lang = new Dictionary<string, HashSet<string>>();
        foreach (string l in new[] { "Chinese", "English" })
        {
            lang[l] = new HashSet<string>();
            foreach (var kv in files)
                if (kv.Key.StartsWith($"base/lang/{l}/") && kv.Value is JsonObject o) lang[l].UnionWith(o.Select(p => p.Key));
        }
        foreach (var kv in files)
        {
            Match mon = Regex.Match(kv.Key, @"^base/monsters/([^/]+)/monster\.json$");
            if (mon.Success && kv.Value?["bestiary"] is JsonObject best)
            {
                string region = (string)best["region"];
                if (region != null && !regions.Contains(region)) Problem(kv.Key, $"bestiary.region '{region}' 不是已知区域");
                foreach (string l in lang.Keys)
                    if (!lang[l].Contains("monster." + mon.Groups[1].Value)) Problem(kv.Key, $"进了图鉴但 lang/{l} 没有 monster.{mon.Groups[1].Value}");
            }
        }
    }

    // 剧情线与状态在对话文件的 states 里声明；条件、动作、时间戳（cyclesSince、stamp）引用的都要声明过。NPC 的 once 行要有名字可记。
    private static void CheckStory(SortedDictionary<string, JsonNode> files)
    {
        var states = new Dictionary<string, HashSet<string>>();
        foreach (var kv in files)
            if (kv.Key.StartsWith("base/dialogue/") && kv.Value?["states"] is JsonObject declared)
                foreach (var line in declared)
                    if (!states.TryAdd(line.Key, line.Value is JsonArray a ? a.Select(v => (string)v).ToHashSet() : new HashSet<string>()))
                        Problem(kv.Key, $"剧情线 '{line.Key}' 重复声明");
        foreach (var kv in files)
        {
            void State(string line, string state)
            {
                if (!states.TryGetValue(line, out HashSet<string> known)) Problem(kv.Key, $"剧情线 '{line}' 没有声明");
                else if (state != null && !known.Contains(state)) Problem(kv.Key, $"'{state}' 不是剧情线 '{line}' 的状态");
            }
            void Walk(JsonNode node)
            {
                if (node is JsonArray array) { foreach (JsonNode child in array) Walk(child); return; }
                if (node is not JsonObject obj) return;
                if (obj["state"] is JsonValue action && obj["to"] is JsonValue to) State((string)action, (string)to);
                foreach (string key in new[] { "state", "reached" })
                    if (obj[key] is JsonObject cond)
                        foreach (var c in cond)
                            if (c.Value is JsonArray any) foreach (JsonNode v in any) State(c.Key, (string)v);
                            else State(c.Key, (string)c.Value);
                void Stamp(string name)
                {
                    int dot = name.LastIndexOf('.');
                    if (dot < 0) Problem(kv.Key, $"时间戳 '{name}' 应为 <线>.<状态> 或 npc.<id>");
                    else if (name[..dot] != "npc") State(name[..dot], name[(dot + 1)..]);
                }
                if (obj["cyclesSince"] is JsonObject since) foreach (var c in since) Stamp(c.Key);
                if (obj["stamp"] is JsonValue stamp) Stamp((string)stamp);
                if (obj["once"] is JsonValue once && once.GetValue<bool>() && obj["id"] == null && obj["say"] is not JsonValue)
                    Problem(kv.Key, "once 行的 say 不是本地化键时要写 id");
                foreach (var pair in obj) if (!pair.Key.StartsWith("_")) Walk(pair.Value);
            }
            Walk(kv.Value);
        }
    }

    // 已发布的段只追加不改：与最新的 v* tag 比，每个已发布的段逐值相同
    private static void CheckMigrations(SortedDictionary<string, JsonNode> files)
    {
        const string rel = "base/migrations.json";
        string tag = Git("describe", "--tags", "--abbrev=0", "--match", "v*");
        if (string.IsNullOrEmpty(tag)) { Console.WriteLine("migrations: no v* tag, skipped"); return; }
        string old = Git("show", $"{tag}:content/{rel}");
        if (old == null || !(JsonNode.Parse(old) is JsonObject published)) { Problem(rel, $"读不到 {tag} 的迁移表"); return; }
        files.TryGetValue(rel, out JsonNode now);
        foreach (var kv in published)
        {
            if (kv.Key == "next" || kv.Key.StartsWith("_")) continue;
            if (!JsonNode.DeepEquals(kv.Value, now?[kv.Key])) Problem(rel, $"已发布的段 {kv.Key} 与 {tag} 不同（已发布的段只能追加到 next，不能改）");
        }
    }

    private static string Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add("-C");
        psi.ArgumentList.Add(_repo);
        foreach (string a in args) psi.ArgumentList.Add(a);
        try
        {
            using Process p = Process.Start(psi);
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode == 0 ? output.Trim() : null;
        }
        catch (Exception) { return null; }
    }

    // 泰拉物品名要本机的原版数据导出（游戏首次运行时生成），找不到就跳过；rw: 名取自 RwItems/CritterItems 的 Keys
    private static void CheckItemNames(SortedDictionary<string, JsonNode> files)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Videocult", "Rain World", "rwterraria");
        string dump = Directory.Exists(dir) ? Directory.GetFiles(dir, "vanilla-*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        if (dump == null) { Console.WriteLine("item names: no vanilla export on this machine, skipped"); return; }
        var names = new HashSet<string>(StringComparer.Ordinal);
        using (JsonDocument d = JsonDocument.Parse(File.ReadAllText(dump)))
            foreach (JsonElement e in d.RootElement.GetProperty("items").EnumerateArray())
                if (e.TryGetProperty("name", out JsonElement n)) names.Add(n.GetString());
        foreach (string cs in new[] { "RwItems.cs", "CritterItems.cs" })
            foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(_repo, "src", "RwTerraria", "Items", cs)), @"\[""(\w+)""\]\s*="))
                names.Add("rw:" + m.Groups[1].Value);
        foreach (var kv in files)
            if (Plain(kv.Value) is Dictionary<string, object> root)
                ItemRefs.Normalize(kv.Key, root, s => names.Contains(s) ? 0 : (int?)null, msg => Problems.Add("content/" + msg));
    }

    /// <summary>转成游戏里 Json.Deserialize 的形状（对象、列表、long、double、string、bool、null）。</summary>
    private static object Plain(JsonNode n)
    {
        switch (n)
        {
            case null: return null;
            case JsonObject o: return o.ToDictionary(p => p.Key, p => Plain(p.Value));
            case JsonArray a: return a.Select(Plain).ToList();
        }
        JsonElement e = n.GetValue<JsonElement>();
        switch (e.ValueKind)
        {
            case JsonValueKind.String: return e.GetString();
            case JsonValueKind.Number: return e.TryGetInt64(out long l) ? l : (object)e.GetDouble();
            case JsonValueKind.True: return true;
            case JsonValueKind.False: return false;
            default: return null;
        }
    }
}
