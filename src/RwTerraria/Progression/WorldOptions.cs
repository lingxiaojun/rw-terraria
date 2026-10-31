using System;
using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Progression
{
    internal enum Difficulty { Classic, Expert, Master }
    internal enum HardmodeRoute { Cobalt, Palladium }

    internal struct WorldChoice
    {
        internal Difficulty Difficulty;
        internal HardmodeRoute HardmodeRoute;

        internal static readonly WorldChoice Default = new WorldChoice();

        public override string ToString() => $"{Difficulty},{HardmodeRoute}".ToLowerInvariant();

        /// <summary>"难度,路线"；多于两项时取首尾两项。</summary>
        internal static WorldChoice Parse(string s)
        {
            WorldChoice c = Default;
            string[] p = (s ?? "").Split(',');
            if (p.Length > 0) TryEnum(p[0], ref c.Difficulty);
            if (p.Length > 1) TryEnum(p[p.Length - 1], ref c.HardmodeRoute);
            return c;
        }

        internal static bool TryEnum<T>(string s, ref T v) where T : struct
        {
            try { v = (T)Enum.Parse(typeof(T), s.Trim(), true); return true; }
            catch (Exception) { return false; }
        }
    }

    // 开局设置：新游戏创建存档时写入 Pending。世界的邪恶永远是腐化（雨世界的蓝菌即腐化），不设选项。
    // 没有该值的存档与故事模式以外按默认（经典、钴）。
    internal static class WorldOptions
    {
        private const string Key = "options";

        internal static WorldChoice Pending = WorldChoice.Default;

        internal static void Enable()
        {
            // 读档时 FromString 清空 unrecognizedSaveStrings，这里只决定新游戏
            On.DeathPersistentSaveData.ctor += (orig, self, slugcat) =>
            {
                orig(self, slugcat);
                SaveFlags.SetValue(self, Key, Pending.ToString());
            };
        }

        internal static WorldChoice Of(RainWorldGame game)
        {
            DeathPersistentSaveData d = Stages.Data(game ?? Stages.CurrentGame);
            string v = d == null ? null : SaveFlags.Value(d, Key);
            return v == null ? WorldChoice.Default : WorldChoice.Parse(v);
        }

        internal static Difficulty Difficulty => Of(null).Difficulty;

        internal static int HostileDamageScale
        {
            get { Difficulty d = Difficulty; return d == Difficulty.Master ? 3 : d == Difficulty.Expert ? 2 : 1; }
        }

        internal static int OreTile(string family, RainWorldGame game = null)
        {
            int[] t = OreTilesAnyWorld(family);
            if (t.Length == 0) return -1;
            return t.Length == 1 || Of(game).HardmodeRoute == HardmodeRoute.Cobalt ? t[0] : t[1];
        }

        internal static int[] OreTilesAnyWorld(string family)
        {
            if (int.TryParse(family, out int id)) return new[] { id };
            switch (family)
            {
                case "hm1": return new[] { 107, 221 };
                case "hm2": return new[] { 108, 222 };
                case "hm3": return new[] { 111, 223 };
                default: return new int[0];
            }
        }

        private static Dictionary<string, object> _cfg;

        internal static float Scale(string key, float def, RainWorldGame game = null)
        {
            if (_cfg == null) _cfg = ContentDb.Obj(ContentDb.Game, "difficulty") ?? new Dictionary<string, object>();
            string diff = Of(game).Difficulty.ToString().ToLowerInvariant();
            return ContentDb.Float(ContentDb.Obj(_cfg, diff), key, def);
        }
    }
}
