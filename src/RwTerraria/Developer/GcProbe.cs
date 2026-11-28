using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using RwTerraria.Core;

namespace RwTerraria.Developer
{
    // GC 探针：记下含 GC 的帧耗时，并经 Mono 运行时接口按持有者和类型统计全部存活对象、追踪分配，日志行以 GCPROBE 开头。
    internal static unsafe class GcProbe
    {
        private const string Mono = "mono-2.0-bdwgc";
        [DllImport(Mono)] private static extern IntPtr mono_profiler_create(IntPtr prof);
        [DllImport(Mono)] private static extern IntPtr mono_unity_liveness_calculation_begin(IntPtr filter, uint maxCount, ObjectsCb cb, IntPtr userData, IntPtr onStart, IntPtr onStop);
        [DllImport(Mono)] private static extern void mono_unity_liveness_calculation_end(IntPtr state);
        [DllImport(Mono)] private static extern void mono_unity_liveness_calculation_from_root(IntPtr root, IntPtr state);
        [DllImport(Mono)] private static extern void mono_unity_liveness_calculation_from_statics(IntPtr state);
        [DllImport(Mono)] private static extern void mono_unity_gc_handles_foreach_get_target(HandleCb cb, IntPtr userData);
        [DllImport(Mono)] private static extern IntPtr mono_gchandle_get_target(uint handle);
        [DllImport(Mono)] private static extern IntPtr mono_get_string_class();
        [DllImport(Mono)] private static extern int mono_class_get_rank(IntPtr klass);
        [DllImport(Mono)] private static extern IntPtr mono_class_get_element_class(IntPtr klass);
        [DllImport(Mono)] private static extern int mono_class_array_element_size(IntPtr klass);
        [DllImport(Mono)] private static extern int mono_class_instance_size(IntPtr klass);
        [DllImport(Mono)] private static extern IntPtr mono_class_get_type(IntPtr klass);
        [DllImport(Mono)] private static extern IntPtr mono_type_get_name(IntPtr type);
        [DllImport(Mono)] private static extern IntPtr mono_class_get_image(IntPtr klass);
        [DllImport(Mono)] private static extern IntPtr mono_image_get_name(IntPtr image);
        [DllImport(Mono)] private static extern void mono_free(IntPtr p);
        [DllImport(Mono)] private static extern int mono_profiler_enable_allocations();
        [DllImport(Mono)] private static extern void mono_profiler_set_gc_allocation_callback(IntPtr handle, AllocCb cb);
        [DllImport(Mono)] private static extern IntPtr mono_object_get_class(IntPtr obj);
        [DllImport(Mono)] private static extern uint mono_object_get_size(IntPtr obj);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void ObjectsCb(IntPtr* objects, int count, IntPtr userData);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void HandleCb(IntPtr target, IntPtr userData);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void AllocCb(IntPtr prof, IntPtr obj);

        private const double Mb = 1048576.0;

        // ---- 停顿记录：按帧看 GC 次数有没有变，记下那一帧的耗时。不用运行时的 GC 事件回调：它在所有线程停住时回到托管代码，会偶发死锁
        private static IntPtr _profiler;
        private static long _frameAt;
        private static int _gcSeen = -1;

        internal static void Watch()
        {
            if (_gcSeen >= 0) return;
            _gcSeen = GC.CollectionCount(0);
            _frameAt = Stopwatch.GetTimestamp();
            _profiler = mono_profiler_create(IntPtr.Zero);
            On.RainWorld.Update += (orig, self) => { orig(self); Flush(); AllocTick(); };
            Log.Info("GCPROBE watching GC frames");
        }

        private static void Flush()
        {
            long now = Stopwatch.GetTimestamp();
            int gc = GC.CollectionCount(0);
            if (gc != _gcSeen)
                Log.Info($"GCPROBE frame with {gc - _gcSeen} GC: {Ms(now - _frameAt):0.0} ms since last frame, heap {GC.GetTotalMemory(false) / Mb:0} MB, gc count {gc}");
            _gcSeen = gc;
            _frameAt = now;
        }

        private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        // ---- 存活对象统计：按 (类型, 持有者) 累计；世界停住时只碰预分配数组
        private const int Slots = 1 << 18;
        private static long[] _klass, _count, _bytes;
        private static int[] _owner;
        private static int _bucket, _used;
        private static long _dropped;
        private static IntPtr _string;
        private static ObjectsCb _onObjects;
        private static HandleCb _onHandle;
        private static IntPtr[] _handles;
        private static int _handleCount;

        private static void OnObjects(IntPtr* objects, int count, IntPtr userData)
        {
            for (int i = 0; i < count; i++) Add(objects[i]);
        }

        // 遍历期间对象的 vtable 指针最低位被打了标记，类型要自己剥掉标记再读
        private static void Add(IntPtr obj)
        {
            IntPtr klass = *(IntPtr*)(*(long*)obj & ~1L);
            long size;
            if (klass == _string) size = 20 + 2L * *(int*)((byte*)obj + 16);
            else if (mono_class_get_rank(klass) > 0) size = 32 + *(long*)((byte*)obj + 24) * mono_class_array_element_size(mono_class_get_element_class(klass));
            else size = mono_class_instance_size(klass);
            size = (size + 7) & ~7L;
            long key = (long)klass * 31 + _bucket;
            if (_used > Slots * 3 / 4) { _dropped += size; return; }
            for (int s = (int)((ulong)key * 0x9E3779B97F4A7C15UL >> 46); ; s = (s + 1) & (Slots - 1))
            {
                if (_klass[s] == 0) { _klass[s] = (long)klass; _owner[s] = _bucket; _used++; }
                else if (_klass[s] != (long)klass || _owner[s] != _bucket) continue;
                _count[s]++;
                _bytes[s] += size;
                return;
            }
        }

        private static void OnHandle(IntPtr target, IntPtr userData)
        {
            if (target != IntPtr.Zero && _handleCount < _handles.Length) _handles[_handleCount++] = target;
        }

        private static IntPtr AddressOf(object o)
        {
            GCHandle h = GCHandle.Alloc(o);
            try { return mono_gchandle_get_target((uint)(long)GCHandle.ToIntPtr(h)); }
            finally { h.Free(); }
        }

        private static string TypeName(IntPtr klass)
        {
            IntPtr p = mono_type_get_name(mono_class_get_type(klass));
            string s = Marshal.PtrToStringAnsi(p);
            mono_free(p);
            return s;
        }

        private static string ImageName(IntPtr klass) => Marshal.PtrToStringAnsi(mono_image_get_name(mono_class_get_image(klass)));

        // ---- 分配追踪：每次分配按类型计数；每分配 SampleBytes 字节抓一次调用栈，按分配位置估算各处产生的垃圾
        private const long SampleBytes = 64 * 1024;
        private static AllocCb _onAlloc;
        [ThreadStatic] private static bool _inAlloc;
        private static readonly object AllocLock = new object();
        private static Dictionary<IntPtr, long[]> _allocTypes;
        private static Dictionary<string, long> _allocSites;
        private static long _allocBytes, _allocCount, _sampleLeft, _allocFrom, _allocUntil;
        private static int _allocGc0;

        internal static void TraceAllocations(float seconds)
        {
            Watch();
            if (_allocUntil != 0) return;
            if (mono_profiler_enable_allocations() == 0) { Log.Warn("GCPROBE allocation tracing is not available on this runtime"); return; }
            _allocTypes = new Dictionary<IntPtr, long[]>();
            _allocSites = new Dictionary<string, long>();
            _onAlloc = _onAlloc ?? OnAlloc;
            object warm = new object();
            _sampleLeft = 0;
            OnAlloc(IntPtr.Zero, AddressOf(warm));
            _allocTypes.Clear(); _allocSites.Clear();
            _allocBytes = _allocCount = 0;
            _sampleLeft = SampleBytes;
            _allocGc0 = GC.CollectionCount(0);
            _allocFrom = Stopwatch.GetTimestamp();
            _allocUntil = _allocFrom + (long)(seconds * Stopwatch.Frequency);
            mono_profiler_set_gc_allocation_callback(_profiler, _onAlloc);
            Log.Info($"GCPROBE tracing allocations for {seconds:0} s");
        }

        private static void OnAlloc(IntPtr prof, IntPtr obj)
        {
            if (_inAlloc) return;
            _inAlloc = true;
            try
            {
                IntPtr klass = mono_object_get_class(obj);
                long size = mono_object_get_size(obj);
                bool sample = false;
                lock (AllocLock)
                {
                    _allocBytes += size;
                    _allocCount++;
                    if (!_allocTypes.TryGetValue(klass, out long[] t)) _allocTypes[klass] = t = new long[2];
                    t[0]++;
                    t[1] += size;
                    _sampleLeft -= size;
                    if (_sampleLeft <= 0) { _sampleLeft += SampleBytes; sample = true; }
                }
                if (!sample) return;
                string site = Site(new StackTrace(1, false));
                lock (AllocLock) { _allocSites.TryGetValue(site, out long n); _allocSites[site] = n + SampleBytes; }
            }
            finally { _inAlloc = false; }
        }

        // 跳过运行库自身的帧，取最先出现的三个不同类型的模组或游戏代码帧作为分配位置
        private static string Site(StackTrace st)
        {
            var parts = new List<string>(3);
            Type last = null;
            for (int i = 0; i < st.FrameCount && parts.Count < 3; i++)
            {
                MethodBase m = st.GetFrame(i)?.GetMethod();
                Type t = m?.DeclaringType;
                if (t == null || t == typeof(GcProbe) || t == last) continue;
                string ns = t.Namespace ?? "";
                if (parts.Count == 0 && (ns.StartsWith("System") || ns.StartsWith("Mono"))) continue;
                parts.Add(t.Name + "." + m.Name);
                last = t;
            }
            return parts.Count == 0 ? "(runtime only)" : string.Join(" < ", parts);
        }

        private static void AllocTick()
        {
            if (_allocUntil == 0 || Stopwatch.GetTimestamp() < _allocUntil) return;
            mono_profiler_set_gc_allocation_callback(_profiler, null);
            double sec = Ms(Stopwatch.GetTimestamp() - _allocFrom) / 1000.0;
            _allocUntil = 0;
            List<KeyValuePair<IntPtr, long[]>> types;
            List<KeyValuePair<string, long>> sites;
            lock (AllocLock) { types = _allocTypes.ToList(); sites = _allocSites.ToList(); }
            Log.Info($"GCPROBE allocations over {sec:0} s: {_allocBytes / Mb / sec:0.00} MB/s, {_allocCount / sec:N0} objects/s, {GC.CollectionCount(0) - _allocGc0} GCs");
            Log.Info("GCPROBE allocated types (MB/s, objects/s):");
            foreach (var kv in types.OrderByDescending(kv => kv.Value[1]).Take(20))
                Log.Info($"GCPROBE {kv.Value[1] / Mb / sec,7:0.000} {kv.Value[0] / sec,9:N0}  {TypeName(kv.Key)}");
            Log.Info($"GCPROBE allocation sites (MB/s, sampled every {SampleBytes / 1024} KB):");
            foreach (var kv in sites.OrderByDescending(kv => kv.Value).Take(30))
                Log.Info($"GCPROBE {kv.Value / Mb / sec,7:0.000}  {kv.Key}");
            _allocTypes = null; _allocSites = null;
        }

        internal static string Snapshot()
        {
            Watch();
            var clock = Stopwatch.StartNew();
            GC.Collect();
            double fullMs = clock.Elapsed.TotalMilliseconds;
            long heap = GC.GetTotalMemory(false);

            // 持有者：游戏与本模组程序集的每个静态字段各算一个，其余静态合成一项，GC 句柄按目标类型分组。
            // 先走游戏的：模组的附加表以游戏对象为键，先走模组会把整个游戏世界记到模组名下；总登记表 GameTable.All 不算持有者，各表按自己的字段计
            var names = new List<string>();
            var ids = new Dictionary<string, int>();
            int Id(string n) { if (!ids.TryGetValue(n, out int i)) { ids[n] = i = names.Count; names.Add(n); } return i; }
            // 静态值装进单元素数组再遍历：根对象本身也被标记，后面的遍历不会重复计入
            var roots = new List<(int owner, IntPtr obj)>();
            var keep = new List<object>();
            foreach (Assembly asm in new[] { typeof(RainWorld).Assembly, typeof(GcProbe).Assembly })
            {
                string tag = asm == typeof(GcProbe).Assembly ? "mod:" : "game:";
                Type[] types;
                try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (Type t in types)
                {
                    if (t.ContainsGenericParameters) continue;
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (f.IsLiteral || f.FieldType.IsValueType) continue;
                        object v;
                        try { v = f.GetValue(null); } catch { continue; }
                        // 弱表不留住键，但遍历会把它当强引用，先走到它就把别处留住的房间、生物都记到它名下
                        if (v == null || v is string || v == GameTable.All || v.GetType().IsGenericType && v.GetType().GetGenericTypeDefinition() == typeof(System.Runtime.CompilerServices.ConditionalWeakTable<,>)) continue;
                        var holder = new[] { v };
                        keep.Add(holder);
                        roots.Add((Id(tag + t.FullName + "." + f.Name), AddressOf(holder)));
                    }
                }
            }
            int otherStatics = Id("other statics");
            _onHandle = _onHandle ?? OnHandle;
            _handles = new IntPtr[1 << 20];
            _handleCount = 0;
            OnHandle(IntPtr.Zero, IntPtr.Zero);
            mono_unity_gc_handles_foreach_get_target(_onHandle, IntPtr.Zero);
            var handleRoots = new List<(int owner, IntPtr obj)>();
            for (int i = 0; i < _handleCount; i++)
                handleRoots.Add((Id("handle:" + TypeName(*(IntPtr*)*(IntPtr*)_handles[i])), _handles[i]));

            _klass = new long[Slots]; _count = new long[Slots]; _bytes = new long[Slots]; _owner = new int[Slots];
            _string = mono_get_string_class();
            _onObjects = _onObjects ?? OnObjects;
            // 先完整空跑一遍，让各个本机调用桩和回调在世界停住前编译好
            object[] samples = { "warm", new int[1], new object() };
            IntPtr* warm = stackalloc IntPtr[samples.Length];
            for (int i = 0; i < samples.Length; i++) warm[i] = AddressOf(samples[i]);
            if (*(IntPtr*)*(IntPtr*)warm[0] != _string) throw new InvalidOperationException("GC probe: object address lookup does not work on this runtime");
            OnObjects(warm, samples.Length, IntPtr.Zero);
            IntPtr warmState = mono_unity_liveness_calculation_begin(IntPtr.Zero, 1000, _onObjects, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            mono_unity_liveness_calculation_from_root(warm[2], warmState);
            mono_unity_liveness_calculation_from_statics(warmState);
            mono_unity_liveness_calculation_end(warmState);
            GC.KeepAlive(samples);
            Array.Clear(_klass, 0, Slots); Array.Clear(_count, 0, Slots); Array.Clear(_bytes, 0, Slots);
            _used = 0; _dropped = 0;

            // 从这里到 end 世界停住，不能分配托管内存
            var walk = Stopwatch.StartNew();
            IntPtr state = mono_unity_liveness_calculation_begin(IntPtr.Zero, 1 << 20, _onObjects, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            foreach ((int owner, IntPtr obj) in roots)
            {
                _bucket = owner;
                mono_unity_liveness_calculation_from_root(obj, state);
            }
            _bucket = otherStatics;
            mono_unity_liveness_calculation_from_statics(state);
            foreach ((int owner, IntPtr obj) in handleRoots)
            {
                _bucket = owner;
                if ((*(long*)obj & 1) == 0) Add(obj);
                mono_unity_liveness_calculation_from_root(obj, state);
            }
            mono_unity_liveness_calculation_end(state);
            double walkMs = walk.Elapsed.TotalMilliseconds;
            GC.KeepAlive(keep);

            Report(heap, fullMs, walkMs, names);
            _klass = _count = _bytes = null; _owner = null; _handles = null;
            return Lang.Get("developer.world.gcProbeDone", "mb", (heap / Mb).ToString("0"), "path", VanillaDataSys.VanillaData.LogPath);
        }

        private static void Report(long heap, double fullMs, double walkMs, List<string> names)
        {
            var rows = new List<(IntPtr klass, int owner, long count, long bytes)>();
            for (int s = 0; s < Slots; s++)
                if (_klass[s] != 0) rows.Add(((IntPtr)_klass[s], _owner[s], _count[s], _bytes[s]));
            long bytes = rows.Sum(r => r.bytes), count = rows.Sum(r => r.count);
            var typeNames = new Dictionary<IntPtr, string>();
            string TN(IntPtr k) => typeNames.TryGetValue(k, out string n) ? n : typeNames[k] = TypeName(k);
            string Row(long b, long c) => $"{b / Mb,8:0.0} MB {c,10:N0}";

            Log.Info($"GCPROBE heap {heap / Mb:0} MB, full GC {fullMs:0} ms; live objects reached from statics and GC handles: {count:N0}, {bytes / Mb:0} MB (walk {walkMs:0} ms{(_dropped > 0 ? $", {_dropped / Mb:0} MB not itemized: table full" : "")}); the rest {Math.Max(0, heap - bytes) / Mb:0} MB is held only by thread stacks / native memory, or is heap overhead");
            Log.Info("GCPROBE by holder:");
            foreach (var g in rows.GroupBy(r => r.owner).Select(g => (owner: g.Key, b: g.Sum(r => r.bytes), c: g.Sum(r => r.count))).OrderByDescending(g => g.b).Take(30))
                Log.Info($"GCPROBE {Row(g.b, g.c)}  {names[g.owner]}");
            Log.Info("GCPROBE by holder group:");
            foreach (var g in rows.GroupBy(r => Group(names[r.owner])).Select(g => (k: g.Key, b: g.Sum(r => r.bytes), c: g.Sum(r => r.count))).OrderByDescending(g => g.b))
                Log.Info($"GCPROBE {Row(g.b, g.c)}  {g.k}");
            Log.Info("GCPROBE by type (bytes):");
            var types = rows.GroupBy(r => r.klass).Select(g => (k: g.Key, b: g.Sum(r => r.bytes), c: g.Sum(r => r.count))).ToList();
            foreach (var g in types.OrderByDescending(g => g.b).Take(25)) Log.Info($"GCPROBE {Row(g.b, g.c)}  {TN(g.k)} [{ImageName(g.k)}]");
            Log.Info("GCPROBE by type (objects):");
            foreach (var g in types.OrderByDescending(g => g.c).Take(25)) Log.Info($"GCPROBE {Row(g.b, g.c)}  {TN(g.k)} [{ImageName(g.k)}]");
            foreach (var g in rows.GroupBy(r => r.owner).OrderByDescending(g => g.Sum(r => r.bytes)).Take(8))
                Log.Info($"GCPROBE in {names[g.Key]}: {string.Join(", ", g.OrderByDescending(r => r.bytes).Take(6).Select(r => $"{TN(r.klass)} {r.bytes / Mb:0.0} MB x{r.count:N0}"))}");
        }

        private static string Group(string holder)
        {
            if (holder.StartsWith("handle:")) return "GC handles";
            if (holder.StartsWith("mod:")) return "mod statics";
            if (holder.StartsWith("game:")) return "game statics";
            return holder;
        }
    }
}
