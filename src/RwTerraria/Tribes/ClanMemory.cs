using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RwTerraria.Tribes
{
    // 族群记忆：去过的房的食物和险，供按价值挑房；跨周期存在名册里。
    internal sealed class ClanMemory
    {
        internal sealed class Note { internal int Cycle; internal float Tick, Rate, Food = -1f, Cross = -1f; internal readonly Dictionary<string, float> Exits = new Dictionary<string, float>(); }

        internal readonly Dictionary<string, Note> Rooms = new Dictionary<string, Note>();

        internal Note Of(AbstractRoom r) => Rooms.TryGetValue(r.name, out Note n) ? n : null;

        internal Note Visit(AbstractRoom r, int cycle, float tick)
        {
            if (!Rooms.TryGetValue(r.name, out Note n)) Rooms[r.name] = n = new Note { Cycle = cycle, Tick = tick };
            return n;
        }

        internal string Save() => string.Join("/", Rooms.Select(kv => string.Join("~", kv.Key, kv.Value.Cycle.ToString(CultureInfo.InvariantCulture),
            F(kv.Value.Tick), F(kv.Value.Food), string.Join(";", kv.Value.Exits.Select(e => e.Key + ":" + F(e.Value)).ToArray()), F(kv.Value.Cross), F(kv.Value.Rate))).ToArray());

        private static string F(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);

        internal static ClanMemory Parse(string text)
        {
            var m = new ClanMemory();
            if (string.IsNullOrEmpty(text)) return m;
            foreach (string part in text.Split('/'))
            {
                string[] f = part.Split('~');
                if (f.Length < 6) continue;
                float P(int i) => float.Parse(f[i], CultureInfo.InvariantCulture);
                var n = m.Rooms[f[0]] = new Note { Cycle = int.Parse(f[1], CultureInfo.InvariantCulture), Tick = P(2), Food = P(3), Cross = P(5), Rate = f.Length > 6 ? P(6) : 0f };
                foreach (string e in f[4].Split(';'))
                    if (e.Split(':') is var kv && kv.Length == 2) n.Exits[kv[0]] = float.Parse(kv[1], CultureInfo.InvariantCulture);
            }
            return m;
        }
    }
}
