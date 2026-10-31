using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 按住智能选择键且光标不在界面上时，按光标下的格临时选中合适的工具，松开回到原来的选择。
    // 只在不使用物品时换。
    internal sealed partial class ItemUser
    {
        private static readonly HashSet<int> Torches = new HashSet<int> { 8, 427, 433, 429, 430, 428, 431, 432, 4388 };
        private static readonly HashSet<int> Glowsticks = new HashSet<int> { 282, 286 };

        private enum Strategy { Torch, Axe, Pick, Wet, Far }

        // 换之前的选择与本功能选中的格；-1 为未接管
        private int _selectBase = -1, _selectSet = -1;

        private void SmartSelect(PlayerInventory inv)
        {
            if (_itemAnimation > 0 || _itemTime > 0 || inv.Mouse != null) return;
            if (_selectBase >= 0 && inv.Selected != _selectSet) _selectBase = inv.Selected;
            bool held = TerraInput.IsHeld(TerraAction.SmartSelect) && !TerraInput.UiCapturesMouse && !UI.TerraHud.ModalOpen;
            if (!held)
            {
                if (_selectBase >= 0) inv.Selected = _selectBase;
                _selectBase = _selectSet = -1;
                return;
            }
            if (_selectBase < 0) _selectBase = inv.Selected;
            Strategy st = ToolStrategy(inv, out bool wetTile);
            if (st == Strategy.Torch || st == Strategy.Wet)
            {
                float dx = Mathf.Abs(_mouse.x - (_pos.x + TerraScale.PlayerW / 2f)), dy = Mathf.Abs(_mouse.y - (_pos.y + TerraScale.PlayerH / 2f)) * 1.3f;
                if (Mathf.Sqrt(dx * dx + dy * dy) > 200f) st = Strategy.Far;
            }
            inv.Selected = _selectSet = PickTool(inv, st, wetTile, _selectBase);
        }

        private Strategy ToolStrategy(PlayerInventory inv, out bool wetTile)
        {
            int i = Mathf.FloorToInt(_mouse.x / 16f), j = Mathf.FloorToInt(_mouse.y / 16f);
            int sx = i, sy = _grid.Height - 1 - j;
            bool wet = PlayerStats.Of(_p).Wet;
            wetTile = false;
            if (sx < 0 || sy < 0 || sx >= _grid.Width || sy >= _grid.Height) return wet ? Strategy.Wet : Strategy.Torch;
            Vector2 c = ToRoom(new Vector2(i * 16f + 8f, j * 16f + 8f));
            wetTile = _p.room.water && _p.room.FloatWaterLevel(c) > c.y;
            int? pickRange = null, axeRange = null;
            for (int k = 0; k < PlayerInventory.MainSlots; k++)
            {
                ItemDef d = inv.Slots[k]?.Def;
                if (d == null) continue;
                if (d.Pick > 0 && pickRange == null) pickRange = d.TileBoost;
                if (d.Axe > 0 && axeRange == null) axeRange = d.TileBoost;
            }
            bool chop = _grid.Choppable(sx, sy);
            bool active = chop || _grid.Solid(sx, sy) || _grid.Rope(sx, sy) || Stations.At(_p.room, i, j) != null;
            if (active)
            {
                if (chop && axeRange.HasValue && InReach(i, j, axeRange.Value)) return Strategy.Axe;
                if (pickRange.HasValue && InReach(i, j, pickRange.Value)) return Strategy.Pick;
            }
            else if (wetTile && wet) return Strategy.Wet;
            return wet ? Strategy.Wet : Strategy.Torch;
        }

        private static int PickTool(PlayerInventory inv, Strategy st, bool wetTile, int current)
        {
            int result = current;
            int currentType = inv.Slots[current]?.Type ?? 0;
            for (int k = 0; k < PlayerInventory.MainSlots; k++)
            {
                ItemStack s = inv.Slots[k];
                if (s == null) continue;
                int type = s.Type;
                ItemDef d = s.Def;
                switch (st)
                {
                    case Strategy.Torch:
                        if (Torches.Contains(type)) return k;
                        if (Glowsticks.Contains(type)) result = k;
                        continue;
                    case Strategy.Axe:
                        if ((d?.Axe ?? 0) > 0) return k;
                        continue;
                    case Strategy.Pick:
                        if ((d?.Pick ?? 0) > 0) return k;
                        continue;
                    case Strategy.Wet:
                        if (!Glowsticks.Contains(type) && Torches.Contains(type))
                        {
                            if (!Torches.Contains(currentType)) result = k;
                            continue;
                        }
                        if (Glowsticks.Contains(type) && wetTile) return k;
                        continue;
                    case Strategy.Far:
                        if (Torches.Contains(type))
                        {
                            if (!Torches.Contains(currentType)) result = k;
                            continue;
                        }
                        if (Glowsticks.Contains(type)) return k;
                        continue;
                }
            }
            return result;
        }
    }
}
