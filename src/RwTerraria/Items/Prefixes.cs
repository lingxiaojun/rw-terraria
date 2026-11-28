using System;
using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    /// <summary>前缀：带前缀的物品定义是原定义改好数值的副本，按 (原定义, 前缀) 缓存。</summary>
    internal static class Prefixes
    {
        private static readonly string[] Names =
        {
            "", "Large", "Massive", "Dangerous", "Savage", "Sharp", "Pointy", "Tiny", "Terrible", "Small", "Dull", "Unhappy", "Bulky", "Shameful",
            "Heavy", "Light", "Sighted", "Rapid", "Hasty", "Intimidating", "Deadly", "Staunch", "Awful", "Lethargic", "Awkward", "Powerful", "Mystic",
            "Adept", "Masterful", "Inept", "Ignorant", "Deranged", "Intense", "Taboo", "Celestial", "Furious", "Keen", "Superior", "Forceful", "Broken",
            "Damaged", "Shoddy", "Quick", "Deadly2", "Agile", "Nimble", "Murderous", "Slow", "Sluggish", "Lazy", "Annoying", "Nasty", "Manic", "Hurtful",
            "Strong", "Unpleasant", "Weak", "Ruthless", "Frenzying", "Godly", "Demonic", "Zealous", "Hard", "Guarding", "Armored", "Warding", "Arcane",
            "Precise", "Lucky", "Jagged", "Spiked", "Angry", "Menacing", "Brisk", "Fleeting", "Hasty2", "Quick2", "Wild", "Rash", "Intrepid", "Violent",
            "Legendary", "Unreal", "Mythical", "Legendary2", "Fabled", "Loyal", "Worthy", "Focused", "Patient", "Rabid", "IllTempered", "Petty", "Feeble",
            "Skittish", "Eager", "Ballistic", "Scraggling",
        };

        private struct Stat
        {
            internal float Dmg, Kb, Spd, Size, Sht, Mcst;
            internal int Crt, Tag, Pen;
        }

        private static Stat S(float dmg = 1f, float kb = 1f, float spd = 1f, float size = 1f, float sht = 1f, float mcst = 1f, int crt = 0, int tag = 0, int pen = 0) =>
            new Stat { Dmg = dmg, Kb = kb, Spd = spd, Size = size, Sht = sht, Mcst = mcst, Crt = crt, Tag = tag, Pen = pen };

        private static readonly Dictionary<int, Stat> Stats = new Dictionary<int, Stat>
        {
            [1] = S(size: 1.12f), [2] = S(size: 1.18f), [3] = S(dmg: 1.05f, crt: 2, size: 1.05f), [4] = S(dmg: 1.1f, size: 1.1f, kb: 1.1f), [5] = S(dmg: 1.15f),
            [6] = S(dmg: 1.1f), [81] = S(kb: 1.15f, dmg: 1.15f, crt: 5, spd: 0.9f, size: 1.1f), [7] = S(size: 0.82f), [8] = S(kb: 0.85f, dmg: 0.85f, size: 0.87f),
            [9] = S(size: 0.9f), [10] = S(dmg: 0.85f), [11] = S(spd: 1.1f, kb: 0.9f, size: 0.9f), [12] = S(kb: 1.1f, dmg: 1.05f, size: 1.1f, spd: 1.15f),
            [13] = S(kb: 0.8f, dmg: 0.9f, size: 1.1f), [14] = S(kb: 1.15f, spd: 1.1f), [15] = S(kb: 0.9f, spd: 0.85f), [16] = S(dmg: 1.1f, crt: 3),
            [17] = S(spd: 0.85f, sht: 1.1f), [18] = S(spd: 0.9f, sht: 1.15f), [19] = S(kb: 1.15f, sht: 1.05f), [20] = S(kb: 1.05f, sht: 1.05f, dmg: 1.1f, spd: 0.95f, crt: 2),
            [21] = S(kb: 1.15f, dmg: 1.1f), [82] = S(kb: 1.15f, dmg: 1.15f, crt: 5, spd: 0.9f, sht: 1.1f), [22] = S(kb: 0.9f, sht: 0.9f, dmg: 0.85f),
            [23] = S(spd: 1.15f, sht: 0.9f), [24] = S(spd: 1.1f, kb: 0.8f), [25] = S(spd: 1.1f, dmg: 1.15f, crt: 1), [58] = S(spd: 0.85f, dmg: 0.85f),
            [26] = S(mcst: 0.85f, dmg: 1.1f), [27] = S(mcst: 0.85f), [28] = S(mcst: 0.85f, dmg: 1.15f, kb: 1.05f), [83] = S(kb: 1.15f, dmg: 1.15f, crt: 5, spd: 0.9f, mcst: 0.9f),
            [29] = S(mcst: 1.1f), [30] = S(mcst: 1.2f, dmg: 0.9f), [31] = S(kb: 0.9f, dmg: 0.9f), [32] = S(mcst: 1.15f, dmg: 1.1f), [33] = S(mcst: 1.1f, kb: 1.1f, spd: 0.9f),
            [34] = S(mcst: 0.9f, kb: 1.1f, spd: 1.1f, dmg: 1.1f), [35] = S(mcst: 1.2f, dmg: 1.15f, kb: 1.15f), [52] = S(mcst: 0.9f, dmg: 0.9f, spd: 0.9f),
            [85] = S(dmg: 1.15f, kb: 1.15f, pen: 10, tag: 3), [86] = S(dmg: 1.1f, kb: 1.05f, pen: 5, tag: 3), [87] = S(dmg: 1.15f, pen: 8), [88] = S(dmg: 1.1f, tag: 3),
            [89] = S(dmg: 0.95f, tag: 3), [90] = S(dmg: 1.1f, kb: 0.9f), [91] = S(dmg: 0.95f, pen: 10), [92] = S(dmg: 0.7f), [93] = S(kb: 0.75f), [94] = S(dmg: 0.85f, kb: 0.9f),
            [95] = S(pen: 25), [96] = S(tag: 5), [97] = S(kb: 1.25f), [84] = S(kb: 1.17f, dmg: 1.17f, crt: 8), [36] = S(crt: 3), [37] = S(dmg: 1.1f, crt: 3, kb: 1.1f),
            [38] = S(kb: 1.15f), [53] = S(dmg: 1.1f), [54] = S(kb: 1.15f), [55] = S(kb: 1.15f, dmg: 1.05f), [59] = S(kb: 1.15f, dmg: 1.15f, crt: 5), [60] = S(dmg: 1.15f, crt: 5),
            [61] = S(crt: 5), [39] = S(dmg: 0.7f, kb: 0.8f), [40] = S(dmg: 0.85f), [56] = S(kb: 0.8f), [41] = S(kb: 0.85f, dmg: 0.9f), [57] = S(kb: 0.9f, dmg: 1.18f),
            [42] = S(spd: 0.9f), [43] = S(dmg: 1.1f, spd: 0.9f), [44] = S(spd: 0.9f, crt: 3), [45] = S(spd: 0.95f), [46] = S(crt: 3, spd: 0.94f, dmg: 1.07f),
            [47] = S(spd: 1.15f), [48] = S(spd: 1.2f), [49] = S(spd: 1.08f), [50] = S(dmg: 0.8f, spd: 1.15f), [51] = S(kb: 0.9f, spd: 0.9f, dmg: 1.05f, crt: 2),
        };

        private static readonly Dictionary<string, int[]> Sets = new Dictionary<string, int[]>
        {
            ["Swords"] = new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 36, 37, 38, 53, 54, 55, 39, 40, 56, 41, 57, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 59, 60, 61, 81 },
            ["Spears"] = new[] { 36, 37, 38, 53, 54, 55, 39, 40, 56, 41, 57, 59, 60, 61 },
            ["GunsBows"] = new[] { 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 58, 36, 37, 38, 53, 54, 55, 39, 40, 56, 41, 57, 42, 44, 45, 46, 47, 48, 49, 50, 51, 59, 60, 61, 82 },
            ["Magic"] = new[] { 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 52, 36, 37, 38, 53, 54, 55, 39, 40, 56, 41, 57, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 59, 60, 61, 83 },
            ["Summons"] = new[] { 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97, 55, 38, 54, 53, 57, 40, 56, 41, 39 },
            ["BoomeransAndChakrums"] = new[] { 36, 37, 38, 53, 54, 55, 39, 40, 56, 41, 57, 59, 60, 61 },
            ["BoomeransAndChakrums_TerrarianYoyo"] = new[] { 36, 37, 38, 53, 54, 55, 39, 40, 56, 41, 57, 59, 60, 61, 84 },
            ["Accessories"] = new[] { 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80 },
        };

        private static readonly HashSet<int> ReducedNatural = new HashSet<int> { 7, 8, 9, 10, 11, 22, 23, 24, 29, 30, 31, 39, 40, 56, 41, 47, 48, 49 };

        internal static string GuessSet(ItemDef d)
        {
            if (d.Accessory) return d.Vanity ? null : "Accessories";
            if (d.Summon) return "Summons";
            if (d.Magic) return "Magic";
            if (d.Ranged || d.UseAmmo > 0) return "GunsBows";
            if (d.Melee) return d.UseStyle == 1 || d.UseStyle == 13 || d.IsTool ? "Swords" : "Spears";
            return null;
        }

        private static int[] Rollable(ItemDef d) => d?.PrefixSet != null && Sets.TryGetValue(d.PrefixSet, out int[] s) ? s : null;

        internal static bool CanHave(ItemDef d) => Rollable(Base(d)) != null;

        internal static bool IsAccessoryPrefix(int p) => p >= 62 && p <= 80;

        private static ItemDef Base(ItemDef d) => d?.Unprefixed ?? d;

        private static bool TryStats(ItemDef d, int p, out Stat s, out float value)
        {
            s = Stats.TryGetValue(p, out Stat st) ? st : S();
            value = s.Dmg * (2f - s.Spd) * (2f - s.Mcst) * s.Size * s.Kb * s.Sht * (1f + s.Crt * 0.02f) * (1f + s.Pen * 0.015f) * (1f + s.Tag * 0.03f);
            if (p == 62 || p == 69 || p == 73 || p == 77) value *= 1.05f;
            if (p == 63 || p == 70 || p == 74 || p == 78 || p == 67) value *= 1.1f;
            if (p == 64 || p == 71 || p == 75 || p == 79 || p == 66) value *= 1.15f;
            if (p == 65 || p == 72 || p == 76 || p == 80 || p == 68) value *= 1.2f;
            if (s.Dmg != 1f && Math.Round(d.Damage * s.Dmg) == d.Damage) return false;
            if (s.Spd != 1f && Math.Round(d.UseAnimation * s.Spd) == d.UseAnimation) return false;
            if (s.Mcst != 1f && Math.Round(d.Mana * s.Mcst) == d.Mana) return false;
            if (s.Kb != 1f && d.KnockBack == 0f) return false;
            return true;
        }

        private static float BestValue(ItemDef d)
        {
            float best = 0f;
            int[] list = Rollable(d);
            if (list != null)
                foreach (int p in list)
                    if (TryStats(d, p, out _, out float v)) best = Mathf.Max(best, v);
            return best;
        }

        internal static bool Valid(ItemDef d, int p)
        {
            d = Base(d);
            int[] list = Rollable(d);
            return p > 0 && list != null && Array.IndexOf(list, p) >= 0 && TryStats(d, p, out _, out _);
        }

        internal static int RollNatural(ItemDef d)
        {
            d = Base(d);
            int[] list = Rollable(d);
            if (list == null) return 0;
            for (int tries = 0; tries < 1000; tries++)
            {
                if (UnityEngine.Random.Range(0, 4) == 0) return 0;
                int p = list[UnityEngine.Random.Range(0, list.Length)];
                if (ReducedNatural.Contains(p) && UnityEngine.Random.Range(0, 3) != 0) return 0;
                if (TryStats(d, p, out _, out _)) return p;
            }
            return 0;
        }

        internal static int RollReforge(ItemDef d, out bool best)
        {
            best = false;
            d = Base(d);
            int[] list = Rollable(d);
            if (list == null) return 0;
            for (int tries = 0; tries < 1000; tries++)
            {
                int p = list[UnityEngine.Random.Range(0, list.Length)];
                if (!TryStats(d, p, out _, out float v)) continue;
                best = v == BestValue(d);
                return p;
            }
            return 0;
        }

        internal static int Reforge(ItemStack s, out bool best)
        {
            best = false;
            if (s == null || !CanHave(s.Base)) return 0;
            s.Prefix = (byte)RollReforge(s.Base, out best);
            return s.Prefix;
        }

        internal static int ReforgeCost(ItemStack s, float priceAdjust)
        {
            if (s?.Def == null) return 0;
            long v = (long)((long)s.Def.Value * s.Stack * priceAdjust);
            return (int)(v / 3);
        }

        private static readonly Dictionary<long, ItemDef> Cache = new Dictionary<long, ItemDef>();

        internal static ItemDef Apply(ItemDef b, int p)
        {
            if (b == null || p <= 0 || p >= Names.Length) return b;
            long key = ((long)b.Type << 8) | (uint)p;
            if (Cache.TryGetValue(key, out ItemDef c) && c.Unprefixed == b) return c;
            if (!TryStats(b, p, out Stat s, out float value) && !IsAccessoryPrefix(p)) return b;
            c = b.Clone();
            c.Prefix = (byte)p;
            c.Unprefixed = b;
            c.Damage = (int)Math.Round(b.Damage * s.Dmg);
            c.UseAnimation = (int)Math.Round(b.UseAnimation * s.Spd);
            c.UseTime = (int)Math.Round(b.UseTime * s.Spd);
            c.ReuseDelay = (int)Math.Round(b.ReuseDelay * s.Spd);
            c.Mana = (int)Math.Round(b.Mana * s.Mcst);
            c.KnockBack = b.KnockBack * s.Kb;
            c.Scale = b.Scale * s.Size;
            c.ShootSpeed = b.ShootSpeed * s.Sht;
            c.Crit = b.Crit + s.Crt;
            c.ArmorPenetration = b.ArmorPenetration + s.Pen;
            c.BonusTagDamage = b.BonusTagDamage + s.Tag;
            int rare = b.Rare;
            if (value >= 1.2f) rare += 2;
            else if (value >= 1.05f) rare++;
            else if (value <= 0.8f) rare -= 2;
            else if (value <= 0.95f) rare--;
            if (rare > -11) rare = Mathf.Clamp(rare, -1, 11);
            c.Rare = rare;
            c.Value = (int)(b.Value * value * value);
            Cache[key] = c;
            return c;
        }

        internal static string Name(int p) => p > 0 && p < Names.Length ? TerraLang.Get("Prefix." + Names[p]) : "";

        internal static string NameWith(string itemName, int p)
        {
            if (p <= 0 || p >= Names.Length) return itemName;
            string format = TerraLang.Has("CombineFormat.Prefix") ? TerraLang.Get("CombineFormat.Prefix") : "{PrefixName} {ItemName}";
            return format.Replace("{PrefixName}", Name(p)).Replace("{ItemName}", itemName);
        }

        internal static void GrantBenefits(int p, PlayerStats st)
        {
            if (p >= 62 && p <= 65) st.Defense += p - 61;
            else if (p == 66) st.ManaMaxBonus += 20;
            else if (p == 67 || p == 68)
            {
                int c = p == 67 ? 2 : 4;
                st.MeleeCrit += c; st.RangedCrit += c; st.MagicCrit += c;
            }
            else if (p >= 69 && p <= 72)
            {
                float d = (p - 68) * 0.01f;
                st.MeleeDamage += d; st.RangedDamage += d; st.MagicDamage += d; st.MinionDamage += d;
            }
            else if (p >= 73 && p <= 76) st.MoveSpeed += (p - 72) * 0.01f;
            else if (p >= 77 && p <= 80) st.MeleeSpeed += (p - 76) * 0.01f;
        }

        private static string Tip(int n) => TerraLang.Get("LegacyTooltip." + n);

        private static string Signed(double v) => (v > 0 ? "+" : "") + v;

        internal static List<KeyValuePair<string, bool>> TooltipLines(ItemDef d)
        {
            var l = new List<KeyValuePair<string, bool>>();
            ItemDef b = d?.Unprefixed;
            if (b == null) return l;
            void Pct(float now, float was, int tip, bool lowerIsGood = false, bool invert = false)
            {
                if (now == was || was == 0f) return;
                double v = Math.Round((now - (double)was) / was * 100.0);
                if (invert) v = -v;
                l.Add(new KeyValuePair<string, bool>(Signed(v) + Tip(tip), lowerIsGood ? v <= 0 : v >= 0));
            }
            Pct(d.Damage, b.Damage, 39);
            Pct(d.UseAnimation, b.UseAnimation, 40, invert: true);
            if (d.Crit != b.Crit) l.Add(new KeyValuePair<string, bool>(Signed(d.Crit - b.Crit) + Tip(41), d.Crit >= b.Crit));
            Pct(d.Mana, b.Mana, 42, lowerIsGood: true);
            Pct(d.Scale, b.Scale, 43);
            Pct(d.ShootSpeed, b.ShootSpeed, 44);
            Pct(d.KnockBack, b.KnockBack, 45);
            void Flat(int diff, string key)
            {
                if (diff != 0) l.Add(new KeyValuePair<string, bool>(string.Format(System.Globalization.CultureInfo.InvariantCulture, TerraLang.Get(key), diff), diff > 0));
            }
            Flat(d.ArmorPenetration - b.ArmorPenetration, "CommonItemTooltip.PrefixArmorPenetration");
            Flat(d.BonusTagDamage - b.BonusTagDamage, "CommonItemTooltip.PrefixTagDamage");
            int p = d.Prefix;
            if (p >= 62 && p <= 65) l.Add(new KeyValuePair<string, bool>("+" + (p - 61) + Tip(25), true));
            if (p == 66) l.Add(new KeyValuePair<string, bool>("+20 " + Tip(31), true));
            if (p == 67 || p == 68) l.Add(new KeyValuePair<string, bool>("+" + (p == 67 ? 2 : 4) + Tip(5), true));
            if (p >= 69 && p <= 72) l.Add(new KeyValuePair<string, bool>("+" + (p - 68) + Tip(39), true));
            if (p >= 73 && p <= 76) l.Add(new KeyValuePair<string, bool>("+" + (p - 72) + Tip(46), true));
            if (p >= 77 && p <= 80) l.Add(new KeyValuePair<string, bool>("+" + (p - 76) + Tip(47), true));
            return l;
        }
    }
}
