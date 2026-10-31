using System.Collections.Generic;

namespace RwTerraria.Saves
{
    // 世界存档（SaveFlags）里每一种键都在此登记它引用什么：迁移据此改写，测试结束时出现未登记的键即失败。
    internal static class SaveKeys
    {
        internal enum Ref
        {
            /// <summary>不引用会被改名或删除的东西。</summary>
            None,
            Room,
            /// <summary>值以“房间名,”开头。</summary>
            RoomValue,
            RoomList,
            Monster,
            Boss,
            /// <summary>剧情标记与计数，名字由 content 决定。</summary>
            Story,
        }

        internal sealed class Entry
        {
            internal string Pattern;
            internal Ref Ref;
            /// <summary>样本存档带不上：只在死亡存档里，或读档后第一 tick 就清掉。只能是 Ref.None。</summary>
            internal bool Transient;
            /// <summary>死亡或中途退出是否回到上次冬眠的值（随 SaveState 走）；为假则死亡也保留（随 DeathPersistentSaveData 走）。
            /// SaveFlags 据此决定存处。</summary>
            internal bool RollsBack;
            internal bool Prefix => Pattern.EndsWith(":");
            internal bool Matches(string key) => Prefix ? key.StartsWith(Pattern) && key.Length > Pattern.Length : key == Pattern;
        }

        // 按顺序匹配，更具体的写在前面
        internal static readonly Entry[] All =
        {
            new Entry { Pattern = "story:kills:", Ref = Ref.Monster, RollsBack = true },
            new Entry { Pattern = "story:", Ref = Ref.Story, RollsBack = true },
            new Entry { Pattern = "boss:", Ref = Ref.Boss, RollsBack = true },
            new Entry { Pattern = "bossCycle:", Ref = Ref.Boss, RollsBack = true },
            new Entry { Pattern = "bossParts:", Ref = Ref.Boss, RollsBack = true },
            new Entry { Pattern = "pylon:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "cobweb:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "rot:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "rotSeal:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "hive:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "hiveVoid:", Ref = Ref.Room },
            new Entry { Pattern = "lifeCrystal:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "lifeCrystalVoid:", Ref = Ref.Room },
            new Entry { Pattern = "lifeFruit:", Ref = Ref.Room, RollsBack = true },
            new Entry { Pattern = "lifeFruitVoid:", Ref = Ref.Room },
            new Entry { Pattern = "meteor:spot", Ref = Ref.RoomValue, RollsBack = true },
            new Entry { Pattern = "meteor:landed", Ref = Ref.None, RollsBack = true },
            new Entry { Pattern = "meteor:news", Ref = Ref.None, Transient = true, RollsBack = true },
            new Entry { Pattern = "pick:", Ref = Ref.RoomList },
            new Entry { Pattern = "seed", Ref = Ref.None },
            new Entry { Pattern = "options", Ref = Ref.None },
            new Entry { Pattern = "capUndo", Ref = Ref.None, Transient = true },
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
