using System.Collections.Generic;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Npcs
{
    /// <summary>钱币，单位铜币。</summary>
    internal static class Coins
    {
        private static readonly long[] Worth = { 1, 100, 10000, 1000000 };

        internal static long Value(int coinType) => Worth[coinType - 71];

        internal static long Total(PlayerInventory inv)
        {
            long n = 0;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
            {
                ItemStack s = inv.Slots[i];
                if (s != null && PlayerInventory.IsCoin(s.Type)) n += Value(s.Type) * s.Stack;
            }
            return n;
        }

        private const int BuySlots = 54;

        internal static long Available(PlayerInventory inv) => Sum(inv.Slots, BuySlots) + Sum(inv.Bank) + Sum(inv.Safe);

        internal static long Sum(ItemStack[] a, int count = int.MaxValue)
        {
            long n = 0;
            for (int i = 0; i < a.Length && i < count; i++)
                if (a[i] != null && PlayerInventory.IsCoin(a[i].Type)) n += Value(a[i].Type) * a[i].Stack;
            return n;
        }

        internal static bool Spend(PlayerInventory inv, long price)
        {
            if (price <= 0) return true;
            if (Available(inv) < price) return false;
            ItemStack[][] box = { inv.Slots, inv.Bank, inv.Safe };
            var coins = new List<(int x, int y)>();
            var empty = new List<(int x, int y)>[box.Length];
            for (int x = 0; x < box.Length; x++)
            {
                empty[x] = new List<(int, int)>();
                for (int y = (x == 0 ? BuySlots : box[x].Length) - 1; y >= 0; y--)
                {
                    ItemStack it = box[x][y];
                    if (it == null || it.Stack <= 0) empty[x].Add((x, y));
                    else if (PlayerInventory.IsCoin(it.Type)) coins.Add((x, y));
                }
            }
            var saved = new Dictionary<(int x, int y), ItemStack>();
            void Save((int x, int y) q)
            {
                ItemStack it = box[q.x][q.y];
                if (!saved.ContainsKey(q)) saved[q] = it == null ? null : new ItemStack(it.Type, it.Stack, it.Prefix) { Data = it.Data, Favorited = it.Favorited };
            }
            long left = price;
            while (left > 0)
            {
                for (int t = 3; t >= 0; t--)
                {
                    if (left < Worth[t]) continue;
                    foreach ((int x, int y) q in coins)
                    {
                        ItemStack it = box[q.x][q.y];
                        if (it == null || it.Type != 71 + t) continue;
                        long take = System.Math.Min(left / Worth[t], it.Stack);
                        Save(q);
                        it.Stack -= (int)take;
                        if (it.Stack <= 0) { box[q.x][q.y] = null; empty[0].Add(q); }
                        left -= Worth[t] * take;
                    }
                }
                if (left <= 0) break;
                if (empty[0].Count == 0)
                {
                    foreach (var kv in saved) box[kv.Key.x][kv.Key.y] = kv.Value;
                    return false;
                }
                (int x, int y)? Break(int x, int t)
                {
                    foreach ((int x, int y) q in coins)
                    {
                        ItemStack it = box[q.x][q.y];
                        if (q.x != x || it == null || it.Type != 71 + t) continue;
                        List<(int x, int y)> into = x > 0 && empty[x].Count > 0 ? empty[x] : empty[0];
                        Save(q);
                        if (--it.Stack <= 0) { box[q.x][q.y] = null; into.Add(q); }
                        (int x, int y) e = into[0];
                        into.RemoveAt(0);
                        Save(e);
                        box[e.x][e.y] = new ItemStack(70 + t, 100);
                        return e;
                    }
                    return null;
                }
                (int x, int y)? made = null;
                for (int x = 0; x < box.Length && made == null; x++)
                {
                    for (int t = 3; t >= 1 && made == null; t--)
                        if (left >= Worth[t - 1]) made = Break(x, t);
                    for (int t = 2; t <= 3 && made == null; t++) made = Break(x, t);
                }
                if (made == null) break;
                coins.Add(made.Value);
                foreach (List<(int x, int y)> l in empty) l.Sort((a, b) => b.y.CompareTo(a.y));
            }
            return left <= 0;
        }

        internal static bool Earn(PlayerInventory inv, long copper)
        {
            var backup = (ItemStack[])inv.Slots.Clone();
            var stacks = new int[backup.Length];
            for (int i = 0; i < backup.Length; i++) stacks[i] = backup[i]?.Stack ?? 0;
            int left = 0;
            for (int t = 0; t < 4 && copper > 0; t++)
            {
                long n = t == 3 ? copper : copper % 100;
                copper = t == 3 ? 0 : copper / 100;
                while (n > 0)
                {
                    int k = (int)System.Math.Min(n, 9999);
                    left += inv.Add(71 + t, k);
                    n -= k;
                }
            }
            if (left == 0) return true;
            for (int i = 0; i < backup.Length; i++)
            {
                inv.Slots[i] = backup[i];
                if (backup[i] != null) backup[i].Stack = stacks[i];
            }
            return false;
        }

        internal static string Text(long v)
        {
            long plat = v / 1000000, gold = v / 10000 % 100, silver = v / 100 % 100, copper = v % 100;
            string s = "";
            if (plat > 0) s += plat + " " + VanillaDataSys.TerraLang.Interface(15) + " ";
            if (gold > 0) s += gold + " " + VanillaDataSys.TerraLang.Interface(16) + " ";
            if (silver > 0) s += silver + " " + VanillaDataSys.TerraLang.Interface(17) + " ";
            if (copper > 0) s += copper + " " + VanillaDataSys.TerraLang.Interface(18) + " ";
            return s.TrimEnd();
        }

        internal static UnityEngine.Color Color(long v) =>
            v >= 1000000 ? new UnityEngine.Color32(220, 220, 198, 255) : v >= 10000 ? new UnityEngine.Color32(224, 201, 92, 255) :
            v >= 100 ? new UnityEngine.Color32(181, 192, 193, 255) : new UnityEngine.Color32(246, 138, 96, 255);
    }

    /// <summary>NPC 商店：刚买的物品卖回时按实付价全额退款且不进回购格。</summary>
    internal sealed class NpcShop
    {
        internal const int Slots = 40, BulkBuy = 10;
        internal readonly ItemStack[] Items = new ItemStack[Slots];
        internal readonly int[] Price = new int[Slots];
        internal readonly bool[] BuyBack = new bool[Slots];
        private sealed class Memo
        {
            internal ItemStack Kind;
            internal long Paid;
        }

        private readonly List<Memo> _sellback = new List<Memo>();

        internal float Adjust = 1f;

        internal NpcShop(NpcDef def, RainWorldGame game) => Refresh(def.Shop, game);

        internal void Refresh(List<ShopEntry> entries, RainWorldGame game)
        {
            List<ShopEntry> rotating = entries.FindAll(e => e.RotateMax > 0);
            if (rotating.Count > 0)
            {
                entries = entries.FindAll(e => e.RotateMax == 0);
                entries.AddRange(Rotation(rotating, game));
            }
            for (int i = 0; i < Slots; i++)
                if (!BuyBack[i]) { Items[i] = null; Price[i] = 0; }
            int k = 0;
            foreach (ShopEntry e in entries)
            {
                while (k < Slots && Items[k] != null) k++;
                if (k >= Slots) break;
                if (ItemDef.Get(e.Item) == null || !Conditions.Check(e.When, game)) continue;
                Items[k] = new ItemStack(e.Item);
                Price[k++] = e.Price;
            }
        }

        private static IEnumerable<ShopEntry> Rotation(List<ShopEntry> pool, RainWorldGame game)
        {
            var rng = new System.Random(Stages.Cycle(game) * 7919 + pool[0].Item);
            var left = new List<ShopEntry>(pool);
            for (int n = rng.Next(pool[0].RotateMin, pool[0].RotateMax + 1); n > 0 && left.Count > 0; n--)
            {
                int k = rng.Next(left.Count);
                yield return left[k];
                left.RemoveAt(k);
            }
        }

        internal long PriceOf(int slot)
        {
            ItemStack s = Items[slot];
            if (s == null) return 0;
            if (!BuyBack[slot]) return (long)System.Math.Round(Price[slot] * Adjust);
            int v = s.Def?.Value ?? 0;
            return v == 0 ? 0 : System.Math.Max(1, (long)System.Math.Round(v / Adjust) / 5);
        }

        internal int Buy(int slot, PlayerInventory inv, int count)
        {
            ItemStack s = slot >= 0 && slot < Slots ? Items[slot] : null;
            if (s == null) return 0;
            ItemStack m0 = inv.Mouse;
            if (m0 != null && !(m0.Type == s.Type && (BuyBack[slot] ? m0.Prefix == s.Prefix : m0.Prefix == 0))) return 0;
            int bought = 0;
            for (int i = 0; i < count && Items[slot] != null; i++)
            {
                ItemStack m = inv.Mouse;
                if (m != null && m.Stack >= PlayerInventory.MaxStack(m)) continue;
                long price = PriceOf(slot);
                if (!Coins.Spend(inv, price)) continue;
                if (m != null) m.Stack++;
                // 买到的物品照搬商店格（含前缀），不另随机前缀
                else inv.Mouse = m = s.Copy(1);
                if (!BuyBack[slot]) Remember(m, price);
                else if (--s.Stack <= 0) { Items[slot] = null; BuyBack[slot] = false; }
                bought++;
            }
            return bought;
        }

        private Memo Find(ItemStack s) => _sellback.Find(x => x.Kind.SameKind(s));

        private void Remember(ItemStack s, long price)
        {
            Memo m = Find(s);
            if (m != null) m.Kind.Stack++;
            else _sellback.Add(new Memo { Kind = s.Copy(1), Paid = price });
        }

        internal long SellValue(ItemStack s)
        {
            long value = (long)System.Math.Round((s.Def?.Value ?? 0) / Adjust);
            if (value <= 0) return 0;
            long each = System.Math.Max(1, value / 5), v = each * s.Stack;
            Memo m = Find(s);
            if (m != null) v += (m.Paid - each) * System.Math.Min(m.Kind.Stack, s.Stack);
            return v;
        }

        internal bool Sell(PlayerInventory inv, ItemStack s)
        {
            if (s == null || PlayerInventory.IsCoin(s.Type)) return false;
            int value = s.Def?.Value ?? 0;
            if (value < 0) return false;
            if (value > 0 && !Coins.Earn(inv, SellValue(s))) return false;
            AddItemToShop(s);
            return true;
        }

        private void AddItemToShop(ItemStack s)
        {
            int back = 0;
            Memo m = Find(s);
            if (m != null)
            {
                back = m.Kind.Stack;
                m.Kind.Stack -= s.Stack;
                if (m.Kind.Stack <= 0) _sellback.Remove(m);
                else back -= m.Kind.Stack;
            }
            if (back >= s.Stack) return;
            for (int i = 0; i < Slots - 1; i++)
            {
                if (Items[i] != null) continue;
                Items[i] = s.Copy(s.Stack - back);
                BuyBack[i] = true;
                break;
            }
        }
    }
}
