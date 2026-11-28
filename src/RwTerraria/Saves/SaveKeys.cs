using System.Collections.Generic;

namespace RwTerraria.Saves
{
    // 世界存档（SaveFlags）里每一种键都在此登记它引用什么：迁移据此改写，测试结束时出现未登记的键即失败。
    internal static class SaveKeys
    {
        internal enum Ref
        {
            None,
            Room,
            RoomValue,
            RoomList,
            Monster,
            Boss,
        }

        internal sealed class Entry
        {
            internal string Pattern;
            internal Ref Ref;
            /// <summary>为真随 SaveState 走（死亡或中途退出回到上次冬眠的值），为假随 DeathPersistentSaveData 走。</summary>
            internal bool RollsBack;
            internal bool Prefix => Pattern[Pattern.Length - 1] == ':';
            internal bool Matches(string key) => Prefix ? key.Length > Pattern.Length && key.StartsWith(Pattern, System.StringComparison.Ordinal) : key == Pattern;
        }

        // 按顺序匹配，更具体的写在前面
        internal static readonly Entry[] All =
        {
            new Entry { Pattern = "story:kills:", Ref = Ref.Monster, RollsBack = true },
            new Entry { Pattern = "story:", RollsBack = true },
            new Entry { Pattern = "boss:", Ref = Ref.Boss, RollsBack = true },
            new Entry { Pattern = "bossCycle:", Ref = Ref.Boss, RollsBack = true },
            new Entry { Pattern = "bossParts:", Ref = Ref.Boss, RollsBack = true },
            new Entry { Pattern = "bossMem:", Ref = Ref.Boss, RollsBack = true },
            new Entry { Pattern = "familyFear:", RollsBack = true },
            new Entry { Pattern = "lcKing:", RollsBack = true },
            new Entry { Pattern = "pylon:", Ref = Ref.Room },
            new Entry { Pattern = "cobweb:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "rot:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "rotDone:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "rotSpeck:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "lifeCrystal:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "lifeCrystalVoid:", Ref = Ref.Room },
            new Entry { Pattern = "meteor:spot", Ref = Ref.RoomValue, RollsBack = true },
            new Entry { Pattern = "meteor:landed", Ref = Ref.None, RollsBack = true },
            new Entry { Pattern = "meteor:news", Ref = Ref.None, RollsBack = true },
            new Entry { Pattern = "bedDen", Ref = Ref.RoomValue, RollsBack = true },
            new Entry { Pattern = "pick:", Ref = Ref.RoomList },
            new Entry { Pattern = "shop:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "scavTip", Ref = Ref.None, RollsBack = true },
            new Entry { Pattern = "city", Ref = Ref.None, RollsBack = true },
            new Entry { Pattern = "clans", Ref = Ref.None, RollsBack = true },
            new Entry { Pattern = "seed", Ref = Ref.None },
            new Entry { Pattern = "options", Ref = Ref.None },
            new Entry { Pattern = "postFp", Ref = Ref.None },
            new Entry { Pattern = "echo:", Ref = Ref.None },
        };

        internal static Entry Of(string key)
        {
            foreach (Entry e in All)
                if (e.Matches(key)) return e;
            return null;
        }

        internal static List<string> Unregistered(IEnumerable<string> keys)
        {
            var r = new List<string>();
            foreach (string k in keys) if (Of(k) == null) r.Add(k);
            return r;
        }
    }
}
