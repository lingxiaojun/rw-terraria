using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;

// PROBE=类型.方法,...（类型按短名找，方法写 * 挂全部）：计这些方法的主线程/后台耗时，猫耗时超过 PROBEMS（缺省 20）毫秒的拍打一行 PROBE，跑完每个方法打一行 PROBESUM 累计；宿主给了 ALLOC=1 时再列分配字节
// 看门狗总开着：10 秒没走完一拍打出主线程正在哪些挂了计时的方法里，超过 STUCKEXIT（缺省 120）秒就退出
public static class Probe
{
    static string[] names = new string[0]; static long[] ms, bg, sumMs, sumBg; static int[] n, callsMs, callsBg;
    [ThreadStatic] static int[] depth; [ThreadStatic] static long[] t0, a0;
    static long[] allocs; static readonly IntPtr slots = long.TryParse(Environment.GetEnvironmentVariable("ALLOCPTR"), out long ap) ? new IntPtr(ap) : IntPtr.Zero;
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    static long Allocated() => System.Runtime.InteropServices.Marshal.ReadInt64(slots, (int)(GetCurrentThreadId() & 0xFFFF) * 8);
    static int main, gc0, gcMax; static readonly List<ILHook> hooks = new List<ILHook>();
    static readonly double threshold = double.TryParse(Environment.GetEnvironmentVariable("PROBEMS"), out double v) ? v : 20;
    internal static void Install()
    {
        main = Environment.CurrentManagedThreadId; Watch();
        string spec = Environment.GetEnvironmentVariable("PROBE");
        if (string.IsNullOrEmpty(spec)) return;
        var types = typeof(RwTerraria.Tribes.Peril).Assembly.GetTypes();
        var list = new List<(string, MethodInfo)>();
        foreach (string s in spec.Split(','))
        {
            int dot = s.LastIndexOf('.'); string tn = s.Substring(0, dot), mn = s.Substring(dot + 1);
            foreach (var ty in types.Where(x => x.Name == tn))
                foreach (var m in ty.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(m => (mn == "*" ? !m.Name.Contains("<") : m.Name == mn) && !m.IsAbstract && !m.ContainsGenericParameters && m.GetMethodBody() != null))
                    list.Add((mn == "*" ? tn + "." + m.Name : s, m));
        }
        names = list.Select(x => x.Item1).Distinct().ToArray();
        int k = names.Length;
        ms = new long[k]; bg = new long[k]; sumMs = new long[k]; sumBg = new long[k]; n = new int[k]; callsMs = new int[k]; callsBg = new int[k]; allocs = new long[k];
        var enter = typeof(Probe).GetMethod(nameof(Enter)); var leave = typeof(Probe).GetMethod(nameof(Leave));
        foreach (var (s, m) in list)
        {
            int id = Array.IndexOf(names, s);
            try
            {
                hooks.Add(new ILHook(m, il =>
                {
                    var c = new ILCursor(il);
                    c.Emit(OpCodes.Ldc_I4, id); c.Emit(OpCodes.Call, enter);
                    while (c.TryGotoNext(i => i.OpCode == OpCodes.Ret)) { c.Emit(OpCodes.Ldc_I4, id); c.Emit(OpCodes.Call, leave); c.Index++; }
                }));
            }
            catch (Exception e) { Console.WriteLine($"PROBE 挂不上 {s}: {e.Message}"); }
        }
        Console.WriteLine($"PROBE 挂了 {hooks.Count} 个：{string.Join(" ", names)}");
    }

    // 看门狗：主线程上进了还没出的方法
    static readonly List<int> open = new List<int>(); static long lastTick = System.Diagnostics.Stopwatch.GetTimestamp();
    static readonly double stuckExit = double.TryParse(Environment.GetEnvironmentVariable("STUCKEXIT"), out double se) ? se : 120;
    static void Watch()
    {
        new Thread(() => { while (true) { Thread.Sleep(5000); double idle = (System.Diagnostics.Stopwatch.GetTimestamp() - Interlocked.Read(ref lastTick)) * 1.0 / System.Diagnostics.Stopwatch.Frequency;
            if (idle > 10) { string[] now; lock (open) now = open.Select(i => names[i]).ToArray(); Console.WriteLine($"PROBESTUCK {idle:0}s 主线程在: {string.Join(" > ", now)}"); Console.Out.Flush(); }
            if (idle > stuckExit) { Console.WriteLine($"PROBESTUCK 超过 {stuckExit} 秒没走完一拍，退出"); Console.Out.Flush(); Environment.Exit(3); } } }) { IsBackground = true }.Start();
    }

    public static void Enter(int i)
    {
        if (depth == null) { depth = new int[names.Length]; t0 = new long[names.Length]; a0 = new long[names.Length]; }
        Interlocked.Increment(ref n[i]);
        if (Environment.CurrentManagedThreadId == main) lock (open) open.Add(i);
        if (depth[i]++ == 0) { t0[i] = System.Diagnostics.Stopwatch.GetTimestamp(); if (slots != IntPtr.Zero) a0[i] = Allocated(); }
    }
    public static void Leave(int i)
    {
        if (depth == null || depth[i] == 0) return;
        bool onMain = Environment.CurrentManagedThreadId == main;
        if (onMain) lock (open) { int at = open.LastIndexOf(i); if (at >= 0) open.RemoveAt(at); }
        if (--depth[i] > 0) return;
        long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0[i];
        if (slots != IntPtr.Zero) Interlocked.Add(ref allocs[i], Allocated() - a0[i]);
        Interlocked.Add(ref (onMain ? ms : bg)[i], dt); Interlocked.Add(ref (onMain ? sumMs : sumBg)[i], dt); Interlocked.Increment(ref (onMain ? callsMs : callsBg)[i]);
    }
    internal static void Report()
    {
        for (int i = 0; i < names.Length; i++) Console.WriteLine($"PROBESUM {names[i]} 主{Ms(sumMs[i]):0}ms/{callsMs[i]}次 后台{Ms(sumBg[i]):0}ms/{callsBg[i]}次");
        if (slots == IntPtr.Zero) return;
        foreach (int i in Enumerable.Range(0, names.Length).OrderByDescending(i => allocs[i]).Take(30)) Console.WriteLine($"PROBEALLOC {allocs[i] / 1048576.0:0.0}MB {names[i]}");
    }
    static double Ms(long t) => t * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    internal static void Flush(double cats, long clock)
    {
        Interlocked.Exchange(ref lastTick, System.Diagnostics.Stopwatch.GetTimestamp());
        if (names.Length == 0) return;
        if (cats > threshold)
            Console.WriteLine($"PROBE {clock} 猫{cats:0.0} {(GC.CollectionCount(0) != gc0 ? "GC" + (GC.CollectionCount(GC.MaxGeneration) != gcMax ? "全 " : " ") : "")}" + string.Join(" ", Enumerable.Range(0, names.Length).Where(i => n[i] > 0 || bg[i] > 0).OrderByDescending(i => Math.Max(ms[i], bg[i])).Select(i => $"{names[i]}={Ms(ms[i]):0.0}/{Ms(bg[i]):0.0}/{n[i]}")));
        gc0 = GC.CollectionCount(0); gcMax = GC.CollectionCount(GC.MaxGeneration);
        for (int i = 0; i < names.Length; i++) { Interlocked.Exchange(ref ms[i], 0); Interlocked.Exchange(ref bg[i], 0); Interlocked.Exchange(ref n[i], 0); }
        if (depth != null) Array.Clear(depth, 0, depth.Length);
        lock (open) open.Clear();
    }
}
