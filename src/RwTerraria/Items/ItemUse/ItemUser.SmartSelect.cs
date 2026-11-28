using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 选中格的切换与智能选择（按住时临时换成光标下合适的工具）。
    internal sealed partial class ItemUser
    {
        private enum Strategy { None, Pick }

        private int _selectBase = -1, _selectSet = -1;
        private int _selectBuffered = -1;

        private bool SelectionLocked => _itemAnimation > 0 || _itemTime > 0 || _reuseDelay > 0 || _channel;

        internal bool SelectOverridden => _selectBase >= 0 && _selectSet != _selectBase && PlayerInventory.For(_p).Selected == _selectSet;

        internal int Hotbar => _selectBuffered >= 0 ? _selectBuffered : _selectBase >= 0 ? _selectBase : PlayerInventory.For(_p).Selected;

        internal bool Select(int slot)
        {
            PlayerInventory inv = PlayerInventory.For(_p);
            if (slot == inv.Selected)
            {
                _selectBuffered = -1;
                if (_selectBase >= 0) _selectBase = _selectSet = slot;
                return false;
            }
            _selectBuffered = slot;
            ApplyBufferedSelect(inv);
            return true;
        }

        private void ApplyBufferedSelect(PlayerInventory inv)
        {
            if (SelectionLocked)
            {
                if (inv.Mouse == null) inv.Selected = _selectedAtStart;
                return;
            }
            if (_selectBuffered < 0) return;
            inv.Selected = _selectBuffered;
            _selectBuffered = -1;
            if (_control) _releaseUse = true;
        }

        private void SmartSelect(PlayerInventory inv)
        {
            if (SelectionLocked || inv.Mouse != null) return;
            if (_selectBase >= 0 && inv.Selected != _selectSet) _selectBase = inv.Selected;
            bool held = TerraInput.IsHeld(TerraAction.SmartSelect) && !TerraInput.UiCapturesMouse && !UI.TerraHud.ModalOpen;
            if (!held)
            {
                if (_selectBase >= 0) inv.Selected = _selectBase;
                _selectBase = _selectSet = -1;
                return;
            }
            if (_selectBase < 0) _selectBase = inv.Selected;
            inv.Selected = _selectSet = PickTool(inv, ToolStrategy(inv), _selectBase);
        }

        private Strategy ToolStrategy(PlayerInventory inv)
        {
            int i = Mathf.FloorToInt(_mouse.x / TerraTiles.Tile), j = Mathf.FloorToInt(_mouse.y / TerraTiles.Tile);
            int sx = i, sy = _grid.Height - 1 - j;
            if (sx < 0 || sy < 0 || sx >= _grid.Width || sy >= _grid.Height) return Strategy.None;
            int? pickRange = null;
            for (int k = 0; k < PlayerInventory.MainSlots; k++)
            {
                ItemDef d = inv.Slots[k]?.Def;
                if (d == null) continue;
                if (d.Pick > 0 && pickRange == null) pickRange = d.TileBoost;
            }
            bool chop = _grid.Choppable(sx, sy);
            bool active = chop || _grid.Solid(sx, sy) || _grid.Rope(sx, sy) || Stations.At(_p.room, i, j) != null;
            if (!active) return Strategy.None;
            if (pickRange.HasValue && InReach(i, j, pickRange.Value)) return Strategy.Pick;
            return Strategy.None;
        }

        private static int PickTool(PlayerInventory inv, Strategy st, int current)
        {
            if (st == Strategy.None) return current;
            for (int k = 0; k < PlayerInventory.MainSlots; k++)
            {
                ItemDef d = inv.Slots[k]?.Def;
                if (d != null && d.Pick > 0) return k;
            }
            return current;
        }
    }
}
