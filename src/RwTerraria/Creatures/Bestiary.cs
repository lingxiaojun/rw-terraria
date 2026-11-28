using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Creatures
{
    // 图鉴条目：monster.json 带 bestiary 块的怪，击杀过即解锁。
    internal static class Bestiary
    {
        internal sealed class Entry
        {
            internal int No, Order;
            internal string Monster, Region;

            internal string Name => Combat.CreatureNames.Get(Monster);
            internal string Flavor => Lang.Has("bestiary." + Monster) ? Lang.Get("bestiary." + Monster) : null;
        }

        private static List<Entry> _all;

        internal static List<Entry> All
        {
            get
            {
                if (_all != null) return _all;
                _all = new List<Entry>();
                foreach (string id in ContentDb.Layers.MonsterIds())
                {
                    Dictionary<string, object> m = ContentDb.Layers.Monster(id, null);
                    if (ContentDb.Obj(m, "bestiary") is Dictionary<string, object> b && Reachable(id, m))
                        _all.Add(new Entry { Monster = id, Region = ContentDb.Str(b, "region"), Order = ContentDb.Int(b, "order", 0) });
                }
                List<string> regions = ContentDb.Layers.RegionCodes();
                int Rank(string r) { int i = regions.IndexOf(r ?? ""); return i < 0 ? regions.Count : i; }
                _all.Sort((a, b) =>
                {
                    int c = Rank(a.Region).CompareTo(Rank(b.Region));
                    if (c == 0) c = string.CompareOrdinal(a.Region, b.Region);
                    if (c == 0) c = a.Order.CompareTo(b.Order);
                    return c != 0 ? c : string.CompareOrdinal(a.Monster, b.Monster);
                });
                for (int i = 0; i < _all.Count; i++) _all[i].No = i + 1;
                return _all;
            }
        }

        private static bool Reachable(string id, Dictionary<string, object> m)
        {
            if (Combat.MonsterDefs.Get(id)?.Body is MonsterBody body && !body.Available) return false;
            var regions = new List<string>();
            foreach (string key in new[] { "spawn", "appear" })
                foreach (object o in ContentDb.List(m, key))
                {
                    if (!(o is Dictionary<string, object> rule)) continue;
                    string[] r = ContentDb.Strs(rule, "regions");
                    if (r.Length == 0) return true;
                    regions.AddRange(r);
                }
            return regions.Count == 0 || regions.Exists(Stages.RegionExists);
        }

        internal static Entry Find(string monster) => All.Find(e => e.Monster == monster);

        internal static bool Unlocked(Entry e, RainWorldGame game = null) => Story.Count("kills:" + e.Monster, game) > 0;
    }
}
