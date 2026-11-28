using System.Collections.Generic;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;

namespace RwTerraria.PlayerSys
{
    internal static class ArmorSets
    {
        private static Dictionary<(string, string), HashSet<int>> _flags;
        private static Dictionary<(string, string), Dictionary<int, int>> _maps;

        internal static bool Has(string kind, string set, int id) => id > 0 && Load().TryGetValue((kind, set), out HashSet<int> s) && s.Contains(Items.RwItems.ArmorBase(id));

        internal static int Map(string kind, string set, int id)
        {
            Load();
            return id > 0 && _maps.TryGetValue((kind, set), out Dictionary<int, int> m) && m.TryGetValue(Items.RwItems.ArmorBase(id), out int v) ? v : -1;
        }

        private static Dictionary<(string, string), HashSet<int>> Load()
        {
            if (_flags != null) return _flags;
            _flags = new Dictionary<(string, string), HashSet<int>>();
            _maps = new Dictionary<(string, string), Dictionary<int, int>>();
            Dictionary<string, object> root = VanillaData.Dict("armorSets");
            if (root == null) return _flags;
            foreach (KeyValuePair<string, object> kind in root)
            {
                if (!(kind.Value is Dictionary<string, object> sets)) continue;
                foreach (KeyValuePair<string, object> set in sets)
                {
                    var key = (kind.Key, set.Key);
                    if (set.Value is List<object>)
                        _flags[key] = new HashSet<int>(VanillaData.Ints(set.Value));
                    else if (set.Value is Dictionary<string, object> map)
                    {
                        var m = new Dictionary<int, int>();
                        foreach (KeyValuePair<string, object> e in map) m[int.Parse(e.Key)] = System.Convert.ToInt32(e.Value);
                        _maps[key] = m;
                    }
                }
            }
            return _flags;
        }
    }

    internal struct AccessoryLook
    {
        internal int Wings, Balloon, BalloonFront, Shoe, Back, Backpack, Tail, Front, HandOn, HandOff, Shield, Waist;
        internal bool Antennae;
        internal int Cheek;

        internal static AccessoryLook None => new AccessoryLook
        {
            Balloon = -1, BalloonFront = -1, Shoe = -1, Back = -1, Backpack = -1, Tail = -1, Front = -1, HandOn = -1, HandOff = -1,
            Shield = -1, Waist = -1,
        };

        internal static AccessoryLook From(global::Player p, ArmorLook armor, bool backArmUsed, int heldType)
        {
            AccessoryLook a = None;
            PlayerInventory inv = PlayerInventory.For(p);
            bool raised = Combat.PlayerShield.For(p).Raised;
            for (int i = 0; i < inv.Accessories.Length; i++)
            {
                ItemDef d = inv.Accessories[i]?.Def;
                if (d == null || !PlayerStats.AccessorySlotUsable(p, i)) continue;
                if (raised && a.Shield == -1 && d.ShieldSlot > 0) a.Shield = d.ShieldSlot;
                if (inv.HideAccessory[i])
                {
                    if (d.WingSlot > 0 && HiddenWingsOut(p)) a.Wings = d.WingSlot;
                    continue;
                }
                if (Incompatible(d, armor, backArmUsed, heldType)) continue;
                a.Apply(d);
            }
            for (int i = 0; i < inv.VanityAccessories.Length; i++)
            {
                ItemDef d = inv.VanityAccessories[i]?.Def;
                if (d != null && PlayerStats.AccessorySlotUsable(p, i) && !Incompatible(d, armor, backArmUsed, heldType)) a.Apply(d);
            }
            a.ApplyArmor(armor);
            if (TerraPlayerState.For(p).Pose == TerraPose.Sit) a.Back = -1;
            return a;
        }

        internal static AccessoryLook Preview(ArmorLook armor, IEnumerable<ItemDef> accessories)
        {
            AccessoryLook a = None;
            foreach (ItemDef d in accessories)
                if (d != null && !Incompatible(d, armor, false, 0)) a.Apply(d);
            a.ApplyArmor(armor);
            return a;
        }

        internal static int VisibleWings(global::Player p)
        {
            int w = 0;
            if (TerraBody.Of(p)?.Crawling == true) return 0;
            PlayerInventory inv = PlayerInventory.For(p);
            foreach (ItemStack[] accs in new[] { inv.Accessories, inv.VanityAccessories })
                for (int i = 0; i < accs.Length; i++)
                {
                    ItemDef d = accs[i]?.Def;
                    if (d != null && d.WingSlot > 0 && PlayerStats.AccessorySlotUsable(p, i) && (accs != inv.Accessories || !inv.HideAccessory[i] || HiddenWingsOut(p))) w = d.WingSlot;
                }
            return w;
        }

        private static bool HiddenWingsOut(global::Player p) =>
            Riding.Of(p) == null && (TerraBody.Of(p) is TerraBody b ? b.Velocity.y != 0f : !TerraPlayerState.For(p).Grounded);

        private static bool Incompatible(ItemDef d, ArmorLook armor, bool backArmUsed, int heldType)
        {
            if (d.ShieldSlot > 0 && (backArmUsed || IsFood(heldType))) return true;
            return armor.Legs > 0 && ArmorSets.Has("Legs", "IncompatibleWithFrogLeg", armor.Legs) && d.ShoeSlot == 15;
        }

        private static bool IsFood(int type)
        {
            ItemDef d = type > 0 ? ItemDef.Get(type) : null;
            return d != null && d.BuffType > 0 && (EquipData.Buff(d.BuffType)?.IsWellFed ?? false);
        }

        private void Apply(ItemDef d)
        {
            if (d.HandOnSlot > 0) HandOn = d.HandOnSlot;
            if (d.HandOffSlot > 0) HandOff = d.HandOffSlot;
            if (d.BackSlot > 0)
            {
                if (ArmorSets.Has("Back", "DrawInBackpackLayer", d.BackSlot)) Backpack = d.BackSlot;
                else if (ArmorSets.Has("Back", "DrawInTailLayer", d.BackSlot)) Tail = d.BackSlot;
                else
                {
                    Back = d.BackSlot;
                    Front = -1;
                }
            }
            if (d.FrontSlot > 0) Front = d.FrontSlot;
            if (d.ShoeSlot > 0) Shoe = d.ShoeSlot;
            if (d.WaistSlot > 0) Waist = d.WaistSlot;
            if (d.ShieldSlot > 0) Shield = d.ShieldSlot;
            if (d.Type == Items.RwItems.LizardAntennae) Antennae = true;
            if (d.Type == Items.RwItems.LizardWhiskers || d.Type == Items.RwItems.LizardGills) Cheek = d.Type;
            if (d.BalloonSlot > 0)
            {
                if (ArmorSets.Has("Balloon", "DrawInFrontOfBackArmLayer", d.BalloonSlot)) BalloonFront = d.BalloonSlot;
                else Balloon = d.BalloonSlot;
            }
            if (d.WingSlot > 0) Wings = d.WingSlot;
        }

        private void ApplyArmor(ArmorLook armor)
        {
            int body = armor.Body;
            if (ArmorSets.Has("Body", "DisableHandOnAndOffAccDraw", body))
            {
                HandOn = 0;
                HandOff = 0;
            }
            if (Waist > 0 && ArmorSets.Has("Body", "DisableBeltAccDraw", body) && ArmorSets.Has("Waist", "IsABelt", Waist)) Waist = 0;
            if (body <= 0) return;
            int cape = ArmorSets.Map("Body", armor.Female ? "IncludedCapeBackFemale" : "IncludedCapeBack", body);
            if (cape > 0)
            {
                if (ArmorSets.Has("Back", "DrawInBackpackLayer", cape)) Backpack = cape;
                else if (ArmorSets.Has("Back", "DrawInTailLayer", cape)) Tail = cape;
                else if (Back == -1) Back = cape;
            }
            int front = ArmorSets.Map("Body", "IncludedCapeFront", body);
            if (front > 0 && Front == -1) Front = front;
        }
    }
}
