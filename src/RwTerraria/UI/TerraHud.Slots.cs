using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.UI
{
    internal sealed partial class TerraHud
    {
        private void HotbarRect(int i, out float x, out float y, out float scale)
        {
            x = 20f;
            for (int k = 0; k < i; k++) x += (int)(SlotPx * _hotbarScale[k]) + 4;
            scale = _hotbarScale[i];
            y = (int)(20f + 22f * (1f - scale));
        }

        private bool SlotRect(int id, out float x, out float y, out float scale)
        {
            scale = InvScale;
            x = y = 0f;
            if (id < PlayerInventory.MainSlots)
            {
                x = (int)(20f + id % 10 * 56 * InvScale);
                y = (int)(20f + id / 10 * 56 * InvScale);
            }
            else if (id < PlayerInventory.TotalSlots)
            {
                int k = (id - PlayerInventory.MainSlots) % 4;
                x = id < 54 ? 497f : 534f;
                y = (int)(85f + k * 56 * SmallScale + 20f);
                scale = SmallScale;
            }
            else if (id == Trash)
            {
                bool shop = ChestOrShopOpen;
                x = shop ? 453f : 448f;
                y = shop ? 426f : 258f;
                if (shop) scale = 0.755f;
            }
            else if (id == InventorySlots.Guide)
            {
                if (UI.NpcUi.Talk == null || UI.NpcUi.Mode != UI.TalkMode.Craft) return false;
                Vector2 g = CraftingWindow.Visible ? CraftingWindow.GuideSlotAt : new Vector2(73f, 331f + Ui.AdjY);
                x = g.x;
                y = g.y;
            }
            else if (id == InventorySlots.Reforge)
            {
                if (UI.NpcUi.Talk == null || UI.NpcUi.Mode != UI.TalkMode.Reforge) return false;
                x = 50f;
                y = 270f;
            }
            else if (InventorySlots.ChestIndex(id) is int c && c >= 0)
            {
                if (!ChestShown) return false;
                x = (int)(73f + c % 10 * 56 * ChestScale);
                y = (int)(258f + c / 10 * 56 * ChestScale);
                scale = ChestScale;
            }
            else if (InventorySlots.MiscIndex(id) >= 0)
            {
                if (!ShowMisc || EquipHidden) return false;
                x = Ui.W - 92f;
                y = Ui.EquipTop + InventorySlots.MiscIndex(id) * 47;
            }
            else if (id >= Equip && id < Equip + EquipCount && !EquipHidden && !ShowMisc)
            {
                if (AccIndex(id) >= 0 && !InventorySlots.AccessoryShown(_player, AccIndex(id))) return false;
                int k = id - Equip;
                x = Ui.W - 64f - 28f;
                y = EquipRowY(k);
            }
            else if (InventorySlots.VanityIndex(id) is int v && v >= 0 && !EquipHidden && !ShowMisc)
            {
                if (v >= ArmorCount && !InventorySlots.AccessoryShown(_player, v - ArmorCount)) return false;
                x = Ui.W - 64f - 28f - 47f;
                y = EquipRowY(v);
            }
            else return false;
            return true;
        }

        internal Vector2? SlotCenter(int id) => SlotRect(id, out float x, out float y, out float s) ? new Vector2(x + SlotPx * s / 2f, y + SlotPx * s / 2f) : (Vector2?)null;

        private int HoverSlot(Vector2 m)
        {
            if (!Inv.Open)
            {
                if (Inv.HotbarLocked || TerraInput.IsHeld(TerraAction.SmartSelect) || ItemUser.For(_player).Channel) return -1;
                for (int i = 0; i < 10; i++)
                {
                    HotbarRect(i, out float x, out float y, out float s);
                    if (Ui.In(m, x, y, SlotPx * s, SlotPx * s)) return i;
                }
                return -1;
            }
            for (int id = 0; id < InventorySlots.ChestEnd; id++)
                if (SlotRect(id, out float x, out float y, out float s) && Ui.In(m, x, y, SlotPx * s, SlotPx * s)) return id;
            return -1;
        }

        internal static bool OnlyHotbarHovered => Current != null && Current.HotbarHoverOnly();

        internal static bool SlotHovered => Current != null && Current.Inv.Open && Current.HoverSlot(MouseT()) >= 0;

        private bool HotbarHoverOnly()
        {
            Vector2 m = MouseT();
            return !Inv.Open && !ModalOpen && !OthersCapture() && HoverSlot(m) >= 0 && !OverUi(m, -1);
        }

        private static Vector2 MiscIconPos => new Vector2(Ui.W - 80f, Ui.EquipTop - 32f);

        private static float EquipRowY(int k) => (int)(Ui.EquipTop + k * 56 * InvScale) + (k >= ArmorCount ? 4 : 0);

        private bool OverUi(Vector2 m, int hover) =>
            hover >= 0 || TickHover(m) >= 0 || LoadoutHover(m) >= 0 || (Inv.Open && Ui.In(m, MiscIconPos.x, MiscIconPos.y, 40f, 40f)) || (Inv.Open && m.x > 20f && m.x < (int)(20f + 560f * InvScale) && m.y > 20f && m.y < (int)(20f + 280f * InvScale))
            || (Inv.Open && SortShown && (SortHit(m) || StackHit(m))) || ChestHovered(m) || LockHovered(m) || ReplaceHovered(m) || RulerToggleHovered(m) || _minimap.CapturesMouse || _info.CapturesMouse || _mapIconHover >= 0 || _settingsHover;

        private static Vector2 MouseT()
        {
            Vector2 f = TerraInput.MouseScreen;
            return new Vector2(f.x, Ui.H - f.y);
        }

        private ItemStack Get(int id) => InventorySlots.Get(Inv, id);

        internal Recipe CraftFocus => _craft.FocusRecipe;

        private static int AccIndex(int id) => InventorySlots.AccIndex(id);

        private void SlotInput(int id, bool leftClick, bool rightClick, bool rightHeld)
        {
            PlayerInventory inv = Inv;
            ItemUser use = ItemUser.For(_player);
            if (Get(id) is ItemStack hovered) hovered.New = false;
            if (leftClick)
            {
                if (InventorySlots.DoAlt(_player, id, _alt, s => Audio.TerraSound.PlayUi(s))) return;
                if (use.ItemAnimation != 0 || use.ItemTime != 0) return;
                bool trashing = id == InventorySlots.Trash && inv.Mouse != null;
                if (InventorySlots.LeftClick(_player, id))
                {
                    if (trashing) Audio.TerraSound.PlayUi(Audio.TerraSoundID.TrashItem);
                    Audio.TerraSound.PlayUi(Audio.TerraSoundID.Grab);
                }
            }
            if (!rightHeld || id == InventorySlots.Trash || use.ItemAnimation > 0) return;
            if (InventorySlots.VanityIndex(id) >= 0 && !(inv.Mouse != null && inv.Mouse.SameKind(Get(id))))
            {
                if (rightClick && InventorySlots.SwapVanity(_player, id)) Audio.TerraSound.PlayUi(Audio.TerraSoundID.Grab);
                return;
            }
            ItemStack s = Get(id);
            if (s == null) return;
            if (inv.Mouse == null || !inv.Mouse.SameKind(s))
            {
                if (id < PlayerInventory.MainSlots && PlayerSys.Whistles.Is(s.Type))
                {
                    if (!rightClick) return;
                    PlayerSys.Whistles.Cycle(s);
                    Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                    return;
                }
                if (id < PlayerInventory.MainSlots && Fishing.Crates.IsCrate(s.Type))
                {
                    if (rightClick) Fishing.Crates.TryOpen(_player, id);
                    return;
                }
                if ((id < PlayerInventory.MainSlots || InventorySlots.ChestIndex(id) >= 0) && s.Stack == 1 && CanBeEquipped(s.Def))
                {
                    if (!rightClick) return;
                    int to = InventorySlots.SwapEquip(_player, id);
                    if (to < 0) return;
                    MiscPage = InventorySlots.MiscIndex(to) >= 0;
                    UI.NpcUi.HousingPage = false;
                    Audio.TerraSound.PlayUi(Audio.TerraSoundID.Grab);
                    return;
                }
            }
            if (!StackSplit.Ready) return;
            for (int i = 0; i < StackSplit.SuperFast + 1; i++)
                if (InventorySlots.TakeOne(_player, id))
                {
                    Audio.TerraSound.PlayUi(Audio.TerraSoundID.MenuTick);
                    StackSplit.Refresh();
                }
        }

        private static bool CanBeEquipped(ItemDef d) =>
            d != null && (d.HeadSlot >= 0 || d.BodySlot >= 0 || d.LegSlot >= 0 || d.Accessory || PlayerInventory.MiscSlotFor(d) >= 0);
    }
}
