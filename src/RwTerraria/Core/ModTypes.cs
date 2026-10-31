using System;
using System.Linq;
using System.Reflection;

namespace RwTerraria.Core
{
    // 本程序集的全部类型，供按反射收集的注册表用；联机模式的类型继承 Rain Meadow，没启用 Meadow 时加载不了，跳过。
    internal static class ModTypes
    {
        internal static readonly Type[] All = Load();

        private static Type[] Load()
        {
            try { return typeof(ModTypes).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { return e.Types.Where(t => t != null).ToArray(); }
        }
    }
}
