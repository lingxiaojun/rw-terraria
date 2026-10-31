using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Npcs;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;

namespace RwTerraria.Items
{
    /// <summary>
    /// 整个 mod 能拿到的物品，不分阶段与世界选项。各获取渠道自己报告可能给出的物品；挖矿、砍杆子要先有够格的工具，匣子与宝藏袋拿到才展开。
    /// 配方产物由 Recipe 在此之上推算。新加给物品的渠道要在 Direct 或 Expand 里登记，漏登的物品生成时会报警告。
    /// </summary>
    internal static class ItemSources
    {
        internal static HashSet<int> Direct()
        {
            var r = new HashSet<int>(PlayerInventory.Kit);
            r.UnionWith(NpcDefs.ShopItemsAnyStage());
            r.UnionWith(Fishing.FishingData.Sources());
            r.UnionWith(StoryActions.GivesAnywhere());
            r.UnionWith(Hives.DropItems());
            foreach (string id in ContentDb.Layers.MonsterIds()) AddMonsterDrops(id, r);
            foreach (DropRule c in DropTable.Common) r.UnionWith(c.Items);
            foreach (string code in ContentDb.Layers.RegionCodes())
                for (int tier = 1; tier <= ContentDb.Layers.MaxStage; tier++)
                    foreach (DropRule c in DropTable.RegionDrops(code, tier).Rules) r.UnionWith(c.Items);
            r.UnionWith(new[] { CreatureDrops.Copper, CreatureDrops.Silver, CreatureDrops.Gold, CreatureDrops.Platinum, CreatureDrops.Heart, CreatureDrops.Star });
            r.UnionWith(new[] { Cobwebs.Item, FallenStars.Item, LifeCrystals.Item, LifeFruits.Item });
            r.UnionWith(RwItems.All.Keys);
            return r;
        }

        internal static bool Expand(HashSet<int> have)
        {
            int before = have.Count, pick = 0;
            bool axe = false;
            foreach (int i in have)
            {
                ItemDef d = ItemDef.Get(i);
                if (d == null) continue;
                if (d.Pick > pick) pick = d.Pick;
                axe |= d.Axe > 0;
            }
            if (pick > 0)
                foreach (int tile in MinedTiles())
                    if (pick >= ItemUser.MinPick(tile)) have.Add(ItemUser.DropFor(tile));
            if (axe) have.Add(ItemUser.PoleWood);
            foreach (int i in new List<int>(have))
            {
                have.UnionWith(Fishing.Crates.PossibleContents(i));
                DropEntry bag = BossBags.Find(i);
                if (bag != null) have.UnionWith(bag.Possible());
            }
            return have.Count != before;
        }

        internal static void Check(int type, string via)
        {
            if (type <= 0) return;
            Recipe.EnsureLoaded();
            HashSet<int> ok = Recipe.Obtainable;
            if (ok == null || ok.Contains(type) || !Warned.Add(type)) return;
            string msg = $"item sources: {type} ({UI.UiStrings.Name(new ItemStack(type))}) given by {via} but not registered in ItemSources";
            Log.Warn(msg);
            AutoTest.Runner.Trace(msg);
        }

        private static readonly HashSet<int> Warned = new HashSet<int>();
        private static HashSet<int> _mined;

        private static void AddMonsterDrops(string id, HashSet<int> into)
        {
            var regions = new List<string>(ContentDb.Layers.RegionCodes()) { null };
            for (int tier = 1; tier <= ContentDb.Layers.MaxStage; tier++)
                foreach (string region in regions)
                {
                    Dictionary<string, object> raw = ContentDb.Layers.Monster(id, tier, region);
                    DropEntry e = raw == null ? null : DropTable.Parse(ContentDb.Obj(raw, "drops"));
                    if (e != null) into.UnionWith(e.Possible());
                }
        }

        private static HashSet<int> MinedTiles()
        {
            if (_mined != null) return _mined;
            var r = _mined = new HashSet<int> { ItemUser.RockTile, Meteorites.Tile };
            foreach (string code in ContentDb.Layers.RegionCodes())
                for (int tier = 1; tier <= ContentDb.Layers.MaxStage; tier++)
                    foreach (object o in ContentDb.List(Stages.Region(code, tier), "ores"))
                        if (o is Dictionary<string, object> d) r.UnionWith(WorldOptions.OreTilesAnyWorld(ContentDb.Str(d, "tile", "7")));
            return r;
        }
    }
}
