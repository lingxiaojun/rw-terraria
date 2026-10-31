using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RwTerraria.Core;

// 用法：ContentWiki <仓库目录> --rw <雨世界目录> --out <输出目录>；退出码 3 表示配方未经审计（网页照常写出）
// 按游戏同样的分层规则（ContentLayers）离线汇总 content，配上本机泰拉的名字与图标、雨世界的原生刷怪表、
// 和最近一次游戏内配方审计，写出 data.js、网页和图标缓存。
static class Program
{
    static string Repo, Out;
    /// <summary>与当前部署匹配的配方审计；没有或指纹不符则为 null。</summary>
    static Dictionary<string, object> Audit;
    static ContentLayers L;
    static readonly List<string> Problems = new List<string>();
    static readonly HashSet<int> Used = new HashSet<int>();
    static Dictionary<string, object> LangZh, LangEn;
    static readonly Dictionary<string, int> RwKeys = new Dictionary<string, int>(StringComparer.Ordinal);
    /// <summary>自定义物品的类别与数值（配方审计里导出，键同原版）；没有审计则空。</summary>
    static readonly Dictionary<int, Dictionary<string, object>> RwDefs = new Dictionary<int, Dictionary<string, object>>();
    /// <summary>抓钩物品编号（hooks.json 里列出的，含原版与自定义）：归为工具。</summary>
    static readonly HashSet<int> HookIds = new HashSet<int>();

    static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception e) { Console.Error.WriteLine(e.GetType().FullName + ": " + e.Message + Environment.NewLine + e.StackTrace); return 1; }
    }

    static int Run(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Repo = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
        string rw = null, outDir = null;
        for (int i = 1; i + 1 < args.Length; i++)
        {
            if (args[i] == "--rw") rw = args[i + 1];
            if (args[i] == "--out") outDir = args[i + 1];
        }
        if (outDir == null) { Console.Error.WriteLine("usage: ContentWiki <仓库目录> --rw <雨世界目录> --out <输出目录>"); return 1; }
        Out = Path.GetFullPath(outDir);
        string content = Path.Combine(Repo, "content");
        if (!File.Exists(Path.Combine(content, "base", "game.json"))) { Console.Error.WriteLine("no content/base/game.json under " + Repo); return 1; }

        Terraria.Load();
        Vanilla.Load();
        RainWorld.Load(rw);
        LoadRwKeys();
        LangZh = Lang("Chinese");
        LangEn = Lang("English");

        L = new ContentLayers(content, Json.Parse, Problems.Add);
        L.Normalize = (rel, d) => ItemRefs.Normalize(rel, d, ResolveItem, Problems.Add);

        Audit = LoadAudit(rw);
        LoadRwDefs();
        LoadHooks();
        var data = new Dictionary<string, object>();
        data["settings"] = Settings();
        data["regions"] = Regions();
        data["monsters"] = Monsters();
        data["bosses"] = Bosses();
        data["npcs"] = Npcs();
        data["pools"] = Pools();
        data["fishing"] = Fishing();
        data["crates"] = Crates();
        data["recipes"] = Recipes();
        data["hooks"] = Hooks();
        data["items"] = Items();
        data["meta"] = Meta();

        Directory.CreateDirectory(Out);
        File.WriteAllText(Path.Combine(Out, "data.js"), "window.WIKI = " + Json.Write(data) + ";\n", new UTF8Encoding(false));
        string web = Path.Combine(Repo, "tools", "ContentWiki", "web");
        foreach (string f in Directory.GetFiles(web)) File.Copy(f, Path.Combine(Out, Path.GetFileName(f)), true);
        foreach (string p in Problems.Distinct()) Console.WriteLine("warning: " + p);
        Console.WriteLine("wiki: " + Path.Combine(Out, "index.html"));
        if (Audit != null) return 0;
        Console.WriteLine("recipes: 没有与当前部署对应的 local/recipes.json，配方沿用原版全量数据");
        return 3;
    }


    static object Get(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out object v) ? v : null;
    static Dictionary<string, object> Obj(Dictionary<string, object> d, string k) => Get(d, k) as Dictionary<string, object>;
    static List<object> List(Dictionary<string, object> d, string k) => Get(d, k) as List<object> ?? new List<object>();
    static List<string> Strs(Dictionary<string, object> d, string k) => List(d, k).Select(x => Convert.ToString(x, CultureInfo.InvariantCulture)).ToList();
    static int Int(object v, int def = 0) => v is long || v is int || v is double ? Convert.ToInt32(v) : int.TryParse(v as string, out int n) ? n : def;
    static string S(int n) => n.ToString(CultureInfo.InvariantCulture);

    static Dictionary<string, object> Lang(string language)
    {
        var r = new Dictionary<string, object>();
        string dir = Path.Combine(Repo, "content", "base", "lang", language);
        if (Directory.Exists(dir))
            foreach (string f in Directory.GetFiles(dir, "*.json"))
                if (Json.Parse(File.ReadAllText(f)) is Dictionary<string, object> d)
                    foreach (KeyValuePair<string, object> kv in d) r[kv.Key] = kv.Value;
        return r;
    }

    static string Text(string key, bool zh) => Get(zh ? LangZh : LangEn, key) as string ?? (zh ? Get(LangEn, key) as string : null);

    // 自定义物品的 rw:<名> 写在代码里（RwItems.Keys、CritterItems.Keys），按源码读出
    static void LoadRwKeys()
    {
        foreach (string f in new[] { "Items/RwItems.cs", "Items/CritterItems.cs" })
        {
            string src = File.ReadAllText(Path.Combine(Repo, "src", "RwTerraria", f));
            var consts = new Dictionary<string, int>();
            foreach (Match m in Regex.Matches(src, @"\b(\w+)\s*=\s*(\d{6})\b")) consts[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            Match keys = Regex.Match(src, @"Dictionary<string, int> Keys = new Dictionary<string, int>\s*\{(.*?)\};", RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(keys.Groups[1].Value, @"\[""(\w+)""\]\s*=\s*(\w+)"))
                if (consts.TryGetValue(m.Groups[2].Value, out int id)) RwKeys["rw:" + m.Groups[1].Value] = id;
        }
    }

    static int? ResolveItem(string name)
    {
        if (RwKeys.TryGetValue(name, out int r)) return r;
        if (Vanilla.ByName.TryGetValue(name, out int v)) return v;
        return Vanilla.Items.Count == 0 && !name.StartsWith("rw:") ? 0 : (int?)null;
    }

    static void LoadRwDefs()
    {
        foreach (object o in List(Audit, "rwItems"))
            if (o is Dictionary<string, object> d && Get(d, "id") is long id) RwDefs[(int)id] = d;
    }

    // hooks.json 的键解析成编号；只用来认出抓钩类并显示抓取参数
    static Dictionary<string, object> RawHooks;
    static void LoadHooks()
    {
        RawHooks = Json.Parse(File.ReadAllText(Path.Combine(Repo, "content", "base", "items", "hooks.json"))) as Dictionary<string, object>;
        foreach (string key in (RawHooks ?? new Dictionary<string, object>()).Keys)
            if (ResolveItem(key) is int id && id > 0) HookIds.Add(id);
    }

    static Dictionary<string, object> Hooks()
    {
        var r = new Dictionary<string, object>();
        foreach (KeyValuePair<string, object> kv in RawHooks ?? new Dictionary<string, object>())
            if (ResolveItem(kv.Key) is int id && id > 0 && kv.Value is Dictionary<string, object> h)
            {
                Used.Add(id);
                r[S(id)] = new Dictionary<string, object>
                {
                    ["reach"] = Get(h, "reach"), ["retract"] = Get(h, "retract"), ["pull"] = Get(h, "pull"),
                    ["maxFlying"] = Get(h, "maxFlying"), ["maxOut"] = Get(h, "maxOut"), ["maxLatched"] = Get(h, "maxLatched"),
                };
            }
        return r;
    }

    static void Collect(object v, string key = null)
    {
        switch (v)
        {
            case Dictionary<string, object> d:
                foreach (KeyValuePair<string, object> kv in d)
                {
                    string k = kv.Key.TrimEnd('+', '-');
                    if (k == "item" || k == "alt" || k == "bag" || k == "potion" || k == "give" || k == "summonItem" || k == "hard")
                    {
                        if (kv.Value is long n) Used.Add((int)n);
                    }
                    else Collect(kv.Value, k);
                }
                break;
            case List<object> l:
                bool items = key == "items" || key == "oneOf" || key == "melee" || key == "ranged" || key == "magic" || key == "summon" || key == "shop";
                foreach (object o in l)
                {
                    if (items && o is long n) Used.Add((int)n);
                    else Collect(o, key);
                }
                break;
        }
    }


    static Dictionary<string, object> Settings()
    {
        Dictionary<string, object> g = L.Game;
        var stages = new List<object>();
        foreach (int n in L.Stages)
        {
            Dictionary<string, object> st = L.StageRaw(n, "stage.json");
            stages.Add(new Dictionary<string, object>
            {
                ["n"] = n, ["regions"] = Strs(st, "regions"), ["lineage"] = Strs(st, "lineageMax"),
                ["moveIn"] = Strs(L.StageRaw(n, "npcs.json"), "moveIn"), ["fishing"] = Strs(L.StageRaw(n, "fishing.json"), "modes"),
            });
        }
        Collect(Get(g, "hive"));
        return new Dictionary<string, object>
        {
            ["maxStage"] = L.MaxStage, ["maxCap"] = L.MaxCap, ["defaultTier"] = L.DefaultTier, ["growth"] = Get(g, "growth"), ["growthSteps"] = Get(g, "growthSteps"),
            ["difficulty"] = Get(g, "difficulty"), ["bossRespawnCycles"] = Get(g, "bossRespawnCycles"), ["refreshCycles"] = Get(g, "refreshCycles"),
            ["meteorite"] = Get(g, "meteorite"), ["hive"] = Get(g, "hive"), ["lifeFruitRegrow"] = Get(g, "lifeFruitRegrow"), ["stages"] = stages,
        };
    }

    static List<string> RegionCodes()
    {
        var codes = new List<string>(L.RegionCodes());
        foreach (int n in L.Stages)
        {
            string rd = L.PathOf(ContentLayers.StageDir(n) + "/regions");
            if (Directory.Exists(rd))
                foreach (string f in Directory.GetFiles(rd, "*.json"))
                {
                    string c = Path.GetFileNameWithoutExtension(f);
                    if (!codes.Contains(c)) codes.Add(c);
                }
        }
        return codes;
    }

    static List<object> Regions()
    {
        Dictionary<string, object> fishAreas = Obj(L.ReadFresh("base/fishing.json"), "regions");
        List<string> ids = L.MonsterIds();
        var r = new List<object>();
        foreach (string code in RegionCodes())
        {
            int tier = L.RegionTier(code);
            var byStage = new Dictionary<string, object>();
            string last = null;
            for (int n = tier; n <= L.MaxStage; n++)
            {
                var d = (Dictionary<string, object>)ContentLayers.Clone(L.Region(code, n));
                foreach (object o in List(d, "ores"))
                    if (o is Dictionary<string, object> ore) ore["oreItem"] = OreItem(Get(ore, "tile"));
                string j = Json.Write(d);
                if (j != last) byStage[S(n)] = d;
                last = j;
            }
            var gates = new List<object>();
            foreach (string gate in RainWorld.Gates(code))
            {
                string[] p = gate.Split('_');
                if (p.Length < 3) continue;
                string other = p[1] == code ? p[2] : p[1];
                gates.Add(new Dictionary<string, object> { ["gate"] = gate, ["to"] = other, ["need"] = L.EntryTier(other, gate), ["back"] = L.EntryTier(code, gate) });
            }
            // 刷怪表的写法大小写不一，按怪 id 归一并合计
            var counts = new Dictionary<string, int[]>();
            foreach (KeyValuePair<string, int[]> kv in RainWorld.Spawns(code))
            {
                string t = ids.FirstOrDefault(x => string.Equals(x, kv.Key, StringComparison.OrdinalIgnoreCase)) ?? kv.Key;
                if (!counts.TryGetValue(t, out int[] c)) counts[t] = c = new int[2];
                c[0] += kv.Value[0]; c[1] += kv.Value[1];
            }
            var spawns = counts.Select(kv => (object)new Dictionary<string, object> { ["type"] = kv.Key, ["dens"] = kv.Value[0], ["lineage"] = kv.Value[1] }).ToList();
            (string en, string zh) = RainWorld.RegionName(code);
            bool msc = byStage.Values.Any(v => Convert.ToString(Get((Dictionary<string, object>)v, "requires"), CultureInfo.InvariantCulture) == "msc");
            foreach (object v in byStage.Values) ((Dictionary<string, object>)v).Remove("requires");
            r.Add(new Dictionary<string, object>
            {
                ["code"] = code, ["tier"] = tier, ["en"] = en, ["zh"] = zh, ["byStage"] = byStage, ["gates"] = gates, ["rwSpawns"] = spawns,
                ["fishing"] = Get(fishAreas, code) ?? Get(fishAreas, "default"), ["listed"] = L.RegionCodes().Contains(code), ["msc"] = msc,
            });
        }
        return r;
    }

    /// <summary>矿的物块号 → 掉落物品；hm1..3 为困难模式矿路线（两条路线都列出）。</summary>
    static object OreItem(object tile)
    {
        string t = Convert.ToString(tile, CultureInfo.InvariantCulture);
        string[] route = t == "hm1" ? new[] { "CobaltOre", "PalladiumOre" } : t == "hm2" ? new[] { "MythrilOre", "OrichalcumOre" } : t == "hm3" ? new[] { "AdamantiteOre", "TitaniumOre" } : null;
        var ids = new List<object>();
        if (route != null) { foreach (string n in route) if (Vanilla.ByName.TryGetValue(n, out int id)) ids.Add(id); }
        else if (int.TryParse(t, out int tileId) && tileId >= 63 && tileId <= 68) ids.Add(177 + tileId - 63);
        else if (int.TryParse(t, out tileId))
        {
            foreach (KeyValuePair<int, Dictionary<string, object>> kv in Vanilla.Items)
                if (Get(kv.Value, "createTile") is long c && c == tileId && Get(kv.Value, "placeStyle") == null) { ids.Add(kv.Key); break; }
        }
        foreach (object o in ids) Used.Add((int)o);
        return ids;
    }

    static List<object> Monsters()
    {
        var bossOf = new Dictionary<string, string>();
        foreach (string id in L.BossIds())
        {
            Dictionary<string, object> b = L.Boss(id);
            bossOf[Get(b, "monster") as string ?? id] = id;
        }
        var r = new List<object>();
        foreach (string id in L.MonsterIds())
        {
            var byStage = new Dictionary<string, object>();
            string last = null;
            Dictionary<string, object> first = null;
            for (int n = 1; n <= L.MaxStage; n++)
            {
                Dictionary<string, object> d = L.Monster(id, n, null);
                if (d == null) continue;
                d = (Dictionary<string, object>)ContentLayers.Clone(d);
                Collect(Get(d, "drops"));
                string j = Json.Write(d);
                if (j != last) byStage[S(n)] = d;
                last = j;
                first = first ?? d;
            }
            if (first == null) continue;
            // 区域覆盖（stages/n/monsters.json 的区域层）
            var regional = new Dictionary<string, object>();
            foreach (int n in L.Stages)
                if (L.StageRaw(n, "monsters.json") is Dictionary<string, object> m)
                    foreach (KeyValuePair<string, object> layer in m)
                        if (layer.Key != "default" && layer.Value is Dictionary<string, object> lv && lv.ContainsKey(id)) regional[layer.Key] = n;
            Dictionary<string, object> body = Obj(first, "body");
            bool icon = Get(body, "from") as string == "terra" && Get(body, "npc") is long npc
                && Terraria.Icon("NPC_" + npc, Path.Combine(Out, "icons", "npc" + npc + ".png"), Int(Get(body, "frames"), 1));
            r.Add(new Dictionary<string, object>
            {
                ["id"] = id, ["zh"] = Text("monster." + id, true), ["en"] = Text("monster." + id, false), ["intro"] = Text("bestiary." + id, true),
                ["byStage"] = byStage, ["regional"] = regional, ["boss"] = bossOf.TryGetValue(id, out string bo) ? bo : null,
                ["icon"] = icon ? "icons/npc" + Get(body, "npc") + ".png" : null,
            });
        }
        return r;
    }

    static List<object> Bosses()
    {
        var r = new List<object>();
        foreach (string id in L.BossIds())
        {
            Dictionary<string, object> b = L.Boss(id);
            if (b == null) continue;
            int stage = Int(Get(b, "stage"), 1);
            Collect(b);
            var byStage = new Dictionary<string, object> { [S(stage)] = b };
            r.Add(new Dictionary<string, object>
            {
                ["id"] = id, ["stage"] = stage, ["def"] = b, ["byStage"] = byStage, ["moves"] = BossNotes(id),
                ["zh"] = Text("monster." + (Get(b, "monster") as string ?? id), true),
            });
        }
        return r;
    }

    /// <summary>行为类（[BossBehavior("id")]）紧挨在上方的注释行；没有行为类为 null。</summary>
    static List<object> BossNotes(string id)
    {
        foreach (string f in Directory.GetFiles(Path.Combine(Repo, "src", "RwTerraria", "Bosses"), "*.cs", SearchOption.AllDirectories))
        {
            string[] lines = File.ReadAllLines(f);
            int at = Array.FindIndex(lines, l => l.Contains("[BossBehavior(\"" + id + "\")]"));
            if (at < 0) continue;
            var notes = new List<object>();
            for (int i = at - 1; i >= 0 && lines[i].TrimStart().StartsWith("//"); i--) notes.Insert(0, lines[i].Trim().Substring(2).Trim());
            return notes;
        }
        return null;
    }

    static List<object> Npcs()
    {
        var r = new List<object>();
        string nd = L.PathOf("base/npcs");
        foreach (string f in Directory.GetFiles(nd, "*.json").OrderBy(x => x, StringComparer.Ordinal))
        {
            string id = Path.GetFileNameWithoutExtension(f);
            var shops = new Dictionary<string, object>();
            string last = null;
            Dictionary<string, object> baseDef = null;
            for (int n = 1; n <= L.MaxStage; n++)
            {
                Dictionary<string, object> d = L.Npc(id, n);
                baseDef = baseDef ?? d;
                List<object> shop = List(d, "shop");
                Collect(shop, "shop");
                string j = Json.Write(shop);
                if (j != last) shops[S(n)] = shop;
                last = j;
            }
            int npc = Int(Get(baseDef, "npc"), -1);
            string key = npc >= 0 && Terraria.NpcNames.TryGetValue(npc, out string nm) ? "NPCName." + nm : null;
            bool icon = Get(baseDef, "head") is long head && Terraria.Icon("NPC_Head_" + head, Path.Combine(Out, "icons", "head" + head + ".png"));
            r.Add(new Dictionary<string, object>
            {
                ["id"] = id, ["zh"] = key == null ? null : Terraria.Text(key, true), ["en"] = key == null ? null : Terraria.Text(key, false),
                ["kind"] = Get(baseDef, "kind"), ["moveIn"] = L.MoveInStage(id), ["buttons"] = Get(baseDef, "buttons"), ["disabled"] = Get(baseDef, "disabled"),
                ["shops"] = shops, ["icon"] = icon ? "icons/head" + Get(baseDef, "head") + ".png" : null,
            });
        }
        return r;
    }

    static Dictionary<string, object> Pools()
    {
        var byStage = new Dictionary<string, object>();
        string last = null;
        for (int n = 1; n <= L.MaxStage; n++)
        {
            var d = (Dictionary<string, object>)ContentLayers.Clone(L.Layered("pools.json", n));
            Collect(d);
            string j = Json.Write(d);
            if (j != last) byStage[S(n)] = d;
            last = j;
        }
        return byStage;
    }

    static Dictionary<string, object> Fishing()
    {
        Dictionary<string, object> f = L.ReadFresh("base/fishing.json") ?? new Dictionary<string, object>();
        Collect(f);
        return new Dictionary<string, object> { ["rules"] = List(f, "rules"), ["regions"] = Obj(f, "regions"), ["reach"] = FishReach(f) };
    }

    /// <summary>
    /// 渔获 → [[钓点, 最早阶段]]：同 Fishing/FishingData.Sources 遍历各区域与单独配置的房间、阶段、高度层与随机条件；
    /// 条件名照抄 Fishing.AreaFlags（游戏代码依赖 Unity，不能直接引用）。
    /// </summary>
    static Dictionary<string, object> FishReach(Dictionary<string, object> f)
    {
        Dictionary<string, object> regions = Obj(f, "regions"), rooms = Obj(f, "rooms") ?? new Dictionary<string, object>();
        var rules = List(f, "rules").OfType<Dictionary<string, object>>().ToList();
        var best = new Dictionary<int, Dictionary<string, int>>();
        var spots = RegionCodes().Select(c => (spot: c, cfg: (Dictionary<string, object>)null))
            .Concat(rooms.Select(kv => (spot: kv.Key, cfg: kv.Value as Dictionary<string, object>)));
        foreach ((string spot, Dictionary<string, object> cfg) in spots)
        {
            string region = spot.Contains("_") ? spot.Substring(0, spot.IndexOf('_')) : spot;
            Dictionary<string, object> reg = Obj(regions, region) ?? Obj(regions, "default");
            Dictionary<string, object> src = cfg ?? reg;
            if (Get(src, "noFishing") is bool nf && nf) continue;
            bool junkOnly = Get(src, "junkOnly") is bool j && j;
            var zones = new HashSet<string>(Strs(src, "zones").Select(z => z == "evil" ? "corruption" : z));
            var heights = new HashSet<int> { Int(Get(src, "height"), 1) };
            if (cfg == null || Get(cfg, "height") == null)
                foreach (object o in List(reg, "layers")) if (o is Dictionary<string, object> l) heights.Add(Int(Get(l, "height"), 1));
            for (int tier = L.RegionTier(region); tier <= L.MaxStage; tier++)
            {
                List<string> modes = Strs(L.Layered("fishing.json", tier), "modes");
                foreach (int h in heights)
                    for (int k = 0; k < 32; k++)
                    {
                        bool junk = (k & 1) != 0;
                        if (junkOnly && !junk) continue;
                        HashSet<string> flags = FishFlags(zones, h, modes, junk, (k & 2) != 0, (k & 4) != 0, (k & 8) != 0, (k & 16) != 0);
                        foreach (Dictionary<string, object> rule in rules)
                        {
                            if (!Strs(rule, "when").All(flags.Contains)) continue;
                            bool stop = Get(rule, "stop") is bool b && b;
                            List<object> items = List(rule, "items");
                            if (!stop)
                                foreach (object o in items)
                                {
                                    int id = Int(o);
                                    if (!best.TryGetValue(id, out Dictionary<string, int> at)) best[id] = at = new Dictionary<string, int>();
                                    if (!at.TryGetValue(spot, out int t) || tier < t) at[spot] = tier;
                                }
                            string chance = Get(rule, "chance") as string ?? "1/1";
                            bool sure = chance.Split('/') is string[] c && c.Length == 2 && int.TryParse(c[0], out int num) && int.TryParse(c[1], out int den) ? num >= den : true;
                            if ((stop || items.Count > 0) && sure && (Get(rule, "rarity") as string ?? "any") == "any") break;
                        }
                    }
            }
        }
        return best.ToDictionary(kv => S(kv.Key), kv => (object)kv.Value.Select(x => (object)new List<object> { x.Key, x.Value }).ToList());
    }

    static HashSet<string> FishFlags(HashSet<string> z, int h, List<string> modes, bool junk, bool crate, bool lava, bool big, bool snowOverJungle)
    {
        var f = new HashSet<string>(modes) { "didNotUseCombatBook" };
        if (junk) f.Add("junk");
        if (crate) f.Add("crate");
        if (lava) f.Add("canFishInLava");
        bool jungle = z.Contains("jungle"), snow = z.Contains("snow"), dungeon = z.Contains("dungeon");
        if (snow && jungle && !snowOverJungle) snow = false;
        if (z.Contains("corruption")) f.Add("corruption");
        if (jungle) f.Add("jungle");
        if (snow) f.Add("snow");
        if (z.Contains("desert") && !dungeon) f.Add("desert");
        if (dungeon) f.Add("dungeon");
        if (z.Contains("beach") || z.Contains("ocean")) f.Add("beach");
        if (z.Contains("glowshroom")) f.Add("glowingMushrooms");
        if (z.Contains("desert")) f.Add("trueDesert");
        if (z.Contains("snow")) f.Add("trueSnow");
        f.Add("height" + h);
        if (h == 1 || h == 2) f.Add("height1And2");
        if (h > 1) f.Add("heightAbove1");
        if (h >= 1) f.Add("heightAboveAnd1");
        if (h < 2) f.Add("heightUnder2");
        if (h > 2) f.Add("heightAbove2");
        if (z.Contains("ocean") && h <= 1 && big) f.Add("ocean");
        if (big) f.Add("water1000");
        return f;
    }

    static Dictionary<string, object> Crates()
    {
        Dictionary<string, object> c = L.ReadFresh("base/items/crates.json") ?? new Dictionary<string, object>();
        Collect(c);
        foreach (KeyValuePair<string, object> kv in Obj(c, "crates") ?? new Dictionary<string, object>()) Used.Add(Int(kv.Key));
        return new Dictionary<string, object> { ["crates"] = Obj(c, "crates"), ["pairs"] = Obj(c, "pairs") };
    }

    /// <summary>
    /// 配方与可获得物品要在游戏里推算（Items/ItemSources + Recipe），这里读最近一次 recipeAudit 的输出；
    /// 没有时退用原版导出的全部配方（未按本作删减）。
    /// </summary>
    static Dictionary<string, object> LoadAudit(string rw)
    {
        string file = Path.Combine(Repo, "local", "recipes.json");
        if (rw == null || !File.Exists(file) || !(Json.Parse(File.ReadAllText(file)) is Dictionary<string, object> a)) return null;
        string mod = Path.Combine(rw, "RainWorld_Data", "StreamingAssets", "mods", "rwterraria");
        return (Get(a, "mod") as string) == ModStamp.Of(mod) ? a : null;
    }

    static Dictionary<string, object> Recipes()
    {
        var a = Audit;
        var r = new Dictionary<string, object>();
        int Lead(object s) => int.TryParse(Convert.ToString(s).Split(' ')[0], out int n) ? n : -1;
        if (a != null)
        {
            var obtainable = List(a, "obtainable").Select(Lead).Where(n => n > 0).ToList();
            var kept = new List<object>();
            foreach (object o in List(a, "kept"))
                if (o is Dictionary<string, object> k)
                {
                    int item = Lead(Get(k, "item"));
                    var req = new List<object>();
                    foreach (object q in List(k, "req"))
                    {
                        string s = Convert.ToString(q);
                        int n = Lead(s);
                        req.Add(n > 0 ? (object)n : s);
                        if (n > 0) Used.Add(n);
                    }
                    Used.Add(item);
                    kept.Add(new Dictionary<string, object> { ["item"] = item, ["tile"] = Get(k, "tile"), ["req"] = req });
                }
            foreach (int n in obtainable) Used.Add(n);
            r["source"] = "audit";
            r["obtainable"] = obtainable;
            r["kept"] = kept;
            r["droppedCount"] = List(a, "dropped").Count;
        }
        else r["source"] = "none";
        r["stations"] = Stations();
        return r;
    }

    static Dictionary<string, object> Stations()
    {
        var tiles = new HashSet<int>();
        if (Audit != null)
            foreach (object o in List(Audit, "kept")) if (o is Dictionary<string, object> k && Get(k, "tile") is long t && t >= 0) tiles.Add((int)t);
        var r = new Dictionary<string, object>();
        foreach (int t in tiles)
        {
            int best = -1;
            foreach (KeyValuePair<int, Dictionary<string, object>> kv in Vanilla.Items.OrderBy(x => x.Key))
                if (Get(kv.Value, "createTile") is long c && c == t) { best = kv.Key; break; }
            if (best > 0) { r[S(t)] = best; Used.Add(best); }
        }
        return r;
    }

    static Dictionary<string, object> Items()
    {
        var r = new Dictionary<string, object>();
        foreach (int id in Used.OrderBy(x => x))
        {
            if (id <= 0) continue;
            var e = new Dictionary<string, object>();
            if (id >= 100000)
            {
                e["zh"] = Text("item." + id, true);
                e["en"] = Text("item." + id, false);
                e["k"] = RwKeys.FirstOrDefault(kv => kv.Value == id).Key;
                if (RwDefs.TryGetValue(id, out Dictionary<string, object> rd))
                {
                    e["cat"] = Category(rd);
                    if (Get(rd, "world") is bool w && w) e["world"] = 1;
                    foreach (string f in new[] { "value", "rare", "damage", "defense", "pick", "axe", "hammer" })
                        if (Get(rd, f) is long v && v > 0) e[f] = v;
                    if (Get(rd, "sprite") is string sp && CopySprite(sp, id)) e["icon"] = 1;
                }
                else e["cat"] = "rw";
            }
            else if (Vanilla.Items.TryGetValue(id, out Dictionary<string, object> it))
            {
                string name = Get(it, "name") as string;
                e["k"] = name;
                e["zh"] = Terraria.Text("ItemName." + name, true);
                e["en"] = Terraria.Text("ItemName." + name, false);
                e["cat"] = Category(it);
                if (Get(it, "headSlot") is long hs && hs >= 0) e["slot"] = 0;
                else if (Get(it, "bodySlot") is long bs && bs >= 0) e["slot"] = 1;
                else if (Get(it, "legSlot") is long ls && ls >= 0) e["slot"] = 2;
                foreach (string f in new[] { "value", "rare", "damage", "defense", "pick", "axe", "hammer" })
                    if (Get(it, f) is long v && v > 0) e[f] = v;
                if (Terraria.Icon("Item_" + id, Path.Combine(Out, "icons", "i" + id + ".png"))) e["icon"] = 1;
            }
            // 抓钩归为工具，前端据此列进工具列
            if (HookIds.Contains(id)) { e["cat"] = "tool"; e["hook"] = 1; }
            r[S(id)] = e;
        }
        return r;
    }

    static bool CopySprite(string rel, int id)
    {
        string src = Path.Combine(Repo, "content", rel.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(src)) return false;
        string dst = Path.Combine(Out, "icons", "i" + id + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(dst));
        File.Copy(src, dst, true);
        return true;
    }

    static string Category(Dictionary<string, object> it)
    {
        bool B(string k) => Get(it, k) is bool b && b;
        long N(string k) => Get(it, k) is long n ? n : -1;
        if (N("headSlot") >= 0 || N("bodySlot") >= 0 || N("legSlot") >= 0) return B("vanity") ? "vanity" : "armor";
        if (B("accessory")) return "accessory";
        if (N("pick") > 0 || N("axe") > 0 || N("hammer") > 0 || N("fishingPole") > 0) return "tool";
        if (N("damage") > 0 && N("ammo") <= 0)
        {
            if (B("summon")) return "summon";
            if (B("magic")) return "magic";
            if (B("ranged")) return "ranged";
            if (B("melee")) return "melee";
        }
        if (N("ammo") > 0) return "ammo";
        if (N("mountType") >= 0) return "mount";
        if (B("potion") || N("healLife") > 0 || N("healMana") > 0 || (B("consumable") && N("buffType") > 0)) return "potion";
        if (N("createTile") >= 0 || N("createWall") >= 0) return "placeable";
        if (B("material")) return "material";
        return "other";
    }

    static Dictionary<string, object> Meta() => new Dictionary<string, object>
    {
        ["generated"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        ["terraria"] = Terraria.Dir != null, ["vanilla"] = Vanilla.Version, ["rainWorld"] = RainWorld.Assets != null,
        ["problems"] = Problems.Distinct().ToList(),
    };
}
