using System.Collections.Generic;
using System.IO;
using System.Text;
using RWCustom;

namespace RwTerraria.Core
{
    // 本 mod 的文本表，缺译依次回落 English、Chinese、键本身。
    internal static class Lang
    {
        private static readonly string[] Fallbacks = { "English", "Chinese" };
        private static readonly Dictionary<string, Dictionary<string, string>> Tables = new Dictionary<string, Dictionary<string, string>>(),
            RwTables = new Dictionary<string, Dictionary<string, string>>();


        internal static string Current => Custom.rainWorld?.inGameTranslator?.currentLanguage?.value ?? "English";

        internal static bool Has(string key) => Raw(key) != null;

        internal static string Get(string key) => Raw(key) ?? key;

        internal static string Get(string key, params object[] args)
        {
            string s = Get(key);
            for (int i = 0; i + 1 < args.Length; i += 2) s = s.Replace("{" + args[i] + "}", System.Convert.ToString(args[i + 1], System.Globalization.CultureInfo.InvariantCulture));
            return s;
        }

        internal static string Text(object t, System.Func<string, string> missing = null)
        {
            if (t is string key) return Raw(key) ?? (missing != null ? missing(key) : key);
            if (!(t is Dictionary<string, object> d)) return "";
            foreach (string code in new[] { TerrariaCulture(Current).Substring(0, 2), "en", "zh" })
                if (d.TryGetValue(code, out object v) && v is string s) return s;
            return "";
        }

        private static string Raw(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (Table(Current).TryGetValue(key, out string v)) return v;
            foreach (string f in Fallbacks)
                if (Table(f).TryGetValue(key, out v)) return v;
            return null;
        }

        private static Dictionary<string, string> Table(string lang)
        {
            if (Tables.TryGetValue(lang, out Dictionary<string, string> t)) return t;
            t = new Dictionary<string, string>();
            foreach (Dictionary<string, object> file in ContentDb.ReadAll("lang/" + lang).Values)
                foreach (KeyValuePair<string, object> kv in file)
                    if (kv.Value is string s && !kv.Key.StartsWith("_"))
                    {
                        if (t.ContainsKey(kv.Key)) Log.Error($"lang {lang}: duplicate key {kv.Key}");
                        t[kv.Key] = s;
                    }
            return Tables[lang] = t;
        }

        internal static string RainWorld(string key)
        {
            if (!RwTables.TryGetValue(Current, out Dictionary<string, string> dict)) RwTables[Current] = dict = ReadRainWorld();
            return dict.TryGetValue(key, out string v) ? v : null;
        }

        private static Dictionary<string, string> ReadRainWorld()
        {
            var dict = new Dictionary<string, string>();
            var lang = ExtEnumBase.TryParse(typeof(InGameTranslator.LanguageID), Current, false, out ExtEnumBase id) ? (InGameTranslator.LanguageID)id : InGameTranslator.LanguageID.English;
            string rel = Path.Combine(Path.Combine("text", "text_" + LocalizationTranslator.LangShort(lang)), "strings.txt").ToLowerInvariant();
            var files = new List<string> { Path.Combine(Custom.RootFolderDirectory(), rel) };
            foreach (ModManager.Mod m in ModManager.ActiveMods) files.Add(Path.Combine(m.path, rel));
            foreach (string f in files)
            {
                if (!File.Exists(f)) continue;
                try
                {
                    string text = File.ReadAllText(f, Encoding.UTF8);
                    if (text.Length > 0 && text[0] == '1') text = Custom.xorEncrypt(text, 12467);
                    else if (text.Length > 0 && text[0] == '0') text = text.Remove(0, 1);
                    foreach (string raw in text.Split('\n'))
                    {
                        string line = raw.TrimEnd('\r');
                        if (line.Contains("///")) line = line.Split('/')[0].TrimEnd();
                        string[] kv = line.Split('|');
                        if (kv.Length >= 2 && !string.IsNullOrEmpty(kv[1])) dict[kv[0]] = kv[1];
                    }
                }
                catch (System.Exception e) { Log.Warn("rain world strings: " + f + ": " + e.Message); }
            }
            return dict;
        }

        internal static string TerrariaCulture(string lang)
        {
            switch (lang)
            {
                case "Chinese": return "zh-Hans";
                case "French": return "fr-FR";
                case "German": return "de-DE";
                case "Italian": return "it-IT";
                case "Spanish": return "es-ES";
                case "Portuguese": return "pt-BR";
                case "Russian": return "ru-RU";
                default: return "en-US";
            }
        }
    }
}
