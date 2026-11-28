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
        (@"^monsters/[^/]+/monster\.json$", "monster"),
        (@"^monsters/[^/]+/boss\.json$", "boss"),
        (@"^regions/[^/]+\.json$", "region"),
        (@"^migrations\.json$", "migrations"),
        (@"^game\.json$", "game"),
        (@"^textures\.json$", "textures"),
        (@"^phenomena\.json$", "phenomena"),
        (@"^fishing\.json$", "fishing"),
        (@"^npcs/[^/]+\.json$", "npc"),
        (@"^dialogue/(fp|moon)\.json$", "oracle"),
        (@"^dialogue/echo\.json$", "echo"),
        (@"^dialogue/death\.json$", "death"),
        (@"^items/items\.json$", "items"),
        (@"^items/(crates|hooks|whips|info|recipes)\.json$", null),
        (@"^worldmap\.json$", "worldmap"),
        (@"^city/[^/]+\.json$", "city"),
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
        CheckItemConsts(files);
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
            if (file.Key == "textures.json" && file.Value is JsonObject global)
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
                string key = name ?? m.Groups[1].Value;
                if (!loaded.TryGetValue(key, out JsonSchema schema)) { Problem(kv.Key, $"缺 schema/{key}.schema.json"); continue; }
                Report(kv.Key, schema.Evaluate(kv.Value, options));
            }
    }

    // 只沿不通过的节点找：oneOf 落选的分支在通过的父节点下，不报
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
            Match m = Regex.Match(kv.Key, @"^regions/([^/]+)\.json$");
            if (m.Success) regions.Add(m.Groups[1].Value);
            if (kv.Key == "game.json" && kv.Value?["regions"] is JsonArray rs)
                foreach (JsonNode r in rs) regions.Add((string)r);
        }
        var lang = new Dictionary<string, HashSet<string>>();
        foreach (string l in new[] { "Chinese", "English" })
        {
            lang[l] = new HashSet<string>();
            foreach (var kv in files)
                if (kv.Key.StartsWith($"lang/{l}/") && kv.Value is JsonObject o) lang[l].UnionWith(o.Select(p => p.Key));
        }
        foreach (var kv in files)
        {
            Match mon = Regex.Match(kv.Key, @"^monsters/([^/]+)/monster\.json$");
            if (mon.Success && kv.Value?["bestiary"] is JsonObject best)
            {
                string region = (string)best["region"];
                if (region != null && !regions.Contains(region)) Problem(kv.Key, $"bestiary.region '{region}' 不是已知区域");
                foreach (string l in lang.Keys)
                    if (!lang[l].Contains("monster." + mon.Groups[1].Value)) Problem(kv.Key, $"进了图鉴但 lang/{l} 没有 monster.{mon.Groups[1].Value}");
            }
        }
    }

    // 条件、动作、时间戳引用的剧情状态都要在对话文件的 states 里声明；NPC 的 once 行要有名字。
    private static void CheckStory(SortedDictionary<string, JsonNode> files)
    {
        var states = new Dictionary<string, HashSet<string>>();
        foreach (var kv in files)
            if (kv.Key.StartsWith("dialogue/") && kv.Value?["states"] is JsonObject declared)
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

    // 已发布的迁移段只追加不改：与最新的 v* tag 逐值比
    private static void CheckMigrations(SortedDictionary<string, JsonNode> files)
    {
        const string rel = "migrations.json";
        string tag = Git("describe", "--tags", "--abbrev=0", "--match", "v*");
        if (string.IsNullOrEmpty(tag)) { Console.WriteLine("migrations: no v* tag, skipped"); return; }
        // v0.0.1 及更早的 tag 里内容还在 content/base/ 下
        string old = Git("show", $"{tag}:content/{rel}") ?? Git("show", $"{tag}:content/base/{rel}");
        if (old == null || !(JsonNode.Parse(old) is JsonObject published)) { Problem(rel, $"读不到 {tag} 的迁移表"); return; }
        files.TryGetValue(rel, out JsonNode now);
        foreach (var kv in published)
        {
            if (kv.Key == "next" || kv.Key.StartsWith("_") || kv.Value is JsonArray { Count: 0 } && now?[kv.Key] == null) continue;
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

    // 要本机的原版数据导出（游戏首次运行时生成），找不到就跳过
    private static void CheckItemNames(SortedDictionary<string, JsonNode> files)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", "Videocult", "Rain World", "rwterraria");
        string dump = Directory.Exists(dir) ? Directory.GetFiles(dir, "vanilla-*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        if (dump == null) { Console.WriteLine("item names: no vanilla export on this machine, skipped"); return; }
        var names = new HashSet<string>(StringComparer.Ordinal);
        using (JsonDocument d = JsonDocument.Parse(File.ReadAllText(dump)))
            foreach (JsonElement e in d.RootElement.GetProperty("items").EnumerateArray())
                if (e.TryGetProperty("name", out JsonElement n)) names.Add(n.GetString());
        if (files.TryGetValue("items/items.json", out JsonNode items) && items?["items"] is JsonObject rw)
            foreach (var kv in rw) names.Add("rw:" + kv.Key);
        foreach (var kv in files)
            if (Plain(kv.Value) is Dictionary<string, object> root)
                ItemRefs.Normalize(kv.Key, root, s => names.Contains(s) ? 0 : (int?)null, msg => Problems.Add("content/" + msg));
    }

    // RwItems.cs 里按物品名写的编号常量要与 items.json 一致
    private static void CheckItemConsts(SortedDictionary<string, JsonNode> files)
    {
        const string src = "src/RwTerraria/Items/RwItems.cs";
        if (!(files.TryGetValue("items/items.json", out JsonNode items) && items?["items"] is JsonObject rw)) return;
        var nameOf = new Dictionary<long, string>();
        foreach (var kv in rw) if (kv.Value?["id"] is JsonValue v) nameOf[v.GetValue<long>()] = kv.Key;
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(_repo, src)), @"\b([A-Z]\w*)\s*=\s*(1\d{5})\b"))
        {
            string name = m.Groups[1].Value;
            long id = long.Parse(m.Groups[2].Value);
            long? want = rw[name]?["id"]?.GetValue<long>();
            if (want != null && want != id) Problems.Add($"{src}: {name} = {id}，items.json 里是 {want}");
            else if (want == null && name != "FirstId" && nameOf.TryGetValue(id, out string other)) Problems.Add($"{src}: {name} = {id}，items.json 里这个编号是 {other}");
        }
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
