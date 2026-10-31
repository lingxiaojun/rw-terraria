using System.Collections.Generic;
using RwTerraria.Items;
using RwTerraria.Progression;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Npcs
{
    /// <summary>单位铜币；花钱后余额按进位重新放回钱币槽。</summary>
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

        internal static bool Spend(PlayerInventory inv, long price)
        {
            if (price <= 0) return true;
            long total = Total(inv);
            if (total < price) return false;
            var before = (ItemStack[])inv.Slots.Clone();
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
                if (inv.Slots[i] != null && PlayerInventory.IsCoin(inv.Slots[i].Type)) inv.Slots[i] = null;
            if (Earn(inv, total - price)) return true;
            System.Array.Copy(before, inv.Slots, before.Length);
            return false;
        }

        /// <summary>按铜→铂放回背包；放不下时还原背包并返回 false。</summary>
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

    /// <summary>
    /// 40 格，货品按阶段、邪恶世界、剧情条件筛选。卖出的物品进第一个空格成为回购品，售价为价值 1/5；
    /// 刚买的物品记下，卖回时按买价全额退款（买时才随机前缀，故记实付价而非价值）且不进回购格。
    /// </summary>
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

        /// <summary>买家；戴着折扣饰品时非回购品 ×0.8。</summary>
        internal Player Buyer;

        internal NpcShop(NpcDef def, RainWorldGame game) : this(NpcDefs.ShopAt(def.Id, Stages.Tier(game)), game) { }

        internal NpcShop(List<ShopEntry> entries, RainWorldGame game)
        {
            Refresh(entries, game);
        }

        /// <summary>Refresh stage-dependent stock while retaining sold items and their buyback accounting.</summary>
        internal void Refresh(List<ShopEntry> entries, RainWorldGame game)
        {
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

        /// <summary>单件买价（铜币）；回购品为价值 1/5，价值非 0 时至少 1。</summary>
        internal long PriceOf(int slot)
        {
            ItemStack s = Items[slot];
            if (s == null) return 0;
            if (!BuyBack[slot]) return Price[slot];
            int v = s.Def?.Value ?? 0;
            return v == 0 ? 0 : System.Math.Max(1, v / 5);
        }

        /// <summary>一次买 count 件放到鼠标上，鼠标满或钱不够的那件跳过。</summary>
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
                else inv.Mouse = m = BuyBack[slot] ? s.Copy(1) : ItemStack.Rolled(s.Type);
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

        /// <summary>卖出收入：每件价值 1/5（至少 1），刚买的按买价。价值 ≤ 0 为 0。</summary>
        internal long SellValue(ItemStack s)
        {
            long value = s.Def?.Value ?? 0;
            if (value <= 0) return 0;
            long each = System.Math.Max(1, value / 5), v = each * s.Stack;
            Memo m = Find(s);
            if (m != null) v += (m.Paid - each) * System.Math.Min(m.Kind.Stack, s.Stack);
            return v;
        }

        /// <summary>整组卖出（价值 0 的白送）；钱币、价值为负、钱放不下时不收。返回是否收下。</summary>
        internal bool Sell(PlayerInventory inv, ItemStack s)
        {
            if (s == null || PlayerInventory.IsCoin(s.Type)) return false;
            int value = s.Def?.Value ?? 0;
            if (value < 0) return false;
            if (value > 0 && !Coins.Earn(inv, SellValue(s))) return false;
            AddItemToShop(s);
            return true;
        }

        // 先抵掉刚买的记录，剩下的进前 39 格里第一个空格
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
