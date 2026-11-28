using System;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace RwTerraria.Core
{
    // 开局前在后台线程把雨世界生物类和本模组的方法先编译好，免得每种生物、每样东西首次出现时主线程卡在 JIT 上。
    // Unity 的 Mono 上 RuntimeHelpers.PrepareMethod 不编译，取函数指针才会。
    internal static class JitWarmup
    {
        internal static void Start() =>
            new Thread(() =>
            {
                try
                {
                    Warm(typeof(Creature).Assembly, t => typeof(Creature).IsAssignableFrom(t) || typeof(ArtificialIntelligence).IsAssignableFrom(t)
                        || typeof(AIModule).IsAssignableFrom(t) || typeof(GraphicsModule).IsAssignableFrom(t));
                }
                catch (Exception e) { Log.Warn("jit warmup: " + e); }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }.Start();

        private static void Warm(Assembly asm, Func<Type, bool> wanted)
        {
            const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int n = 0;
            foreach (Type t in types)
            {
                if (t == null || t.ContainsGenericParameters || !wanted(t)) continue;
                MethodBase[] methods;
                try { methods = t.GetMethods(all).Cast<MethodBase>().Concat(t.GetConstructors(all)).ToArray(); }
                catch (Exception) { continue; }
                foreach (MethodBase m in methods)
                {
                    MethodImplAttributes impl = m.GetMethodImplementationFlags();
                    if (m.IsAbstract || m.ContainsGenericParameters || (m.Attributes & MethodAttributes.PinvokeImpl) != 0
                        || (impl & MethodImplAttributes.CodeTypeMask) != MethodImplAttributes.IL || (impl & MethodImplAttributes.InternalCall) != 0) continue;
                    try { m.MethodHandle.GetFunctionPointer(); n++; }
                    catch (Exception) { }
                }
            }
            Log.Info($"jit warmup {asm.GetName().Name}: {n} methods, {sw.Elapsed.TotalMilliseconds:0} ms");
        }
    }
}
