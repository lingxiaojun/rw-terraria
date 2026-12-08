using System.Collections.Generic;
using System.Linq;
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
        /// <summary>刚从地上捡进空格，光标扫过前底框闪烁，不存档。</summary>
        internal bool New;

        /// <summary>雨世界实物的存档串，同串才算同一种。</summary>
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
            if (r.Base == null ? prefix > 0 && prefix < 256 : Prefixes.Valid(r.Base, prefix)) r.Prefix = (byte)prefix;
            r.Favorited = fav;
            r.Data = data;
            return r;
        }
    }

    // 背包布局：0-49（0-9 快捷栏），钱币 50-53，弹药 54-57。
    internal sealed class PlayerInventory
    {
        internal const int MainSlots = 50, TotalSlots = 58, HotbarSlots = 10;
        /// <summary>最后一格为大师栏。</summary>
        internal const int AccessorySlots = 6, ArmorSlots = 3;
        internal const int MiscPet = 0, MiscLight = 1, MiscHook = 4, MiscSlots = 5;

        // 按 AbstractCreature 存：玩家重新实体化也不丢
        private static readonly GameTable<AbstractCreature, PlayerInventory> Table = new GameTable<AbstractCreature, PlayerInventory>();

        internal static PlayerInventory For(Player p) => Table.GetValue(p.abstractCreature, x => Online.OnlineModule.IsMine(x) ? FromCharacter() : Empty());

        internal static bool TryGet(AbstractCreature ac, out PlayerInventory inv) => Table.TryGetValue(ac, out inv);

        private static PlayerInventory FromCharacter()
        {
            Saves.CharacterData c = Saves.CharacterStore.Current;
            PlayerInventory inv = c.Inventory != null ? InventorySave.Decode(c.Inventory) : new PlayerInventory();
            if (c.PendingCoins > 0 && Npcs.Coins.Earn(inv, c.PendingCoins)) c.PendingCoins = 0;
            return inv;
        }

        internal readonly ItemStack[] Slots = new ItemStack[TotalSlots];
        internal readonly ItemStack[] Accessories = new ItemStack[AccessorySlots];
        internal readonly ItemStack[] Armor = new ItemStack[ArmorSlots];
        internal readonly ItemStack[] VanityArmor = new ItemStack[ArmorSlots];
        internal readonly ItemStack[] VanityAccessories = new ItemStack[AccessorySlots];
        internal readonly ItemStack[] Misc = new ItemStack[MiscSlots];
        internal readonly ItemStack[] Bank = new ItemStack[Chests.Slots], Safe = new ItemStack[Chests.Slots];
        internal ItemStack Hook { get => Misc[MiscHook]; set => Misc[MiscHook] = value; }
        internal ItemStack Mouse;
        internal ItemStack Trash;
        internal int Selected;
        internal bool Open;
        internal bool HotbarLocked;
        internal bool BlockReplaceOff;
        internal bool RulerOn;
        internal readonly bool[] HideMisc = new bool[2];
        internal readonly bool[] HideAccessory = new bool[AccessorySlots];

        internal const int Loadouts = 3;
        internal int Loadout;
        /// <summary>各套配装；当前那套的东西在上面的装备栏里，这里那格空着。</summary>
        internal readonly Outfit[] Outfits = { new Outfit(), new Outfit(), new Outfit() };

        internal sealed class Outfit
        {
            internal readonly ItemStack[] Armor = new ItemStack[ArmorSlots], Accessories = new ItemStack[AccessorySlots];
            internal readonly ItemStack[] VanityArmor = new ItemStack[ArmorSlots], VanityAccessories = new ItemStack[AccessorySlots];
            internal readonly bool[] HideAccessory = new bool[AccessorySlots];

            internal IEnumerable<ItemStack> All => Armor.Concat(Accessories).Concat(VanityArmor).Concat(VanityAccessories);

            internal bool Empty => All.All(s => s == null) && !HideAccessory.Any(h => h);

            internal void Swap(PlayerInventory inv)
            {
                void Each<T>(T[] a, T[] b) { for (int i = 0; i < a.Length; i++) { T t = a[i]; a[i] = b[i]; b[i] = t; } }
                Each(Armor, inv.Armor);
                Each(Accessories, inv.Accessories);
                Each(VanityArmor, inv.VanityArmor);
                Each(VanityAccessories, inv.VanityAccessories);
                Each(HideAccessory, inv.HideAccessory);
            }
        }

        internal void SwitchLoadout(int k)
        {
            Outfits[Loadout].Swap(this);
            Outfits[k].Swap(this);
            Loadout = k;
        }

        internal ItemStack Held => Mouse ?? Slots[Selected];

        internal ItemStack LookArmor(int k) => VanityArmor[k] ?? Armor[k];

        internal static void Forget(Player p) => Table.Remove(p.abstractCreature);

        internal static PlayerInventory Empty() => new PlayerInventory(false);

        private PlayerInventory(bool kit = true)
        {
            if (!kit) return;
            for (int i = 0; i < 3; i++) Slots[i] = new ItemStack(Kit[i]);
            for (int k = 0; k < ArmorSlots; k++) Armor[k] = new ItemStack(Kit[3 + k]);
            Hook = new ItemStack(Kit[6]);
        }

        internal static readonly int[] Kit = { 4, 1, 7, 90, 81, 77, 84 };

        internal int Add(int type, int stack) => Add(new ItemStack(type, stack));

        internal bool HasInMain(int type)
        {
            for (int i = 0; i < TotalSlots; i++)
                if (Slots[i] != null && Slots[i].Type == type && Slots[i].Stack > 0) return true;
            return false;
        }

        internal int Add(ItemStack item)
        {
            if (item.Type == RwItems.Rock) item = new ItemStack(BuildingItems.Masonry, item.Stack);
            ItemSources.Check(item.Type, "inventory add");
            ItemStack r = item.Copy(item.Stack);
            r.Favorited = item.Favorited;
            r.New = item.New;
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

        internal bool HasRoom(ItemStack s)
        {
            int end = IsCoin(s.Type) ? 54 : MainSlots;
            bool ammo = FitsAmmoSlot(s.Base) && CanFillEmptyAmmoSlot(s.Base);
            for (int i = 0; i < TotalSlots; i++)
            {
                ItemStack o = Slots[i];
                if (o == null ? i < end || i >= 54 && ammo : o.SameKind(s) && o.Stack < MaxStack(o)) return true;
            }
            return false;
        }

        internal static bool IsCoin(int type) => type >= 71 && type <= 74;

        internal static int MaxStack(ItemStack s) => s.Type == RwItems.DataPearl && s.Data != null ? 1 : s.Base?.MaxStack ?? 9999;

        internal static bool FitsAmmoSlot(ItemDef d) =>
            d != null && (d.Ammo > 0 || d.Bait > 0) && !d.NotAmmo;

        internal static bool CanFillEmptyAmmoSlot(ItemDef d)
        {
            if (d == null || d.Bait > 0) return false;
            switch (d.Type)
            {
                case 353: case 849: case 169: case 75: case 23: case 408: case 370: case 1246: return false;
            }
            return !d.NotAmmo;
        }

        internal static bool MiscFits(int k, ItemDef d)
        {
            if (d == null) return false;
            EquipData.BuffDef b = d.BuffType > 0 ? EquipData.Buff(d.BuffType) : null;
            switch (k)
            {
                case MiscPet: return b != null && b.VanityPet && !b.LightPet;
                case MiscLight: return b != null && b.LightPet;
                case MiscHook: return Projectiles.GrappleSpec.IsHook(d);
            }
            return false;
        }

        internal static int MiscSlotFor(ItemDef d)
        {
            if (d == null) return -1;
            if (Projectiles.GrappleSpec.IsHook(d)) return MiscHook;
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

        private bool FillEmpty(ItemStack r, int i)
        {
            if (Slots[i] != null) return false;
            int n = System.Math.Min(r.Stack, MaxStack(r));
            Slots[i] = r.Copy(n);
            Slots[i].Favorited = r.Favorited;
            Slots[i].New = r.New;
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
