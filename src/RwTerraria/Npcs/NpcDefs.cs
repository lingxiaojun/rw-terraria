using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Npcs
{
    internal sealed class ShopEntry
    {
        internal int Item, Price;
        internal object When;
    }

    internal sealed class NpcDef
    {
        internal string Id, Sprite, Names, Dialogue;
        /// <summary>入住阶段：最早在 npcs.json 的 moveIn 列出它的阶段；没列出为 int.MaxValue（不入住）。</summary>
        internal int Stage;
        internal int Npc, Head, Frames = 25, Extra = 9, Life = 250, Defense = 15, RespawnCycles = 2;
        internal readonly List<string> Buttons = new List<string>();
        /// <summary>闲聊与帮助的台词行（见 NpcLines），台词 id 显示时用 Line 取文本。</summary>
        internal readonly List<NpcLine> Lines = new List<NpcLine>();
        internal readonly List<NpcLine> Help = new List<NpcLine>();
        /// <summary>base 定义，不含阶段叠加。</summary>
        internal Dictionary<string, object> Raw;
        /// <summary>不入住、不出现。</summary>
        internal bool Disabled;
        /// <summary>入住的剧情条件（如打败某 Boss），null 不限。</summary>
        internal object MoveInWhen;

        internal bool Has(string button) => Buttons.Contains(button);

        /// <summary>一句台词的文本：{"zh", "en"} 直接取，字符串为泰拉本地化键。</summary>
        internal static string Line(object say) => Lang.Text(say, TerraLang.Get);

        internal string TypeName => TerraLang.Get("NPCName." + NameKey);

        internal string Portrait => "Images/TownNPCs/Portraits/Portrait_" + NameKey;

        private string NameKey
        {
            get
            {
                switch (Npc)
                {
                    case 17: return "Merchant";
                    case 18: return "Nurse";
                    case 19: return "ArmsDealer";
                    case 22: return "Guide";
                    case 38: return "Demolitionist";
                    case 107: return "GoblinTinkerer";
                    case 108: return "Wizard";
                    case 178: return "Steampunker";
                    case 209: return "Cyborg";
                    case 228: return "WitchDoctor";
                    default: return Id;
                }
            }
        }

        internal string RandomName(Random rng)
        {
            List<string> pool = Names == null ? new List<string>() : TerraLang.Group(Names + ".");
            return pool.Count == 0 ? TypeName : pool[rng.Next(pool.Count)];
        }
    }

    internal static class NpcDefs
    {
        private static List<NpcDef> _all;

        /// <summary>按泰拉 NPC 类型号排序，即入住顺序。</summary>
        internal static List<NpcDef> All
        {
            get
            {
                if (_all != null) return _all;
                _all = new List<NpcDef>();
                _standalone = new Dictionary<string, string>();
                foreach (KeyValuePair<string, Dictionary<string, object>> kv in ContentDb.ReadAll("base/npcs"))
                {
                    if (ContentDb.Str(kv.Value, "kind") == "shop") _standalone[ContentDb.Str(kv.Value, "id", kv.Key)] = kv.Key;
                    else _all.Add(Parse(kv.Key, kv.Value));
                }
                _all.Sort((a, b) => a.Npc.CompareTo(b.Npc));
                return _all;
            }
        }

        internal static NpcDef Get(string id) => All.Find(d => d.Id == id);

        /// <summary>独立商店 id → 文件名。</summary>
        private static Dictionary<string, string> _standalone;
        private static readonly Dictionary<string, List<ShopEntry>> Shops = new Dictionary<string, List<ShopEntry>>();

        /// <summary>不属于 NPC 的独立商店在该阶段的货单；没有为 null。</summary>
        internal static List<ShopEntry> Shop(string id, int tier)
        {
            if (_all == null) _ = All;
            return _standalone.TryGetValue(id, out string file) ? ShopAt(file, tier) : null;
        }

        /// <summary>任一阶段的商店（会入住且有商店按钮的 NPC、独立商店）卖的全部物品。</summary>
        internal static HashSet<int> ShopItemsAnyStage()
        {
            var files = new List<string>();
            foreach (NpcDef d in All) if (!d.Disabled && d.Stage != int.MaxValue && d.Has("shop")) files.Add(d.Id);
            files.AddRange(_standalone.Values);
            var r = new HashSet<int>();
            for (int tier = 1; tier <= ContentDb.Layers.MaxStage; tier++)
                foreach (string f in files)
                    foreach (ShopEntry e in ShopAt(f, tier)) r.Add(e.Item);
            return r;
        }

        /// <summary>该阶段合并后的定义（含各阶段追加的货单、渔夫任务等）。</summary>
        internal static Dictionary<string, object> Data(string file, int tier) => ContentDb.Layers.Npc(file, tier);

        /// <summary>base/npcs/文件 叠到该阶段后的 shop。</summary>
        internal static List<ShopEntry> ShopAt(string file, int tier)
        {
            string key = file + "@" + tier;
            if (!Shops.TryGetValue(key, out List<ShopEntry> l)) Shops[key] = l = ParseShop(Data(file, tier));
            return l;
        }

        private static NpcDef Parse(string file, Dictionary<string, object> d)
        {
            var n = new NpcDef
            {
                Id = ContentDb.Str(d, "id", file),
                Npc = ContentDb.Int(d, "npc", 0),
                Head = ContentDb.Int(d, "head", 0),
                Sprite = ContentDb.Str(d, "sprite"),
                Frames = ContentDb.Int(d, "frames", 25),
                Extra = ContentDb.Int(d, "extraFrames", 9),
                Life = ContentDb.Int(d, "life", 250),
                Defense = ContentDb.Int(d, "defense", 15),
                RespawnCycles = ContentDb.Int(d, "respawnCycles", 2),
                Names = ContentDb.Str(d, "names"),
                Dialogue = ContentDb.Str(d, "dialogue", file),
                Raw = d,
                Disabled = ContentDb.Bool(d, "disabled", false),
                MoveInWhen = ContentDb.Has(d, "moveInWhen") ? d["moveInWhen"] : null,
            };
            int moveIn = ContentDb.Layers.MoveInStage(file);
            n.Stage = moveIn > 0 ? moveIn : int.MaxValue;
            if (n.Sprite == null) n.Sprite = "Images/NPC_" + n.Npc;
            foreach (object b in ContentDb.List(d, "buttons")) n.Buttons.Add(Convert.ToString(b));
            Dictionary<string, object> dlg = ContentDb.Read("base/dialogue/" + n.Dialogue + ".json");
            ReadLines(ContentDb.List(dlg, "lines"), n.Lines);
            ReadLines(ContentDb.List(dlg, "help"), n.Help);
            return n;
        }

        // bossDrops 项展开为该 Boss 掉落表的物品（不含池抽取），价格按物品价值
        private static List<ShopEntry> ParseShop(Dictionary<string, object> d)
        {
            var r = new List<ShopEntry>();
            foreach (object o in ContentDb.List(d, "shop"))
            {
                if (!(o is Dictionary<string, object> e)) continue;
                object when = ContentDb.Has(e, "when") ? e["when"] : null;
                if (ContentDb.Has(e, "bossDrops"))
                {
                    string boss = ContentDb.Str(e, "bossDrops");
                    Items.DropEntry drops = Bosses.BossDirector.Def(boss)?.Drops;
                    if (drops == null) { Log.Warn($"shop: no boss '{boss}' for bossDrops"); continue; }
                    float mult = ContentDb.Float(e, "priceMult", 1f);
                    var seen = new HashSet<int>();
                    foreach (Items.DropRule rule in drops.Rules)
                        foreach (int item in rule.Items)
                            if (item > 0 && seen.Add(item))
                                r.Add(new ShopEntry { Item = item, Price = (int)Math.Round((VanillaDataSys.ItemDef.Get(item)?.Value ?? 0) * mult), When = when });
                    continue;
                }
                int id = ContentDb.Int(e, "item", 0);
                r.Add(new ShopEntry
                {
                    Item = id,
                    Price = ContentDb.Int(e, "price", VanillaDataSys.ItemDef.Get(id)?.Value ?? 0),
                    When = when,
                });
            }
            return r;
        }

        private static void ReadLines(List<object> src, List<NpcLine> into)
        {
            foreach (object o in src)
            {
                NpcLine l = NpcLine.Parse(o);
                if (l.Say.Count > 0) into.Add(l);
            }
        }
    }
}
