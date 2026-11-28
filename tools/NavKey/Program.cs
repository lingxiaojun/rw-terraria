// 导航键：从模组程序集沿调用关系找出建图、存读图实际用到的方法，按名字哈希它们的签名、局部变量、指令和读到的配置值；只有这些变了键才变。
// 编译器生成的名字按遍历中第一次遇到的先后重编号，日志调用不进键，所以别处增删方法、改日志都不牵动键。
// 用法：NavKey 模组.dll game.json 输出文件（第一行导航键、第二行虫键）
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class Program
{
    static readonly (string type, string method)[] Entries =
    {
        ("RwTerraria.Tribes.NavGen", "Build"), ("RwTerraria.Tribes.NavGen", "Quick"), ("RwTerraria.Tribes.NavGen", "Update"),
        ("RwTerraria.Tribes.NavStore", "Save"), ("RwTerraria.Tribes.NavStore", "Load"),
        ("RwTerraria.Tribes.NavWorms", "Bind"),
    };
    // 虫键入口：导航键遍历到这里就停，这些代码另算成虫键（输出第二行）；虫键变了旧图只在读时重算危险
    static readonly string[] WormEntries = { "RwTerraria.Tribes.NavWorms.Danger", "RwTerraria.Tribes.NavWorms.Rebind" };
    static bool worms;
    // 读配置的入口：方法 → 配置节（game.json 里 clans 下）
    static readonly Dictionary<string, string> Readers = new Dictionary<string, string> { ["RwTerraria.Tribes.CatHunt.W"] = "hunt", ["RwTerraria.Tribes.ClanLife.L"] = "life" };
    // 不进键的配置：NavStore 把它和门估计一起存，读时对不上就不用门估计
    static readonly HashSet<(string, string)> Rehashed = new HashSet<(string, string)> { ("hunt", "clutchTick") };

    static MetadataReader md;
    static readonly Dictionary<short, OpCode> ops = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(f => (OpCode)f.GetValue(null)).ToDictionary(o => o.Value);

    static int Main(string[] a)
    {
        using var pe = new PEReader(File.OpenRead(a[0]));
        md = pe.GetMetadataReader();
        var byName = md.MethodDefinitions.GroupBy(h => md.GetString(md.GetMethodDefinition(h).Name)).ToDictionary(g => g.Key, g => g.ToList());
        var navStarts = new List<MethodDefinitionHandle>();
        foreach (var (t, m) in Entries)
        {
            var found = Find(t, m);
            if (found.Count == 0) { Console.Error.WriteLine($"NavKey: 入口 {t}.{m} 不存在"); return 1; }
            navStarts.AddRange(found);
        }
        var wormStarts = new List<MethodDefinitionHandle>();
        foreach (string w in WormEntries)
        {
            int dot = w.LastIndexOf('.'); var found = Find(w.Substring(0, dot), w.Substring(dot + 1));
            if (found.Count == 0) { Console.Error.WriteLine($"NavKey: 入口 {w} 不存在"); return 1; }
            wormStarts.AddRange(found);
        }
        string game = File.ReadAllText(a[1]);
        worms = false; var (all, count, cfg) = Walk(pe, navStarts, byName, game);
        worms = true; var (wormAll, wormCount, wormCfg) = Walk(pe, wormStarts, byName, game);
        string raw = Key(all), navkey = Same(raw), wormkey = Same(Key(wormAll));
        File.WriteAllText(a[2], navkey + "\n" + wormkey + "\n");
        Console.WriteLine($"NavKey {navkey}{(navkey == raw ? "" : $"（代码算出 {raw}，按 same.txt 沿用）")}：{count} 个方法，日志调用去掉 {logsDropped} 处、留下 {logsKept} 处，配置 {cfg}；虫键 {wormkey}：{wormCount} 个方法，配置 {wormCfg}");
        if (a.Length > 3) File.WriteAllText(a[3], all + "\n== 虫键 ==\n" + wormAll);
        return 0;
    }

    sealed class Ins
    {
        internal int Off; internal OpCode Op; internal string Text = "", Target, Str; internal List<int> Jumps = new List<int>();
        internal List<MethodDefinitionHandle> Calls = new List<MethodDefinitionHandle>(); internal int Pop, Push;
    }

    static List<Ins> Decode(MethodBodyBlock body, Dictionary<string, List<MethodDefinitionHandle>> byName)
    {
        var list = new List<Ins>(); var il = body.GetILReader();
        while (il.RemainingBytes > 0)
        {
            var x = new Ins { Off = il.Offset };
            short v = il.ReadByte();
            if (v == 0xFE) v = (short)(0xFE00 | il.ReadByte());
            x.Op = ops[v];
            switch (x.Op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget: { int d = (sbyte)il.ReadByte(); x.Jumps.Add(il.Offset + d); break; }
                case OperandType.InlineBrTarget: { int d = il.ReadInt32(); x.Jumps.Add(il.Offset + d); break; }
                case OperandType.InlineSwitch: { int n = il.ReadInt32(); var d = new int[n]; for (int i = 0; i < n; i++) d[i] = il.ReadInt32(); foreach (int k in d) x.Jumps.Add(il.Offset + k); break; }
                case OperandType.ShortInlineI: case OperandType.ShortInlineVar: x.Text = ":" + il.ReadByte(); break;
                case OperandType.InlineVar: x.Text = ":" + il.ReadUInt16(); break;
                case OperandType.InlineI: x.Text = ":" + il.ReadInt32(); break;
                case OperandType.InlineI8: x.Text = ":" + il.ReadInt64(); break;
                case OperandType.ShortInlineR: x.Text = ":" + BitConverter.SingleToInt32Bits(il.ReadSingle()); break;
                case OperandType.InlineR: x.Text = ":" + BitConverter.DoubleToInt64Bits(il.ReadDouble()); break;
                case OperandType.InlineString: x.Str = md.GetUserString(MetadataTokens.UserStringHandle(il.ReadInt32())); x.Text = ":" + JsonSerializer.Serialize(x.Str); break;
                default:
                    {
                        var tok = MetadataTokens.EntityHandle(il.ReadInt32());
                        var calls = new Stack<MethodDefinitionHandle>();
                        x.Target = Member(tok, calls, byName, x.Op); x.Text = ":" + x.Target; x.Calls.AddRange(calls);
                        if (x.Op.OperandType == OperandType.InlineMethod) Arity(tok, x);
                        break;
                    }
            }
            if (x.Op.StackBehaviourPop != StackBehaviour.Varpop) x.Pop = Count(x.Op.StackBehaviourPop);
            if (x.Op.StackBehaviourPush != StackBehaviour.Varpush) x.Push = Count(x.Op.StackBehaviourPush);
            list.Add(x);
        }
        return list;
    }

    static void Arity(EntityHandle tok, Ins x)
    {
        if (tok.Kind == HandleKind.MethodSpecification) tok = md.GetMethodSpecification((MethodSpecificationHandle)tok).Method;
        BlobHandle sig = tok.Kind == HandleKind.MethodDefinition ? md.GetMethodDefinition((MethodDefinitionHandle)tok).Signature
            : tok.Kind == HandleKind.MemberReference ? md.GetMemberReference((MemberReferenceHandle)tok).Signature : default;
        if (sig.IsNil) { x.Pop = -1; return; }
        var r = md.GetBlobReader(sig);
        var ms = new SignatureDecoder<string, object>(new Names(), md, null).DecodeMethodSignature(ref r);
        bool ctor = x.Op == OpCodes.Newobj;
        x.Pop = ms.ParameterTypes.Length + (ms.Header.IsInstance && !ctor ? 1 : 0);
        x.Push = ctor || ms.ReturnType != "Void" ? 1 : 0;
    }

    static int Count(StackBehaviour b) => b switch
    {
        StackBehaviour.Pop0 or StackBehaviour.Push0 => 0,
        StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8 or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi or StackBehaviour.Push1_push1 => 2,
        StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8 or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref or StackBehaviour.Popref_popi_pop1 => 3,
        _ => 1,
    };

    // 日志调用连同算参数的那段直线指令（无跳转、不被跳进、不跨异常块）一起去掉
    static readonly string[] LogCalls = { "RwTerraria.Tribes.NavStore.Say(", "RwTerraria.Core.Log." };
    static int logsDropped, logsKept;
    static bool[] Logs(List<Ins> ins, MethodBodyBlock body)
    {
        var drop = new bool[ins.Count];
        var into = new HashSet<int>(ins.SelectMany(x => x.Jumps));
        foreach (var r in body.ExceptionRegions) { into.Add(r.TryOffset); into.Add(r.TryOffset + r.TryLength); into.Add(r.HandlerOffset); into.Add(r.HandlerOffset + r.HandlerLength); }
        for (int i = 0; i < ins.Count; i++)
        {
            if (ins[i].Target == null || !LogCalls.Any(ins[i].Target.StartsWith)) continue;
            int need = ins[i].Pop, j = i, end = i;
            if (ins[i].Push > 0) end = i + 1 < ins.Count && ins[i + 1].Op == OpCodes.Pop ? i + 1 : -1;
            while (need > 0 && j > 0 && end >= 0)
            {
                j--;
                var x = ins[j];
                if (x.Jumps.Count > 0 || x.Pop < 0 || x.Op.FlowControl != FlowControl.Next && x.Op.FlowControl != FlowControl.Call) { end = -1; break; }
                need += x.Pop - x.Push;
                if (need < 0) end = -1;
            }
            bool ok = end >= 0 && need == 0;
            for (int k = j + 1; ok && k <= end; k++) if (into.Contains(ins[k].Off)) ok = false;
            if (ok) { for (int k = j; k <= end; k++) drop[k] = true; logsDropped++; } else logsKept++;
        }
        return drop;
    }

    static (string all, int count, string config) Walk(PEReader pe, List<MethodDefinitionHandle> starts, Dictionary<string, List<MethodDefinitionHandle>> byName, string game)
    {
        var todo = new Stack<MethodDefinitionHandle>(starts); var seen = new HashSet<MethodDefinitionHandle>();
        gen.Clear();
        var parts = new SortedDictionary<string, string>(StringComparer.Ordinal); var config = new SortedSet<(string, string)>(); bool wholeConfig = false;
        while (todo.Count > 0)
        {
            var h = todo.Pop();
            if (!seen.Add(h)) continue;
            var def = md.GetMethodDefinition(h);
            string owner = TypeName(def.GetDeclaringType()), name = owner + "." + Id(owner, md.GetString(def.Name));
            var sb = new StringBuilder();
            sb.Append(Sig(def.Signature));
            if (def.RelativeVirtualAddress != 0)
            {
                var body = pe.GetMethodBody(def.RelativeVirtualAddress);
                if (!body.LocalSignature.IsNil) sb.Append(" locals ").Append(Sig(md.GetStandaloneSignature(body.LocalSignature).Signature));
                var ins = Decode(body, byName);
                var drop = Logs(ins, body);
                var kept = new int[ins.Count + 1];
                for (int i = 0; i < ins.Count; i++) kept[i + 1] = kept[i] + (drop[i] ? 0 : 1);
                var at = new Dictionary<int, int>(); for (int i = 0; i < ins.Count; i++) at[ins[i].Off] = i; at[body.Size] = ins.Count;
                int K(int off) => at.TryGetValue(off, out int i) ? kept[i] : -1;
                foreach (var r in body.ExceptionRegions) sb.Append($" try{r.Kind}{K(r.TryOffset)},{K(r.TryOffset + r.TryLength)},{K(r.HandlerOffset)},{K(r.HandlerOffset + r.HandlerLength)}");
                string lastString = null;
                for (int i = 0; i < ins.Count; i++)
                {
                    if (drop[i]) continue;
                    var x = ins[i];
                    sb.Append(' ').Append(x.Op.Name).Append(x.Text);
                    foreach (int t in x.Jumps) sb.Append(':').Append(K(t));
                    foreach (var m in x.Calls) todo.Push(m);
                    if (x.Target != null)
                    {
                        if (Readers.TryGetValue(x.Target.Split('(')[0], out string section)) { if (lastString != null) { if (!Rehashed.Contains((section, lastString))) config.Add((section, lastString)); } else wholeConfig = true; }
                        else if (x.Target.StartsWith("RwTerraria.Core.ContentDb.") || x.Target.StartsWith("RwTerraria.Tribes.Roster.get_Cfg")) wholeConfig = true;
                    }
                    lastString = x.Str;
                }
            }
            parts[name + Sig(def.Signature)] = sb.ToString();
        }
        var all = new StringBuilder();
        foreach (var kv in parts) all.Append(kv.Key).Append('\n').Append(kv.Value).Append('\n');
        if (wholeConfig) all.Append("game.json ").Append(game);
        else
        {
            using var doc = JsonDocument.Parse(game, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var clans = doc.RootElement.GetProperty("clans");
            foreach (var (section, key) in config)
                all.Append($"cfg {section}.{key}=").Append(clans.TryGetProperty(section, out var s) && s.TryGetProperty(key, out var v) ? v.GetRawText() : "缺").Append('\n');
        }
        return (all.ToString(), parts.Count, wholeConfig ? "整个 game.json" : string.Join(",", config.Select(c => c.Item1 + "." + c.Item2)));
    }

    static List<MethodDefinitionHandle> Find(string t, string m) =>
        md.MethodDefinitions.Where(h => md.GetString(md.GetMethodDefinition(h).Name) == m && TypeName(md.GetMethodDefinition(h).GetDeclaringType()) == t).ToList();

    static string Key(string all) => string.Concat(SHA256.HashData(Encoding.UTF8.GetBytes(all)).Take(6).Select(b => b.ToString("x2")));

    // 委托只跟到在这些代码里创建的（ldftn）：从外面传进来的委托建图时为空
    static string Member(EntityHandle tok, Stack<MethodDefinitionHandle> todo, Dictionary<string, List<MethodDefinitionHandle>> byName, OpCode op)
    {
        switch (tok.Kind)
        {
            case HandleKind.MethodDefinition:
                {
                    var h = (MethodDefinitionHandle)tok; var d = md.GetMethodDefinition(h);
                    // 读配置的方法当叶子：它读到的值另按键名记进来，不顺着它走进内容加载
                    string full = TypeName(d.GetDeclaringType()) + "." + md.GetString(d.Name);
                    if (!Readers.ContainsKey(full) && (worms || !WormEntries.Contains(full))) todo.Push(h);
                    if ((d.Attributes & MethodAttributes.Virtual) != 0 && (d.Attributes & MethodAttributes.Final) == 0) Overrides(h, d, todo, byName);
                    // 造出来的对象可能经系统接口被调（迭代器的 MoveNext、比较器、ToString…），它的虚方法都算上
                    if (op == OpCodes.Newobj) Virtuals(d.GetDeclaringType(), todo);
                    string owner = TypeName(d.GetDeclaringType()); return owner + "." + Id(owner, md.GetString(d.Name)) + Sig(d.Signature);
                }
            case HandleKind.MethodSpecification:
                {
                    var s = md.GetMethodSpecification((MethodSpecificationHandle)tok);
                    return Member(s.Method, todo, byName, op) + "<" + Sig(s.Signature) + ">";
                }
            case HandleKind.MemberReference:
                {
                    var r = md.GetMemberReference((MemberReferenceHandle)tok);
                    string n = md.GetString(r.Name), parent = Parent(r.Parent);
                    if (r.Parent.Kind == HandleKind.TypeSpecification && Generic(r.Parent) is TypeDefinitionHandle td)
                    {
                        foreach (var mh in md.GetTypeDefinition(td).GetMethods()) if (md.GetString(md.GetMethodDefinition(mh).Name) == n) todo.Push(mh);
                    }
                    return parent + "." + Id(parent, n) + Sig(r.Signature);
                }
            case HandleKind.FieldDefinition:
                {
                    var f = md.GetFieldDefinition((FieldDefinitionHandle)tok);
                    if ((f.Attributes & FieldAttributes.Static) != 0) Cctor(f.GetDeclaringType(), todo);
                    string owner = TypeName(f.GetDeclaringType()); return owner + "." + Id(owner, md.GetString(f.Name)) + " " + Sig(f.Signature);
                }
            case HandleKind.TypeDefinition: if (op == OpCodes.Box || op == OpCodes.Newarr) Virtuals((TypeDefinitionHandle)tok, todo); return TypeName((TypeDefinitionHandle)tok);
            case HandleKind.TypeReference: return TypeRefName((TypeReferenceHandle)tok);
            case HandleKind.TypeSpecification: return Spec(md.GetTypeSpecification((TypeSpecificationHandle)tok).Signature);
            case HandleKind.StandaloneSignature: return Sig(md.GetStandaloneSignature((StandaloneSignatureHandle)tok).Signature);
            default: return tok.Kind.ToString();
        }
    }

    static void Overrides(MethodDefinitionHandle h, MethodDefinition d, Stack<MethodDefinitionHandle> todo, Dictionary<string, List<MethodDefinitionHandle>> byName)
    {
        var owner = d.GetDeclaringType(); string sig = Sig(d.Signature);
        foreach (var o in byName[md.GetString(d.Name)])
        {
            var od = md.GetMethodDefinition(o);
            if (o != h && Sig(od.Signature) == sig && Derives(od.GetDeclaringType(), owner)) todo.Push(o);
        }
    }

    static bool Derives(TypeDefinitionHandle t, TypeDefinitionHandle owner)
    {
        for (int k = 0; k < 32 && !t.IsNil; k++)
        {
            if (t == owner) return true;
            var td = md.GetTypeDefinition(t);
            foreach (var i in td.GetInterfaceImplementations()) if (md.GetInterfaceImplementation(i).Interface is var ih && ih.Kind == HandleKind.TypeDefinition && (TypeDefinitionHandle)ih == owner) return true;
            var b = td.BaseType;
            t = b.Kind == HandleKind.TypeDefinition ? (TypeDefinitionHandle)b : b.Kind == HandleKind.TypeSpecification && Generic(b) is TypeDefinitionHandle g ? g : default;
        }
        return false;
    }

    static void Virtuals(TypeDefinitionHandle t, Stack<MethodDefinitionHandle> todo)
    {
        for (int k = 0; k < 32 && !t.IsNil; k++)
        {
            var td = md.GetTypeDefinition(t);
            foreach (var m in td.GetMethods()) if ((md.GetMethodDefinition(m).Attributes & MethodAttributes.Virtual) != 0) todo.Push(m);
            var b = td.BaseType;
            t = b.Kind == HandleKind.TypeDefinition ? (TypeDefinitionHandle)b : b.Kind == HandleKind.TypeSpecification && Generic(b) is TypeDefinitionHandle g ? g : default;
        }
    }

    static void Cctor(TypeDefinitionHandle t, Stack<MethodDefinitionHandle> todo)
    {
        foreach (var m in md.GetTypeDefinition(t).GetMethods()) if (md.GetString(md.GetMethodDefinition(m).Name) == ".cctor") todo.Push(m);
    }

    // same.txt 每行"新键 旧键 依据"：新键的建图代码和旧键的建出同样的图（逐个核对过变了的方法），沿用旧键和它建好的图
    static string Same(string key)
    {
        string f = Path.Combine(AppContext.BaseDirectory, "..", "same.txt");
        var map = !File.Exists(f) ? new Dictionary<string, string>() : File.ReadAllLines(f).Select(l => l.Split(' ', 3)).Where(x => x.Length >= 2 && x[0].Length == 12).ToDictionary(x => x[0], x => x[1]);
        for (int n = 0; n < 64 && map.TryGetValue(key, out string old); n++) key = old;
        return key;
    }

    static readonly Dictionary<string, string> gen = new Dictionary<string, string>();
    static string Id(string owner, string n) => !n.Contains('<') ? n : gen.TryGetValue(owner + "/" + n, out string c) ? c : gen[owner + "/" + n] = "<gen" + gen.Count + ">";

    static TypeDefinitionHandle? Generic(EntityHandle spec)
    {
        var b = md.GetBlobReader(md.GetTypeSpecification((TypeSpecificationHandle)spec).Signature);
        if (b.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance) return null;
        b.ReadSignatureTypeCode();
        var h = b.ReadTypeHandle();
        return h.Kind == HandleKind.TypeDefinition ? (TypeDefinitionHandle)h : (TypeDefinitionHandle?)null;
    }

    static string Parent(EntityHandle p) => p.Kind switch
    {
        HandleKind.TypeDefinition => TypeName((TypeDefinitionHandle)p),
        HandleKind.TypeReference => TypeRefName((TypeReferenceHandle)p),
        HandleKind.TypeSpecification => Spec(md.GetTypeSpecification((TypeSpecificationHandle)p).Signature),
        HandleKind.MethodDefinition => TypeName(md.GetMethodDefinition((MethodDefinitionHandle)p).GetDeclaringType()),
        _ => p.Kind.ToString(),
    };

    static string TypeName(TypeDefinitionHandle h)
    {
        var t = md.GetTypeDefinition(h);
        string n = md.GetString(t.Name);
        var outer = t.GetDeclaringType();
        if (outer.IsNil) return (md.GetString(t.Namespace) is var ns && ns.Length > 0 ? ns + "." : "") + n;
        string o = TypeName(outer);
        return o + "/" + Id(o, n);
    }

    static string TypeRefName(TypeReferenceHandle h)
    {
        var t = md.GetTypeReference(h);
        string n = md.GetString(t.Name);
        return t.ResolutionScope.Kind == HandleKind.TypeReference ? TypeRefName((TypeReferenceHandle)t.ResolutionScope) + "/" + n : (md.GetString(t.Namespace) is var ns && ns.Length > 0 ? ns + "." : "") + n;
    }

    static string Sig(BlobHandle blob)
    {
        var r = md.GetBlobReader(blob);
        var dec = new SignatureDecoder<string, object>(new Names(), md, null);
        var head = r.ReadSignatureHeader(); r.Reset();
        switch (head.Kind)
        {
            case SignatureKind.Method: case SignatureKind.Property: { var m = dec.DecodeMethodSignature(ref r); return $"({string.Join(",", m.ParameterTypes)}){m.ReturnType}" + (m.GenericParameterCount > 0 ? "`" + m.GenericParameterCount : ""); }
            case SignatureKind.Field: return dec.DecodeFieldSignature(ref r);
            case SignatureKind.LocalVariables: return "[" + string.Join(",", dec.DecodeLocalSignature(ref r)) + "]";
            case SignatureKind.MethodSpecification: return "<" + string.Join(",", dec.DecodeMethodSpecificationSignature(ref r)) + ">";
            default: return dec.DecodeType(ref r);
        }
    }

    // 类型规格的签名直接是一个类型（没有签名头）
    static string Spec(BlobHandle blob) { var r = md.GetBlobReader(blob); return new SignatureDecoder<string, object>(new Names(), md, null).DecodeType(ref r); }

    sealed class Names : ISignatureTypeProvider<string, object>
    {
        public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString();
        public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => TypeName(h);
        public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => TypeRefName(h);
        public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte k) => Spec(md.GetTypeSpecification(h).Signature);
        public string GetSZArrayType(string e) => e + "[]";
        public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
        public string GetByReferenceType(string e) => e + "&";
        public string GetPointerType(string e) => e + "*";
        public string GetPinnedType(string e) => e + " pinned";
        public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
        public string GetGenericTypeParameter(object c, int i) => "!" + i;
        public string GetGenericMethodParameter(object c, int i) => "!!" + i;
        public string GetFunctionPointerType(MethodSignature<string> m) => "fn(" + string.Join(",", m.ParameterTypes) + ")" + m.ReturnType;
        public string GetModifiedType(string mod, string t, bool req) => t + (req ? " modreq " : " modopt ") + mod;
    }
}
