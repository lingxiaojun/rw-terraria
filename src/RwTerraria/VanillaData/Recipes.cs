using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;

namespace RwTerraria.VanillaDataSys
{
    internal sealed class RecipeGroup
    {
        internal const int FakeItemIdOffset = 1000000;
        internal int Id;
        internal string Key;
        internal List<int> Items = new List<int>();
        internal HashSet<int> Valid = new HashSet<int>();

        internal string Text
        {
            get
            {
                string what = Key == null ? "?" : TerraLang.Get(Key);
                return TerraLang.Get("CombineFormat.RecipeGroup").Replace("{0}", what);
            }
        }
    }

    internal struct Ingredient
    {
        internal int Id, Stack;
        internal bool IsGroup => Id >= RecipeGroup.FakeItemIdOffset;
        internal RecipeGroup Group => Recipe.Groups.TryGetValue(Id, out RecipeGroup g) ? g : null;
        internal int DisplayItem => IsGroup ? (Group?.Items.Count > 0 ? Group.Items[0] : 0) : Id;
        internal bool Matches(int type) => IsGroup ? Group != null && Group.Valid.Contains(type) : Id == type;
    }

    internal sealed class CraftEnv
    {
        internal readonly HashSet<int> AdjTile = new HashSet<int>();
        internal bool Water, Lava, Honey, Snow, Graveyard, TorchGod;

        internal void SetAdjTile(int tile)
        {
            if (!AdjTile.Add(tile)) return;
            int[] up = TileProps.Get(tile)?.CountsAs;
            if (up != null) foreach (int t in up) SetAdjTile(t);
        }

        public override string ToString() => $"tiles [{string.Join(",", new List<int>(AdjTile).ConvertAll(t => t.ToString()).ToArray())}] water {Water} lava {Lava} honey {Honey}";
    }

    internal sealed class Recipe
    {
        internal int Index, Item, Stack = 1, Tile = -1;
        internal readonly List<Ingredient> Req = new List<Ingredient>();
        internal bool NeedWater, NeedLava, NeedHoney, NeedSnow, NeedGraveyard, NeedTorchGod, NeedMechdusa, Alchemy;

        internal static readonly List<Recipe> All = new List<Recipe>();
        internal static readonly Dictionary<int, RecipeGroup> Groups = new Dictionary<int, RecipeGroup>();
        private static bool _loaded;

        internal static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            ItemDef.EnsureLoaded();
            List<object> groups = VanillaData.Take("groups"), recipes = VanillaData.Take("recipes");
            if (groups != null)
                foreach (object o in groups)
                {
                    var d = (Dictionary<string, object>)o;
                    var g = new RecipeGroup { Id = VanillaData.Int(d, "id"), Key = VanillaData.Str(d, "key") };
                    g.Items.AddRange(VanillaData.Ints(d["items"]));
                    foreach (int i in g.Items) g.Valid.Add(i);
                    Groups[g.Id] = g;
                }
            if (recipes != null)
                foreach (object o in recipes)
                {
                    var d = (Dictionary<string, object>)o;
                    var r = new Recipe
                    {
                        Index = All.Count,
                        Item = VanillaData.Int(d, "item"),
                        Stack = VanillaData.Int(d, "stack", 1),
                        Tile = VanillaData.Int(d, "tile", -1),
                        NeedWater = VanillaData.Bool(d, "needWater"),
                        Alchemy = VanillaData.Bool(d, "alchemy"),
                        NeedLava = VanillaData.Bool(d, "needLava"),
                        NeedHoney = VanillaData.Bool(d, "needHoney"),
                        NeedSnow = VanillaData.Bool(d, "needSnowBiome"),
                        NeedGraveyard = VanillaData.Bool(d, "needGraveyardBiome"),
                        NeedTorchGod = VanillaData.Bool(d, "needTorchGodsFavor"),
                        NeedMechdusa = VanillaData.Bool(d, "needMechdusa"),
                    };
                    foreach (object q in (List<object>)d["req"])
                    {
                        int[] a = VanillaData.Ints(q);
                        r.Req.Add(new Ingredient { Id = a[0], Stack = a[1] });
                    }
                    All.Add(r);
                }
            if (All.Count == 0) AddFallback();
            else DropPairedOres();
            ApplyEdits();
            DropInfeasible();
            MarkMaterials();
            Log.Info($"Recipes: {All.Count} recipes, {Groups.Count} groups");
        }

        private static void MarkMaterials()
        {
            var used = new HashSet<int>();
            foreach (Recipe r in All)
                foreach (Ingredient q in r.Req)
                {
                    if (!q.IsGroup) used.Add(q.Id);
                    else if (q.Group != null) used.UnionWith(q.Group.Valid);
                }
            foreach (ItemDef d in ItemDef.Each()) d.Material |= used.Contains(d.Type);
        }

        internal static HashSet<int> Obtainable { get; private set; }

        internal static readonly List<Recipe> Dropped = new List<Recipe>();

        private static void DropInfeasible()
        {
            HashSet<int> have = ItemSources.Direct();
            var ok = new bool[All.Count];
            bool changed = true;
            while (changed)
            {
                changed = ItemSources.Expand(have);
                CraftEnv env = ReachableEnv(have);
                for (int k = 0; k < All.Count; k++)
                {
                    Recipe r = All[k];
                    if (ok[k] || !r.MeetsEnvironment(env) || !r.Req.TrueForAll(q => Obtained(q, have))) continue;
                    ok[k] = true;
                    if (have.Add(r.Item)) changed = true;
                }
            }
            var kept = new List<Recipe>();
            Dropped.Clear();
            for (int k = 0; k < All.Count; k++)
            {
                if (!ok[k]) { Dropped.Add(All[k]); continue; }
                All[k].Index = kept.Count;
                kept.Add(All[k]);
            }
            All.Clear();
            All.AddRange(kept);
            Obtainable = have;
            Log.Info($"Recipes: {Dropped.Count} recipes dropped as infeasible, {have.Count} items obtainable");
        }

        private static void ApplyEdits()
        {
            Dictionary<string, object> cfg = ContentDb.Read("items/recipes.json");
            var removed = new HashSet<int>(ContentDb.Ints(ContentDb.Obj(cfg, "remove"), "items"));
            int before = All.Count;
            All.RemoveAll(r => removed.Contains(r.Item));
            if (removed.Count > 0) Log.Info($"Recipes: removed {before - All.Count} recipes of {removed.Count} excluded items");
            foreach (object o in ContentDb.List(cfg, "add"))
            {
                if (!(o is Dictionary<string, object> e)) continue;
                var r = new Recipe { Index = All.Count, Item = ContentDb.Int(e, "item", 0), Stack = ContentDb.Int(e, "stack", 1), Tile = ContentDb.Int(e, "tile", -1) };
                foreach (object q in ContentDb.List(e, "req"))
                {
                    int[] a = VanillaData.Ints(q);
                    r.Req.Add(new Ingredient { Id = a[0], Stack = a.Length > 1 ? a[1] : 1 });
                }
                All.Add(r);
            }
            foreach (object o in ContentDb.List(cfg, "edit"))
            {
                if (!(o is Dictionary<string, object> e)) continue;
                int item = ContentDb.Int(e, "item", 0), n = 0;
                foreach (Recipe r in All)
                {
                    if (r.Item != item) continue;
                    if (ContentDb.Has(e, "tile")) r.Tile = ContentDb.Int(e, "tile", -1);
                    if (ContentDb.Has(e, "stack")) r.Stack = ContentDb.Int(e, "stack", 1);
                    if (ContentDb.Has(e, "req"))
                    {
                        r.Req.Clear();
                        foreach (object q in ContentDb.List(e, "req"))
                        {
                            int[] a = VanillaData.Ints(q);
                            r.Req.Add(new Ingredient { Id = a[0], Stack = a.Length > 1 ? a[1] : 1 });
                        }
                    }
                    n++;
                }
                if (n == 0) Log.Warn($"Recipes: edit for item {item} matches no recipe");
            }
        }

        private static void AddFallback()
        {
            Groups[1000025] = new RecipeGroup { Id = 1000025, Key = "ItemName.Wood", Items = { 9 }, Valid = { 9 } };
            void Add(int item, int stack, int tile, params int[] req)
            {
                var r = new Recipe { Index = All.Count, Item = item, Stack = stack, Tile = tile };
                for (int i = 0; i < req.Length; i += 2) r.Req.Add(new Ingredient { Id = req[i], Stack = req[i + 1] });
                All.Add(r);
            }
            Add(36, 1, -1, 9, 10);
            Add(94, 2, -1, 9, 1);
            Add(24, 1, 18, 9, 7);
            Add(25, 1, 18, 9, 6);
            Add(35, 1, 18, 22, 5);
        }

        private static readonly string[,] PairNames = { { "Tin", "Copper" }, { "Lead", "Iron" }, { "Tungsten", "Silver" }, { "Platinum", "Gold" } };
        private static readonly HashSet<string> NotPaired = new HashSet<string> { "PlatinumCoin", "TinCan" };

        private static void DropPairedOres()
        {
            var byName = new Dictionary<string, int>();
            foreach (ItemDef d in ItemDef.Each()) if (d.NameKey != null && d.Rw == null) byName[d.NameKey] = d.Type;
            var swap = new Dictionary<int, int>();
            foreach (KeyValuePair<string, int> kv in byName)
            {
                string n = kv.Key;
                if (NotPaired.Contains(n)) continue;
                for (int i = 0; i < PairNames.GetLength(0); i++)
                {
                    string from = PairNames[i, 0];
                    if (n.Length <= from.Length || !n.StartsWith(from) || !char.IsUpper(n[from.Length])) continue;
                    swap[kv.Value] = byName.TryGetValue(PairNames[i, 1] + n.Substring(from.Length), out int to) ? to : 0;
                }
            }
            foreach (RecipeGroup g in Groups.Values)
            {
                g.Items.RemoveAll(swap.ContainsKey);
                g.Valid.RemoveWhere(swap.ContainsKey);
            }
            var kept = new List<Recipe>();
            var seen = new HashSet<string>();
            int before = All.Count;
            foreach (Recipe r in All)
            {
                if (swap.ContainsKey(r.Item)) continue;
                bool ok = true;
                for (int i = 0; i < r.Req.Count && ok; i++)
                {
                    if (!swap.TryGetValue(r.Req[i].Id, out int to)) continue;
                    if (to == 0) ok = false;
                    else r.Req[i] = new Ingredient { Id = to, Stack = r.Req[i].Stack };
                }
                if (!ok || !seen.Add(r.Signature())) continue;
                r.Index = kept.Count;
                kept.Add(r);
            }
            All.Clear();
            All.AddRange(kept);
            Log.Info($"Recipes: paired ores {swap.Count} items, {before - kept.Count} recipes dropped");
        }

        internal static CraftEnv ReachableEnv(HashSet<int> have)
        {
            CraftEnv env = Stations.ReachableEnv();
            foreach (int i in have)
            {
                ItemDef d = ItemDef.Get(i);
                if (d != null && Stations.IsFurniture(d)) env.SetAdjTile(d.CreateTile);
            }
            return env;
        }

        internal static bool Obtained(Ingredient q, HashSet<int> have) => q.IsGroup ? q.Group != null && q.Group.Valid.Overlaps(have) : have.Contains(q.Id);

        private string Signature()
        {
            var req = Req.ConvertAll(q => q.Id + "x" + q.Stack);
            req.Sort(string.CompareOrdinal);
            return $"{Item}x{Stack}@{Tile}:{NeedWater}{NeedLava}{NeedHoney}{NeedSnow}{NeedGraveyard}{NeedTorchGod}{NeedMechdusa}:{string.Join(",", req.ToArray())}";
        }

        internal bool MeetsEnvironment(CraftEnv e) =>
            (Tile < 0 || e.AdjTile.Contains(Tile)) && (!NeedWater || e.Water) && (!NeedLava || e.Lava) && (!NeedHoney || e.Honey) &&
            (!NeedSnow || e.Snow) && (!NeedGraveyard || e.Graveyard) && (!NeedTorchGod || e.TorchGod) && !NeedMechdusa;

        private static List<KeyValuePair<ItemStack[], int>> Sources(PlayerInventory inv, List<ItemStack[]> chests)
        {
            var l = new List<KeyValuePair<ItemStack[], int>>();
            for (int i = 0; i < PlayerInventory.TotalSlots; i++) l.Add(new KeyValuePair<ItemStack[], int>(inv.Slots, i));
            foreach (ItemStack[] c in chests)
                for (int i = 0; i < c.Length; i++) l.Add(new KeyValuePair<ItemStack[], int>(c, i));
            return l;
        }

        private static HashSet<int> _stationTiles;

        internal static bool IsStation(int tile)
        {
            if (_stationTiles == null)
            {
                EnsureLoaded();
                _stationTiles = new HashSet<int>();
                foreach (Recipe r in All) if (r.Tile >= 0) _stationTiles.Add(r.Tile);
            }
            var env = new CraftEnv();
            env.SetAdjTile(tile);
            return env.AdjTile.Overlaps(_stationTiles);
        }

        internal static Dictionary<int, int> Owned(PlayerInventory inv, Player p)
        {
            var owned = new Dictionary<int, int>();
            foreach (KeyValuePair<ItemStack[], int> at in Sources(inv, Chests.ForCrafting(p)))
            {
                ItemStack s = at.Key[at.Value];
                if (s == null || s.Stack <= 0) continue;
                owned.TryGetValue(s.Type, out int n);
                owned[s.Type] = n + s.Stack;
            }
            foreach (RecipeGroup g in Groups.Values)
            {
                int n = 0;
                foreach (int t in g.Valid) if (owned.TryGetValue(t, out int c)) n += c;
                owned[g.Id] = n;
            }
            return owned;
        }

        internal int TimesCraftable(Dictionary<int, int> owned)
        {
            int n = int.MaxValue;
            foreach (Ingredient q in Req)
            {
                if (!owned.TryGetValue(q.Id, out int have)) return 0;
                n = System.Math.Min(n, have / q.Stack);
                if (n == 0) break;
            }
            return n;
        }

        internal static void Available(PlayerInventory inv, Player p, CraftEnv env, List<Recipe> into)
        {
            EnsureLoaded();
            into.Clear();
            Dictionary<int, int> owned = Owned(inv, p);
            foreach (Recipe r in All)
                if (r.MeetsEnvironment(env) && r.TimesCraftable(owned) > 0) into.Add(r);
        }

        internal int ConsumeIngredients(PlayerInventory inv, Player p)
        {
            int segments = 0;
            List<ItemStack[]> chests = Chests.ForCrafting(p);
            List<KeyValuePair<ItemStack[], int>> src = Sources(inv, chests);
            var touched = new HashSet<ItemStack[]>();
            var order = new List<int>();
            for (int i = 0; i < src.Count; i++) order.Add(i);
            ItemStack At(int k) => src[k].Key[src[k].Value];
            order.Sort((x, y) =>
            {
                int c = CentiItems.Segments(At(y)).CompareTo(CentiItems.Segments(At(x)));
                return c != 0 ? c : x.CompareTo(y);
            });
            const int AlchemyTable = 355;
            bool alchemy = Alchemy && p != null && Stations.Env(p).AdjTile.Contains(AlchemyTable);
            foreach (Ingredient q in Req)
            {
                int left = q.Stack;
                if (alchemy) for (int k = q.Stack; k > 0; k--) if (UnityEngine.Random.Range(0, 3) == 0) left--;
                foreach (int k in order)
                {
                    if (left <= 0) break;
                    ItemStack s = At(k);
                    if (s == null || !q.Matches(s.Type)) continue;
                    int n = System.Math.Min(left, s.Stack);
                    segments += CentiItems.Segments(s) * n;
                    s.Stack -= n;
                    left -= n;
                    if (s.Stack <= 0) src[k].Key[src[k].Value] = null;
                    touched.Add(src[k].Key);
                }
            }
            foreach (ItemStack[] c in chests) if (touched.Contains(c)) Chests.Touched(p.room, c);
            return segments;
        }
    }
}
