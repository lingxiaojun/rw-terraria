using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// 与游戏用的 MiniJSON 同样的类型：对象 Dictionary、数组 List、整数 long、小数 double；重复键后者覆盖
static class Json
{
    internal static object Parse(string s)
    {
        int i = 0;
        if (s.Length > 0 && s[0] == (char)0xFEFF) i = 1;
        object v = Value(s, ref i);
        Ws(s, ref i);
        if (i != s.Length) throw new FormatException("trailing data at " + i);
        return v;
    }

    // 泰拉的本地化文件带 // 注释与尾逗号，一并容忍
    static void Ws(string s, ref int i)
    {
        while (i < s.Length)
        {
            if (char.IsWhiteSpace(s[i])) i++;
            else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != (char)10) i++; }
            else return;
        }
    }

    static object Value(string s, ref int i)
    {
        Ws(s, ref i);
        if (i >= s.Length) throw new FormatException("unexpected end");
        char c = s[i];
        if (c == '{')
        {
            var d = new Dictionary<string, object>();
            i++; Ws(s, ref i);
            if (s[i] == '}') { i++; return d; }
            while (true)
            {
                Ws(s, ref i);
                if (s[i] == '}') { i++; return d; }
                string k = Str(s, ref i);
                Ws(s, ref i);
                if (s[i++] != ':') throw new FormatException("':' expected at " + i);
                d[k] = Value(s, ref i);
                Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i++] == '}') return d;
                throw new FormatException("',' or '}' expected at " + i);
            }
        }
        if (c == '[')
        {
            var l = new List<object>();
            i++; Ws(s, ref i);
            if (s[i] == ']') { i++; return l; }
            while (true)
            {
                Ws(s, ref i);
                if (s[i] == ']') { i++; return l; }
                l.Add(Value(s, ref i));
                Ws(s, ref i);
                if (s[i] == ',') { i++; continue; }
                if (s[i++] == ']') return l;
                throw new FormatException("',' or ']' expected at " + i);
            }
        }
        if (c == '"') return Str(s, ref i);
        if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
        if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
        if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
        int st = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
        string num = s.Substring(st, i - st);
        if (num.IndexOfAny(new[] { '.', 'e', 'E' }) < 0 && long.TryParse(num, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n)) return n;
        return double.Parse(num, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    static string Str(string s, ref int i)
    {
        if (s[i] != '"') throw new FormatException("string expected at " + i);
        var b = new StringBuilder();
        for (i++; s[i] != '"'; i++)
        {
            if (s[i] != '\\') { b.Append(s[i]); continue; }
            char e = s[++i];
            switch (e)
            {
                case 'n': b.Append('\n'); break;
                case 't': b.Append('\t'); break;
                case 'r': b.Append('\r'); break;
                case 'b': b.Append('\b'); break;
                case 'f': b.Append('\f'); break;
                case 'u': b.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; break;
                default: b.Append(e); break;
            }
        }
        i++;
        return b.ToString();
    }

    /// <summary>紧凑输出；IDictionary 的键一律转字符串。</summary>
    internal static string Write(object v)
    {
        var b = new StringBuilder();
        Write(b, v);
        return b.ToString();
    }

    static void Write(StringBuilder b, object v)
    {
        switch (v)
        {
            case null: b.Append("null"); return;
            case bool x: b.Append(x ? "true" : "false"); return;
            case string s: Quote(b, s); return;
            case int n: b.Append(n.ToString(CultureInfo.InvariantCulture)); return;
            case long n: b.Append(n.ToString(CultureInfo.InvariantCulture)); return;
            case float f: b.Append(((double)f).ToString("R", CultureInfo.InvariantCulture)); return;
            case double x: b.Append(x.ToString("R", CultureInfo.InvariantCulture)); return;
            case IDictionary d:
                b.Append('{');
                bool first = true;
                foreach (DictionaryEntry kv in d)
                {
                    if (!first) b.Append(',');
                    first = false;
                    Quote(b, Convert.ToString(kv.Key, CultureInfo.InvariantCulture));
                    b.Append(':');
                    Write(b, kv.Value);
                }
                b.Append('}');
                return;
            case IEnumerable l:
                b.Append('[');
                bool f1 = true;
                foreach (object o in l)
                {
                    if (!f1) b.Append(',');
                    f1 = false;
                    Write(b, o);
                }
                b.Append(']');
                return;
            default: Quote(b, Convert.ToString(v, CultureInfo.InvariantCulture)); return;
        }
    }

    static void Quote(StringBuilder b, string s)
    {
        b.Append('"');
        foreach (char c in s)
        {
            if (c == '"' || c == '\\') b.Append('\\').Append(c);
            else if (c == '\n') b.Append("\\n");
            else if (c == '\r') b.Append("\\r");
            else if (c == '\t') b.Append("\\t");
            else if (c < ' ' || c == (char)0x2028 || c == (char)0x2029 || c == '<') b.Append("\\u").Append(((int)c).ToString("x4"));
            else b.Append(c);
        }
        b.Append('"');
    }
}
