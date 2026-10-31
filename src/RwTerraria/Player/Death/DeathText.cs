using System;
using System.Collections.Generic;
using RwTerraria.Bosses;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.PlayerSys
{
    /// <summary>
    /// 按最后一次致命伤的来源选文案：生物与 Boss 用随机通用文案 + 凶手名，武器类物件按投射物，摔落、溺水用泰拉文案。
    /// 文本表 death.source.&lt;来源首词&gt;.1、.2…… 为该来源的自定义文案（{name} 为名字），death.name.&lt;物件类型&gt; 为物件显示名。
    /// </summary>
    internal static class DeathText
    {
        private static Dictionary<string, object> _cfg;
        private static readonly Random Rng = new Random();

        internal static Dictionary<string, object> Config => _cfg ?? (_cfg = ContentDb.Read("base/dialogue/death.json") ?? new Dictionary<string, object>());

        internal static string PlayerName
        {
            get
            {
                string n = Saves.CharacterStore.Current.Name;
                return string.IsNullOrEmpty(n) ? Lang.Get("dialogue.playerName") : n;
            }
        }

        internal static string Build(string source)
        {
            string name = PlayerName;
            string[] w = (source ?? "").Split(' ');
            string head = w[0];
            int custom = 0;
            while (Lang.Has($"death.source.{head}.{custom + 1}")) custom++;
            if (custom > 0) return Lang.Get($"death.source.{head}.{Rng.Next(custom) + 1}", "name", name);
            switch (head)
            {
                case "Fall":
                case "FallVanilla":
                    return Fill(TerraLang.Get("DeathText.Fell_" + Rng.Next(1, 10)), name);
                case "Drown":
                    return Fill(TerraLang.Get("DeathText.Drowned_" + Rng.Next(1, 8)), name);
            }
            string boss = BossName(head);
            if (boss != null) return Killer("DeathSource.NPC", name, boss);
            if (w.Length > 1)
            {
                string who = w[1];
                if (CreatureNames.Known(who))
                    return Killer("DeathSource.NPC", name, CreatureNames.Get(who));
                if (Lang.Has("death.name." + who)) return Killer("DeathSource.Projectile", name, Lang.Get("death.name." + who));
            }
            return Fill(TerraLang.Get("DeathText.Slain"), name);
        }

        private static string BossName(string head)
        {
            if (head.Length == 0) return null;
            foreach (BossDef d in BossDirector.Defs)
                if (d.Id == head || d.Id.StartsWith(head + "_")) return d.Name;
            return null;
        }

        private static string Killer(string key, string name, string killer) =>
            TerraLang.Get(key).Replace("{0}", Generic(name)).Replace("{1}", killer);

        private static string Generic(string name)
        {
            List<string> all = TerraLang.Group("DeathTextGeneric.").FindAll(t => t.Contains("{0}") && !t.Contains("{1}"));
            return all.Count == 0 ? name : Fill(all[Rng.Next(all.Count)], name);
        }

        private static string Fill(string template, string name) => template.Replace("{0}", name);
    }
}
