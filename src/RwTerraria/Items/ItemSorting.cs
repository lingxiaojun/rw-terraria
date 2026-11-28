using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 整理背包（分类层由 TerraDump 导出）。
    internal static class ItemSorting
    {
        private const int First = PlayerInventory.HotbarSlots, End = PlayerInventory.MainSlots, CoinStart = 50, AmmoStart = 54;

        private static List<bool> _stackLayer, _byName;
        private static Dictionary<int, int[]> _rank;

        private static void Load()
        {
            if (_rank != null) return;
            _stackLayer = new List<bool>();
            _byName = new List<bool>();
            _rank = new Dictionary<int, int[]>();
            List<object> rows = VanillaData.Take("sortLayers");
            if (rows == null) return;
            foreach (object o in rows)
            {
                var r = (Dictionary<string, object>)o;
                foreach (object e in (List<object>)r["items"])
                {
                    int[] a = VanillaData.Ints(e);
                    _rank[a[0]] = new[] { _stackLayer.Count, a[1] };
                }
                _stackLayer.Add(VanillaData.Bool(r, "stack"));
                _byName.Add((VanillaData.Str(r, "name") ?? "").StartsWith("Last - Tiles"));
            }
        }

        internal const int GlowFrames = 300;
        /// <summary>整理后搬过的物品发光：x 色相、y 剩余帧。</summary>
        internal static readonly Dictionary<ItemStack, Vector2> Glow = new Dictionary<ItemStack, Vector2>();

        internal static void StepGlow()
        {
            foreach (ItemStack s in new List<ItemStack>(Glow.Keys))
            {
                Vector2 g = Glow[s];
                if (--g.y <= 0f) Glow.Remove(s); else Glow[s] = g;
            }
        }

        internal static void SortInventory(Player p)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            SortCoins(p, inv);
            ClearAmmoSlotSpaces(inv);
            FillAmmoFromInventory(inv);
            for (int i = 54; i < 58; i++) if (inv.Slots[i] != null) Glow[inv.Slots[i]] = new Vector2(0.31f, GlowFrames);
            Sort(inv.Slots, First, End, PlayerStats.Of(p));
        }

        internal static void SortChest(Player p, ItemStack[] chest) => Sort(chest, 0, chest.Length, PlayerStats.Of(p));

        private static void Sort(ItemStack[] s, int first, int end, PlayerStats st)
        {
            Load();
            var toSort = new List<int>();
            for (int i = first; i < end; i++)
                if (s[i] != null && s[i].Stack > 0 && !s[i].Favorited) toSort.Add(i);
            for (int j = 0; j < toSort.Count; j++)
            {
                ItemStack a = s[toSort[j]];
                int room = PlayerInventory.MaxStack(a) - a.Stack;
                if (room <= 0) continue;
                for (int k = j + 1; k < toSort.Count; k++)
                {
                    ItemStack b = s[toSort[k]];
                    if (!a.SameKind(b) || b.Stack == PlayerInventory.MaxStack(b)) continue;
                    int n = System.Math.Min(b.Stack, room);
                    a.Stack += n;
                    b.Stack -= n;
                    room -= n;
                    if (b.Stack == 0)
                    {
                        s[toSort[k]] = null;
                        toSort.RemoveAt(k);
                        j--;
                        break;
                    }
                    if (room == 0) break;
                }
            }
            var free = new List<int>(toSort);
            for (int i = first; i < end; i++)
                if (s[i] == null) free.Add(i);
            free.Sort();

            var order = new List<int>();
            for (int i = 0; i < _stackLayer.Count; i++) order.Add(i);
            if (order.Count >= 4)
            {
                float[] mult = { st.MeleeDamage, st.RangedDamage, st.MagicDamage, st.MinionDamage };
                order.Sort((x, y) => x < 4 && y < 4 ? (mult[y].CompareTo(mult[x]) is int c && c != 0 ? c : x.CompareTo(y)) : x.CompareTo(y));
            }
            var sorted = new List<ItemStack>();
            var groups = new List<int>();
            foreach (int layer in order)
            {
                List<int> mine = toSort.FindAll(i => Rank(s[i])?[0] == layer);
                mine.Sort((x, y) =>
                {
                    int c = _byName[layer] ? string.Compare(UI.UiStrings.Name(s[x]), UI.UiStrings.Name(s[y]), System.StringComparison.OrdinalIgnoreCase)
                        : Rank(s[x])[1].CompareTo(Rank(s[y])[1]);
                    if (c == 0 && _stackLayer[layer]) c = s[y].Stack.CompareTo(s[x].Stack);
                    return c != 0 ? c : x.CompareTo(y);
                });
                foreach (int i in mine) sorted.Add(s[i]);
                toSort.RemoveAll(mine.Contains);
                if (mine.Count > 0) groups.Add(mine.Count);
            }
            foreach (int i in toSort) sorted.Add(s[i]);
            if (toSort.Count > 0) groups.Add(toSort.Count);
            foreach (int i in free) s[i] = null;
            for (int i = 0; i < sorted.Count; i++) s[free[i]] = sorted[i];
            for (int g = 0, i = 0; g < groups.Count; g++)
                for (int n = 0; n < groups[g]; n++, i++) Glow[sorted[i]] = new Vector2((g + 0.5f) / groups.Count, GlowFrames);
        }

        internal static int Layer(ItemStack s)
        {
            Load();
            return Rank(s)?[0] ?? 0;
        }

        private static int[] Rank(ItemStack s) => _rank.TryGetValue(s.Base?.EquipType ?? s.Type, out int[] r) ? r : null;

        private static void SortCoins(Player p, PlayerInventory inv)
        {
            ItemStack[] s = inv.Slots;
            long total = Npcs.Coins.Total(inv);
            long[] split = { total % 100, total / 100 % 100, total / 10000 % 100, total / 1000000 };
            int need = 0, have = 0;
            for (int t = 0; t < 3; t++) need += (int)((split[t] + 98) / 99);
            for (long n = split[3]; n > 9999; n -= 9999) need++;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
                if (s[i] != null && PlayerInventory.IsCoin(s[i].Type)) have++;
            if (have < need) return;
            for (int i = 0; i < PlayerInventory.TotalSlots; i++)
                if (s[i] != null && PlayerInventory.IsCoin(s[i].Type)) s[i] = null;
            for (int tries = 0; tries < 100; tries++)
            {
                int t = 3;
                while (t >= 0 && split[t] <= 0) t--;
                if (t < 0) return;
                int n = (int)System.Math.Min(split[t], t == 3 ? 9999 : long.MaxValue);
                int slot = System.Array.FindIndex(s, CoinStart, AmmoStart - CoinStart, x => x == null);
                if (slot < 0) slot = System.Array.FindIndex(s, 0, End, x => x == null);
                if (slot < 0) continue;
                s[slot] = new ItemStack(71 + t, n);
                split[t] -= n;
            }
            for (int t = 3; t >= 0; t--)
                if (split[t] > 0 && p.room != null) WorldItem.Spawn(p.room, UI.NpcUi.PlayerBox(p).center, 71 + t, (int)split[t]);
        }

        private static void ClearAmmoSlotSpaces(PlayerInventory inv)
        {
            ItemStack[] s = inv.Slots;
            for (int i = AmmoStart; i < PlayerInventory.TotalSlots; i++)
                if (s[i] != null && (s[i].Base?.Ammo ?? 0) > 0 && s[i].Stack < PlayerInventory.MaxStack(s[i]))
                    Refill(s, s[i], s[i].Favorited ? AmmoStart : i + 1, PlayerInventory.TotalSlots);
            for (int i = AmmoStart; i < PlayerInventory.TotalSlots; i++)
            {
                if (s[i] == null || s[i].Favorited) continue;
                int up = System.Array.FindIndex(s, AmmoStart, i - AmmoStart, x => x == null);
                if (up >= 0) { s[up] = s[i]; s[i] = null; }
            }
        }

        private static void FillAmmoFromInventory(PlayerInventory inv)
        {
            ItemStack[] s = inv.Slots;
            var accepted = new List<int>();
            var empty = new List<int>();
            for (int i = AmmoStart; i < PlayerInventory.TotalSlots; i++)
            {
                if (s[i] == null) empty.Add(i);
                else if ((s[i].Base?.Ammo ?? 0) > 0)
                {
                    if (!accepted.Contains(s[i].Type)) accepted.Add(s[i].Type);
                    Refill(s, s[i], 0, End);
                }
            }
            for (int pass = 0; pass < 2; pass++)
                for (int j = 0; j < End && empty.Count > 0; j++)
                {
                    ItemStack o = s[j];
                    if (o == null || o.Favorited || !PlayerInventory.CanFillEmptyAmmoSlot(o.Base)) continue;
                    if (pass == 0 ? !accepted.Contains(o.Type) : !PlayerInventory.FitsAmmoSlot(o.Base)) continue;
                    int to = empty[0];
                    empty.RemoveAt(0);
                    s[j] = s[to];
                    s[to] = o;
                    Refill(s, o, 0, End);
                }
        }

        private static void Refill(ItemStack[] s, ItemStack into, int from, int to)
        {
            for (int i = from; i < to && into.Stack < PlayerInventory.MaxStack(into); i++)
            {
                ItemStack o = s[i];
                if (o == null || o == into || o.Favorited || !o.SameKind(into)) continue;
                int n = System.Math.Min(o.Stack, PlayerInventory.MaxStack(into) - into.Stack);
                into.Stack += n;
                o.Stack -= n;
                if (o.Stack <= 0) s[i] = null;
            }
        }
    }
}
