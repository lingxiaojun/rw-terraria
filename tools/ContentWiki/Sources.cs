using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Mono.Cecil;
using RwTerraria.VanillaDataSys;

// 本机原版数据：泰拉安装（文本、常量、贴图）、mod 写出的原版导出、雨世界的区域文件。都可能缺，缺时对应信息留空。
static class Terraria
{
    internal static string Dir;
    static readonly Dictionary<string, string> En = new Dictionary<string, string>(), Zh = new Dictionary<string, string>();
    internal static readonly Dictionary<int, string> NpcNames = new Dictionary<int, string>();

    internal static void Load()
    {
        Dir = Candidates().FirstOrDefault(d => !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "Terraria.exe")));
        if (Dir == null) { Console.WriteLine("terraria: not found (set RWTERRARIA_DIR), names and icons skipped"); return; }
        using (var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(Path.Combine(Dir, "Terraria.exe")))))
        {
            const string prefix = "Terraria.Localization.Content.";
            foreach (Resource res in asm.MainModule.Resources)
            {
                if (!(res is EmbeddedResource er) || !er.Name.StartsWith(prefix) || !er.Name.EndsWith(".json")) continue;
                string rest = er.Name.Substring(prefix.Length);
                var into = rest.StartsWith("en-US.") ? En : rest.StartsWith("zh-Hans.") ? Zh : null;
                if (into != null) Flatten(null, Json.Parse(Encoding.UTF8.GetString(er.GetResourceData())), into);
            }
            TypeDefinition npcId = asm.MainModule.GetType("Terraria.ID.NPCID");
            if (npcId != null)
                foreach (FieldDefinition f in npcId.Fields)
                    if (f.HasConstant && f.Constant is short s && !NpcNames.ContainsKey(s)) NpcNames[s] = f.Name;
        }
        Console.WriteLine($"terraria: {Dir} ({Zh.Count} zh / {En.Count} en strings)");
    }

    internal static string Text(string key, bool zh)
    {
        var t = zh ? Zh : En;
        if (!t.TryGetValue(key, out string v) && !(zh && En.TryGetValue(key, out v))) return null;
        for (int i = 0; i < 5 && v.Contains("{$"); i++)
            v = Regex.Replace(v, "{\\$(\\w+\\.\\w+)}", m => Text(m.Groups[1].Value, zh) ?? m.Value);
        return v;
    }

    static void Flatten(string path, object v, Dictionary<string, string> into)
    {
        if (v is Dictionary<string, object> d)
            foreach (KeyValuePair<string, object> kv in d) Flatten(path == null ? kv.Key : path + "." + kv.Key, kv.Value, into);
        else if (v is string s && path != null && path.IndexOf('$') < 0) into[path] = s;
    }

    internal static bool Icon(string image, string png, int frames = 1)
    {
        if (File.Exists(png)) return true;
        string xnb = Dir == null ? null : Path.Combine(Dir, "Content", "Images", image + ".xnb");
        if (xnb == null || !File.Exists(xnb)) return false;
        try
        {
            XnbTexture t = XnbReader.ReadTexture(xnb);
            int h = Math.Max(1, t.Height / Math.Max(1, frames));
            byte[] px = t.ToStraightAlpha();
            using (var bmp = new Bitmap(t.Width, h, PixelFormat.Format32bppArgb))
            {
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, t.Width, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                var row = new byte[t.Width * 4];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < t.Width; x++)
                    {
                        int s = (y * t.Width + x) * 4;
                        row[x * 4] = px[s + 2]; row[x * 4 + 1] = px[s + 1]; row[x * 4 + 2] = px[s]; row[x * 4 + 3] = px[s + 3];
                    }
                    Marshal.Copy(row, 0, bd.Scan0 + y * bd.Stride, row.Length);
                }
                bmp.UnlockBits(bd);
                Directory.CreateDirectory(Path.GetDirectoryName(png));
                bmp.Save(png, ImageFormat.Png);
            }
            return true;
        }
        catch (Exception e) { Console.WriteLine($"icon {image}: {e.Message}"); return false; }
    }

    static IEnumerable<string> Candidates()
    {
        yield return Environment.GetEnvironmentVariable("RWTERRARIA_DIR");
        foreach (string v in new[] { "", @"WOW6432Node\" })
            yield return Reg($@"HKEY_LOCAL_MACHINE\SOFTWARE\{v}Microsoft\Windows\CurrentVersion\Uninstall\Steam App 105600", "InstallLocation");
        string steam = Reg(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath");
        if (!string.IsNullOrEmpty(steam))
        {
            yield return Path.Combine(steam, @"steamapps\common\Terraria");
            string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    yield return Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), @"steamapps\common\Terraria");
        }
        foreach (string v in new[] { "", @"WOW6432Node\" })
            yield return Reg($@"HKEY_LOCAL_MACHINE\SOFTWARE\{v}GOG.com\Games\1207665503", "path");
    }

    static string Reg(string key, string name)
    {
        try { return (Registry.GetValue(key, name, null) as string)?.Replace('/', '\\'); }
        catch { return null; }
    }
}

// mod 首次运行时由 TerraDump 写出的原版导出（物品、配方、NPC）
static class Vanilla
{
    internal static string File_;
    internal static string Version;
    internal static readonly Dictionary<int, Dictionary<string, object>> Items = new Dictionary<int, Dictionary<string, object>>();
    internal static readonly Dictionary<int, int> ItemFrames = new Dictionary<int, int>();
    internal static readonly Dictionary<string, int> ByName = new Dictionary<string, int>(StringComparer.Ordinal);
    internal static List<object> Recipes = new List<object>(), Groups = new List<object>();

    internal static void Load()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), @"AppData\LocalLow\Videocult\Rain World\rwterraria");
        File_ = Directory.Exists(dir) ? Directory.GetFiles(dir, "vanilla-*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        if (File_ == null) { Console.WriteLine("vanilla export: none (run the mod once), item names and recipes skipped"); return; }
        var root = (Dictionary<string, object>)Json.Parse(File.ReadAllText(File_));
        Version = root.TryGetValue("version", out object v) ? v as string : null;
        foreach (object o in (List<object>)root["items"])
            if (o is Dictionary<string, object> it)
            {
                int id = Convert.ToInt32(it["id"]);
                Items[id] = it;
                if (it.TryGetValue("name", out object n) && n is string s) ByName[s] = id;
            }
        if (root.TryGetValue("itemFrames", out object af) && af is Dictionary<string, object> afd)
            foreach (KeyValuePair<string, object> kv in afd) ItemFrames[int.Parse(kv.Key)] = Convert.ToInt32(kv.Value);
        Recipes = root.TryGetValue("recipes", out object r) ? (List<object>)r : Recipes;
        Groups = root.TryGetValue("groups", out object g) ? (List<object>)g : Groups;
        Console.WriteLine($"vanilla export: {Path.GetFileName(File_)} ({Items.Count} items)");
    }
}

// 雨世界区域文件：门、原生刷怪表（只取生存者能见到的）、显示名
static class RainWorld
{
    internal static string Assets;
    static readonly Dictionary<string, string> Zh = new Dictionary<string, string>();

    // MSC（More Slugcats）只新增区域，不改基础区域：基础区域缺世界文件时回退到 moreslugcats。
    static string MscWorld => Assets == null ? null : Path.Combine(Assets, "mods", "moreslugcats", "world");

    internal static void Load(string gameDir)
    {
        Assets = string.IsNullOrEmpty(gameDir) ? null : Path.Combine(gameDir, "RainWorld_Data", "StreamingAssets");
        if (Assets == null || !Directory.Exists(Path.Combine(Assets, "world"))) { Assets = null; Console.WriteLine("rain world: not found, native spawns and region names skipped"); return; }
        LoadStrings(Path.Combine(Assets, "text", "text_chi", "strings.txt"));
        LoadStrings(Path.Combine(Assets, "mods", "moreslugcats", "text", "text_chi", "strings.txt"));
    }

    static void LoadStrings(string path)
    {
        if (!File.Exists(path)) return;
        foreach (string line in File.ReadAllLines(path))
        {
            int i = line.IndexOf('|');
            if (i > 0) Zh[line.Substring(0, i).Trim('\uFEFF')] = line.Substring(i + 1);
        }
    }

    static string RegionDir(string code)
    {
        if (Assets == null) return null;
        string lc = code.ToLowerInvariant();
        string baseDir = Path.Combine(Assets, "world", lc);
        if (File.Exists(Path.Combine(baseDir, "world_" + lc + ".txt"))) return baseDir;
        string msc = Path.Combine(MscWorld, lc);
        return File.Exists(Path.Combine(msc, "world_" + lc + ".txt")) ? msc : baseDir;
    }

    static string WorldFile(string code) { string d = RegionDir(code); return d == null ? null : Path.Combine(d, "world_" + code.ToLowerInvariant() + ".txt"); }

    internal static (string en, string zh) RegionName(string code)
    {
        string d = RegionDir(code);
        string f = d == null ? null : Path.Combine(d, "displayname.txt");
        if (f == null || !File.Exists(f)) return (null, null);
        string en = File.ReadAllText(f).Trim();
        return (en, Zh.TryGetValue(en, out string zh) ? zh : null);
    }

    internal static List<string> Gates(string code)
    {
        var r = new List<string>();
        foreach (string line in Section(code, "ROOMS"))
        {
            string room = line.Split(':')[0].Trim();
            if (room.StartsWith("GATE_") && !r.Contains(room)) r.Add(room);
        }
        return r;
    }

    internal static Dictionary<string, int[]> Spawns(string code)
    {
        var r = new Dictionary<string, int[]>();
        void Add(string type, int slot)
        {
            if (!r.TryGetValue(type, out int[] c)) r[type] = c = new int[2];
            c[slot]++;
        }
        foreach (string raw in Section(code, "CREATURES"))
        {
            string line = raw;
            Match camp = Regex.Match(line, @"^\(([^)]*)\)(.*)$");
            if (camp.Success)
            {
                string c = camp.Groups[1].Value;
                bool white = c.StartsWith("X-") ? !c.Substring(2).Split(',').Contains("White") : c.Split(',').Contains("White");
                if (!white) continue;
                line = camp.Groups[2].Value;
            }
            string[] parts = line.Split(new[] { " : " }, StringSplitOptions.None).Select(p => p.Trim()).ToArray();
            if (parts[0] == "LINEAGE")
            {
                if (parts.Length < 4) continue;
                string[] chain = Regex.Split(parts[3], @",\s*");
                for (int i = 0; i < chain.Length; i++)
                    foreach (string t in Types(chain[i].Split('-')[0])) Add(t, i == 0 ? 0 : 1);
                continue;
            }
            if (parts.Length < 2) continue;
            foreach (string e in Regex.Split(parts[1], @",\s*"))
            {
                string[] es = e.Split('-');
                if (es.Length < 2 || !es[0].Trim().All(char.IsDigit)) continue;
                foreach (string t in Types(es[1])) Add(t, 0);
            }
        }
        return r;
    }

    static IEnumerable<string> Section(string code, string name)
    {
        string f = WorldFile(code);
        if (f == null || !File.Exists(f)) yield break;
        bool inside = false;
        foreach (string l in File.ReadAllLines(f))
        {
            string s = l.Trim();
            if (s == name) { inside = true; continue; }
            if (s == "END " + name) { inside = false; continue; }
            if (inside && s.Length > 0 && !s.StartsWith("//")) yield return s;
        }
    }

    static readonly Dictionary<string, string> Alias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["pink"] = "PinkLizard", ["green"] = "GreenLizard", ["blue"] = "BlueLizard", ["yellow"] = "YellowLizard", ["white"] = "WhiteLizard",
        ["red"] = "RedLizard", ["black"] = "BlackLizard", ["cyan"] = "CyanLizard", ["sea leech"] = "SeaLeech", ["cicada a"] = "CicadaA",
        ["cicada b"] = "CicadaB", ["cicada"] = "CicadaA|CicadaB", ["lantern mouse"] = "LanternMouse", ["mouse"] = "LanternMouse",
        ["worm"] = "GarbageWorm", ["garbage worm"] = "GarbageWorm", ["leviathan"] = "BigEel", ["lev"] = "BigEel", ["big eel"] = "BigEel",
        ["tube"] = "TubeWorm", ["tube worm"] = "TubeWorm", ["daddy"] = "DaddyLongLegs", ["daddy long legs"] = "DaddyLongLegs",
        ["bro"] = "BrotherLongLegs", ["bro long legs"] = "BrotherLongLegs", ["brolonglegs"] = "BrotherLongLegs", ["tentacle plant"] = "TentaclePlant",
        ["tentacle"] = "TentaclePlant", ["pole mimic"] = "PoleMimic", ["mimic"] = "PoleMimic", ["miros bird"] = "MirosBird", ["miros"] = "MirosBird",
        ["cent"] = "Centipede", ["jet fish"] = "JetFish", ["egg bug"] = "EggBug", ["big spider"] = "BigSpider", ["spitter spider"] = "SpitterSpider",
        ["bigneedle"] = "BigNeedleWorm", ["big needle"] = "BigNeedleWorm", ["needle"] = "BigNeedleWorm", ["needle worm"] = "BigNeedleWorm",
        ["smallneedle"] = "SmallNeedleWorm", ["small needle"] = "SmallNeedleWorm", ["drop bug"] = "DropBug", ["dropwig"] = "DropBug",
        ["drop wig"] = "DropBug", ["king vulture"] = "KingVulture", ["red centipede"] = "RedCentipede", ["red centi"] = "RedCentipede",
        ["redcenti"] = "RedCentipede", ["small centipede"] = "SmallCentipede", ["aquacentipede"] = "AquaCenti", ["aqua centipede"] = "AquaCenti",
        ["aqua centi"] = "AquaCenti", ["aquapede"] = "AquaCenti", ["caramel"] = "SpitLizard", ["strawberry"] = "ZoopLizard", ["eel"] = "EelLizard",
        ["terror"] = "TerrorLongLegs", ["terror long legs"] = "TerrorLongLegs", ["mother"] = "TerrorLongLegs", ["mother long legs"] = "TerrorLongLegs",
        ["motherlonglegs"] = "TerrorLongLegs", ["mother spider"] = "MotherSpider", ["miros vulture"] = "MirosVulture", ["stowaway"] = "StowawayBug",
        ["stowaway bug"] = "StowawayBug", ["elitescavenger"] = "ScavengerElite", ["scavenger elite"] = "ScavengerElite",
        ["elite scavenger"] = "ScavengerElite", ["elite"] = "ScavengerElite", ["big jelly"] = "BigJelly", ["train"] = "TrainLizard",
        ["hellbug"] = "FireBug", ["hell bug"] = "FireBug", ["fire bug"] = "FireBug", ["jungle leech"] = "JungleLeech",
    };

    static IEnumerable<string> Types(string s)
    {
        string k = s.Trim();
        if (k.Length == 0 || k.Equals("none", StringComparison.OrdinalIgnoreCase)) return Enumerable.Empty<string>();
        if (Alias.TryGetValue(k, out string t)) return t.Split('|');
        return new[] { char.ToUpperInvariant(k[0]) + k.Substring(1).Replace(" ", "") };
    }
}
