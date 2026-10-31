using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    internal sealed partial class ItemUser
    {
        // 与方块分开：同一小格可以同时有方块和墙
        private static readonly ConditionalWeakTable<FineGrid, TileDamage> BackDamage = new ConditionalWeakTable<FineGrid, TileDamage>();
        private static Dictionary<int, int> _wallItems;

        private TileDamage Back => BackDamage.GetValue(_grid, x => new TileDamage());

        /// <summary>没有返回 -1。</summary>
        internal static int ItemForWall(int wall)
        {
            if (_wallItems == null)
            {
                _wallItems = new Dictionary<int, int>();
                foreach (ItemDef d in ItemDef.Each())
                    if (d.CreateWall > 0 && !_wallItems.ContainsKey(d.CreateWall)) _wallItems[d.CreateWall] = d.Type;
            }
            return _wallItems.TryGetValue(wall, out int t) ? t : -1;
        }

        private bool CanUseWorld(ItemDef d) =>
            (d.Type != LifeCrystals.Item || LifeCrystals.CanUse(_p)) && (d.Type != LifeFruits.Item || LifeFruits.CanUse(_p)) && (d.Type != PlayerSys.PlayerMana.ManaCrystal || PlayerSys.PlayerMana.For(_p).CanUseCrystal) && CanSummon(d);

        private void PlaceWall(PlayerInventory inv)
        {
            if (!Target(PlaceBoost, out int sx, out int sy)) { Refuse(sx, sy, "out of reach"); return; }
            if (_grid.Walls.ContainsKey(_grid.SubIndex(sx, sy))) return;
            if (_grid.IsProtected(sx, sy)) { Refuse(sx, sy, "protected"); return; }
            if (_grid.NearDen(sx, sy)) { Refuse(sx, sy, "near a den"); return; }
            bool anchor = false;
            for (int k = 0; k < 4 && !anchor; k++)
            {
                int nx = sx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = sy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                anchor = _grid.Solid(nx, ny) || _grid.Beam(nx, ny) || _grid.WallBehind(nx, ny);
            }
            if (!anchor) { Refuse(sx, sy, "nothing to attach to"); return; }
            _lastRefusal = null;
            _grid.SetWall(sx, sy, _def.CreateWall);
            inv.ConsumeHeld();
            _itemTime = PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).WallSpeed);
            TileSounds.PlaceWall(_p.room, CellCorner(sx, sy));
            AutoTest.Runner.Trace($"placed wall {_def.CreateWall} ({_def.Type}) at ({sx},{sy})");
        }

        private static Dictionary<int, int> _tileItems;

        /// <summary>没有返回 -1。</summary>
        internal static int ItemForTile(int tile)
        {
            if (_tileItems == null)
            {
                _tileItems = new Dictionary<int, int>();
                foreach (ItemDef d in ItemDef.Each())
                    if (d.CreateTile >= 0 && !_tileItems.ContainsKey(d.CreateTile)) _tileItems[d.CreateTile] = d.Type;
            }
            return _tileItems.TryGetValue(tile, out int t) ? t : -1;
        }

        // 对准绳子时顺绳往下放到绳底（可超出够得着范围）；不受"压在玩家身上"限制
        private void PlaceRope(PlayerInventory inv)
        {
            if (!Target(PlaceBoost, out int sx, out int sy)) { Refuse(sx, sy, "out of reach"); return; }
            while (_grid.Rope(sx, sy)) sy--;
            if (_grid.Solid(sx, sy) || Items.Stations.At(_p.room, sx, _grid.Height - 1 - sy) != null) return;
            if (_grid.IsProtected(sx, sy)) { Refuse(sx, sy, "protected"); return; }
            bool anchor = _grid.WallBehind(sx, sy);
            for (int k = 0; k < 4 && !anchor; k++)
            {
                int nx = sx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = sy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                anchor = _grid.Solid(nx, ny) || _grid.Beam(nx, ny) || _grid.Rope(nx, ny) || _grid.WallBehind(nx, ny);
            }
            if (!anchor) { Refuse(sx, sy, "nothing to attach to"); return; }
            if (!_grid.SetRope(sx, sy, _def.CreateTile)) return;
            _lastRefusal = null;
            inv.ConsumeHeld();
            _itemTime = PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).TileSpeed);
            TileSounds.PlaceTile(_p.room, CellCorner(sx, sy), _def.CreateTile);
            AutoTest.Runner.Trace($"placed rope {_def.CreateTile} ({_def.Type}) at ({sx},{sy})");
        }

        private void PickRope(Room room, int sx, int sy)
        {
            int tile = _grid.Ropes[_grid.SubIndex(sx, sy)];
            _toolTime = PlayerStats.Of(_p).ToolTime(_def);
            _grid.SetRope(sx, sy, 0);
            TileSounds.KillTile(room, CellCorner(sx, sy), tile, false);
            int item = ItemForTile(tile);
            if (item > 0) WorldItem.Spawn(room, SubCellCenterT(sx, sy), item, 1);
            AutoTest.Runner.Trace($"mined rope ({sx},{sy}) -> drop {item}");
        }

        private void HammerWall(Room room, int sx, int sy)
        {
            if (!_grid.Walls.TryGetValue(_grid.SubIndex(sx, sy), out int wall) || _grid.IsProtected(sx, sy)) return;
            int total = Back.Add(sx, sy, false, (int)(_def.Hammer * 1.5f));
            _toolTime = Mathf.Max(1, _def.UseTime / 2);
            TileSounds.KillWall(room, CellCorner(sx, sy));
            TileFeedback.For(room).SpawnDust(sx, sy, wall == 4 ? 7 : 1, total < 100 ? 3 : 10);
            AutoTest.Runner.Trace($"hammer wall ({sx},{sy}) wall {wall} damage {total}");
            if (total < 100) { Back.Prune(); return; }
            Back.Clear(sx, sy, false);
            _grid.SetWall(sx, sy, 0);
            int item = ItemForWall(wall);
            if (item > 0) WorldItem.Spawn(room, SubCellCenterT(sx, sy), item, 1);
            AutoTest.Runner.Trace($"wall removed ({sx},{sy}) -> drop {item}");
        }

        private bool HitCrystal(Room room, int sx, int sy)
        {
            LifeCrystal c = LifeCrystals.At(room, sx, sy);
            if (c == null) return false;
            int total = Back.Add(c.Sx, c.Sy, true, PickDamage(12, _def.Pick));
            _toolTime = _def.UseTime;
            // 打碎那一下的声音由 Break 按四格各播一次
            if (total < 100) TileSounds.KillTile(room, CellCorner(sx, sy), 12, true);
            TileFeedback.For(room).SpawnDust(sx, sy, 12, total < 100 ? 3 : 10);
            AutoTest.Runner.Trace($"pick life crystal damage {total}");
            if (total < 100) { Back.Prune(); return true; }
            Back.Clear(c.Sx, c.Sy, true);
            LifeCrystals.Break(room, c);
            return true;
        }

        private bool HitLifeFruit(Room room, int sx, int sy)
        {
            LifeFruit f = LifeFruits.At(room, sx, sy);
            if (f == null) return false;
            int total = Back.Add(f.Sx, f.Sy, true, PickDamage(236, _def.Pick));
            _toolTime = _def.UseTime;
            // 打碎那一下的声音由 Break 按四格各播一次
            if (total < 100) TileSounds.KillTile(room, CellCorner(sx, sy), 236, true);
            TileFeedback.For(room).SpawnDust(sx, sy, 3, total < 100 ? 3 : 10);
            AutoTest.Runner.Trace($"pick life fruit damage {total}");
            if (total < 100) { Back.Prune(); return true; }
            Back.Clear(f.Sx, f.Sy, true);
            LifeFruits.Break(room, f);
            return true;
        }

        private void UseWorld(PlayerInventory inv)
        {
            if (UseSummon(inv)) return;
            if (_def.Type == LifeCrystals.Item)
            {
                if (!LifeCrystals.CanUse(_p)) return;
                _itemTime = _def.UseTime;
                inv.ConsumeHeld();
                LifeCrystals.Use(_p);
                return;
            }
            if (_def.Type == LifeFruits.Item)
            {
                if (!LifeFruits.CanUse(_p)) return;
                _itemTime = _def.UseTime;
                inv.ConsumeHeld();
                LifeFruits.Use(_p);
                return;
            }
            if (_def.Type == PlayerSys.PlayerMana.ManaCrystal)
            {
                PlayerSys.PlayerMana m = PlayerSys.PlayerMana.For(_p);
                if (!m.CanUseCrystal) return;
                _itemTime = _def.UseTime;
                inv.ConsumeHeld();
                m.UseCrystal();
            }
        }
    }
}
