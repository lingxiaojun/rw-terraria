using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace RwTerraria.Core
{
    // 已部署 mod（插件 dll 与 content/）的指纹：配方审计记下它，wiki 据此核对审计是否仍对应当前部署。游戏与 ContentWiki 共用。
    internal static class ModStamp
    {
        internal static string Of(string modDir)
        {
            string root = Path.GetFullPath(modDir).TrimEnd('\\', '/');
            var files = new List<string>();
            string dll = Path.Combine(root, "plugins", "RwTerraria.dll");
            if (File.Exists(dll)) files.Add(dll);
            string content = Path.Combine(root, "content");
            if (Directory.Exists(content)) files.AddRange(Directory.GetFiles(content, "*", SearchOption.AllDirectories));
            using (var buf = new MemoryStream())
            {
                foreach (string f in files.OrderBy(f => f.Substring(root.Length), StringComparer.Ordinal))
                {
                    byte[] name = Encoding.UTF8.GetBytes(f.Substring(root.Length));
                    buf.Write(name, 0, name.Length);
                    byte[] data = File.ReadAllBytes(f);
                    buf.Write(data, 0, data.Length);
                }
                byte[] hash = SHA256.Create().ComputeHash(buf.ToArray());
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
