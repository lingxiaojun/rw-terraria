using System;
using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Fishing
{
    /// <summary>宝匣开箱：按 crates.json 的 loop 逐条掷出物品。</summary>
    internal static class Crates
    {
        private static Dictionary<string, object> _root;
        private static Dictionary<int, (Dictionary<string, object> def, bool hard)> _byItem;

        private static Dictionary<string, object> Root => _root ?? (_root = ContentDb.Read("base/items/crates.json") ?? new Dictionary<string, object>());

        private static Dictionary<int, (Dictionary<string, object> def, bool hard)> ByItem
        {
            get
            {
                if (_byItem != null) return _byItem;
                _byItem = new Dictionary<int, (Dictionary<string, object> def, bool hard)>();
                Dictionary<string, object> crates = ContentDb.Obj(Root, "crates");
                if (crates != null)
                    foreach (KeyValuePair<string, object> kv in crates)
                    {
                        if (!(kv.Value is Dictionary<string, object> d) || !int.TryParse(kv.Key, out int early)) continue;
                        _byItem[early] = (d, false);
                        int hard = ContentDb.Int(d, "hard", 0);
                        if (hard > 0) _byItem[hard] = (d, true);
                    }
                return _byItem;
            }
        }

        internal static bool IsCrate(int type) => ByItem.ContainsKey(type) || Items.BossBags.IsBag(type);

        internal static bool TryOpen(Player p, int slot)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack s = slot >= 0 && slot < PlayerInventory.TotalSlots ? inv.Slots[slot] : null;
            if (s == null || !IsCrate(s.Type)) return false;
            int type = s.Type;
            if (--s.Stack <= 0) inv.Slots[slot] = null;
            List<ItemStack> got = Items.BossBags.IsBag(type) ? Items.BossBags.Open(type, inv) : Contents(type, p.room?.game);
            foreach (ItemStack g in got) Fishing.GiveStack(p, g);
            Audio.TerraSound.PlayUi(Audio.TerraSoundID.Grab);
            var names = new List<string>();
            foreach (ItemStack g in got) names.Add(g.Type + "x" + g.Stack + (g.Prefix > 0 ? "p" + g.Prefix : ""));
            Log.Info($"crate {type} opened: {string.Join(", ", names.ToArray())}");
            return true;
        }

        internal static List<ItemStack> Contents(int crate, RainWorldGame game)
        {
            var got = new List<ItemStack>();
            if (!ByItem.TryGetValue(crate, out var c)) return got;
            var ctx = new Ctx { Hard = c.hard, Game = game, Got = got, Rng = Fishing.Rng };
            List<object> loop = ContentDb.List(c.def, "loop");
            for (int pass = 0; pass < 1000; pass++)
            {
                ctx.Given = false;
                Run(loop, ctx);
                if (ctx.Given || loop.Count == 0) break;
            }
            ctx.Given = false;
            Run(ContentDb.List(c.def, "after"), ctx);
            return got;
        }

        internal static HashSet<int> PossibleContents(int crate)
        {
            var got = new HashSet<int>();
            if (!ByItem.TryGetValue(crate, out var c)) return got;
            Collect(ContentDb.List(c.def, "loop"), c.hard, got);
            Collect(ContentDb.List(c.def, "after"), c.hard, got);
            return got;
        }

        private static void Collect(List<object> entries, bool hard, HashSet<int> got)
        {
            foreach (object o in entries)
            {
                if (!(o is Dictionary<string, object> e)) continue;
                string mode = ContentDb.Str(e, "mode");
                if (mode == "hard" && !hard || mode == "early" && hard) continue;
                var items = new List<int>(ContentDb.Ints(e, "items"));
                items.AddRange(ContentDb.Ints(ContentDb.Obj(e, "rare"), "items"));
                if (hard) items.AddRange(ContentDb.Ints(ContentDb.Obj(e, "hardSwap"), "items"));
                foreach (int i in items)
                    foreach (int k in KeptAnyWorld(i)) got.Add(k);
                Collect(ContentDb.List(e, "then"), hard, got);
            }
        }

        private sealed class Ctx
        {
            internal bool Hard, Given;
            internal RainWorldGame Game;
            internal List<ItemStack> Got;
            internal Random Rng;
        }

        private static bool Run(List<object> entries, Ctx ctx)
        {
            bool prevFired = false;
            foreach (object o in entries)
            {
                if (!(o is Dictionary<string, object> e)) continue;
                if (ContentDb.Bool(e, "else") && prevFired) continue;
                bool fired = Fire(e, ctx, out bool abort);
                if (abort) return false;
                prevFired = fired;
            }
            return true;
        }

        private static bool Fire(Dictionary<string, object> e, Ctx ctx, out bool abort)
        {
            abort = false;
            if (ContentDb.Bool(e, "first") && ctx.Given) return false;
            string mode = ContentDb.Str(e, "mode");
            if (mode == "hard" && !ctx.Hard || mode == "early" && ctx.Hard) return false;
            if (!Roll(ContentDb.Str(e, "chance"), ctx.Rng))
            {
                abort = ContentDb.Bool(e, "skipRestOnFail");
                return false;
            }
            int[] items = ContentDb.Ints(e, "items");
            if (items.Length > 0)
            {
                Dictionary<string, object> rare = ContentDb.Obj(e, "rare");
                if (rare != null && Roll(ContentDb.Str(rare, "chance"), ctx.Rng)) items = ContentDb.Ints(rare, "items");
                int item = items[ctx.Rng.Next(items.Length)];
                int min = ContentDb.Int(e, "min", 1), max = ContentDb.Int(e, "max", min);
                int stack = ctx.Rng.Next(min, max + 1);
                Dictionary<string, object> swap = ContentDb.Obj(e, "hardSwap");
                if (swap != null && ctx.Hard && Roll(ContentDb.Str(swap, "chance"), ctx.Rng))
                {
                    int[] hi = ContentDb.Ints(swap, "items");
                    if (hi.Length > 0) item = hi[ctx.Rng.Next(hi.Length)];
                    if (ContentDb.Has(swap, "min")) stack = ctx.Rng.Next(ContentDb.Int(swap, "min", 1), ContentDb.Int(swap, "max", 1) + 1);
                    int[] minus = ContentDb.Ints(swap, "minus");
                    if (minus.Length == 2) stack -= ctx.Rng.Next(minus[0], minus[1] + 1);
                }
                Add(ctx, Kept(item, ctx.Game), Math.Max(1, stack));
            }
            Run(ContentDb.List(e, "then"), ctx);
            return true;
        }

        private static void Add(Ctx ctx, int item, int stack)
        {
            ctx.Given = true;
            ItemDef d = ItemDef.Get(item);
            if (d == null) return;
            ctx.Got.Add(d.PrefixSet != null ? ItemStack.Rolled(item, stack) : new ItemStack(item, stack));
        }

        internal static int Kept(int item, RainWorldGame game)
        {
            Dictionary<string, object> pairs = ContentDb.Obj(Root, "pairs");
            WorldChoice w = WorldOptions.Of(game);
            if (Swap(ContentDb.List(pairs, "keep"), item, true, out int r)) return r;
            if (Swap(ContentDb.List(pairs, "route"), item, w.HardmodeRoute == HardmodeRoute.Cobalt, out r)) return r;
            return item;
        }

        private static int[] KeptAnyWorld(int item)
        {
            Dictionary<string, object> pairs = ContentDb.Obj(Root, "pairs");
            if (Swap(ContentDb.List(pairs, "keep"), item, true, out int r)) return new[] { r };
            if (Swap(ContentDb.List(pairs, "route"), item, true, out r) && Swap(ContentDb.List(pairs, "route"), item, false, out int r2)) return new[] { r, r2 };
            return new[] { item };
        }

        private static bool Swap(List<object> pairs, int item, bool first, out int result)
        {
            result = item;
            foreach (object o in pairs)
            {
                if (!(o is List<object> l) || l.Count != 2) continue;
                int a = Convert.ToInt32(l[0]), b = Convert.ToInt32(l[1]);
                if (item != a && item != b) continue;
                result = first ? a : b;
                return true;
            }
            return false;
        }

        private static bool Roll(string chance, Random rng)
        {
            if (chance == null) return true;
            FishingData.ParseChance(chance, out int num, out int den);
            return rng.Next(den) < num;
        }
    }
}
