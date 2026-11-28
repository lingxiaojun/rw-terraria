using System.Collections.Generic;
using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.UI;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 箱子与梳妆台的储物，内容随家具记录存档。
    internal static class Chests
    {
        internal const int Slots = 40, MaxNameLength = 20;
        private const float StackRange = 600f;

        internal static PlacedObject Open { get; private set; }
        private static Room _room;
        private static string _seen;
        private static float _frameAcc;

        internal static event System.Action<Room, PlacedObject> Changed;

        internal static bool IsContainer(int tile) => tile == 21 || tile == 88;

        internal static bool IsBank(int tile) => tile == 29 || tile == 97;

        private static ItemStack[] BankOf(Player p, PlacedObject o) => o.Tile == 29 ? PlayerInventory.For(p).Bank : PlayerInventory.For(p).Safe;

        // 梳妆台只有上排打开储物：下排原是换装窗口，这里没有
        internal static bool Opens(PlacedObject o, int j) => IsContainer(o.Tile) && (o.Tile != 88 || j == o.Y) || IsBank(o.Tile);

        internal static bool HasItems(PlacedObject o) => o.Items != null && System.Array.Exists(o.Items, s => s != null);

        internal static int FrameOffset(PlacedObject o) => o.Tile == 88 || !IsContainer(o.Tile) ? 0 : Frame(o) * 38;

        internal static string DefaultName(PlacedObject o) =>
            IsBank(o.Tile) ? TerraLang.Interface(o.Tile == 29 ? 32 : 33)
            : o.Tile == 21 ? TerraLang.Get("LegacyChestType." + o.FrameX / 36)
            : TerraLang.Get("LegacyDresserType." + o.FrameX / 54);

        internal static string DisplayName(PlacedObject o) => o.Name != "" ? o.Name : DefaultName(o);

        internal static bool Hint(Player p, Vector2 mouseRoom, out int icon, out string text)
        {
            icon = 0;
            text = null;
            if (!(Stations.Under(p, mouseRoom, out int j, out bool reach) is PlacedObject o) || o.Items == null && !IsBank(o.Tile)) return false;
            if (o.Name != "") text = o.Name;
            else if (reach && Opens(o, j)) icon = o.Item;
            return text != null || icon > 0;
        }

        internal static void Toggle(Player p, PlacedObject o)
        {
            if (o == Open || IsBank(o.Tile) && Open != null && Open.Tile == o.Tile) Close(true);
            else if (IsBank(o.Tile))
            {
                OpenNow(p, o);
                o.Items = BankOf(p, o);
                _seen = null;
            }
            else if (Online.OnlineModule.TryUseChest(p.room, o)) OpenNow(p, o);
        }

        internal static void Granted(Player p, PlacedObject o, string code)
        {
            o.Items = Decode(code, out o.Name);
            OpenNow(p, o);
        }

        private static void OpenNow(Player p, PlacedObject o)
        {
            TerraSound.PlayUi(Open == null ? TerraSoundID.MenuOpen : TerraSoundID.MenuTick);
            if (Open != null) Release(Open);
            NpcUi.Close(p, false);
            Open = o;
            _room = p.room;
            ItemStack[] items = IsBank(o.Tile) ? BankOf(p, o) : o.Items;
            _seen = Encode(o);
            CritterItems.Spoil(items);
            foreach (ItemStack it in items) if (it != null) ItemSorting.Glow.Remove(it);
            CoinAnim.ForceChest(items);
            PlayerInventory.For(p).Open = true;
            StackSplit.Lock();
        }

        internal static void Close(bool sound)
        {
            if (Open == null) return;
            Release(Open);
            Open = null;
            if (sound) TerraSound.PlayUi(TerraSoundID.MenuClose);
        }

        private static void Release(PlacedObject o)
        {
            if (IsBank(o.Tile)) o.Items = null;
            else Online.OnlineModule.ChestClosed(_room, o);
        }

        internal static void Update(Player p, FineGrid g, Vector2 pos)
        {
            FurnitureGrid.TryGet(g, out FurnitureGrid f);
            if (Open != null)
            {
                if (f == null || !f.Objects.Contains(Open) || !InRange(p, Open, pos)) Close(true);
                else if (!PlayerInventory.For(p).Open || NpcUi.Talk != null || NpcUi.Host != null) Close(false);
                else if (!IsBank(Open.Tile)) Notice(p.room, Open);
            }
            if (f == null) return;
            for (_frameAcc += TerraScale.FramesPerTick; _frameAcc >= 1f; _frameAcc -= 1f)
                foreach (PlacedObject o in f.Objects)
                {
                    if (o.Items == null) continue;
                    int was = Frame(o);
                    o.Anim += o == Open || Online.OnlineModule.ChestBusy(p.room, o) ? 1 : -1;
                    if (o.Eat == 9 && was == 1) TerraSound.Play(TerraSoundID.Grab, p.room, TerraScale.ToRoom(new Vector2(o.X * TerraTiles.Tile + TerraTiles.Tile, o.Y * TerraTiles.Tile + TerraTiles.Tile), g.Height * 10f));
                    if (o.Eat > 0) o.Eat--;
                    o.Anim = Mathf.Clamp(Mathf.Max(o.Anim, o.Eat), 0, 10);
                }
        }

        private static int Frame(PlacedObject o) => o.Anim <= 0 ? 0 : o.Anim >= 10 ? 2 : 1;

        private static void Notice(Room room, PlacedObject o)
        {
            string now = Encode(o);
            if (now == _seen) return;
            _seen = now;
            Changed?.Invoke(room, o);
        }

        internal static void Apply(PlacedObject o, string code)
        {
            o.Items = Decode(code, out o.Name);
            if (o == Open) _seen = Encode(o);
        }

        private static bool InRange(Player p, PlacedObject o, Vector2 pos)
        {
            Vector2 c = pos + new Vector2(TerraScale.PlayerW, TerraScale.PlayerH) * 0.5f;
            int i = (int)(Mathf.Clamp(c.x, o.X * TerraTiles.Tile + 1f, (o.X + o.W) * TerraTiles.Tile - 1f) / TerraTiles.Tile), j = (int)(Mathf.Clamp(c.y, o.Y * TerraTiles.Tile + 1f, (o.Y + o.H) * TerraTiles.Tile - 1f) / TerraTiles.Tile);
            Stations.Region(p, pos, 0, out int lx, out int hx, out int ly, out int hy);
            return i >= lx && i <= hx && j >= ly && j <= hy;
        }

        /// <summary>存档串 "名字的 Base64.格.格…"，'/' 记作 '_' 以免撞房间记录的分隔符。</summary>
        internal static string Encode(ItemStack[] items, string name)
        {
            int n = items.Length;
            while (n > 0 && items[n - 1] == null) n--;
            if (n == 0 && name == "") return null;
            var b = new System.Text.StringBuilder(System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(name)));
            for (int i = 0; i < n; i++) b.Append('.').Append(items[i]?.Encode());
            return b.ToString().Replace('/', '_');
        }

        internal static string Encode(PlacedObject o) => o.Items == null || IsBank(o.Tile) ? null : Encode(o.Items, o.Name);

        internal static ItemStack[] Decode(string code, out string name)
        {
            var items = new ItemStack[Slots];
            name = "";
            if (string.IsNullOrEmpty(code)) return items;
            string[] p = code.Replace('_', '/').Split('.');
            try { name = System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(p[0])); }
            catch (System.FormatException) { }
            for (int i = 1; i < p.Length && i <= Slots; i++) items[i - 1] = ItemStack.Decode(p[i]);
            return items;
        }

        private static int Max(ItemStack s) => PlayerInventory.MaxStack(s);

        private static void Grab(ItemStack s) => TerraSound.PlayUi(InventorySlots.GetItemSound(s));

        private static bool StackInto(ItemStack s, ItemStack[] c)
        {
            bool moved = false;
            for (int i = 0; i < c.Length && s.Stack > 0; i++)
            {
                ItemStack o = c[i];
                if (o == null || o.Stack >= Max(o) || !o.SameKind(s)) continue;
                int n = Mathf.Min(s.Stack, Max(o) - o.Stack);
                o.Stack += n;
                s.Stack -= n;
                moved = true;
            }
            return moved;
        }

        internal static bool CanPlace(ItemStack s) =>
            System.Array.Exists(Open.Items, o => o == null || Max(s) > 1 && o.SameKind(s) && o.Stack < Max(o));

        internal static void Place(ItemStack s)
        {
            ItemStack[] c = Open.Items;
            if (Max(s) > 1) StackInto(s, c);
            int e = System.Array.IndexOf(c, null);
            if (s.Stack <= 0 || e < 0) return;
            c[e] = s.Copy(s.Stack);
            s.Stack = 0;
        }

        internal static void LootAll(Player p)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack[] c = Open.Items;
            ItemStack last = null;
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] == null) continue;
                int left = inv.Add(c[i]);
                if (left < c[i].Stack) { last = c[i]; PopupText.Item(p.room, p.mainBodyChunk.pos, c[i], c[i].Stack - left); }
                if (left > 0) c[i].Stack = left;
                else c[i] = null;
            }
            if (last != null) Grab(last);
        }

        internal static void DepositAll(Player p)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack[] c = Open.Items;
            bool moved = MoveCoins(inv, c);
            for (int k = PlayerInventory.MainSlots - 1; k >= PlayerInventory.HotbarSlots; k--)
            {
                ItemStack s = inv.Slots[k];
                if (s == null || s.Favorited) continue;
                if (Max(s) > 1) moved |= StackInto(s, c);
                int e = s.Stack > 0 ? System.Array.IndexOf(c, null) : -1;
                if (e >= 0) { c[e] = s; s = null; moved = true; }
                if (s == null || s.Stack <= 0) inv.Slots[k] = null;
            }
            if (moved) TerraSound.PlayUi(TerraSoundID.Grab);
        }

        internal static void QuickStack(Player p)
        {
            ItemStack[] s = PlayerInventory.For(p).Slots, c = Open.Items;
            var types = new HashSet<int>();
            var empty = new List<int>();
            for (int i = 0; i < c.Length; i++)
                if (c[i] == null) empty.Add(i);
                else if (!PlayerInventory.IsCoin(c[i].Type)) types.Add(c[i].Type);
            var from = new List<int>();
            for (int j = PlayerInventory.HotbarSlots; j < PlayerInventory.MainSlots; j++)
                if (s[j] != null && types.Contains(s[j].Type) && !s[j].Favorited) from.Add(j);
            bool moved = false;
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] == null || PlayerInventory.IsCoin(c[i].Type)) continue;
                foreach (int j in from)
                {
                    if (s[j] == null || !s[j].SameKind(c[i])) continue;
                    int n = Mathf.Min(s[j].Stack, Max(c[i]) - c[i].Stack);
                    if (n <= 0) break;
                    c[i].Stack += n;
                    if ((s[j].Stack -= n) == 0) s[j] = null;
                    moved = true;
                }
            }
            from.RemoveAll(j => s[j] == null);
            foreach (int i in empty)
            {
                bool first = true;
                foreach (int j in from)
                {
                    if (s[j] == null || !first && !s[j].SameKind(c[i])) continue;
                    if (first) { c[i] = s[j]; s[j] = null; }
                    else
                    {
                        int n = Mathf.Min(s[j].Stack, Max(c[i]) - c[i].Stack);
                        if (n <= 0) break;
                        c[i].Stack += n;
                        if ((s[j].Stack -= n) == 0) s[j] = null;
                    }
                    first = false;
                    moved = true;
                }
            }
            if (moved) TerraSound.PlayUi(TerraSoundID.Grab);
        }

        internal static void Restock(Player p)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack[] s = inv.Slots, c = Open.Items;
            var types = new HashSet<int>();
            List<int> partial = new List<int>(), empty = new List<int>();
            for (int k = PlayerInventory.TotalSlots - 1; k >= 0; k--)
            {
                if (k >= PlayerInventory.MainSlots && k < 54 || s[k] != null && PlayerInventory.IsCoin(s[k].Type)) continue;
                if (s[k] == null) empty.Add(k);
                else if (Max(s[k]) > 1 && (!s[k].Favorited || !PlayerInventory.OnlyNeedOne(s[k].Base)))
                {
                    types.Add(s[k].Type);
                    if (s[k].Stack < Max(s[k])) partial.Add(k);
                }
            }
            bool moved = false;
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] == null || c[i].Prefix != 0 || !types.Contains(c[i].Type)) continue;
                bool done = false;
                for (int j = 0; j < partial.Count; j++)
                {
                    int k = partial[j];
                    if (!s[k].SameKind(c[i]) || InventorySlots.Movement(inv, k, c[i]) < 0) continue;
                    int n = Mathf.Min(c[i].Stack, Max(s[k]) - s[k].Stack);
                    s[k].Stack += n;
                    c[i].Stack -= n;
                    moved = true;
                    if (s[k].Stack == Max(s[k])) partial.RemoveAt(j--);
                    if (c[i].Stack == 0) { c[i] = null; done = true; break; }
                }
                if (done || empty.Count == 0 || (c[i].Base?.Ammo ?? 0) == 0) continue;
                for (int j = 0; j < empty.Count; j++)
                {
                    if (InventorySlots.Movement(inv, empty[j], c[i]) < 0) continue;
                    s[empty[j]] = c[i];
                    c[i] = null;
                    partial.Add(empty[j]);
                    empty.RemoveAt(j);
                    moved = true;
                    break;
                }
            }
            if (moved) TerraSound.PlayUi(TerraSoundID.Grab);
        }

        internal static void Sort(Player p) => ItemSorting.SortChest(p, Open.Items);

        internal static void Rename(string text) => Open.Name = text == DefaultName(Open) ? "" : text;

        private static bool MoveCoins(PlayerInventory inv, ItemStack[] c)
        {
            var sum = new long[4];
            var was = new int[c.Length];
            var free = new List<int>();
            bool any = false;
            for (int i = 0; i < c.Length; i++)
            {
                was[i] = -1;
                if (c[i] == null) { free.Add(i); continue; }
                if (!PlayerInventory.IsCoin(c[i].Type)) continue;
                was[i] = c[i].Type - 71;
                sum[was[i]] += c[i].Stack;
                free.Add(i);
                c[i] = null;
                any = true;
            }
            if (!any) return false;
            var back = new List<int>();
            ItemStack[] s = inv.Slots;
            for (int j = 0; j < PlayerInventory.TotalSlots; j++)
            {
                if (s[j] == null || s[j].Favorited || !PlayerInventory.IsCoin(s[j].Type)) continue;
                sum[s[j].Type - 71] += s[j].Stack;
                back.Add(j);
                s[j] = null;
            }
            for (int t = 0; t < 3; t++)
            {
                sum[t + 1] += sum[t] / 100;
                sum[t] %= 100;
            }
            ItemStack Take(int t)
            {
                var r = new ItemStack(71 + t);
                r.Stack = (int)System.Math.Min(sum[t], Max(r));
                sum[t] -= r.Stack;
                return r;
            }
            int Highest() { int t = 3; while (t >= 0 && sum[t] <= 0) t--; return t; }
            for (int i = 0; i < c.Length; i++)
            {
                if (was[i] < 0 || c[i] != null) continue;
                if (sum[was[i]] > 0) { c[i] = Take(was[i]); was[i] = -1; }
                free.Remove(i);
            }
            for (int i = 0; i < c.Length; i++)
            {
                if (was[i] < 0 || c[i] != null) continue;
                if (Highest() >= 0) c[i] = Take(Highest());
                free.Remove(i);
            }
            foreach (int i in free)
                if (Highest() >= 0) c[i] = Take(Highest());
            foreach (int j in back)
                if (Highest() >= 0) s[j] = Take(Highest());
            return true;
        }

        internal static List<ItemStack[]> ForCrafting(Player p)
        {
            var l = new List<ItemStack[]>();
            if (Open != null) l.Add(Open.Items);
            if (!TerraSettings.CraftFromNearbyChests || p?.room == null || !FurnitureGrid.TryGet(FineGrid.For(p.room), out FurnitureGrid f)) return l;
            foreach (PlacedObject b in NearbyBanks(p))
                if (!l.Contains(BankOf(p, b))) l.Add(BankOf(p, b));
            Vector2 pos = TerraPos(p);
            foreach (PlacedObject o in f.Objects)
                if (o.Items != null && o != Open && !IsBank(o.Tile) && !Online.OnlineModule.ChestBusy(p.room, o)
                    && Vector2.Distance(new Vector2(o.X * TerraTiles.Tile + TerraTiles.Tile, o.Y * TerraTiles.Tile + TerraTiles.Tile), pos) <= StackRange) l.Add(o.Items);
            return l;
        }

        private static List<PlacedObject> NearbyBanks(Player p)
        {
            var l = new List<PlacedObject>();
            if (p?.room == null || !FurnitureGrid.TryGet(FineGrid.For(p.room), out FurnitureGrid f)) return l;
            Vector2 c = TerraPos(p) + new Vector2(TerraScale.PlayerW, TerraScale.PlayerH) * 0.5f;
            int r = (int)(StackRange / TerraTiles.Tile + 2f), ci = (int)(c.x / TerraTiles.Tile), cj = (int)(c.y / TerraTiles.Tile);
            foreach (PlacedObject o in f.Objects)
                if (IsBank(o.Tile) && !l.Exists(b => b.Tile == o.Tile) && o.X + o.W > ci - r && o.X <= ci + r && o.Y + o.H > cj - r && o.Y <= cj + r) l.Add(o);
            return l;
        }

        internal static void Touched(Room room, ItemStack[] items)
        {
            if (!FurnitureGrid.TryGet(FineGrid.For(room), out FurnitureGrid f)) return;
            foreach (PlacedObject o in f.Objects)
                if (o.Items == items && !IsBank(o.Tile)) Changed?.Invoke(room, o);
        }

        internal static void StackToNearby(Player p, bool smart)
        {
            if (Online.OnlineModule.StackPending) return;
            ItemStack[] s = PlayerInventory.For(p).Slots;
            var slots = new List<int>();
            for (int k = PlayerInventory.HotbarSlots; k < PlayerInventory.MainSlots; k++)
                if (s[k] != null && !s[k].Favorited && !PlayerInventory.IsCoin(s[k].Type)) slots.Add(k);
            ItemStack[] src = slots.ConvertAll(k => s[k]).ToArray();
            Vector2 pos = TerraPos(p);
            StackToBanks(p, src, pos);
            if (Online.OnlineModule.StackOnOwner(p.room, pos, slots.ToArray(), src, smart))
            {
                foreach (int k in slots) s[k] = null;
                return;
            }
            var blocked = new bool[src.Length];
            List<PlacedObject> busy = Transfer(p.room, pos, src, smart, o => Online.OnlineModule.ChestBusy(p.room, o), blocked);
            for (int i = 0; i < slots.Count; i++) s[slots[i]] = src[i];
            Indicate(p.room, slots.ToArray(), blocked, busy);
        }

        private static void StackToBanks(Player p, ItemStack[] src, Vector2 pos)
        {
            List<PlacedObject> banks = NearbyBanks(p);
            if (banks.Count == 0) return;
            PlayerInventory inv = PlayerInventory.For(p);
            foreach (PlacedObject b in banks)
            {
                MoveCoins(inv, BankOf(p, b));
                b.Items = BankOf(p, b);
            }
            Transfer(p.room, pos, src, false, o => false, new bool[src.Length], banks);
            foreach (PlacedObject b in banks)
                if (b != Open) b.Items = null;
        }

        private static Vector2 TerraPos(Player p) => new TerraTiles(FineGrid.For(p.room)).ToTerra(TerraPlayerState.For(p).Feet, TerraScale.PlayerW, TerraScale.PlayerH);

        internal static void StackReturned(Player p, int[] slots, ItemStack[] left, bool[] blocked, List<PlacedObject> busy)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            for (int i = 0; i < slots.Length; i++)
            {
                if (left[i] == null) continue;
                if (inv.Slots[slots[i]] == null) { inv.Slots[slots[i]] = left[i]; continue; }
                int n = inv.Add(left[i]);
                if (n > 0) WorldItem.Spawn(p.room, NpcUi.PlayerBox(p).center, left[i].Copy(n));
            }
            Indicate(p.room, slots, blocked, busy);
        }

        private static void Indicate(Room room, int[] slots, bool[] blocked, List<PlacedObject> busy)
        {
            for (int i = 0; i < slots.Length; i++)
                if (blocked[i]) TerraHud.PulseSlot(slots[i]);
            foreach (PlacedObject o in busy) room.AddObject(new BlockedMark(new Vector2(o.X * TerraTiles.Tile + TerraTiles.Tile, o.Y * TerraTiles.Tile + TerraTiles.Tile), FineGrid.For(room).Height * 10f));
        }

        internal static List<PlacedObject> Transfer(Room room, Vector2 pos, ItemStack[] src, bool smart, System.Func<PlacedObject, bool> inUse, bool[] blocked, List<PlacedObject> only = null)
        {
            var busy = new List<PlacedObject>();
            if (!FurnitureGrid.TryGet(FineGrid.For(room), out FurnitureGrid f)) return busy;
            Vector2 from = pos + new Vector2(TerraScale.PlayerW, TerraScale.PlayerH) * 0.5f;
            var dests = new List<PlacedObject>();
            var locked = new HashSet<PlacedObject>();
            var free = new Dictionary<PlacedObject, Queue<int>>();
            var score = new Dictionary<PlacedObject, Dictionary<int, int>>();
            var byType = new Dictionary<int, List<PlacedObject>>();
            var touched = new HashSet<PlacedObject>();
            foreach (PlacedObject o in only ?? f.Objects)
            {
                if (o.Items == null || !HasItems(o) || only == null && IsBank(o.Tile) || only == null && Vector2.Distance(new Vector2(o.X * TerraTiles.Tile + TerraTiles.Tile, o.Y * TerraTiles.Tile + TerraTiles.Tile), pos) > StackRange) continue;
                if (inUse(o)) locked.Add(o);
                dests.Add(o);
                var q = free[o] = new Queue<int>();
                var sc = score[o] = new Dictionary<int, int>();
                for (int i = 0; i < o.Items.Length; i++)
                {
                    ItemStack c = o.Items[i];
                    if (c == null) { q.Enqueue(i); continue; }
                    int layer = ItemSorting.Layer(c);
                    sc[layer] = (sc.TryGetValue(layer, out int v) ? v : 0) + 1;
                    for (int k = 0; k < src.Length; k++)
                    {
                        if (src[k] == null || src[k].Type != c.Type) continue;
                        if (locked.Contains(o)) { blocked[k] = true; if (!busy.Contains(o)) busy.Add(o); continue; }
                        if (src[k].SameKind(c) && c.Stack < Max(c))
                        {
                            int n = Mathf.Min(Max(c) - c.Stack, src[k].Stack);
                            Fly(room, from, o, src[k].Type);
                            c.Stack += n;
                            src[k].Stack -= n;
                            touched.Add(o);
                            if (src[k].Stack == 0) { src[k] = null; continue; }
                        }
                        if (!byType.TryGetValue(c.Type, out List<PlacedObject> l)) byType[c.Type] = l = new List<PlacedObject>();
                        if (l.Count == 0 || l[l.Count - 1] != o) l.Add(o);
                    }
                }
            }
            for (int a = 0; a < src.Length; a++)
            {
                if (src[a] == null || !byType.TryGetValue(src[a].Type, out List<PlacedObject> l)) continue;
                while (l.Count > 0 && free[l[0]].Count == 0) l.RemoveAt(0);
                if (l.Count > 0) Insert(room, from, src, a, l[0], free[l[0]], touched);
            }
            if (smart)
                for (int a = 0; a < src.Length; a++)
                {
                    if (src[a] == null || blocked[a]) continue;
                    int layer = ItemSorting.Layer(src[a]), best = int.MinValue;
                    PlacedObject dest = null;
                    foreach (PlacedObject o in dests)
                        if (free[o].Count > 0 && score[o].TryGetValue(layer, out int v) && v > best) { dest = o; best = v; }
                    if (dest == null) continue;
                    if (!locked.Contains(dest)) Insert(room, from, src, a, dest, free[dest], touched);
                    else
                    {
                        blocked[a] = true;
                        if (!busy.Contains(dest)) busy.Add(dest);
                    }
                }
            foreach (PlacedObject o in touched) if (!IsBank(o.Tile)) Changed?.Invoke(room, o);
            return busy;
        }

        private static void Insert(Room room, Vector2 from, ItemStack[] src, int a, PlacedObject o, Queue<int> free, HashSet<PlacedObject> touched)
        {
            ItemStack it = src[a];
            for (int b = a + 1; b < src.Length; b++)
            {
                ItemStack x = src[b];
                if (x == null || !x.SameKind(it)) continue;
                int n = Mathf.Min(Max(it) - it.Stack, x.Stack);
                it.Stack += n;
                if ((x.Stack -= n) == 0) src[b] = null;
            }
            Fly(room, from, o, it.Type);
            o.Items[free.Dequeue()] = it;
            src[a] = null;
            touched.Add(o);
        }

        internal static event System.Action<Room, Vector2, PlacedObject, int> Flew;

        internal static void Fly(Room room, Vector2 from, PlacedObject o, int type)
        {
            var t = new Flight(new ItemStack(type).Texture, from, new Vector2(o.X * TerraTiles.Tile + TerraTiles.Tile, o.Y * TerraTiles.Tile + TerraTiles.Tile), FineGrid.For(room).Height * 10f);
            room.AddObject(t);
            o.Eat = Mathf.Max(o.Eat, t.Total + 10);
            Flew?.Invoke(room, from, o, type);
        }

        private sealed class BlockedMark : CosmeticSprite
        {
            private const float Life = 60f;
            private readonly Vector2 _at;
            private readonly float _roomH;
            private float _t, _y, _vy = 0.1f, _acc;

            internal BlockedMark(Vector2 at, float roomH)
            {
                _at = at;
                _roomH = roomH;
            }

            public override void Update(bool eu)
            {
                base.Update(eu);
                for (_acc += TerraScale.FramesPerTick; _acc >= 1f; _acc -= 1f)
                {
                    _vy -= 0.4f / Life;
                    _y += _vy;
                    _t += 1f;
                }
                if (_t >= Life) Destroy();
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new[] { new FSprite(Textures.Element("Images/Cd") ?? "pixel") };
                AddToContainer(sLeaser, rCam, rCam.ReturnFContainer("HUD"));
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                float k = _t / Life, a = Mathf.InverseLerp(0f, 5f / Life, k) * Mathf.InverseLerp(1f, 40f / Life, k);
                FSprite sp = sLeaser.sprites[0];
                sp.SetPosition(TerraScale.ToRoom(_at + new Vector2(0f, _y), _roomH) - camPos);
                sp.scale = TerraScale.Px;
                sp.color = new Color(1f, 40f / 255f, 40f / 255f, a);
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }
        }

        private sealed class Flight : CosmeticSprite
        {
            internal readonly int Total = Random.Range(60, 80);
            private readonly string _tex;
            private readonly Vector2 _start, _end, _startOffset, _endOffset, _h1, _h2;
            private readonly float _roomH;
            private float _life;

            internal Flight(string tex, Vector2 start, Vector2 end, float roomH)
            {
                _tex = tex;
                _start = start;
                _end = end;
                _roomH = roomH;
                var r = new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f));
                _startOffset = r * 24f;
                _endOffset = r * 8f;
                float d = Vector2.Distance(start, end);
                _h1 = new Vector2(0f, -d) + Random.insideUnitCircle * 32f;
                _h2 = new Vector2(0f, d) + Random.insideUnitCircle * 32f;
            }

            public override void Update(bool eu)
            {
                base.Update(eu);
                if ((_life += TerraScale.FramesPerTick) >= Total) Destroy();
            }

            private static float Remap(float v, float a, float b, float c, float d) => Mathf.Lerp(c, d, Mathf.InverseLerp(a, b, v));

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new[] { new FSprite(Textures.Element(_tex) ?? "pixel") };
                AddToContainer(sLeaser, rCam, rCam.ReturnFContainer("Items"));
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                float t = Mathf.Clamp01((_life + timeStacker * TerraScale.FramesPerTick) / Total);
                float k = Remap(t, 0.5f, 0.9f, Remap(t, 0.1f, 0.5f, 0f, 0.85f), 1f), k2 = k * k, k3 = k2 * k;
                Vector2 at = _start * (2f * k3 - 3f * k2 + 1f) + _end * (3f * k2 - 2f * k3) + _h1 * (k3 - 2f * k2 + k) + _h2 * (k3 - k2);
                at += t <= 0.15f ? Vector2.Lerp(Vector2.zero, _startOffset, t / 0.15f) : t <= 0.5f ? Vector2.Lerp(_startOffset, _endOffset, (t - 0.15f) / 0.35f)
                    : t <= 0.85f ? _endOffset : Vector2.Lerp(_endOffset, Vector2.zero, Remap(t, 0.85f, 0.95f, 0f, 1f));
                Vector2 size = Textures.Size(_tex);
                float fit = Mathf.Max(size.x, size.y) > 32f ? 32f / Mathf.Max(size.x, size.y) : 1f;
                FSprite sp = sLeaser.sprites[0];
                sp.SetPosition(TerraScale.ToRoom(at, _roomH) - camPos);
                sp.scale = TerraScale.Px * fit * Remap(t, 0f, 0.15f, 0f, 1f) * Remap(t, 0.85f, 0.95f, 1f, 0f);
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }
        }
    }
}
