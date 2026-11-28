using System;
using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    internal enum Difficulty { Classic, Expert, Master }

    // 世界难度：新游戏创建存档时写入 Pending，没有该值的存档与故事模式以外按经典。
    internal static class WorldOptions
    {
        private const string Key = "options";

        internal static Difficulty Pending;

        internal static void Enable()
        {
            // 读档时 FromString 清空 unrecognizedSaveStrings，这里只决定新游戏
            On.DeathPersistentSaveData.ctor += (orig, self, slugcat) =>
            {
                orig(self, slugcat);
                SaveFlags.SetValue(self, Key, Pending.ToString().ToLowerInvariant());
            };
        }

        /// <summary>旧存档为“难度,困难模式路线”，只取逗号前；认不出为经典。</summary>
        internal static Difficulty Parse(string s)
        {
            if (s == null) return Difficulty.Classic;
            if (ReferenceEquals(s, _parsedFrom)) return _parsed;
            string first = s.Split(',')[0].Trim();
            _parsed = Enum.TryParse(first, true, out Difficulty d) && Enum.IsDefined(typeof(Difficulty), d) ? d : Difficulty.Classic;
            _parsedFrom = s;
            return _parsed;
        }

        private static string _parsedFrom;
        private static Difficulty _parsed;

        internal static Difficulty Of(RainWorldGame game)
        {
            DeathPersistentSaveData d = Stages.Data(game ?? Stages.CurrentGame);
            return Parse(d == null ? null : SaveFlags.Value(d, Key));
        }

        internal static Difficulty Difficulty => Of(null);

        internal static int HostileDamageScale => Difficulty == Difficulty.Master ? 3 : Difficulty == Difficulty.Expert ? 2 : 1;

        private static Dictionary<string, object> _cfg;
        private static readonly string[] Names = { "classic", "expert", "master" };

        internal static float Scale(string key, float def, RainWorldGame game = null)
        {
            if (_cfg == null) _cfg = ContentDb.Obj(ContentDb.Game, "difficulty") ?? new Dictionary<string, object>();
            return ContentDb.Float(ContentDb.Obj(_cfg, Names[(int)Of(game)]), key, def);
        }
    }
}
