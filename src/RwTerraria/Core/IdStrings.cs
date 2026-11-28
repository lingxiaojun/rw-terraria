using System.Collections.Generic;

namespace RwTerraria.Core
{
    // 逐帧要用的"前缀+编号"串（贴图路径、语言键、序号）只拼一次，免得每帧产生垃圾。
    internal static class IdStrings
    {
        private static readonly Dictionary<(string, int), string> Cache = new Dictionary<(string, int), string>();

        internal static string Of(string prefix, int n)
        {
            if (!Cache.TryGetValue((prefix, n), out string s)) Cache[(prefix, n)] = s = prefix + n;
            return s;
        }
    }
}
