using System.Runtime.CompilerServices;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.Items
{
    internal sealed class ItemStack
    {
        internal int Type, Stack;
        internal byte Prefix;

        internal ItemDef Def => Prefixes.Apply(ItemDef.Get(Type), Prefix);
        internal ItemDef Base => ItemDef.Get(Type);

        internal string Texture => Data != null && Base?.Rw != null ? RwItems.Asset(Type, Data) : Def?.Texture ?? "Images/Item_" + Type;

        internal ItemStack(int type, int stack = 1, int prefix = 0) { Type = type; Stack = stack; Prefix = (byte)prefix; }

        internal bool Favorited;

        /// <summary>雨世界实物的存档串（AbstractPhysicalObject.ToString），带状态的实物（珍珠等）才有；同串才算同一种。</summary>
        internal string Data;

        internal ItemStack Copy(int stack) => new ItemStack(Type, stack, Prefix) { Data = Data };

        internal bool SameKind(ItemStack o) => o != null && o.Type == Type && o.Prefix == Prefix && o.Data == Data;

        internal static ItemStack Rolled(int type, int stack = 1) => new ItemStack(type, stack, Prefixes.RollNatural(ItemDef.Get(type)));

        /// <summary>"类型x数量[p前缀][f][~实物存档串的 Base64]"，f 为收藏。</summary>
        internal string Encode() => (Prefix == 0 ? Type + "x" + Stack : Type + "x" + Stack + "p" + Prefix) + (Favorited ? "f" : "")
            + (Data != null ? "~" + System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Data)) : "");

        internal static ItemStack Decode(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            string data = null;
            int tilde = s.IndexOf('~');
            if (tilde >= 0)
            {
                try { data = System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(s.Substring(tilde + 1))); }
                catch (System.FormatException) { }
                s = s.Substring(0, tilde);
                if (s.Length == 0) return null;
            }
            bool fav = s[s.Length - 1] == 'f';
            if (fav) s = s.Substring(0, s.Length - 1);
            int x = s.IndexOf('x'), p = s.IndexOf('p');
            if (x <= 0 || !int.TryParse(s.Substring(0, x), out int type)) return null;
            string count = p > x ? s.Substring(x + 1, p - x - 1) : s.Substring(x + 1);
            if (!int.TryParse(count, out int stack)) return null;
            int prefix = 0;
            if (p > x) int.TryParse(s.Substring(p + 1), out prefix);
            var r = new ItemStack(type, stack);
            // 认不出的物品前缀原样保留
            if (r.Base == null ? prefix > 0 && prefix < 256 : Prefixes.Valid(r.Base, prefix)) r.Prefix = (byte)prefix;
            r.Favorited = fav;
            r.Data = data;
            return r;
        }
    }

    // 泰拉布局：0-49（0-9 快捷栏），钱币 50-53，弹药 54-57；盔甲、饰品、杂项装备另存。空槽为 null。
    internal sealed class PlayerInventory
    {
        internal const int MainSlots = 50, TotalSlots = 58, HotbarSlots = 10;
        internal const int AccessorySlots = 7, ArmorSlots = 3;
        internal const int MiscPet = 0, MiscLight = 1, MiscCart = 2, MiscMount = 3, MiscHook = 4, MiscSlots = 5;

        // 按 AbstractCreature 存：玩家重新实体化也不丢
        private static readonly ConditionalWeakTable<AbstractCreature, PlayerInventory> Table = new ConditionalWeakTable<AbstractCreature, PlayerInventory>();

        // 联机时别人化身的背包只装着同步来的装备
        internal static PlayerInventory For(Player p) => Table.GetValue(p.abstractCreature, x => Online.OnlineModule.IsMine(x) ? FromCharacter() : Empty());

        internal static bool TryGet(AbstractCreature ac, out PlayerInventory inv) => Table.TryGetValue(ac, out inv);

        private static PlayerInventory FromCharacter()
        {
            Saves.CharacterData c = Saves.CharacterStore.Current;
            PlayerInventory inv = c.Inventory != null ? InventorySave.Decode(c.Inventory) : new PlayerInventory();
            // 迁移时没放下的退款，有空位就补上（随下次角色写盘落地）
            if (c.PendingCoins > 0 && Npcs.Coins.Earn(inv, c.PendingCoins)) c.PendingCoins = 0;
            return inv;
        }

        internal readonly ItemStack[] Slots = new ItemStack[TotalSlots];
        internal readonly ItemStack[] Accessories = new ItemStack[AccessorySlots];
        internal readonly ItemStack[] Armor = new ItemStack[ArmorSlots];
        internal readonly ItemStack[] Misc = new ItemStack[MiscSlots];
        internal ItemStack Hook { get => Misc[MiscHook]; set => Misc[MiscHook] = value; }
        internal ItemStack MountItem => Misc[MiscMount];
        internal ItemStack Mouse;
        internal ItemStack Trash;
        internal int Selected;
        internal bool Open;

        internal ItemStack Held => Mouse ?? Slots[Selected];

        internal static void Forget(Player p) => Table.Remove(p.abstractCreature);

        internal static PlayerInventory Empty() => new PlayerInventory(false);

        private PlayerInventory(bool kit = true)
        {
            if (!kit) return;
            Slots[0] = new ItemStack(Kit[0]);
            Slots[1] = new ItemStack(Kit[1]);
            Slots[2] = new ItemStack(Kit[2]);
            Slots[3] = new ItemStack(Kit[3]);
            Slots[54] = new ItemStack(Kit[4], 100);
            Accessories[0] = new ItemStack(Kit[5]);
            Accessories[1] = new ItemStack(Kit[6]);
            Slots[4] = new ItemStack(Kit[7], 100);
            Hook = new ItemStack(Kit[8]);
            for (int i = 0; i < ArmorSlots; i++) Armor[i] = new ItemStack(Kit[9 + i]);
        }

        internal static readonly int[] Kit = { 3507, 3509, 3506, 39, 40, 187, 953, 9, 84, 90, 81, 77 };

        internal int Add(int type, int stack) => Add(new ItemStack(type, stack));

        internal bool HasInMain(int type)
        {
            for (int i = 0; i < TotalSlots; i++)
                if (Slots[i] != null && Slots[i].Type == type && Slots[i].Stack > 0) return true;
            return false;
        }

        internal int Add(ItemStack item)
        {
            ItemSources.Check(item.Type, "inventory add");
            ItemStack r = item.Copy(item.Stack);
            r.Favorited = item.Favorited;
            bool coin = IsCoin(r.Type);
            ItemDef def = r.Base;
            int emptyEnd = coin ? 54 : MainSlots;
            if (FitsAmmoSlot(def) && FillAmmo(r)) return 0;
            for (int i = coin ? -4 : 0; i < MainSlots; i++)
                if (FillOccupied(r, i < 0 ? 54 + i : i)) return 0;
            if (!coin && def != null && def.UseStyle != 0)
                for (int i = 0; i < HotbarSlots; i++)
                    if (FillEmpty(r, i)) return 0;
            if (r.Favorited)
            {
                for (int i = 0; i < emptyEnd; i++)
                    if (FillEmpty(r, i)) return 0;
            }
            else
                for (int i = emptyEnd - 1; i >= 0; i--)
                    if (FillEmpty(r, i)) return 0;
            return r.Stack;
        }

        internal static bool IsCoin(int type) => type >= 71 && type <= 74;

        internal static int MaxStack(ItemStack s) => s.Base?.MaxStack ?? 9999;

        internal static bool FitsAmmoSlot(ItemDef d) => d != null && (d.Ammo > 0 || d.Bait > 0) && !d.NotAmmo;

        internal static bool CanFillEmptyAmmoSlot(ItemDef d)
        {
            if (d == null || d.Bait > 0) return false;
            switch (d.Type)
            {
                case 75: case 23: return false;
            }
            return !d.NotAmmo;
        }

        internal static bool IsMountItem(ItemDef d) => d != null && d.MountType >= 0 && !IsCartItem(d);

        internal static bool IsCartItem(ItemDef d) => d != null && d.MountType >= 0 && (PlayerSys.MountDef.Get(d.MountType)?.Cart ?? false);

        internal static bool MiscFits(int k, ItemDef d)
        {
            if (d == null) return false;
            EquipData.BuffDef b = d.BuffType > 0 ? EquipData.Buff(d.BuffType) : null;
            switch (k)
            {
                case MiscPet: return b != null && b.VanityPet && !b.LightPet;
                case MiscLight: return b != null && b.LightPet;
                case MiscCart: return IsCartItem(d);
                case MiscMount: return IsMountItem(d);
                case MiscHook: return Projectiles.GrappleSpec.IsHook(d);
            }
            return false;
        }

        internal static int MiscSlotFor(ItemDef d)
        {
            if (d == null) return -1;
            if (Projectiles.GrappleSpec.IsHook(d)) return MiscHook;
            if (d.MountType >= 0) return IsCartItem(d) ? MiscCart : MiscMount;
            EquipData.BuffDef b = d.BuffType > 0 ? EquipData.Buff(d.BuffType) : null;
            if (b != null && b.LightPet) return MiscLight;
            if (b != null && b.VanityPet) return MiscPet;
            return -1;
        }

        internal static bool OnlyNeedOne(ItemDef d)
        {
            if (d == null || d.Consumable) return false;
            if (d.UseStyle != 0) return true;
            return d.HeadSlot != -1 || d.BodySlot != -1 || d.LegSlot != -1 || d.Accessory || MiscSlotFor(d) >= 0;
        }

        private bool FillAmmo(ItemStack r)
        {
            for (int i = 54; i < TotalSlots; i++)
                if (FillOccupied(r, i)) return true;
            if (!CanFillEmptyAmmoSlot(r.Base)) return false;
            for (int i = 54; i < TotalSlots; i++)
                if (FillEmpty(r, i)) return true;
            return false;
        }

        private bool FillOccupied(ItemStack r, int i)
        {
            ItemStack s = Slots[i];
            if (s == null || s.Stack >= MaxStack(s) || !s.SameKind(r) || (s.Favorited && OnlyNeedOne(s.Base))) return false;
            int n = System.Math.Min(r.Stack, MaxStack(s) - s.Stack);
            s.Stack += n;
            r.Stack -= n;
            DoCoins(i);
            return r.Stack <= 0;
        }

        // 超过上限的整组拆开放（泰拉假定拾取物不超上限）
        private bool FillEmpty(ItemStack r, int i)
        {
            if (Slots[i] != null) return false;
            int n = System.Math.Min(r.Stack, MaxStack(r));
            Slots[i] = r.Copy(n);
            Slots[i].Favorited = r.Favorited;
            r.Stack -= n;
            DoCoins(i);
            return r.Stack <= 0;
        }

        internal void DoCoins(int i)
        {
            ItemStack s = Slots[i];
            if (s == null || s.Stack != 100 || s.Type < 71 || s.Type > 73) return;
            Slots[i] = new ItemStack(s.Type + 1);
            for (int j = 0; j < 54; j++)
            {
                ItemStack o = Slots[j];
                if (j == i || o == null || Slots[i] == null || o.Type != Slots[i].Type || o.Stack >= MaxStack(o)) continue;
                o.Stack++;
                Slots[i] = null;
                DoCoins(j);
            }
        }

        internal void ConsumeHeld()
        {
            ItemStack s = Held;
            if (s == null || --s.Stack > 0) return;
            if (Mouse == s) Mouse = null; else Slots[Selected] = null;
        }
    }
}
