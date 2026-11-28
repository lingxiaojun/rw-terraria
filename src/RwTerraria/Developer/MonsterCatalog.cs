using System;
using System.Collections.Generic;
using RwTerraria.Bosses;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Developer
{
    // 开发模式的怪物目录，由怪物定义自动生成。
    internal static class MonsterCatalog
    {
        internal sealed class Entry
        {
            internal string Id, Name;
            internal int No;
            internal string Boss;
            internal bool FixedSpot => MonsterDefs.Get(Id, Stages.CurrentGame?.world?.region?.name)?.Body?.Template is CreatureTemplate.Type type
                && FixedTypes.Contains(type.value);

            internal string Label => No > 0 ? $"#{No} {Name}" : Name;

            internal string Unavailable(RainWorldGame game) => Boss != null
                ? BossDirector.Unavailable(game, BossDirector.Def(Boss), true)
                : MonsterDefs.Get(Id, game?.world?.region?.name)?.Body?.Available == true ? null : "bodyMissing";
        }

        // 定点生物的位置由巢穴与 spawnData 决定，随便放会卡死或不出现。
        private static readonly HashSet<string> FixedTypes = new HashSet<string> { "PoleMimic", "TentaclePlant", "GarbageWorm" };

        private static List<Entry> _all;

        internal static List<Entry> All => _all ?? (_all = Build());

        internal static Entry Find(string id) => All.Find(e => e.Id == id);

        internal static Entry Resolve(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string k = key.TrimStart('#');
            if (int.TryParse(k, out int no)) return All.Find(e => e.No == no);
            return Find(key) ?? All.Find(e => e.Boss == key);
        }

        internal static bool Matches(Entry e, string q)
        {
            q = (q ?? "").Trim();
            if (q.Length == 0) return true;
            string k = q.TrimStart('#');
            if (k.Length > 0 && int.TryParse(k, out int no)) return e.No == no;
            return Has(e.Name, q) || Has(e.Id, q) || (e.Boss != null && Has(e.Boss, q));
        }

        private static bool Has(string s, string q) => s != null && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;

        private static List<Entry> Build()
        {
            var segments = new HashSet<string>();
            foreach (string id in ContentDb.Layers.MonsterIds())
                foreach (object o in ContentDb.List(ContentDb.Obj(MonsterDefs.Get(id)?.Raw, "ai"), "segments"))
                    if (o is string seg && seg != id) segments.Add(seg);

            var list = new List<Entry>();
            foreach (string id in ContentDb.Layers.MonsterIds())
            {
                if (segments.Contains(id) || !ContentDb.Bool(MonsterDefs.Get(id)?.Raw, "standalone", true)) continue;
                BossDef boss = BossDirector.Def(id);
                Creatures.MonsterBody body = MonsterDefs.Get(id)?.Body;
                if (boss == null && body == null) continue;
                var e = new Entry { Id = id, Name = CreatureNames.Get(id), Boss = boss?.Id };
                Creatures.Bestiary.Entry be = Creatures.Bestiary.Find(id);
                if (be != null) e.No = be.No;
                list.Add(e);
            }
            list.Sort((a, b) =>
            {
                int c = (a.No > 0 ? a.No : int.MaxValue).CompareTo(b.No > 0 ? b.No : int.MaxValue);
                return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
            });
            Log.Info($"monster catalog: {list.Count} entries ({list.FindAll(e => e.Boss != null).Count} bosses)");
            return list;
        }
    }
}
