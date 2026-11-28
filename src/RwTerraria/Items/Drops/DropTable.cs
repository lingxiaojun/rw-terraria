using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Items
{
    /// <summary>专家以上（含开宝藏袋）改用 Expert 各项；When 不满足不掷。</summary>
    internal struct DropRule
    {
        internal int Item, Min, Max, ExpertMin, ExpertMax;
        internal float Chance, ExpertChance;
        internal object When;

        internal DropRule(int item, float chance, int min, int max, float expertChance)
        {
            Item = item; Min = min; Max = max;
            When = null;
            ExpertMin = min; ExpertMax = max;
            Chance = chance;
            ExpertChance = expertChance >= 0f ? expertChance : (chance < RareBelow ? chance * RareBoost : chance);
        }

        internal const float RareBelow = 0.2f, RareBoost = 1.25f;
    }

    internal sealed class DropEntry
    {
        /// <summary>铜币。</summary>
        internal int Value;
        internal readonly DropRule[] Rules;
        internal int Bag;
        internal int Relic;
        internal DropEntry(int value, params DropRule[] rules) { Value = value; Rules = rules; }

        internal HashSet<int> Possible()
        {
            var r = new HashSet<int>();
            foreach (DropRule rule in Rules) if (rule.Item > 0) r.Add(rule.Item);
            if (Bag > 0) r.Add(Bag);
            if (Relic > 0) r.Add(Relic);
            return r;
        }
    }

    internal static class DropTable
    {
        internal static readonly DropEntry Default = new DropEntry(100);

        internal static DropEntry Parse(Dictionary<string, object> d)
        {
            if (d == null) return null;
            var rules = new List<DropRule>();
            foreach (object o in ContentDb.List(d, "items"))
            {
                if (!(o is Dictionary<string, object> r)) continue;
                float chance = ParseChance(ContentDb.Str(r, "chance", "1"));
                float expert = ContentDb.Has(r, "expertChance") ? ParseChance(ContentDb.Str(r, "expertChance")) : -1f;
                int min = ContentDb.Int(r, "min", 1);
                var rule = new DropRule(ContentDb.Int(r, "item", 0), chance, min, ContentDb.Int(r, "max", min), expert);
                rule.ExpertMin = ContentDb.Int(r, "expertMin", rule.Min);
                rule.ExpertMax = ContentDb.Int(r, "expertMax", Math.Max(rule.ExpertMin, rule.Max));
                rule.When = ContentDb.Has(r, "when") ? r["when"] : null;
                rules.Add(rule);
            }
            return new DropEntry(ContentDb.Int(d, "value", 0), rules.ToArray())
            {
                Bag = ContentDb.Int(d, "bag", 0),
                Relic = ContentDb.Int(d, "relic", 0),
            };
        }

        internal static void Roll(DropRule r, bool expert, List<int> into)
        {
            if (r.When != null && !Conditions.Check(r.When)) return;
            if (UnityEngine.Random.value >= (expert ? r.ExpertChance : r.Chance)) return;
            if (r.Item != 0) into.Add(r.Item);
        }

        internal static float ParseChance(string s)
        {
            try
            {
                string[] p = s.Split('/');
                float num = float.Parse(p[0].Trim(), System.Globalization.CultureInfo.InvariantCulture);
                return p.Length > 1 ? num / Math.Max(1f, float.Parse(p[1].Trim(), System.Globalization.CultureInfo.InvariantCulture)) : num;
            }
            catch (FormatException) { Log.Warn($"drops: bad chance '{s}'"); return 0f; }
        }
    }
}
