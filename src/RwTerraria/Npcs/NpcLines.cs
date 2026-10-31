using System;
using System.Collections.Generic;
using System.Globalization;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Npcs
{
    /// <summary>
    /// 一行台词：say 为一句或几句（随机取一），每句是 {"zh", "en"} 或泰拉本地化键；可带 when（剧情条件，另有下面注册的玩家、NPC 条件）、
    /// chance（满足条件后说出的概率）、first（只在第一次和该 NPC 对话时）、once（每个世界只说一次，记在 id 下）。纯字符串即无条件的一行。
    /// </summary>
    internal sealed class NpcLine
    {
        internal readonly List<object> Say = new List<object>();
        internal string Id;
        internal object When;
        internal float Chance = 1f;
        internal bool First, Once;

        internal bool Plain => When == null && Chance >= 1f && !First && !Once;

        internal static NpcLine Parse(object o)
        {
            var l = new NpcLine();
            if (o is string s) { if (s.Length > 0) l.Say.Add(s); return l; }
            if (!(o is Dictionary<string, object> d)) return l;
            object say = ContentDb.Has(d, "say") ? d["say"] : null;
            if (say is List<object> several) l.Say.AddRange(several);
            else if (say != null) l.Say.Add(say);
            l.Id = ContentDb.Str(d, "id", say as string);
            l.When = ContentDb.Has(d, "when") ? d["when"] : null;
            l.Chance = ContentDb.Float(d, "chance", 1f);
            l.First = ContentDb.Bool(d, "first");
            l.Once = ContentDb.Bool(d, "once");
            return l;
        }
    }

    // 闲聊：带条件的行按顺序判断，第一行满足的说；都不满足时从无条件的行里随机取。
    // 帮助：每按一次从上次之后往下找第一行满足条件的，到底再从头。
    internal static class NpcLines
    {
        private static string SaidKey(NpcDef d, NpcLine l) => "said_" + d.Id + "_" + l.Id?.Replace('.', '_');

        private static string TalkCounter(NpcDef d) => "talks_" + d.Id;

        private static bool Passes(NpcLine l, NpcDef d, RainWorldGame game, bool first)
        {
            if (l.Say.Count == 0 || (l.First && !first) || !Conditions.Check(l.When, game)) return false;
            if (l.Once && Story.Get(SaidKey(d, l), game)) return false;
            return l.Chance >= 1f || UnityEngine.Random.value < l.Chance;
        }

        private static object Pick(NpcLine l) => l.Say[UnityEngine.Random.Range(0, l.Say.Count)];

        /// <summary>打开对话时的一句（已替换占位符）；同时记一次对话。</summary>
        internal static string Chat(NpcDef d, RainWorldGame game)
        {
            bool first = Story.Count(TalkCounter(d), game) == 0;
            Story.Add(TalkCounter(d), 1, game);
            foreach (NpcLine l in d.Lines)
            {
                if (l.Plain || !Passes(l, d, game, first)) continue;
                if (l.Once) Story.Set(SaidKey(d, l), true, game);
                return Fill(NpcDef.Line(Pick(l)), game);
            }
            var pool = new List<object>();
            foreach (NpcLine l in d.Lines)
                if (l.Plain) pool.AddRange(l.Say);
            return pool.Count == 0 ? "..." : Fill(NpcDef.Line(pool[UnityEngine.Random.Range(0, pool.Count)]), game);
        }

        /// <summary>帮助按钮：从 index 起找第一行满足条件的，index 移到它之后。</summary>
        internal static string Help(NpcDef d, RainWorldGame game, ref int index)
        {
            int n = d.Help.Count;
            for (int k = 0; k < n; k++)
            {
                int i = ((index + k) % n + n) % n;
                if (!Passes(d.Help[i], d, game, false)) continue;
                index = i + 1;
                return Fill(NpcDef.Line(Pick(d.Help[i])), game);
            }
            return "...";
        }

        // 泰拉台词里的 NPC 占位符 → 本 mod 的住户 id
        private static readonly Dictionary<string, string> NpcTokens = new Dictionary<string, string>
        {
            ["Guide"] = "guide", ["Merchant"] = "merchant", ["Nurse"] = "nurse", ["ArmsDealer"] = "armsdealer", ["Demolitionist"] = "demolitionist",
            ["GoblinTinkerer"] = "goblin", ["Wizard"] = "wizard", ["Steampunker"] = "steampunker", ["Cyborg"] = "cyborg", ["WitchDoctor"] = "witchdoctor",
        };

        /// <summary>{PlayerName}、{InventoryKey}、{InputTrigger_*} 与 NPC 占位符（住户名，没有住户时为职业名）。</summary>
        internal static string Fill(string t, RainWorldGame game)
        {
            t = t.Replace("{PlayerName}", DeathText.PlayerName);
            if (t.Contains("{InventoryKey}"))
            {
                KeyCode[] keys = TerraInput.Bindings[TerraAction.Inventory];
                t = t.Replace("{InventoryKey}", keys.Length == 0 ? "" : UI.PauseMenuView.KeyName(keys[0]));
            }
            t = UI.ItemTooltip.InputNames(t);
            NpcWorld w = game == null ? null : NpcWorld.For(game);
            foreach (KeyValuePair<string, string> kv in NpcTokens)
            {
                string token = "{" + kv.Key + "}";
                if (!t.Contains(token)) continue;
                Resident r = w?.Get(kv.Value);
                t = t.Replace(token, r?.Name ?? NpcDefs.Get(kv.Value)?.TypeName ?? kv.Key);
            }
            return t;
        }


        private static readonly HashSet<int> Ores = new HashSet<int> { 11, 12, 13, 14 };
        private static readonly HashSet<int> Bars = new HashSet<int> { 19, 20, 21, 22 };

        private static bool AnyItem(Player p, Func<int, bool> test)
        {
            if (p == null) return false;
            foreach (ItemStack s in PlayerInventory.For(p).Slots)
                if (s != null && test(s.Type)) return true;
            return false;
        }

        // 背包里的镐、斧、锤只有开局的铜镐、铜斧
        private static bool StarterTools(Player p) => p != null && !AnyItem(p, t =>
        {
            ItemDef d = ItemDef.Get(t);
            return d != null && (d.Pick > 0 || d.Axe > 0 || d.Hammer > 0) && Array.IndexOf(PlayerInventory.Kit, t) < 0;
        });

        private static bool Alive(RainWorldGame game, string id) => (NpcWorld.For(game)?.Get(id)?.Alive) ?? false;

        private static bool AllNpcs(object v, RainWorldGame game, bool want)
        {
            if (v is List<object> l)
            {
                foreach (object o in l) if (Alive(game, Convert.ToString(o, CultureInfo.InvariantCulture)) != want) return false;
                return true;
            }
            return Alive(game, Convert.ToString(v, CultureInfo.InvariantCulture)) == want;
        }

        private static float Num(object v) => Convert.ToSingle(v, CultureInfo.InvariantCulture);

        private static bool Flag(object v) => v is bool b ? b : Convert.ToBoolean(v, CultureInfo.InvariantCulture);

        internal static void Enable()
        {
            // npc / notNpc：这些住户都在镇上（活着）/ 都不在；resident：住过（活着或死了）；lifeBelow：当前生命低于上限的这个比例；maxLifeAtMost：基础生命上限不超过 n；
            // starterTools、hasOre、hasBar、slept（冬眠过）、male（男性角色）：true / false
            Conditions.Extra["npc"] = (v, g) => AllNpcs(v, g, true);
            Conditions.Extra["notNpc"] = (v, g) => AllNpcs(v, g, false);
            Conditions.Extra["resident"] = (v, g) => NpcWorld.For(g)?.Get(Convert.ToString(v, CultureInfo.InvariantCulture)) != null;
            Conditions.Extra["lifeBelow"] = (v, g) =>
            {
                Player p = TerraPlayers.Local(g);
                if (p == null) return false;
                PlayerHealth h = PlayerHealth.For(p);
                return h.Life < h.LifeMax2 * Num(v);
            };
            Conditions.Extra["maxLifeAtMost"] = (v, g) => TerraPlayers.Local(g) is Player p && PlayerHealth.For(p).MaxLife <= Num(v);
            Conditions.Extra["starterTools"] = (v, g) => StarterTools(TerraPlayers.Local(g)) == Flag(v);
            Conditions.Extra["hasOre"] = (v, g) => AnyItem(TerraPlayers.Local(g), Ores.Contains) == Flag(v);
            Conditions.Extra["hasBar"] = (v, g) => AnyItem(TerraPlayers.Local(g), Bars.Contains) == Flag(v);
            Conditions.Extra["slept"] = (v, g) => (Stages.Cycle(g) > 0) == Flag(v);
            Conditions.Extra["male"] = (v, g) => Saves.CharacterStore.Current.Look.Male == Flag(v);
        }
    }
}
