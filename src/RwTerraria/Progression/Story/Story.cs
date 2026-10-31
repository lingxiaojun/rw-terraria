using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Progression
{
    // 剧情状态：命名标记、计数、各条线的状态与时间戳，存在 SaveFlags 的回滚类（随冬眠存档，死亡回到上次冬眠）。
    // 标记与计数的键都是 "story:<name>"，名字不能含 '<' 与 '='。
    internal static class Story
    {
        private const string Prefix = "story:";

        private static RainWorldGame G(RainWorldGame game) => game ?? Stages.CurrentGame;

        internal static bool Get(string flag, RainWorldGame game = null) => SaveFlags.Has(G(game), Prefix + flag);

        internal static void Set(string flag, bool on = true, RainWorldGame game = null)
        {
            if (on) SaveFlags.Set(G(game), Prefix + flag);
            else SaveFlags.Clear(G(game), Prefix + flag);
            Log.Info($"story: {flag} = {on}");
        }

        internal static int Count(string name, RainWorldGame game = null) =>
            int.TryParse(SaveFlags.Value(G(game), Prefix + name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;

        internal static void SetCount(string name, int n, RainWorldGame game = null)
        {
            SaveFlags.SetValue(G(game), Prefix + name, n == 0 ? null : n.ToString(CultureInfo.InvariantCulture));
            Log.Info($"story: {name} = #{n}");
        }

        /// <summary>联机按增量同步，几人同时加不会互相覆盖。</summary>
        internal static int Add(string name, int n = 1, RainWorldGame game = null)
        {
            int v = Count(name, game) + n;
            bool applying = Online.OnlineModule.Applying;
            Online.OnlineModule.Applying = true;
            try { SetCount(name, v, game); }
            finally { Online.OnlineModule.Applying = applying; }
            Online.OnlineModule.FlagChanged(Online.OnlineModule.FlagOp.Add, Prefix + name, n.ToString(CultureInfo.InvariantCulture), false, SaveFlags.InMilestone);
            return v;
        }

        /// <summary>别人发来的计数增量（key 带前缀）。</summary>
        internal static void ApplyAdd(RainWorldGame game, string key, string delta)
        {
            if (key.StartsWith(Prefix) && int.TryParse(delta, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                Add(key.Substring(Prefix.Length), n, game);
        }

        // 一条线一个状态，按对话文件 states 里声明的顺序推进；进入某状态时记下周期（时间戳 "<线>.<状态>"）。
        // 里程碑写的一份可能比主存处的新，取走得更远的；往回改（测试器）两份一起改。

        private static Dictionary<string, string[]> _orders;

        internal static string[] Order(string line)
        {
            if (_orders == null)
            {
                _orders = new Dictionary<string, string[]>();
                foreach (Dictionary<string, object> f in ContentDb.ReadAll("base/dialogue").Values)
                {
                    Dictionary<string, object> states = ContentDb.Obj(f, "states");
                    if (states != null)
                        foreach (string l in states.Keys) _orders[l] = ContentDb.Strs(states, l);
                }
            }
            return _orders.TryGetValue(line, out string[] o) ? o : new string[0];
        }

        internal static int Index(string line, RainWorldGame game = null)
        {
            int i = -1;
            foreach (string v in SaveFlags.Values(G(game), Prefix + line)) i = Mathf.Max(i, System.Array.IndexOf(Order(line), v));
            return i;
        }

        internal static bool Reached(string line, string state, RainWorldGame game = null)
        {
            int at = System.Array.IndexOf(Order(line), state);
            if (at < 0) Log.Error($"story: '{state}' is not a state of '{line}'");
            return at >= 0 && Index(line, game) >= at;
        }

        internal static bool IsState(string line, string state, RainWorldGame game = null)
        {
            int i = Index(line, game);
            return i >= 0 && Order(line)[i] == state;
        }

        internal static void SetState(string line, string state, RainWorldGame game = null)
        {
            int to = System.Array.IndexOf(Order(line), state);
            if (to < 0) { Log.Error($"story: '{state}' is not a state of '{line}'"); return; }
            SaveFlags.SetValue(G(game), Prefix + line, state, to < Index(line, game));
            Stamp(line + "." + state, game);
            Log.Info($"story: {line} -> {state}");
        }

        internal static void Stamp(string name, RainWorldGame game = null) =>
            SaveFlags.SetValue(G(game), Prefix + "at:" + name, Stages.Cycle(game).ToString(CultureInfo.InvariantCulture));

        internal static int CyclesSince(string name, RainWorldGame game = null) =>
            int.TryParse(SaveFlags.Value(G(game), Prefix + "at:" + name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int at) ? Stages.Cycle(game) - at : -1;
    }
}
