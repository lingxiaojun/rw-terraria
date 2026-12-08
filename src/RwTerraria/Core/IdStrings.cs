using System.Collections.Generic;

namespace RwTerraria.Core
{
    // 逐帧要用的"前缀+编号"串（贴图路径、语言键、序号）只拼一次，免得每帧产生垃圾。
    internal static class IdStrings
    {
        private static readonly Dictionary<(string, int, string), string> Cache = new Dictionary<(string, int, string), string>();

        internal static string Of(string prefix, int n, string suffix = "")
        {
            if (!Cache.TryGetValue((prefix, n, suffix), out string s)) Cache[(prefix, n, suffix)] = s = prefix + n + suffix;
            return s;
        }
    }
}
