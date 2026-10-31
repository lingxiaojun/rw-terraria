using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;

namespace RwTerraria.VanillaDataSys
{
    /// <summary>读 Terraria.exe 内嵌的本地化 json，语言跟随雨世界设置，某文化首次用到时读入；查不到回落英文，再回落键本身。</summary>
    public static class TerraLang
    {
        public const string Fallback = "en-US";
        private const string Prefix = "Terraria.Localization.Content.";

        private static readonly Dictionary<string, Dictionary<string, string>> Tables = new Dictionary<string, Dictionary<string, string>>();
        private static readonly Regex CopyRef = new Regex("{\\$(\\w+\\.\\w+)}");

        public static string LoadError { get; private set; }

        private static string Culture => Core.Lang.TerrariaCulture(Core.Lang.Current);

        public static string Get(string key)
        {
            string v = Raw(key);
            if (v == null) return key;
            for (int i = 0; i < 10 && v.IndexOf("{$", StringComparison.Ordinal) >= 0; i++)
                v = CopyRef.Replace(v, m => Raw(m.Groups[1].Value) ?? m.Groups[1].Value);
            return v;
        }

        public static bool Has(string key) => Raw(key) != null;

        public static List<string> Group(string prefix)
        {
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string c in new[] { Culture, Fallback })
                foreach (string k in Table(c).Keys) if (k.StartsWith(prefix, StringComparison.Ordinal)) keys.Add(k);
            var r = new List<string>();
            foreach (string k in keys) r.Add(Get(k));
            return r;
        }

        public static string ItemName(string nameKey) => Get("ItemName." + nameKey);

        public static string Interface(int i) => Get("LegacyInterface." + i);

        private static string Raw(string key) =>
            Table(Culture).TryGetValue(key, out var v) ? v : Table(Fallback).TryGetValue(key, out v) ? v : null;

        private static Dictionary<string, string> Table(string culture)
        {
            if (Tables.TryGetValue(culture, out Dictionary<string, string> t)) return t;
            Tables[culture] = t = new Dictionary<string, string>();
            try
            {
                string exe = TerrariaInstall.Directory == null ? null : Path.Combine(TerrariaInstall.Directory, "Terraria.exe");
                if (exe == null || !File.Exists(exe)) { LoadError = "Terraria.exe not found"; return t; }
                using (var asm = AssemblyDefinition.ReadAssembly(new MemoryStream(File.ReadAllBytes(exe))))
                {
                    foreach (var res in asm.MainModule.Resources)
                    {
                        if (!(res is EmbeddedResource er) || !er.Name.StartsWith(Prefix) || !er.Name.EndsWith(".json")) continue;
                        if (!er.Name.Substring(Prefix.Length).StartsWith(culture + ".")) continue;
                        new Json(Encoding.UTF8.GetString(er.GetResourceData())).ReadInto(t);
                    }
                }
                if (t.Count == 0) LoadError = "no " + culture + " resources";
            }
            catch (Exception e) { LoadError = e.GetType().Name + ": " + e.Message; }
            return t;
        }

        // 极简 JSON：嵌套对象拍平为 "外.内" → 字符串；变体键（含 '$'）与非字符串值忽略。
        private sealed class Json
        {
            private readonly string _s;
            private int _i;
            public Json(string s) { _s = s; if (_s.Length > 0 && _s[0] == '﻿') _i = 1; }

            public void ReadInto(Dictionary<string, string> dst) => Value(null, dst);

            private void Value(string path, Dictionary<string, string> dst)
            {
                Ws();
                char c = _s[_i];
                if (c == '{')
                {
                    _i++;
                    while (true)
                    {
                        Ws();
                        if (_s[_i] == '}') { _i++; return; }
                        if (_s[_i] == ',') { _i++; continue; }
                        string k = Str();
                        Ws(); _i++;
                        Value(path == null ? k : path + "." + k, dst);
                    }
                }
                if (c == '"')
                {
                    string v = Str();
                    if (path != null && path.IndexOf('$') < 0) dst[path] = v;
                    return;
                }
                if (c == '[')
                {
                    _i++;
                    while (true)
                    {
                        Ws();
                        if (_s[_i] == ']') { _i++; return; }
                        if (_s[_i] == ',') { _i++; continue; }
                        Value(null, new Dictionary<string, string>());
                    }
                }
                while (_i < _s.Length && ",}] \t\r\n".IndexOf(_s[_i]) < 0) _i++;
            }

            private string Str()
            {
                var sb = new StringBuilder();
                _i++;
                while (true)
                {
                    char c = _s[_i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    char e = _s[_i++];
                    switch (e)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u': sb.Append((char)Convert.ToInt32(_s.Substring(_i, 4), 16)); _i += 4; break;
                        default: sb.Append(e); break;
                    }
                }
            }

            private void Ws()
            {
                while (_i < _s.Length)
                {
                    char c = _s[_i];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') _i++;
                    else if (c == '/' && _i + 1 < _s.Length && _s[_i + 1] == '/') { while (_i < _s.Length && _s[_i] != '\n') _i++; }
                    else return;
                }
            }
        }
    }
}
