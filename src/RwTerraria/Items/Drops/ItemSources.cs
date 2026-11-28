using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Npcs;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;

namespace RwTerraria.Items
{
    // 整个 mod 能拿到的物品；新加渠道要在 Direct 或 Expand 里登记，漏登的生成时报警告。
    internal static class ItemSources
    {
        internal static HashSet<int> Direct()
        {
            var r = new HashSet<int>(PlayerInventory.Kit);
            r.UnionWith(NpcDefs.ShopItems());
            r.UnionWith(Fishing.FishingData.Sources());
            r.UnionWith(StoryActions.GivesAnywhere());
            foreach (string id in ContentDb.Layers.MonsterIds()) AddMonsterDrops(id, r);
            r.UnionWith(new[] { CreatureDrops.Copper, CreatureDrops.Silver, CreatureDrops.Gold, CreatureDrops.Platinum, CreatureDrops.Heart, CreatureDrops.Star });
            r.UnionWith(new[] { Cobwebs.Item, FallenStars.Item, LifeCrystals.Item });
            foreach (int i in RwItems.All.Keys) if (RwItems.IsWorldObject(i)) r.Add(i);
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
            if (pick > 0) { have.Add(BuildingItems.Masonry); have.Add(BuildingItems.Scrap); have.Add(BuildingItems.Rod); }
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
        }

        private static readonly HashSet<int> Warned = new HashSet<int>();
        private static HashSet<int> _mined;

        private static void AddMonsterDrops(string id, HashSet<int> into)
        {
            var regions = new List<string>(ContentDb.Layers.RegionCodes()) { null };
            foreach (string region in regions)
            {
                Dictionary<string, object> raw = ContentDb.Layers.Monster(id, region);
                DropEntry e = raw == null ? null : DropTable.Parse(ContentDb.Obj(raw, "drops"));
                if (e != null) into.UnionWith(e.Possible());
            }
        }

        private static HashSet<int> MinedTiles()
        {
            if (_mined != null) return _mined;
            var r = _mined = new HashSet<int> { ItemUser.RockTile, Meteorites.Tile };
            foreach (string code in ContentDb.Layers.RegionCodes())
                foreach (object o in ContentDb.List(Stages.Region(code), "ores"))
                    if (o is Dictionary<string, object> d && OreMap.OreTile(ContentDb.Str(d, "tile", "7")) is int t && t >= 0) r.Add(t);
            return r;
        }
    }
}
