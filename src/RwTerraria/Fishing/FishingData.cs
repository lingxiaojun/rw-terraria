using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.Core;
using UnityEngine;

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
        internal int Height = 1;
        internal bool JunkOnly, NoFishing;
    }

    internal static class FishingData
    {
        private static Dictionary<string, object> _root;
        private static List<FishRule> _rules;
        private static readonly ConditionalWeakTable<World, float[]> MapRange = new ConditionalWeakTable<World, float[]>();

        private static Dictionary<string, object> Root => _root ?? (_root = ContentDb.Read("base/fishing.json") ?? new Dictionary<string, object>());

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

        internal static string[] Modes(int tier) => ContentDb.Strs(ContentDb.Layered("fishing.json", tier), "modes");

        internal static FishArea AreaOf(Room room)
        {
            string name = room.abstractRoom.name;
            Dictionary<string, object> cfg = ContentDb.Obj(ContentDb.Obj(Root, "rooms"), name);
            string region = room.world?.name ?? (name.Contains("_") ? name.Substring(0, name.IndexOf('_')) : name);
            Dictionary<string, object> regions = ContentDb.Obj(Root, "regions");
            Dictionary<string, object> reg = ContentDb.Obj(regions, region) ?? ContentDb.Obj(regions, "default");
            FishArea a = Parse(cfg ?? reg);
            if (cfg == null || !ContentDb.Has(cfg, "height"))
            {
                float depth = RelativeHeight(room);
                float best = float.MaxValue;
                foreach (object o in ContentDb.List(reg, "layers"))
                {
                    if (!(o is Dictionary<string, object> l)) continue;
                    float below = ContentDb.Float(l, "below", 0f);
                    if (depth < below && below < best) { best = below; a.Height = ContentDb.Int(l, "height", a.Height); }
                }
            }
            return a;
        }

        private static FishArea Parse(Dictionary<string, object> src)
        {
            var a = new FishArea();
            foreach (object z in ContentDb.List(src, "zones"))
            {
                string s = Convert.ToString(z);
                if (s == "evil") s = "corruption";
                a.Zones.Add(s);
            }
            a.Height = ContentDb.Int(src, "height", 1);
            a.JunkOnly = ContentDb.Bool(src, "junkOnly");
            a.NoFishing = ContentDb.Bool(src, "noFishing");
            return a;
        }

        internal static HashSet<int> Sources()
        {
            var got = new HashSet<int>();
            Dictionary<string, object> regions = ContentDb.Obj(Root, "regions"), rooms = ContentDb.Obj(Root, "rooms");
            var spots = new List<KeyValuePair<string, Dictionary<string, object>>>();
            foreach (string code in ContentDb.Layers.RegionCodes()) spots.Add(new KeyValuePair<string, Dictionary<string, object>>(code, null));
            if (rooms != null)
                foreach (KeyValuePair<string, object> kv in rooms)
                    spots.Add(new KeyValuePair<string, Dictionary<string, object>>(kv.Key, kv.Value as Dictionary<string, object>));
            foreach (KeyValuePair<string, Dictionary<string, object>> spot in spots)
            {
                string region = spot.Key.Contains("_") ? spot.Key.Substring(0, spot.Key.IndexOf('_')) : spot.Key;
                Dictionary<string, object> reg = ContentDb.Obj(regions, region) ?? ContentDb.Obj(regions, "default");
                Dictionary<string, object> cfg = spot.Value;
                FishArea a = Parse(cfg ?? reg);
                if (a.NoFishing) continue;
                var heights = new HashSet<int> { a.Height };
                if (cfg == null || !ContentDb.Has(cfg, "height"))
                    foreach (object o in ContentDb.List(reg, "layers"))
                        if (o is Dictionary<string, object> l) heights.Add(ContentDb.Int(l, "height", a.Height));
                for (int tier = ContentDb.Layers.RegionTier(region); tier <= ContentDb.Layers.MaxStage; tier++)
                {
                    string[] modes = Modes(tier);
                    foreach (int h in heights)
                    {
                        a.Height = h;
                        for (int k = 0; k < 16; k++)
                        {
                            bool junk = (k & 1) != 0, crate = (k & 2) != 0, big = (k & 4) != 0, snow = (k & 8) != 0;
                            if (a.JunkOnly && !junk) continue;
                            Reach(Fishing.AreaFlags(a, modes, junk, crate, big ? Fishing.BigWater + 1 : 0, snow), got);
                        }
                    }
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

        internal static float RelativeHeight(Room room)
        {
            World w = room.world;
            if (w == null) return 0.5f;
            float[] r = MapRange.GetValue(w, x =>
            {
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (AbstractRoom ar in x.abstractRooms)
                {
                    if (ar == null) continue;
                    float y = ar.mapPos.y + ar.size.y * 0.5f;
                    lo = Mathf.Min(lo, y);
                    hi = Mathf.Max(hi, y);
                }
                return new[] { lo, hi };
            });
            AbstractRoom me = room.abstractRoom;
            return r[1] > r[0] ? Mathf.InverseLerp(r[0], r[1], me.mapPos.y + me.size.y * 0.5f) : 0.5f;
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
