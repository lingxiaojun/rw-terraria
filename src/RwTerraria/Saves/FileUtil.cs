using System.IO;

namespace RwTerraria.Saves
{
    internal static class FileUtil
    {
        internal static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text);
            if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
            else File.Move(tmp, path);
        }

        /// <summary>读坏的存档换回 .bak；read 解析失败须抛异常。</summary>
        internal static bool RestoreBackup(string path, System.Action<string> read)
        {
            string bak = path + ".bak";
            if (!File.Exists(bak)) return false;
            try { read(File.ReadAllText(bak)); }
            catch { return false; }
            File.Copy(path, path + ".broken", true);
            File.Copy(bak, path, true);
            return true;
        }

        internal static void Backup(string from, string to)
        {
            if (!File.Exists(from) || File.Exists(to)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(from, to);
        }
    }
}
