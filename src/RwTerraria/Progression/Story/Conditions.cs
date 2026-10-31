using System;
using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    // JSON 条件：null 恒真；列表 = 全部满足；对象内各键同时满足：
    //   stage: n | "max"（业力上限 ≥ n）、stageBelow: n、flag / notFlag: 名字或名字列表、boss / notBoss: Boss id 或列表（打败过）、
    //   counter: 名字 + min / max、state: {线: 状态或状态列表（任一）}、reached: {线: 状态（已到或已过）}、cyclesSince: {时间戳: 至少几个周期}、
    //   all: [..]、any: [..]、not: 条件。以 "_" 开头的键为注释。其他模块可注册自己的键（Extra）。
    internal static class Conditions
    {
        internal static readonly Dictionary<string, Func<object, RainWorldGame, bool>> Extra = new Dictionary<string, Func<object, RainWorldGame, bool>>();

        private static readonly HashSet<string> Warned = new HashSet<string>();

        internal static bool Check(object cond, RainWorldGame game = null)
        {
            game = game ?? Stages.CurrentGame;
            if (cond == null) return true;
            if (cond is List<object> list)
            {
                foreach (object c in list) if (!Check(c, game)) return false;
                return true;
            }
            if (!(cond is Dictionary<string, object> d)) return Warn("not an object: " + cond);
            foreach (KeyValuePair<string, object> kv in d)
            {
                if (kv.Key.StartsWith("_") || kv.Key == "min" || kv.Key == "max") continue;
                if (!One(kv.Key, kv.Value, d, game)) return false;
            }
            return true;
        }

        private static bool One(string key, object v, Dictionary<string, object> d, RainWorldGame game)
        {
            switch (key)
            {
                case "stage": return Stages.Tier(game) >= Stages.ParseStage(Str(v));
                case "stageBelow": return Stages.Tier(game) < Stages.ParseStage(Str(v));
                case "flag": return All(v, f => Story.Get(f, game));
                case "notFlag": return All(v, f => !Story.Get(f, game));
                case "boss": return All(v, id => SaveFlags.Has(game, "boss:" + id));
                case "notBoss": return All(v, id => !SaveFlags.Has(game, "boss:" + id));
                case "counter":
                    int n = Story.Count(Str(v), game);
                    return n >= ContentDb.Int(d, "min", int.MinValue) && n <= ContentDb.Int(d, "max", int.MaxValue);
                case "state": return Each(v, (line, s) => All(s, one => Story.IsState(line, one, game), true));
                case "reached": return Each(v, (line, s) => Story.Reached(line, Str(s), game));
                case "cyclesSince": return Each(v, (name, c) => Story.CyclesSince(name, game) >= System.Convert.ToInt32(c, CultureInfo.InvariantCulture));
                case "all": return Check(v, game);
                case "any":
                    if (!(v is List<object> l)) return Check(v, game);
                    foreach (object c in l) if (Check(c, game)) return true;
                    return false;
                case "not": return !Check(v, game);
                default: return Extra.TryGetValue(key, out Func<object, RainWorldGame, bool> f) ? f(v, game) : Warn("unknown key " + key);
            }
        }

        private static string Str(object v) => Convert.ToString(v, CultureInfo.InvariantCulture);

        private static bool All(object v, Func<string, bool> test, bool any = false)
        {
            if (v is List<object> l)
            {
                foreach (object o in l) if (test(Str(o)) == any) return any;
                return !any;
            }
            return test(Str(v));
        }

        private static bool Each(object v, Func<string, object, bool> test)
        {
            if (!(v is Dictionary<string, object> d)) return Warn("not an object: " + v);
            foreach (KeyValuePair<string, object> kv in d) if (!test(kv.Key, kv.Value)) return false;
            return true;
        }

        // 未知写法当作不满足，只记一次
        private static bool Warn(string what)
        {
            if (Warned.Add(what)) Log.Warn("conditions: " + what);
            return false;
        }
    }
}
