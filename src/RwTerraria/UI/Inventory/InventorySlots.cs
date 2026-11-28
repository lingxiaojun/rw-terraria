using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.UI
{
    /// <summary>背包格操作；格 id：0-49 背包，50-53 钱币，54-57 弹药，58 垃圾桶，60-62 盔甲，63-68 饰品，69 钩爪，70-73 杂项，74-76 外观盔甲，77-82 外观饰品，83 向导栏，84 重铸栏，其后为开着的箱子。</summary>
    internal static class InventorySlots
    {
        internal const int Trash = PlayerInventory.TotalSlots, Equip = 60, ArmorCount = PlayerInventory.ArmorSlots, EquipCount = ArmorCount + PlayerInventory.AccessorySlots, Hook = Equip + EquipCount,
            MiscBase = Hook + 1, MaxSlot = MiscBase + PlayerInventory.MiscHook - 1,
            Vanity = MaxSlot + 1, VanityEnd = Vanity + ArmorCount + PlayerInventory.AccessorySlots,
            Guide = VanityEnd, Reforge = Guide + 1, Chest = Reforge + 1, ChestEnd = Chest + Chests.Slots;

        internal enum Alt { None = -1, Favorite = 3, Trash = 6, Unequip = 7, FromChest = 8, ToSlot = 9, Sell = 10 }

        internal static int ChestIndex(int id) => id >= Chest && id < ChestEnd ? id - Chest : -1;

        internal static bool IsEquip(int id) => id >= Equip && id < VanityEnd;

        internal static int VanityIndex(int id) => id >= Vanity && id < VanityEnd ? id - Vanity : -1;

        internal static int AccIndex(int id) => id >= Equip + ArmorCount && id < Equip + EquipCount ? id - Equip - ArmorCount : -1;

        internal static int MiscIndex(int id) => id == Hook ? PlayerInventory.MiscHook : id >= MiscBase && id <= MaxSlot ? id - MiscBase : -1;

        internal static int MiscId(int k) => k == PlayerInventory.MiscHook ? Hook : MiscBase + k;

        internal static int AccId(int i) => Equip + ArmorCount + i;

        internal static ItemStack Get(PlayerInventory inv, int id)
        {
            if (id < PlayerInventory.TotalSlots) return inv.Slots[id];
            if (id == Trash) return inv.Trash;
            if (id == Guide) return NpcUi.GuideItem;
            if (id == Reforge) return NpcUi.ReforgeItem;
            if (ChestIndex(id) >= 0) return Chests.Open?.Items[ChestIndex(id)];
            if (MiscIndex(id) >= 0) return inv.Misc[MiscIndex(id)];
            int v = VanityIndex(id);
            if (v >= 0) return v < ArmorCount ? inv.VanityArmor[v] : inv.VanityAccessories[v - ArmorCount];
            if (AccIndex(id) >= 0) return inv.Accessories[AccIndex(id)];
            if (id >= Equip && id < Equip + ArmorCount) return inv.Armor[id - Equip];
            return null;
        }

        internal static void Set(Player p, int id, ItemStack s)
        {
            if (s != null && s.Stack <= 0) s = null;
            PlayerInventory inv = PlayerInventory.For(p);
            if (id < PlayerInventory.TotalSlots) inv.Slots[id] = s;
            else if (id == Trash) inv.Trash = s;
            else if (id == Guide) NpcUi.GuideItem = s;
            else if (id == Reforge) NpcUi.ReforgeItem = s;
            else if (ChestIndex(id) >= 0) { if (Chests.Open != null) Chests.Open.Items[ChestIndex(id)] = s; }
            else if (MiscIndex(id) >= 0) inv.Misc[MiscIndex(id)] = s;
            else if (VanityIndex(id) >= 0 && VanityIndex(id) < ArmorCount) inv.VanityArmor[VanityIndex(id)] = s;
            else if (VanityIndex(id) >= 0) inv.VanityAccessories[VanityIndex(id) - ArmorCount] = s;
            else if (AccIndex(id) >= 0) inv.Accessories[AccIndex(id)] = s;
            else if (id >= Equip && id < Equip + ArmorCount) inv.Armor[id - Equip] = s;
            if (id >= Equip && ChestIndex(id) < 0) PlayerStats.Invalidate(p);
        }

        /// <summary>0 交换/合并，1 装备栏单件，-1 不能放。</summary>
        internal static int Movement(PlayerInventory inv, int id, ItemStack m)
        {
            ItemDef d = m?.Def;
            if (id < PlayerInventory.MainSlots || id == Trash || ChestIndex(id) >= 0) return 0;
            if (id < 54) return m == null || PlayerInventory.IsCoin(m.Type) ? 0 : -1;
            if (id < PlayerInventory.TotalSlots) return m == null || PlayerInventory.FitsAmmoSlot(m.Base) ? 0 : -1;
            if (id == Guide) return m == null || (m.Base?.Material ?? false) ? 0 : -1;
            if (id == Reforge) return m == null || Prefixes.CanHave(m.Base) ? 1 : -1;
            if (MiscIndex(id) >= 0) return m == null || PlayerInventory.MiscFits(MiscIndex(id), d) ? 1 : -1;
            int v = VanityIndex(id);
            if (v >= 0)
            {
                if (m == null) return 1;
                if (v < ArmorCount) return ArmorFits(v, d) ? 1 : -1;
                return d != null && d.Accessory && FitsAt(inv.VanityAccessories, m, v - ArmorCount) && !Has(inv.Accessories, m.Type) ? 1 : -1;
            }
            if (id >= Equip && id < Equip + ArmorCount)
            {
                int k = id - Equip;
                if (m == null) return inv.Armor[k] != null ? 1 : -1;
                return ArmorFits(k, d) ? 1 : -1;
            }
            if (AccIndex(id) >= 0)
            {
                if (m == null) return 1;
                if (d == null || !d.Accessory) return -1;
                return FitsAt(inv.Accessories, m, AccIndex(id)) && !Has(inv.VanityAccessories, m.Type) ? 1 : -1;
            }
            return -1;
        }

        private static bool ArmorFits(int k, ItemDef d) =>
            d != null && ((k == 0 && d.HeadSlot > -1) || (k == 1 && d.BodySlot > -1) || (k == 2 && d.LegSlot > -1));

        private static int Clash(ItemStack[] accs, ItemDef d)
        {
            for (int i = 0; i < accs.Length; i++)
            {
                ItemDef o = accs[i]?.Def;
                if (o != null && (o.Type == d.Type || (o.WingSlot > 0 && d.WingSlot > 0))) return i;
            }
            return -1;
        }

        private static bool Has(ItemStack[] items, int type) => System.Array.Exists(items, x => x?.Type == type);

        private static bool FitsAt(ItemStack[] accs, ItemStack s, int slot) => s == null || Clash(accs, s.Def) is int c && (c < 0 || c == slot);

        internal static Alt AltAction(PlayerInventory inv, int id) =>
            AltAction(inv, id, TerraInput.HeldRaw(TerraAction.Favorite), TerraInput.HeldRaw(TerraAction.QuickMove), TerraInput.HeldRaw(TerraAction.QuickTrash));

        internal static Alt AltAction(PlayerInventory inv, int id, bool favoriteKey, bool quickKey, bool trashKey)
        {
            ItemStack s = Get(inv, id);
            if (s == null) return Alt.None;
            if (favoriteKey && id < PlayerInventory.TotalSlots) return Alt.Favorite;
            if (s.Favorited) return Alt.None;
            if (trashKey)
            {
                if (id >= PlayerInventory.TotalSlots && id != Guide && ChestIndex(id) < 0) return Alt.None;
                if (NpcUi.ShopOpen && NpcUi.Shop != null) return PlayerInventory.IsCoin(s.Type) ? Alt.None : Alt.Sell;
                return Alt.Trash;
            }
            if (!quickKey) return Alt.None;
            if (id < PlayerInventory.TotalSlots)
            {
                if (InReforge) return id < PlayerInventory.MainSlots && Prefixes.CanHave(s.Base) ? Alt.ToSlot : Alt.None;
                if (InGuide) return id < PlayerInventory.MainSlots && (s.Base?.Material ?? false) ? Alt.ToSlot : Alt.None;
                return Chests.Open != null && Chests.CanPlace(s) ? Alt.ToSlot : Alt.None;
            }
            if (ChestIndex(id) >= 0) return inv.HasRoom(s) ? Alt.FromChest : Alt.None;
            return (IsEquip(id) || id == Trash || id >= Guide) && inv.HasRoom(s) ? Alt.Unequip : Alt.None;
        }

        private static bool InReforge => NpcUi.Talk != null && NpcUi.Mode == TalkMode.Reforge;
        private static bool InGuide => NpcUi.Talk != null && NpcUi.Mode == TalkMode.Craft;

        private static readonly TerraSoundStyle GrabSound = new TerraSoundStyle(TerraSoundID.Grab, 1), TickSound = new TerraSoundStyle(TerraSoundID.MenuTick, 1),
            CoinsSound = new TerraSoundStyle(TerraSoundID.Coins, 1), CoinPickupSound = new TerraSoundStyle(TerraSoundID.CoinPickup, 1);

        internal static TerraSoundStyle GetItemSound(ItemStack s) => s != null && PlayerInventory.IsCoin(s.Type) ? CoinPickupSound : GrabSound;

        internal static bool DoAlt(Player p, int id, Alt a, System.Action<TerraSoundStyle> play)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack s = Get(inv, id);
            if (s == null || a == Alt.None) return false;
            switch (a)
            {
                case Alt.Favorite:
                    s.Favorited = !s.Favorited;
                    play(TickSound);
                    return true;
                case Alt.Trash:
                    s.Favorited = false;
                    inv.Trash = s;
                    Set(p, id, null);
                    play(TerraSoundID.TrashItem);
                    play(GrabSound);
                    return true;
                case Alt.Sell:
                    if (!NpcUi.Shop.Sell(inv, s)) return true;
                    play((s.Def?.Value ?? 0) > 0 ? CoinsSound : GrabSound);
                    Set(p, id, null);
                    return true;
                case Alt.Unequip:
                case Alt.FromChest:
                {
                    int left = inv.Add(s);
                    if (left == s.Stack) return true;
                    s.Stack = left;
                    Set(p, id, left > 0 ? s : null);
                    play(GetItemSound(s));
                    if (a == Alt.Unequip) play(TickSound);
                    return true;
                }
                case Alt.ToSlot:
                    if (InReforge)
                    {
                        if (s.Stack <= 1) { Set(p, id, NpcUi.ReforgeItem); NpcUi.ReforgeItem = s; }
                        else if (NpcUi.ReforgeItem == null) { NpcUi.ReforgeItem = s.Copy(1); s.Stack--; }
                        else return true;
                    }
                    else if (InGuide)
                    {
                        ItemStack g = NpcUi.GuideItem;
                        NpcUi.GuideItem = s;
                        Set(p, id, g);
                    }
                    else
                    {
                        Chests.Place(s);
                        Set(p, id, s);
                    }
                    play(GrabSound);
                    return true;
            }
            return false;
        }

        internal static int LockedAccessory(Player p, int id)
        {
            int i = AccIndex(id) >= 0 ? AccIndex(id) : VanityIndex(id) >= ArmorCount ? VanityIndex(id) - ArmorCount : -1;
            return i >= 0 && !PlayerStats.AccessorySlotUsable(p, i) ? i : -1;
        }

        internal static bool AccessoryShown(Player p, int i)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            return PlayerStats.AccessorySlotUsable(p, i) || inv.Accessories[i] != null || inv.VanityAccessories[i] != null;
        }

        internal static bool LeftClick(Player p, int id)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack slot = Get(inv, id), m = inv.Mouse;
            if (m != null && LockedAccessory(p, id) >= 0) return false;
            int move = Movement(inv, id, m);
            if (move < 0 || (slot == null && m == null)) return false;
            if (id == Trash && m != null)
            {
                m.Favorited = false;
                inv.Trash = m;
                inv.Mouse = null;
                return true;
            }
            if (move == 0)
            {
                Set(p, id, m);
                inv.Mouse = slot;
                ItemStack now = Get(inv, id);
                if (now != null && slot != null && now.SameKind(slot))
                {
                    bool f = now.Favorited;
                    now.Favorited = slot.Favorited;
                    slot.Favorited = f;
                    int max = PlayerInventory.MaxStack(now);
                    if (now.Stack != max && slot.Stack != max)
                    {
                        int n = System.Math.Min(slot.Stack, max - now.Stack);
                        now.Stack += n;
                        slot.Stack -= n;
                        if (slot.Stack <= 0) inv.Mouse = null;
                    }
                }
            }
            else if (m != null && m.Stack == 1 && slot != null) { Set(p, id, m); inv.Mouse = slot; }
            else if (m == null) { inv.Mouse = slot; Set(p, id, null); }
            else if (slot == null)
            {
                if (m.Stack == 1) { Set(p, id, m); inv.Mouse = null; }
                else { Set(p, id, m.Copy(1)); m.Stack--; }
            }
            else return false;
            if (id >= PlayerInventory.TotalSlots && id != Reforge && Get(inv, id) != null) Get(inv, id).Favorited = false;
            return true;
        }

        internal static bool TakeOne(Player p, int id)
        {
            if (id == Trash) return false;
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack slot = Get(inv, id), m = inv.Mouse;
            if (slot == null || (m != null && (!m.SameKind(slot) || m.Stack >= PlayerInventory.MaxStack(m)))) return false;
            if (m == null)
            {
                inv.Mouse = slot.Copy(1);
                inv.Mouse.Favorited = slot.Favorited && slot.Stack == 1;
            }
            else m.Stack++;
            slot.Stack--;
            if (slot.Stack <= 0) Set(p, id, null);
            else if (id >= Equip) PlayerStats.Invalidate(p);
            return true;
        }

        internal static bool SwapVanity(Player p, int id)
        {
            int v = VanityIndex(id);
            if (v < 0 || NpcUi.ShopOpen) return false;
            PlayerInventory inv = PlayerInventory.For(p);
            int target = v < ArmorCount ? Equip + v : AccId(v - ArmorCount);
            ItemStack vanity = Get(inv, id), worn = Get(inv, target);
            if (vanity == null && worn == null) return false;
            if (v >= ArmorCount)
            {
                int slot = v - ArmorCount;
                if (!PlayerStats.AccessorySlotUsable(p, slot) || !FitsAt(inv.Accessories, vanity, slot) || !FitsAt(inv.VanityAccessories, worn, slot)) return false;
            }
            Set(p, id, worn);
            Set(p, target, vanity);
            return true;
        }

        internal static int SwapEquip(Player p, int id)
        {
            if (id >= PlayerInventory.MainSlots && ChestIndex(id) < 0) return -1;
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack s = Get(inv, id);
            ItemDef d = s?.Def;
            if (d == null || s.Stack != 1) return -1;
            if (d.Accessory && Has(d.Vanity ? inv.Accessories : inv.VanityAccessories, d.Type)) return -1;
            int misc = PlayerInventory.MiscSlotFor(d);
            int armor = d.HeadSlot > -1 ? 0 : d.BodySlot > -1 ? 1 : d.LegSlot > -1 ? 2 : -1;
            int target = misc >= 0 ? MiscId(misc) : armor >= 0 ? (d.Vanity && !RwItems.IsWorldObject(s.Type) ? Vanity : Equip) + armor : -1;
            if (target < 0 && d.Accessory && d.Vanity)
            {
                int clash = Clash(inv.VanityAccessories, d);
                if (clash >= 0)
                {
                    if (!PlayerStats.AccessorySlotUsable(p, clash)) return -1;
                    target = Vanity + ArmorCount + clash;
                }
                for (int i = 0; i < PlayerInventory.AccessorySlots && target < 0; i++)
                    if (inv.VanityAccessories[i] == null && PlayerStats.AccessorySlotUsable(p, i)) target = Vanity + ArmorCount + i;
                if (target < 0) target = Vanity + ArmorCount;
            }
            if (target < 0 && d.Accessory)
            {
                int clash = Clash(inv.Accessories, d);
                if (clash >= 0)
                {
                    if (!PlayerStats.AccessorySlotUsable(p, clash)) return -1;
                    target = AccId(clash);
                }
                for (int i = 0; i < PlayerInventory.AccessorySlots && target < 0; i++)
                    if (inv.Accessories[i] == null && PlayerStats.AccessorySlotUsable(p, i)) target = AccId(i);
                if (target < 0) target = Equip + ArmorCount;
            }
            if (target < 0) return -1;
            ItemStack old = Get(inv, target);
            s.Favorited = false;
            Set(p, target, s);
            Set(p, id, old);
            return target;
        }

        internal static void ReturnMouse(Player p)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            if (inv.Open || inv.Mouse == null || p.room == null) return;
            ItemStack m = inv.Mouse;
            inv.Mouse = null;
            int left = inv.Add(m);
            if (left < m.Stack) TerraSound.PlayUi(GetItemSound(m));
            if (left > 0) Items.WorldItem.Spawn(p.room, NpcUi.PlayerBox(p).center, m.Copy(left));
        }
    }
}
