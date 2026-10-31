using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RwTerraria.Progression
{
    // 本 mod 的世界数据（标记与键值）：回滚类键（Saves.SaveKeys 声明）存在 SaveState、只随冬眠写盘；其余存在 DeathPersistentSaveData、死亡也保存。
    // 里程碑（Milestone 作用域）期间写的回滚类键在死亡保留处也写一份，读时合并。值不能含 '<' 和 '='。
    internal static class SaveFlags
    {
        private sealed class Store
        {
            internal List<string> Strings;
            internal string Flags, Values, Sep;
        }

        private static readonly Store Dpsd = new Store { Flags = "RWTERRARIA<dpB>", Values = "RWTERRARIAVAL<dpB>", Sep = "<dpC>" };
        private static readonly Store Saved = new Store { Flags = "RWTWORLD<svB>", Values = "RWTWORLDVAL<svB>", Sep = "<svC>" };

        private static int _milestone;

        private sealed class MilestoneScope : IDisposable
        {
            public void Dispose() => _milestone--;
        }

        internal static bool InMilestone => _milestone > 0;

        internal static IDisposable Milestone()
        {
            _milestone++;
            return new MilestoneScope();
        }

        private static bool RollsBack(string key) => Saves.SaveKeys.Of(key)?.RollsBack ?? false;

        private static Store DpsdOf(RainWorldGame game) => With(Dpsd, Stages.Data(game ?? Stages.CurrentGame)?.unrecognizedSaveStrings);

        private static Store SavedOf(RainWorldGame game) => With(Saved, ((game ?? Stages.CurrentGame)?.session as StoryGameSession)?.saveState?.unrecognizedSaveStrings);

        private static Store[] Of(RainWorldGame game, string key) =>
            RollsBack(key) ? new[] { SavedOf(game), DpsdOf(game) } : new[] { DpsdOf(game) };

        private static Store[] WriteTo(RainWorldGame game, string key) =>
            RollsBack(key) && !InMilestone ? new[] { SavedOf(game) } : Of(game, key);

        private static Store With(Store kind, List<string> strings) =>
            strings == null ? null : new Store { Strings = strings, Flags = kind.Flags, Values = kind.Values, Sep = kind.Sep };

        internal static bool Has(RainWorldGame game, string flag)
        {
            foreach (Store s in Of(game, flag))
                if (Read(s, false).Contains(flag)) return true;
            return false;
        }

        internal static void Set(RainWorldGame game, string flag)
        {
            foreach (Store s in WriteTo(game, flag))
            {
                HashSet<string> flags = Read(s, false);
                if (s != null && flags.Add(flag)) Write(s, false, flags);
            }
            Online.OnlineModule.FlagChanged(Online.OnlineModule.FlagOp.Set, flag, null, false, InMilestone);
        }

        internal static void Clear(RainWorldGame game, string flag)
        {
            foreach (Store s in Of(game, flag))
            {
                HashSet<string> flags = Read(s, false);
                if (s != null && flags.Remove(flag)) Write(s, false, flags);
            }
            Online.OnlineModule.FlagChanged(Online.OnlineModule.FlagOp.Clear, flag, null, false, InMilestone);
        }

        internal static List<string> WithPrefix(RainWorldGame game, string prefix)
        {
            var r = new List<string>();
            foreach (Store s in new[] { SavedOf(game), DpsdOf(game) })
                foreach (string f in Read(s, false))
                    if (f.StartsWith(prefix) && !r.Contains(f.Substring(prefix.Length))) r.Add(f.Substring(prefix.Length));
            return r;
        }

        internal static HashSet<string> Keys(RainWorldGame game)
        {
            var r = new HashSet<string>();
            foreach (Store s in new[] { SavedOf(game), DpsdOf(game) })
            {
                r.UnionWith(Read(s, false));
                foreach (string e in Read(s, true)) r.Add(e.Substring(0, Math.Max(0, e.IndexOf('='))));
            }
            return r;
        }

        internal static string Value(RainWorldGame game, string key)
        {
            foreach (Store s in Of(game, key))
            {
                string v = Value(s, key);
                if (v != null) return v;
            }
            return null;
        }

        internal static string Value(DeathPersistentSaveData d, string key) => Value(With(Dpsd, d?.unrecognizedSaveStrings), key);

        private static string Value(Store s, string key)
        {
            foreach (string e in Read(s, true))
                if (e.Length > key.Length && e[key.Length] == '=' && e.StartsWith(key)) return e.Substring(key.Length + 1);
            return null;
        }

        internal static List<string> Values(RainWorldGame game, string key)
        {
            var r = new List<string>();
            foreach (Store s in Of(game, key))
            {
                string v = Value(s, key);
                if (v != null) r.Add(v);
            }
            return r;
        }

        internal static void SetValue(RainWorldGame game, string key, string value, bool everywhere = false)
        {
            foreach (Store s in value == null || everywhere ? Of(game, key) : WriteTo(game, key)) SetValue(s, key, value);
            Online.OnlineModule.FlagChanged(Online.OnlineModule.FlagOp.Value, key, value, everywhere, InMilestone);
        }

        internal static void SetValue(DeathPersistentSaveData d, string key, string value) => SetValue(With(Dpsd, d?.unrecognizedSaveStrings), key, value);

        private static void SetValue(Store s, string key, string value)
        {
            if (s == null) return;
            HashSet<string> entries = Read(s, true);
            entries.RemoveWhere(e => e.Length > key.Length && e[key.Length] == '=' && e.StartsWith(key));
            if (value != null) entries.Add(key + "=" + value);
            Write(s, true, entries);
        }

        /// <summary>返回新键，null 为删除；标记的 value 为 null，键值可改 value。</summary>
        internal delegate string KeyMap(string key, ref string value);

        internal static void Remap(List<string> strings, bool deathPersistent, KeyMap map)
        {
            Store s = With(deathPersistent ? Dpsd : Saved, strings);
            var flags = new HashSet<string>();
            foreach (string f in Read(s, false))
            {
                string none = null;
                string k = map(f, ref none);
                if (k != null) flags.Add(k);
            }
            // 改名撞上已有的键：story: 下的计数相加，其余保留已有的值
            var raw = new HashSet<string>();
            var kept = new Dictionary<string, string>();
            var moved = new List<KeyValuePair<string, string>>();
            foreach (string e in Read(s, true))
            {
                int i = e.IndexOf('=');
                if (i <= 0) { raw.Add(e); continue; }
                string key = e.Substring(0, i), v = e.Substring(i + 1);
                string k = map(key, ref v);
                if (k == null || v == null) continue;
                if (k == key) kept[k] = v;
                else moved.Add(new KeyValuePair<string, string>(k, v));
            }
            foreach (KeyValuePair<string, string> kv in moved)
            {
                if (!kept.TryGetValue(kv.Key, out string old)) kept[kv.Key] = kv.Value;
                else if (kv.Key.StartsWith("story:") && int.TryParse(old, out int a) && int.TryParse(kv.Value, out int b)) kept[kv.Key] = (a + b).ToString();
                else Core.Log.Info($"save key {kv.Key}: renamed onto an existing key, kept {old}, dropped {kv.Value}");
            }
            foreach (var kv in kept) raw.Add(kv.Key + "=" + kv.Value);
            Write(s, false, flags);
            Write(s, true, raw);
        }

        private static void Write(Store s, bool values, HashSet<string> entries)
        {
            string prefix = values ? s.Values : s.Flags;
            s.Strings.RemoveAll(e => e.StartsWith(prefix));
            if (entries.Count > 0) s.Strings.Add(prefix + string.Join(s.Sep, new List<string>(entries).ToArray()));
        }

        private static HashSet<string> Read(Store s, bool values)
        {
            var r = new HashSet<string>();
            if (s == null) return r;
            string prefix = values ? s.Values : s.Flags;
            foreach (string e in s.Strings)
                if (e.StartsWith(prefix))
                    foreach (string f in Regex.Split(e.Substring(prefix.Length), Regex.Escape(s.Sep)))
                        if (f.Length > 0) r.Add(f);
            return r;
        }
    }
}
