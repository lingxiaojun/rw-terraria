using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.UI;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.AutoTest
{
    internal static class RecipeSteps
    {
        internal static void Register()
        {
            // recipeAudit [out has lacks]：把可获得物品、保留与去掉的配方（附原因）与部署指纹写到 out（缺省为输出目录的 recipes.json）；
            // has 里的物品须可获得，lacks 里的须不可获得
            Steps.Register("recipeAudit", a =>
            {
                Recipe.EnsureLoaded();
                HashSet<int> have = Recipe.Obtainable;
                CraftEnv env = Recipe.ReachableEnv(have);
                var items = new List<int>(have);
                items.Sort();
                var obtainable = new List<object>();
                foreach (int i in items) obtainable.Add(Name(i));
                var kept = new List<object>();
                foreach (Recipe r in Recipe.All) kept.Add(Describe(r, null));
                var dropped = new List<object>();
                foreach (Recipe r in Recipe.Dropped) dropped.Add(Describe(r, Why(r, have, env)));
                var rwItems = new List<object>();
                foreach (ItemDef d in ItemDef.Each())
                    if (d.Rw != null && d.Prefix == 0) rwItems.Add(RwDef(d));
                string mod = ModStamp.Of(Path.Combine(UnityEngine.Application.dataPath, "StreamingAssets", "mods", "rwterraria"));
                File.WriteAllText(a.Str("out", Path.Combine(Runner.OutputDir, "recipes.json")), Json.Serialize(new Dictionary<string, object>
                {
                    ["mod"] = mod, ["obtainable"] = obtainable, ["kept"] = kept, ["dropped"] = dropped, ["rwItems"] = rwItems,
                }));
                Runner.Write($"recipeAudit: {have.Count} obtainable, {kept.Count} recipes kept, {dropped.Count} dropped");
                foreach (object o in a.List("has"))
                    if (!have.Contains(System.Convert.ToInt32(o))) Runner.Fail($"recipeAudit: {Name(System.Convert.ToInt32(o))} should be obtainable");
                foreach (object o in a.List("lacks"))
                    if (have.Contains(System.Convert.ToInt32(o))) Runner.Fail($"recipeAudit: {Name(System.Convert.ToInt32(o))} should not be obtainable");
                return () => true;
            });
        }

        private static string Name(int type) => type + " " + UiStrings.Name(new ItemStack(type));

        // 自定义物品的类别/数值（ContentWiki 按同一套规则分类）；有图片精灵时记下路径。
        private static Dictionary<string, object> RwDef(ItemDef d)
        {
            var e = new Dictionary<string, object> { ["id"] = d.Type };
            if (d.Melee) e["melee"] = true;
            if (d.Ranged) e["ranged"] = true;
            if (d.Magic) e["magic"] = true;
            if (d.Summon) e["summon"] = true;
            if (d.Accessory) e["accessory"] = true;
            if (d.Material) e["material"] = true;
            if (d.Vanity) e["vanity"] = true;
            if (d.Potion) e["potion"] = true;
            if (d.Consumable) e["consumable"] = true;
            if (d.HeadSlot >= 0) e["headSlot"] = d.HeadSlot;
            if (d.BodySlot >= 0) e["bodySlot"] = d.BodySlot;
            if (d.LegSlot >= 0) e["legSlot"] = d.LegSlot;
            if (d.Pick > 0) e["pick"] = d.Pick;
            if (d.Axe > 0) e["axe"] = d.Axe;
            if (d.Hammer > 0) e["hammer"] = d.Hammer;
            if (d.FishingPole > 0) e["fishingPole"] = d.FishingPole;
            if (d.Damage > 0) e["damage"] = d.Damage;
            if (d.Ammo > 0) e["ammo"] = d.Ammo;
            if (d.MountType >= 0) e["mountType"] = d.MountType;
            if (d.CreateTile >= 0) e["createTile"] = d.CreateTile;
            if (d.CreateWall >= 0) e["createWall"] = d.CreateWall;
            if (d.HealLife > 0) e["healLife"] = d.HealLife;
            if (d.HealMana > 0) e["healMana"] = d.HealMana;
            if (d.BuffType > 0) e["buffType"] = d.BuffType;
            if (d.Value > 0) e["value"] = d.Value;
            if (d.Rare > 0) e["rare"] = d.Rare;
            if (d.Defense > 0) e["defense"] = d.Defense;
            if (d.Rw.IconAsset != null) e["sprite"] = d.Rw.IconAsset;
            // 雨世界原生实物/小动物：一开局就在世界里，区别于掉落或合成的内容物品
            if (d.Rw.Object != null || CritterItems.Keys.ContainsValue(d.Type)) e["world"] = true;
            return e;
        }

        private static Dictionary<string, object> Describe(Recipe r, string why)
        {
            var req = new List<object>();
            foreach (Ingredient q in r.Req) req.Add(q.IsGroup ? q.Group?.Text ?? q.Id.ToString() : Name(q.Id));
            var d = new Dictionary<string, object> { ["item"] = Name(r.Item), ["tile"] = r.Tile, ["req"] = req };
            if (why != null) d["why"] = why;
            return d;
        }

        private static string Why(Recipe r, HashSet<int> have, CraftEnv env)
        {
            var miss = new List<string>();
            foreach (Ingredient q in r.Req)
                if (!Recipe.Obtained(q, have)) miss.Add(q.IsGroup ? q.Group?.Text ?? q.Id.ToString() : Name(q.Id));
            if (r.Tile >= 0 && !env.AdjTile.Contains(r.Tile)) miss.Add("站 " + r.Tile);
            if (r.NeedLava) miss.Add("熔岩");
            if (r.NeedHoney) miss.Add("蜂蜜");
            if (r.NeedSnow) miss.Add("雪原");
            if (r.NeedGraveyard) miss.Add("墓地");
            if (r.NeedTorchGod) miss.Add("火把神");
            if (r.NeedMechdusa) miss.Add("机械美杜莎");
            return string.Join("、", miss.ToArray());
        }
    }
}
