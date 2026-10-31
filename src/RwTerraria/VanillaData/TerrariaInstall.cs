using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RwTerraria.Core;

namespace RwTerraria.VanillaDataSys
{
    public static class TerrariaInstall
    {
        private static string _dir;
        private static bool _resolved;

        public static string Directory { get { Resolve(); return _dir; } }
        public static string ContentDir => Directory == null ? null : Path.Combine(Directory, "Content");
        public static bool Found => Directory != null;

        public static string Version
        {
            get
            {
                try
                {
                    string exe = Path.Combine(Directory ?? "", "Terraria.exe");
                    return File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).FileVersion : null;
                }
                catch { return null; }
            }
        }

        /// <summary>内容按 1.4.5 的物品与弹幕编号写成。</summary>
        public static bool TooOld => System.Version.TryParse(Version ?? "", out System.Version v) && v < new System.Version(1, 4, 5);

        private static void Resolve()
        {
            if (_resolved) return;
            _resolved = true;
            foreach (string c in Candidates())
                if (IsInstall(c)) { _dir = Path.GetFullPath(c); Log.Info("terraria install: " + _dir); return; }
            Log.Warn("terraria install not found");
        }

        private static bool IsInstall(string dir)
        {
            try { return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "Terraria.exe")) && File.Exists(Path.Combine(dir, "Content", "Images", "Tiles_0.xnb")); }
            catch { return false; }
        }

        // 玩家不做任何设置：依次试 Steam 为该游戏登记的安装位置、雨世界所在的 Steam 库、Steam 的全部库、GOG、各盘常见的库目录。
        private static IEnumerable<string> Candidates()
        {
            string[] views = { "", @"WOW6432Node\" };
            yield return Environment.GetEnvironmentVariable("RWTERRARIA_DIR");
            foreach (string v in views)
                yield return Reg($@"HKEY_LOCAL_MACHINE\SOFTWARE\{v}Microsoft\Windows\CurrentVersion\Uninstall\Steam App 105600", "InstallLocation");
            string common = null;
            try { common = Path.GetDirectoryName(Path.GetDirectoryName(UnityEngine.Application.dataPath)); }
            catch { }
            if (common != null) yield return Path.Combine(common, "Terraria");

            var steams = new List<string> { Reg(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath") };
            foreach (string v in views) steams.Add(Reg($@"HKEY_LOCAL_MACHINE\SOFTWARE\{v}Valve\Steam", "InstallPath"));
            foreach (string steam in steams)
            {
                if (string.IsNullOrEmpty(steam)) continue;
                yield return Path.Combine(steam, @"steamapps\common\Terraria");
                foreach (string vdf in new[] { @"steamapps\libraryfolders.vdf", @"config\libraryfolders.vdf" })
                    foreach (string lib in ReadLibraries(Path.Combine(steam, vdf)))
                        yield return Path.Combine(lib, @"steamapps\common\Terraria");
            }

            foreach (string v in views)
                yield return Reg($@"HKEY_LOCAL_MACHINE\SOFTWARE\{v}GOG.com\Games\1207665503", "path");

            var drives = new List<string>();
            try { foreach (DriveInfo d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed) drives.Add(d.Name); }
            catch { }
            foreach (string d in drives)
            {
                foreach (string lib in new[] { "SteamLibrary", "Steam", @"Program Files (x86)\Steam", @"Program Files\Steam", @"Games\Steam", @"Games\SteamLibrary" })
                    yield return Path.Combine(d, lib + @"\steamapps\common\Terraria");
                yield return Path.Combine(d, @"GOG Games\Terraria");
            }
        }

        private static string Reg(string key, string name)
        {
            try { return (Registry.GetValue(key, name, null) as string)?.Replace('/', '\\'); }
            catch { return null; }
        }

        private static List<string> ReadLibraries(string vdf)
        {
            var list = new List<string>();
            try
            {
                if (!File.Exists(vdf)) return list;
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    list.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            }
            catch { }
            return list;
        }
    }
}
