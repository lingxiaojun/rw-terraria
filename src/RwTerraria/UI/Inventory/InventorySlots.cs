using RwTerraria.Audio;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.UI
{
    /// <summary>
    /// 背包格操作。格 id：0-49 背包（0-9 快捷栏），50-53 钱币，54-57 弹药，58 垃圾桶，60-62 盔甲，63-67 饰品，68 钩爪，
    /// 69-70 额外饰品，71-74 杂项装备（宠物、照明宠物、矿车、坐骑；钩爪为杂项装备第 5 格，即 68）。
    /// 收藏只能在 0-57；放进垃圾桶和装备栏即取消收藏。
    /// </summary>
    internal static class InventorySlots
    {
        internal const int Trash = PlayerInventory.TotalSlots, Equip = 60, ArmorCount = 3, EquipCount = 8, Hook = Equip + EquipCount,
            MiscBase = Hook + 3, MaxSlot = MiscBase + PlayerInventory.MiscHook - 1;

        internal enum Alt { None = -1, Favorite = 3, Trash = 6, Unequip = 7, ToSlot = 9, Sell = 10 }

        internal static bool IsEquip(int id) => id >= Equip && id <= MaxSlot;

        internal static int AccIndex(int id) =>
            id >= Equip + ArmorCount && id < Equip + EquipCount ? id - Equip - ArmorCount
            : id > Hook && id < MiscBase ? PlayerStats.AccessoryBase + id - Hook - 1 : -1;

        internal static int MiscIndex(int id) => id == Hook ? PlayerInventory.MiscHook : id >= MiscBase && id <= MaxSlot ? id - MiscBase : -1;

        internal static int MiscId(int k) => k == PlayerInventory.MiscHook ? Hook : MiscBase + k;

        internal static int AccId(int i) => i < PlayerStats.AccessoryBase ? Equip + ArmorCount + i : Hook + 1 + i - PlayerStats.AccessoryBase;

        internal static ItemStack Get(PlayerInventory inv, int id)
        {
            if (id < PlayerInventory.TotalSlots) return inv.Slots[id];
            if (id == Trash) return inv.Trash;
            if (MiscIndex(id) >= 0) return inv.Misc[MiscIndex(id)];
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
            else if (MiscIndex(id) >= 0) inv.Misc[MiscIndex(id)] = s;
            else if (AccIndex(id) >= 0) inv.Accessories[AccIndex(id)] = s;
            else if (id >= Equip && id < Equip + ArmorCount) inv.Armor[id - Equip] = s;
            if (id >= Equip) PlayerStats.Invalidate(p);
        }

        /// <summary>0 交换/合并，1 装备栏单件，-1 不能放。</summary>
        internal static int Movement(PlayerInventory inv, int id, ItemStack m)
        {
            ItemDef d = m?.Def;
            if (id < PlayerInventory.MainSlots || id == Trash) return 0;
            if (id < 54) return m == null || PlayerInventory.IsCoin(m.Type) ? 0 : -1;
            if (id < PlayerInventory.TotalSlots) return m == null || PlayerInventory.FitsAmmoSlot(m.Base) ? 0 : -1;
            if (MiscIndex(id) >= 0) return m == null || PlayerInventory.MiscFits(MiscIndex(id), d) ? 1 : -1;
            if (id >= Equip && id < Equip + ArmorCount)
            {
                int k = id - Equip;
                if (m != null && inv.Armor[k]?.Type == m.Type) return -1;
                if (m == null) return inv.Armor[k] != null ? 1 : -1;
                return (k == 0 && d.HeadSlot > -1) || (k == 1 && d.BodySlot > -1) || (k == 2 && d.LegSlot > -1) ? 1 : -1;
            }
            if (AccIndex(id) >= 0)
            {
                if (m == null) return 1;
                if (d == null || !d.Accessory) return -1;
                int clash = AccessoryClash(inv, d);
                return clash < 0 || clash == AccIndex(id) ? 1 : -1;
            }
            return -1;
        }

        private static int AccessoryClash(PlayerInventory inv, ItemDef d)
        {
            for (int i = 0; i < PlayerInventory.AccessorySlots; i++)
            {
                ItemDef o = inv.Accessories[i]?.Def;
                if (o != null && (o.Type == d.Type || (o.WingSlot > 0 && d.WingSlot > 0))) return i;
            }
            return -1;
        }

        internal static Alt AltAction(PlayerInventory inv, int id) =>
            AltAction(inv, id, TerraInput.HeldRaw(TerraAction.Favorite), TerraInput.HeldRaw(TerraAction.QuickMove), TerraInput.HeldRaw(TerraAction.QuickTrash));

        /// <summary>Ctrl 卖出/丢弃，Shift 移到向导/重铸栏或卸下装备。</summary>
        internal static Alt AltAction(PlayerInventory inv, int id, bool favoriteKey, bool quickKey, bool trashKey)
        {
            ItemStack s = Get(inv, id);
            if (s == null) return Alt.None;
            if (favoriteKey) return id < PlayerInventory.TotalSlots ? Alt.Favorite : Alt.None;
            if (s.Favorited) return Alt.None;
            if (trashKey)
            {
                if (id >= PlayerInventory.TotalSlots) return Alt.None;
                if (NpcUi.ShopOpen && NpcUi.Shop != null) return PlayerInventory.IsCoin(s.Type) ? Alt.None : Alt.Sell;
                return Alt.Trash;
            }
            if (!quickKey) return Alt.None;
            if (id < PlayerInventory.TotalSlots)
            {
                if (InReforge) return id < PlayerInventory.MainSlots && Prefixes.CanHave(s.Base) ? Alt.ToSlot : Alt.None;
                if (InGuide) return id < PlayerInventory.MainSlots && (s.Base?.Material ?? false) ? Alt.ToSlot : Alt.None;
                return Alt.None;
            }
            return IsEquip(id) ? Alt.Unequip : Alt.None;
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
                {
                    int left = inv.Add(s);
                    if (left == s.Stack) return true;
                    s.Stack = left;
                    Set(p, id, left > 0 ? s : null);
                    play(GetItemSound(s));
                    play(TickSound);
                    return true;
                }
                case Alt.ToSlot:
                    if (InReforge)
                    {
                        if (s.Stack <= 1) { Set(p, id, NpcUi.ReforgeItem); NpcUi.ReforgeItem = s; }
                        else if (NpcUi.ReforgeItem == null) { NpcUi.ReforgeItem = s.Copy(1); s.Stack--; }
                        else return true;
                    }
                    else
                    {
                        ItemStack g = NpcUi.GuideItem;
                        NpcUi.GuideItem = s;
                        Set(p, id, g);
                    }
                    play(GrabSound);
                    return true;
            }
            return false;
        }

        internal static bool LeftClick(Player p, int id)
        {
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack slot = Get(inv, id), m = inv.Mouse;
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
            if (id >= PlayerInventory.TotalSlots && Get(inv, id) != null) Get(inv, id).Favorited = false;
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

        /// <summary>
        /// 右键背包里的单件装备直接换上，返回目标格（-1 没换）。杂项装备（钩爪、坐骑、矿车、照明宠物、宠物）先判；
        /// 盔甲按部位；饰品先找冲突的（同种或同为翅膀，该栏不可用则不换）、再找空栏、否则换第一栏。
        /// </summary>
        internal static int SwapEquip(Player p, int id)
        {
            if (id >= PlayerInventory.MainSlots) return -1;
            PlayerInventory inv = PlayerInventory.For(p);
            ItemStack s = Get(inv, id);
            ItemDef d = s?.Def;
            if (d == null || s.Stack != 1) return -1;
            int misc = PlayerInventory.MiscSlotFor(d);
            int target = misc >= 0 ? MiscId(misc) : d.HeadSlot > -1 ? Equip : d.BodySlot > -1 ? Equip + 1 : d.LegSlot > -1 ? Equip + 2 : -1;
            if (target < 0 && d.Accessory)
            {
                int clash = AccessoryClash(inv, d);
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
