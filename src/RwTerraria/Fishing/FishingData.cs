using System;
using System.Collections.Generic;
using RwTerraria.Core;

namespace RwTerraria.Fishing
{
    internal enum FishRarity { Any, Common, Uncommon, Rare, VeryRare, Legendary, Bomb, UncommonOrCommon }

    /// <summary>钓鱼规则：条件、概率与稀有度命中则取一件；Stop 为挡板，命中即无渔获。</summary>
    internal sealed class FishRule
    {
        internal FishRarity Rarity;
        internal int Num = 1, Den = 1;
        internal int[] Items = new int[0];
        internal string[] When = new string[0];
        internal bool Stop;
    }

    internal sealed class FishArea
    {
        internal readonly HashSet<string> Zones = new HashSet<string>();
        internal int Height;
        internal bool JunkOnly, NoFishing;
    }

    internal static class FishingData
    {
        private static Dictionary<string, object> _root;
        private static List<FishRule> _rules;

        private static Dictionary<string, object> Root => _root ?? (_root = ContentDb.Read("fishing.json") ?? new Dictionary<string, object>());

        internal static List<FishRule> Rules
        {
            get
            {
                if (_rules != null) return _rules;
                _rules = new List<FishRule>();
                foreach (object o in ContentDb.List(Root, "rules"))
                {
                    if (!(o is Dictionary<string, object> d)) continue;
                    var r = new FishRule
                    {
                        Rarity = ParseRarity(ContentDb.Str(d, "rarity", "any")),
                        Items = ContentDb.Ints(d, "items") ?? new int[0],
                        Stop = ContentDb.Bool(d, "stop"),
                    };
                    ParseChance(ContentDb.Str(d, "chance", "1/1"), out r.Num, out r.Den);
                    var when = new List<string>();
                    foreach (object w in ContentDb.List(d, "when")) when.Add(Convert.ToString(w));
                    r.When = when.ToArray();
                    _rules.Add(r);
                }
                return _rules;
            }
        }

        internal static FishArea AreaOf(Room room)
        {
            string name = room.abstractRoom.name;
            return Parse(room.world?.name ?? (name.Contains("_") ? name.Substring(0, name.IndexOf('_')) : name));
        }

        private static FishArea Parse(string region)
        {
            Dictionary<string, object> regions = ContentDb.Obj(Root, "regions");
            Dictionary<string, object> src = ContentDb.Obj(regions, region) ?? ContentDb.Obj(regions, "default");
            var a = new FishArea();
            foreach (object z in ContentDb.List(src, "zones")) a.Zones.Add(Convert.ToString(z));
            a.Height = ContentDb.Int(src, "height", 1);
            a.JunkOnly = ContentDb.Bool(src, "junkOnly");
            a.NoFishing = ContentDb.Bool(src, "noFishing");
            return a;
        }

        internal static HashSet<int> Sources()
        {
            var got = new HashSet<int>();
            foreach (string code in ContentDb.Layers.RegionCodes())
            {
                FishArea a = Parse(code);
                if (a.NoFishing) continue;
                for (int k = 0; k < 8; k++)
                {
                    bool junk = (k & 1) != 0, crate = (k & 2) != 0, big = (k & 4) != 0;
                    if (a.JunkOnly && !junk) continue;
                    Reach(Fishing.AreaFlags(a, junk, crate, big ? Fishing.BigWater + 1 : 0), got);
                }
            }
            return got;
        }

        private static void Reach(HashSet<string> flags, HashSet<int> got)
        {
            foreach (FishRule rule in Rules)
            {
                bool ok = true;
                foreach (string w in rule.When) if (!flags.Contains(w)) { ok = false; break; }
                if (!ok) continue;
                if (!rule.Stop) foreach (int i in rule.Items) got.Add(i);
                if ((rule.Stop || rule.Items.Length > 0) && rule.Num >= rule.Den && rule.Rarity == FishRarity.Any) return;
            }
        }

        private static FishRarity ParseRarity(string s)
        {
            switch (s)
            {
                case "common": return FishRarity.Common;
                case "uncommon": return FishRarity.Uncommon;
                case "rare": return FishRarity.Rare;
                case "veryRare": return FishRarity.VeryRare;
                case "legendary": return FishRarity.Legendary;
                case "bomb": return FishRarity.Bomb;
                case "uncommonOrCommon": return FishRarity.UncommonOrCommon;
                default: return FishRarity.Any;
            }
        }

        internal static void ParseChance(string s, out int num, out int den)
        {
            num = den = 1;
            int k = s?.IndexOf('/') ?? -1;
            if (k <= 0) return;
            int.TryParse(s.Substring(0, k), out num);
            int.TryParse(s.Substring(k + 1), out den);
            if (den <= 0) den = 1;
        }
    }
}
