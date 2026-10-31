using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Progression;

namespace RwTerraria.Items
{
    /// <summary>
    /// 以 Chance 的概率掉落 [Min, Max] 个。Alt 非 0 时与 Item 各占一半；Pool 非空时从池抽一件；
    /// OneOf 非空时从中不重复地抽 Pick 件（专家以上 ExpertPick 件，与宝藏袋的“两件不同”）；专家以上用 ExpertChance。
    /// BagOnly 的只在开宝藏袋时掷（泰拉袋子独有的专家物品）；Loose 的不进宝藏袋、专家以上也直接掉（纪念章、圣物、宠物）；Master 的只在大师难度掷；BagUnlessOwned 的开袋时背包里已有就不给（泰拉月总袋的传送枪）。
    /// When 为剧情条件，不满足不掷。专家以上数量为 ExpertMin~ExpertMax。
    /// </summary>
    internal struct DropRule
    {
        internal int Item, Alt, Min, Max, Pick, ExpertPick, ExpertMin, ExpertMax;
        internal bool BagOnly, Loose, Master, BagUnlessOwned;
        internal int[] OneOf;
        internal float Chance, ExpertChance;
        internal string Pool;
        internal object When;

        internal List<int> Items
        {
            get
            {
                var l = new List<int>();
                if (Item > 0) l.Add(Item);
                if (Alt > 0) l.Add(Alt);
                if (OneOf != null) l.AddRange(OneOf);
                return l;
            }
        }
        internal DropRule(int item, float chance, int min = 1, int max = 1, int alt = 0, string pool = null, float expertChance = -1f)
        {
            Item = item; Alt = alt; Min = min; Max = max; Pool = pool;
            OneOf = null; Pick = ExpertPick = 1; BagOnly = Loose = Master = BagUnlessOwned = false; When = null;
            ExpertMin = min; ExpertMax = max;
            Chance = chance;
            ExpertChance = expertChance >= 0f ? expertChance : (chance < RareBelow ? chance * RareBoost : chance);
        }

        internal const float RareBelow = 0.2f, RareBoost = 1.25f;
    }

    internal sealed class DropEntry
    {
        /// <summary>铜币计；击杀时浮动后拆成钱币。</summary>
        internal readonly int Value;
        internal readonly DropRule[] Rules;
        internal bool Common = true;
        internal int Bag;
        internal int Potion;
        internal DropEntry(int value, params DropRule[] rules) { Value = value; Rules = rules; }

        internal HashSet<int> Possible()
        {
            var r = new HashSet<int>();
            foreach (DropRule rule in Rules)
            {
                r.UnionWith(rule.Items);
                if (rule.Pool != null) r.UnionWith(Pools.AnyStage(rule.Pool));
            }
            if (Bag > 0) r.Add(Bag);
            if (Potion > 0) r.Add(Potion);
            return r;
        }
    }

    internal static class DropTable
    {
        private const int ManaCrystal = 109;

        internal static readonly DropEntry Default = new DropEntry(100);

        internal static DropEntry RegionDrops(string region, int tier = 0) =>
            region == null ? null : Parse(new Dictionary<string, object> { ["items"] = ContentDb.List(Stages.Region(region, tier), "drops") });

        internal static readonly DropRule[] Common = { new DropRule(ManaCrystal, 1f / 12f) };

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
                var rule = new DropRule(ContentDb.Int(r, "item", 0), chance, min, ContentDb.Int(r, "max", min), ContentDb.Int(r, "alt", 0), ContentDb.Str(r, "pool"), expert);
                int[] oneOf = ContentDb.Ints(r, "oneOf");
                if (oneOf.Length > 0)
                {
                    rule.OneOf = oneOf;
                    rule.Pick = ContentDb.Int(r, "pick", 1);
                    rule.ExpertPick = ContentDb.Int(r, "expertPick", rule.Pick);
                }
                rule.BagOnly = ContentDb.Bool(r, "bagOnly");
                rule.Loose = ContentDb.Bool(r, "loose");
                rule.Master = ContentDb.Bool(r, "master");
                rule.BagUnlessOwned = ContentDb.Bool(r, "bagUnlessOwned");
                rule.ExpertMin = ContentDb.Int(r, "expertMin", rule.Min);
                rule.ExpertMax = ContentDb.Int(r, "expertMax", Math.Max(rule.ExpertMin, rule.Max));
                rule.When = ContentDb.Has(r, "when") ? r["when"] : null;
                rules.Add(rule);
            }
            return new DropEntry(ContentDb.Int(d, "value", 0), rules.ToArray())
            {
                Common = ContentDb.Bool(d, "common", true),
                Bag = ContentDb.Int(d, "bag", 0),
                Potion = ContentDb.Int(d, "potion", 0),
            };
        }

        internal static void Roll(DropRule r, bool expert, List<int> into, string region)
        {
            if (r.When != null && !Conditions.Check(r.When)) return;
            if (UnityEngine.Random.value >= (expert ? r.ExpertChance : r.Chance)) return;
            if (r.OneOf != null)
            {
                var left = new List<int>(r.OneOf);
                for (int n = expert ? r.ExpertPick : r.Pick; n > 0 && left.Count > 0; n--)
                {
                    int k = UnityEngine.Random.Range(0, left.Count);
                    into.Add(left[k]);
                    left.RemoveAt(k);
                }
                return;
            }
            int item = r.Pool != null ? Pools.Draw(r.Pool, region) : r.Alt != 0 && UnityEngine.Random.Range(0, 2) == 0 ? r.Alt : r.Item;
            if (item != 0) into.Add(item);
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

    // 池按死亡所在区域分，每区域分困难模式前（early）、后（hard，打败五块卵石后）两组；先在非空的类（武器按职业，饰品只有 items 一类）中均匀抽一类，再在该类中均匀抽一件。
    // 困难模式后按 earlyShare 保留肉前组；有肉前组或标了 useShared 的区域，其肉后组并入公共池。
    internal static class Pools
    {
        internal static readonly string[] Classes = { "melee", "ranged", "magic", "summon", "items" };
        private static readonly string[] Groups = { "early", "hard" };
        private const string Shared = "shared";

        private static Dictionary<string, object> Find(string id, int tier) => ContentDb.Obj(ContentDb.Layered("pools.json", tier), id);

        internal static HashSet<int> AnyStage(string id)
        {
            var r = new HashSet<int>();
            for (int tier = 1; tier <= ContentDb.Layers.MaxStage; tier++)
            {
                Dictionary<string, object> pool = Find(id, tier);
                if (pool == null) continue;
                foreach (string region in pool.Keys)
                    foreach (string g in Groups)
                        foreach (string c in Classes) r.UnionWith(ContentDb.Ints(ContentDb.Obj(ContentDb.Obj(pool, region), g), c));
            }
            return r;
        }

        internal static int Draw(string id, string region)
        {
            int tier = Stages.Tier();
            Dictionary<string, object> pool = Find(id, tier);
            if (pool == null) { Log.Warn($"drops: unknown pool '{id}'"); return 0; }
            Dictionary<string, object> here = ContentDb.Obj(pool, region ?? "");
            Dictionary<string, object> early = ContentDb.Obj(here, "early");
            if (tier < Stages.MaxStage) return Pick(early);
            if (early != null && UnityEngine.Random.value < ContentDb.Float(pool, "earlyShare", 0f)) return Pick(early);
            return Pick(ContentDb.Obj(here, "hard"), early != null || ContentDb.Bool(here, "useShared") ? ContentDb.Obj(ContentDb.Obj(pool, Shared), "hard") : null);
        }

        private static int Pick(params Dictionary<string, object>[] groups)
        {
            var classes = new List<List<int>>();
            foreach (string c in Classes)
            {
                var items = new List<int>();
                foreach (Dictionary<string, object> g in groups)
                    if (g != null && (!g.TryGetValue("when", out object when) || Conditions.Check(when))) items.AddRange(ContentDb.Ints(g, c));
                if (items.Count > 0) classes.Add(items);
            }
            if (classes.Count == 0) return 0;
            List<int> pick = classes[UnityEngine.Random.Range(0, classes.Count)];
            return pick[UnityEngine.Random.Range(0, pick.Count)];
        }

    }
}
