using System;
using System.Runtime.InteropServices;

// 用游戏自带的 Mono 跑模拟器（host 模拟器.exe 参数...），浮点结果和游戏一致
static class Program
{
    const string Dll = @"E:\steam\steamapps\common\Rain World\MonoBleedingEdge\EmbedRuntime\mono-2.0-bdwgc.dll";
    [DllImport(Dll)] static extern void mono_set_dirs([MarshalAs(UnmanagedType.LPUTF8Str)] string lib, [MarshalAs(UnmanagedType.LPUTF8Str)] string etc);
    [DllImport(Dll)] static extern void mono_set_assemblies_path([MarshalAs(UnmanagedType.LPUTF8Str)] string path);
    [DllImport(Dll)] static extern void mono_config_parse(IntPtr file);
    [DllImport(Dll)] static extern IntPtr mono_jit_init_version([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string version);
    [DllImport(Dll)] static extern IntPtr mono_domain_assembly_open(IntPtr domain, [MarshalAs(UnmanagedType.LPUTF8Str)] string path);
    [DllImport(Dll)] static extern int mono_jit_exec(IntPtr domain, IntPtr assembly, int argc, IntPtr[] argv);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectory(string path);

    // PROF=1：量主线程上本模组各方法的总耗时和自身耗时，跑完打出最耗的
    [DllImport(Dll)] static extern IntPtr mono_profiler_create(IntPtr prof);
    [DllImport(Dll)] static extern void mono_profiler_set_call_instrumentation_filter_callback(IntPtr h, Filter cb);
    [DllImport(Dll)] static extern void mono_profiler_set_method_enter_callback(IntPtr h, Call cb);
    [DllImport(Dll)] static extern void mono_profiler_set_method_leave_callback(IntPtr h, Call cb);
    [DllImport(Dll)] static extern void mono_profiler_set_method_tail_call_callback(IntPtr h, Tail cb);
    [DllImport(Dll)] static extern void mono_profiler_set_method_exception_leave_callback(IntPtr h, Exc cb);
    [DllImport(Dll)] static extern IntPtr mono_method_full_name(IntPtr method, int signature);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport(Dll)] static extern void mono_profiler_enable_allocations();
    [DllImport(Dll)] static extern void mono_profiler_set_gc_allocation_callback(IntPtr h, Alloc cb);
    [DllImport(Dll)] static extern uint mono_object_get_size(IntPtr obj);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Alloc(IntPtr prof, IntPtr obj);
    static Alloc alloc; static IntPtr bytes;

    // ALLOC=1：按线程累计分配字节，表地址放进环境变量 ALLOCPTR 供模拟器探针读
    static void Allocs()
    {
        bytes = Marshal.AllocHGlobal(65536 * 8);
        for (int i = 0; i < 65536; i++) Marshal.WriteInt64(bytes, i * 8, 0);
        Environment.SetEnvironmentVariable("ALLOCPTR", bytes.ToInt64().ToString());
        IntPtr h = mono_profiler_create(IntPtr.Zero);
        alloc = (p, o) => { IntPtr slot = bytes + (int)(GetCurrentThreadId() & 0xFFFF) * 8; Marshal.WriteInt64(slot, Marshal.ReadInt64(slot) + mono_object_get_size(o)); };
        mono_profiler_enable_allocations();
        mono_profiler_set_gc_allocation_callback(h, alloc);
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Filter(IntPtr prof, IntPtr method);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Call(IntPtr prof, IntPtr method, IntPtr ctx);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Tail(IntPtr prof, IntPtr method, IntPtr target);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Exc(IntPtr prof, IntPtr method, IntPtr exc);
    static Filter filter; static Call enter, leave; static Tail tail; static Exc exc;
    static uint main;
    static readonly System.Collections.Generic.Dictionary<IntPtr, string> names = new System.Collections.Generic.Dictionary<IntPtr, string>();
    static readonly System.Collections.Generic.Dictionary<IntPtr, (double incl, double self, long n)> stats = new System.Collections.Generic.Dictionary<IntPtr, (double, double, long)>();
    static readonly System.Collections.Generic.List<(IntPtr m, long t0, long child)> stack = new System.Collections.Generic.List<(IntPtr, long, long)>();
    static void Pop()
    {
        if (stack.Count == 0) return;
        var f = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1);
        long now = System.Diagnostics.Stopwatch.GetTimestamp(), dt = now - f.t0;
        stats.TryGetValue(f.m, out var s); stats[f.m] = (s.incl + dt, s.self + (dt - f.child), s.n + 1);
        if (stack.Count > 0) { var p = stack[stack.Count - 1]; stack[stack.Count - 1] = (p.m, p.t0, p.child + dt); }
    }
    static void Prof()
    {
        main = GetCurrentThreadId();
        IntPtr h = mono_profiler_create(IntPtr.Zero);
        filter = (p, m) =>
        {
            IntPtr q = mono_method_full_name(m, 0); string n = Marshal.PtrToStringAnsi(q) ?? "";
            if (n == "Sim:MeasureOn") { lock (names) names[m] = n; return 1 << 1; }
            if (!n.StartsWith("RwTerraria.")) return 0;
            lock (names) names[m] = n;
            return (1 << 1) | (1 << 3) | (1 << 5) | (1 << 6);
        };
        enter = (p, m, c) =>
        {
            if (GetCurrentThreadId() != main) return;
            if (names.TryGetValue(m, out var nm) && nm == "Sim:MeasureOn") { stats.Clear(); stack.Clear(); return; }
            stack.Add((m, System.Diagnostics.Stopwatch.GetTimestamp(), 0));
        };
        leave = (p, m, c) => { if (GetCurrentThreadId() == main) Pop(); };
        tail = (p, m, t) => { if (GetCurrentThreadId() == main) Pop(); };
        exc = (p, m, e) => { if (GetCurrentThreadId() == main) Pop(); };
        mono_profiler_set_call_instrumentation_filter_callback(h, filter);
        mono_profiler_set_method_enter_callback(h, enter);
        mono_profiler_set_method_leave_callback(h, leave);
        mono_profiler_set_method_tail_call_callback(h, tail);
        mono_profiler_set_method_exception_leave_callback(h, exc);
    }
    static void Dump()
    {
        double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        var l = new System.Collections.Generic.List<(string n, double incl, double self, long c)>();
        foreach (var kv in stats) l.Add((names.TryGetValue(kv.Key, out var n) ? n : "?", kv.Value.incl * f, kv.Value.self * f, kv.Value.n));
        l.Sort((a, b) => b.self.CompareTo(a.self));
        Console.WriteLine("PROF 自身耗时前 40（毫秒，主线程）");
        for (int i = 0; i < Math.Min(40, l.Count); i++) Console.WriteLine($"PROF self {l[i].self:0} incl {l[i].incl:0} n {l[i].c} {l[i].n}");
        l.Sort((a, b) => b.incl.CompareTo(a.incl));
        for (int i = 0; i < Math.Min(40, l.Count); i++) Console.WriteLine($"PROFI incl {l[i].incl:0} self {l[i].self:0} n {l[i].c} {l[i].n}");
    }

    static int Main(string[] args)
    {
        string rw = @"E:\steam\steamapps\common\Rain World";
        SetDllDirectory(rw + @"\MonoBleedingEdge\EmbedRuntime");   // MonoPosixHelper（DeflateStream 用）
        mono_set_dirs(rw + @"\RainWorld_Data\Managed", rw + @"\MonoBleedingEdge\etc");
        string patched = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(args[0])), "patched");
        mono_set_assemblies_path(patched + ";" + rw + @"\RainWorld_Data\Managed");
        mono_config_parse(IntPtr.Zero);
        bool prof = Environment.GetEnvironmentVariable("PROF") == "1";
        if (prof) Prof();
        if (Environment.GetEnvironmentVariable("ALLOC") == "1") Allocs();
        IntPtr d = mono_jit_init_version("sim", "v4.0.30319");
        IntPtr a = mono_domain_assembly_open(d, args[0]);
        if (a == IntPtr.Zero) { Console.Error.WriteLine("打不开 " + args[0]); return 2; }
        var argv = Array.ConvertAll(args, x => { byte[] b = System.Text.Encoding.UTF8.GetBytes(x + "\0"); IntPtr q = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, q, b.Length); return q; });
        int r = mono_jit_exec(d, a, argv.Length, argv);
        if (prof) Dump();
        return r;
    }
}
