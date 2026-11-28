using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.VanillaDataSys
{
    /// <summary>从本机 Terraria.exe 导出的泰拉数据；取不到时 Root 为 null，调用方用内置后备值。</summary>
    internal static class VanillaData
    {
        private const int WaitMs = 60000;
        private const int Format = 6;
        private static Process _dump;
        private static Stopwatch _dumpTime;
        private static readonly System.Text.StringBuilder _dumpOutput = new System.Text.StringBuilder();
        private static bool _loaded;
        private static Dictionary<string, object> _root;

        internal static string LoadError { get; private set; }

        internal static string FilePath =>
            Path.Combine(Path.Combine(Application.persistentDataPath, "rwterraria"), "vanilla-" + (TerrariaInstall.Version ?? "unknown") + "-" + DumperStamp + ".json");

        private static string _stamp;

        private static string DumperStamp
        {
            get
            {
                if (_stamp != null) return _stamp;
                try
                {
                    using (var sha = System.Security.Cryptography.SHA1.Create())
                    using (FileStream f = File.OpenRead(DumperPath))
                        _stamp = BitConverter.ToString(sha.ComputeHash(f), 0, 4).Replace("-", "").ToLowerInvariant();
                }
                catch (Exception) { _stamp = "f" + Format; }
                return _stamp;
            }
        }

        private static string DumperPath
        {
            get
            {
                string plugins = Path.GetDirectoryName(typeof(VanillaData).Assembly.Location) ?? "";
                return Path.Combine(Path.Combine(Path.GetDirectoryName(plugins) ?? plugins, "tools"), "TerraDump.exe");
            }
        }

        internal static void StartDumpIfMissing()
        {
            try
            {
                if (!TerrariaInstall.Found || File.Exists(FilePath) || _dump != null) return;
                string exe = DumperPath;
                if (!File.Exists(exe)) { LoadError = "dumper missing: " + exe; MissingDumper = true; return; }
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var psi = new ProcessStartInfo(exe, Quote(Path.Combine(TerrariaInstall.Directory, "Terraria.exe")) + " " + Quote(FilePath))
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                };
                _dump = Process.Start(psi);
                _dumpTime = Stopwatch.StartNew();
                // 边跑边读：输出塞满管道时导出器会停住
                _dump.OutputDataReceived += (s, e) => { if (e.Data != null) lock (_dumpOutput) _dumpOutput.AppendLine(e.Data); };
                _dump.BeginOutputReadLine();
                Log.Info("vanilla data: dumping to " + FilePath);
            }
            catch (Exception e) { LoadError = "dump start failed: " + e.Message; MissingDumper = true; }
        }

        internal static bool Busy => !_loaded && _dump != null && !_dump.HasExited && _dumpTime.ElapsedMilliseconds < WaitMs;

        private static string Quote(string s) => "\"" + s + "\"";

        internal static Dictionary<string, object> Root
        {
            get
            {
                if (_loaded) return _root;
                _loaded = true;
                try
                {
                    StartDumpIfMissing();
                    bool fresh = false;
                    if (_dump != null)
                    {
                        if (!_dump.WaitForExit(Math.Max(0, WaitMs - (int)_dumpTime.ElapsedMilliseconds)))
                        {
                            LoadError = "dump timed out";
                            try { _dump.Kill(); } catch (Exception) { }
                        }
                        else
                        {
                            _dump.WaitForExit();
                            string output;
                            lock (_dumpOutput) output = _dumpOutput.ToString();
                            Log.Info("vanilla data: dumper exit " + _dump.ExitCode + ": " + output.Trim());
                            fresh = _dump.ExitCode == 0;
                            // 泰拉依赖的 XNA 由 Steam 在泰拉首次启动时安装
                            if (!fresh && output.Contains("Microsoft.Xna.Framework")) MissingXna = true;
                        }
                    }
                    string file = File.Exists(FilePath) ? FilePath : Previous();
                    if (file == null) { LoadError = LoadError ?? "no vanilla data"; return null; }
                    if (file != FilePath) Log.Warn($"vanilla data: {LoadError ?? "no current dump"}, falling back to {file}");
                    else if (fresh) RemoveStale();
                    var sw = Stopwatch.StartNew();
                    _root = Json.Deserialize(File.ReadAllText(file)) as Dictionary<string, object>;
                    Log.Info($"vanilla data: loaded {file} in {sw.ElapsedMilliseconds} ms");
                }
                catch (Exception e) { LoadError = e.GetType().Name + ": " + e.Message; _root = null; }
                if (_root == null) Log.Warn("vanilla data unavailable: " + LoadError);
                return _root;
            }
        }

        internal static bool MissingXna { get; private set; }

        internal static bool MissingDumper { get; private set; }

        internal static string Problem => !TerrariaInstall.Found ? "noTerraria" : TerrariaInstall.TooOld ? "oldTerraria" : Root != null ? null : MissingXna ? "noXna" : MissingDumper ? "noDumper" : "noData";

        internal static string LogPath => Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log");

        private static IEnumerable<string> OtherDumps()
        {
            string dir = Path.GetDirectoryName(FilePath);
            if (!Directory.Exists(dir)) yield break;
            foreach (string f in Directory.GetFiles(dir, "vanilla-*.json"))
                if (!string.Equals(Path.GetFileName(f), Path.GetFileName(FilePath), StringComparison.OrdinalIgnoreCase)) yield return f;
        }

        private static string Previous()
        {
            string best = null;
            foreach (string f in OtherDumps())
                if (best == null || File.GetLastWriteTimeUtc(f) > File.GetLastWriteTimeUtc(best)) best = f;
            return best;
        }

        private static void RemoveStale()
        {
            foreach (string f in new List<string>(OtherDumps()))
                try { File.Delete(f); }
                catch (Exception e) { Log.Warn($"vanilla data: could not delete {f}: {e.Message}"); }
        }

        internal static List<object> List(string key) => Root != null && Root.TryGetValue(key, out object v) ? v as List<object> : null;

        // 只在加载时读一次的大节：读完从树上摘掉，免得几十万个节点常驻、拖长每次 GC
        internal static List<object> Take(string key)
        {
            List<object> l = List(key);
            Root?.Remove(key);
            return l;
        }

        internal static Dictionary<string, object> Dict(string key) => Root != null && Root.TryGetValue(key, out object v) ? v as Dictionary<string, object> : null;

        internal static int Int(Dictionary<string, object> d, string key, int def = 0) => Core.ContentDb.Int(d, key, def);
        internal static float Float(Dictionary<string, object> d, string key, float def = 0f) => Core.ContentDb.Float(d, key, def);
        internal static bool Bool(Dictionary<string, object> d, string key) => d != null && d.TryGetValue(key, out object v) && v is bool b && b;
        internal static string Str(Dictionary<string, object> d, string key) => d != null && d.TryGetValue(key, out object v) ? v as string : null;

        internal static int[] Ints(object o)
        {
            if (!(o is List<object> l)) return null;
            var r = new int[l.Count];
            for (int i = 0; i < l.Count; i++) r[i] = Convert.ToInt32(l[i]);
            return r;
        }
    }
}
