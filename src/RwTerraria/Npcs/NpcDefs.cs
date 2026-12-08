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
        internal int RotateMin, RotateMax;
    }

    internal sealed class NpcDef
    {
        internal string Id, Sprite, Names;
        internal int Stage;
        internal List<ShopEntry> Shop;
        internal int Npc, Head, Frames = 25, Extra = 9, Life = 250, Defense = 15, RespawnCycles = 1;
        internal readonly List<string> Buttons = new List<string>();
        internal readonly List<NpcLine> Lines = new List<NpcLine>();
        internal readonly List<NpcLine> Help = new List<NpcLine>();
        internal Dictionary<string, object> Raw;
        internal object MoveInWhen;
        internal float Order;

        internal bool Has(string button) => Buttons.Contains(button);

        internal static string Line(object say) => Lang.Text(say, TerraLang.Get);

        internal string TypeName => TerraLang.Get("NPCName." + NameKey);

        internal string Portrait => "Images/TownNPCs/Portraits/Portrait_" + NameKey;

        internal string NameKey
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
                    case 368: return "TravellingMerchant";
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

        internal static List<NpcDef> All
        {
            get
            {
                if (_all != null) return _all;
                _all = new List<NpcDef>();
                foreach (KeyValuePair<string, Dictionary<string, object>> kv in ContentDb.ReadAll("npcs")) _all.Add(Parse(kv.Key, kv.Value));
                _all.Sort((a, b) => a.Order.CompareTo(b.Order));
                return _all;
            }
        }

        internal static NpcDef Get(string id)
        {
            foreach (NpcDef d in All) if (d.Id == id) return d;
            return null;
        }

        internal static HashSet<int> ShopItems()
        {
            var r = new HashSet<int>();
            foreach (NpcDef d in All)
                if (d.Has("shop")) foreach (ShopEntry e in d.Shop) r.Add(e.Item);
            return r;
        }

        private static NpcDef Parse(string file, Dictionary<string, object> d)
        {
            var n = new NpcDef
            {
                Id = file,
                Npc = ContentDb.Int(d, "npc", 0),
                Head = ContentDb.Int(d, "head", 0),
                Sprite = ContentDb.Str(d, "sprite"),
                Frames = ContentDb.Int(d, "frames", 25),
                Extra = ContentDb.Int(d, "extraFrames", 9),
                Life = ContentDb.Int(d, "life", 250),
                Defense = ContentDb.Int(d, "defense", 15),
                RespawnCycles = ContentDb.Int(d, "respawnCycles", 1),
                Names = ContentDb.Str(d, "names"),
                Raw = d,
                MoveInWhen = ContentDb.Has(d, "moveInWhen") ? d["moveInWhen"] : null,
            };
            n.Order = ContentDb.Float(d, "order", n.Npc);
            n.Stage = ContentDb.Bool(d, "afterPebbles") ? 2 : 1;
            n.Shop = ParseShop(d);
            if (n.Sprite == null) n.Sprite = "Images/NPC_" + n.Npc;
            foreach (object b in ContentDb.List(d, "buttons")) n.Buttons.Add(Convert.ToString(b));
            ReadLines(ContentDb.List(d, "lines"), n.Lines);
            ReadLines(ContentDb.List(d, "help"), n.Help);
            return n;
        }

        private static List<ShopEntry> ParseShop(Dictionary<string, object> d)
        {
            var r = new List<ShopEntry>();
            foreach (object o in ContentDb.List(d, "shop"))
            {
                if (!(o is Dictionary<string, object> e)) continue;
                object when = ContentDb.Has(e, "when") ? e["when"] : null;
                int id = ContentDb.Int(e, "item", 0);
                r.Add(new ShopEntry
                {
                    Item = id,
                    Price = ContentDb.Int(e, "price", VanillaDataSys.ItemDef.Get(id)?.Value ?? 0),
                    When = when,
                });
            }
            Dictionary<string, object> rotate = ContentDb.Obj(d, "rotate");
            int[] count = ContentDb.Ints(rotate, "count");
            foreach (int id in ContentDb.Ints(rotate, "items"))
                r.Add(new ShopEntry { Item = id, Price = VanillaDataSys.ItemDef.Get(id)?.Value ?? 0, RotateMin = count.Length > 0 ? count[0] : 1, RotateMax = count.Length > 1 ? count[1] : count.Length > 0 ? count[0] : 1 });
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
