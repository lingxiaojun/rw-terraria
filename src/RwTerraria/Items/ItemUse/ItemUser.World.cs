using System.Collections.Generic;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    internal sealed partial class ItemUser
    {
        private static readonly GameTable<FineGrid, TileDamage> BackDamage = new GameTable<FineGrid, TileDamage>();
        private static Dictionary<int, int> _wallItems;

        private TileDamage Back => BackDamage.GetValue(_grid, x => new TileDamage());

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
            (d.Type != LifeCrystals.Item || LifeCrystals.CanUse(_p)) && (d.Type != PlayerSys.PlayerMana.ManaCrystal || PlayerSys.PlayerMana.For(_p).CanUseCrystal);

        private void PlaceWall(PlayerInventory inv)
        {
            if (!Target(PlaceBoost, out int sx, out int sy)) { Refuse(sx, sy, "out of reach"); return; }
            if (!_grid.Walls.TryGetValue(_grid.SubIndex(sx, sy), out int old)) old = 0;
            if (old == _def.CreateWall) return;
            if (_grid.IsProtected(sx, sy)) { Refuse(sx, sy, "protected"); return; }
            if (_grid.NearDen(sx, sy)) { Refuse(sx, sy, "near a den"); return; }
            if (!WallAnchored(_grid, sx, sy)) { Refuse(sx, sy, "nothing to attach to"); return; }
            _lastRefusal = null;
            if (old > 0)
            {
                TileSounds.KillWall(_p.room, CellCorner(sx, sy));
                TileFeedback.For(_p.room).SpawnDust(sx, sy, old == 4 ? 7 : 1, 10);
                int drop = ItemForWall(old);
                if (drop > 0) WorldItem.Spawn(_p.room, SubCellCenterT(sx, sy), drop, 1);
            }
            _grid.SetWall(sx, sy, _def.CreateWall);
            inv.ConsumeHeld();
            _itemTime = PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).WallSpeed);
            if (old == 0)
            {
                TileSounds.PlaceWall(_p.room, CellCorner(sx, sy));
                FillWalls(inv, sx, sy);
            }
        }

        private void FillWalls(PlayerInventory inv, int sx, int sy)
        {
            int wall = _def.CreateWall;
            for (int k = 0; k < 4; k++)
            {
                if (inv.Held?.Type != _def.Type) return;
                int nx = sx + (k == 0 ? -1 : k == 1 ? 1 : 0), ny = sy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (nx < 0 || ny < 0 || nx >= _grid.Width || ny >= _grid.Height || _grid.Walls.ContainsKey(_grid.SubIndex(nx, ny)) || _grid.IsProtected(nx, ny) || _grid.NearDen(nx, ny)) continue;
                bool closed = true;
                for (int q = 0; q < 4 && closed; q++)
                {
                    int ax = nx + (q == 0 ? -1 : q == 1 ? 1 : 0), ay = ny + (q == 2 ? 1 : q == 3 ? -1 : 0);
                    closed = ax >= 0 && ay >= 0 && ax < _grid.Width && ay < _grid.Height && _grid.Walls.TryGetValue(_grid.SubIndex(ax, ay), out int w) && w == wall;
                }
                if (!closed) continue;
                _grid.SetWall(nx, ny, wall);
                inv.ConsumeHeld();
            }
        }

        private static Dictionary<int, int> _tileItems;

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

        private void PlaceRope(PlayerInventory inv)
        {
            if (!Target(PlaceBoost, out int sx, out int sy)) { Refuse(sx, sy, "out of reach"); return; }
            while (_grid.Rope(sx, sy)) sy--;
            if (_grid.Solid(sx, sy) || Items.Stations.At(_p.room, sx, _grid.Height - 1 - sy) != null) return;
            if (_grid.IsProtected(sx, sy) || City.CityDecor.Footprint(_p.room, sx >> 1, sy >> 1)) { Refuse(sx, sy, "protected"); return; }
            if (!BlockAnchored(sx, sy)) { Refuse(sx, sy, "nothing to attach to"); return; }
            if (!_grid.SetRope(sx, sy, _def.CreateTile)) return;
            _lastRefusal = null;
            inv.ConsumeHeld();
            _itemTime = PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).TileSpeed);
            TileSounds.PlaceTile(_p.room, CellCorner(sx, sy), _def.CreateTile);
        }

        private void PickRope(Room room, int sx, int sy)
        {
            int tile = _grid.Ropes[_grid.SubIndex(sx, sy)];
            _toolTime = PlayerStats.Of(_p).ToolTime(_def);
            _grid.SetRope(sx, sy, 0);
            TileSounds.KillTile(room, CellCorner(sx, sy), tile);
            int item = ItemForTile(tile);
            if (item > 0) WorldItem.Spawn(room, SubCellCenterT(sx, sy), item, 1);
        }

        private void HammerWall(Room room, int sx, int sy)
        {
            int tx = sx >> 1, ty = sy >> 1;
            bool native = NativeMining.WallCell(_grid, sx, sy);
            if (!_grid.Walls.ContainsKey(_grid.SubIndex(sx, sy)))
            {
                int ox = _mouse.x / TerraTiles.Tile < Mathf.Round(_mouse.x / TerraTiles.Tile) ? 0 : -1, oy = _mouse.y / TerraTiles.Tile < Mathf.Round(_mouse.y / TerraTiles.Tile) ? 0 : -1;
                int ti = sx, tj = _grid.Height - 1 - sy;
                bool found = false;
                for (int i = ti + ox; i <= ti + ox + 1 && !found; i++)
                    for (int j = tj + oy; j <= tj + oy + 1 && !found; j++)
                    {
                        int s = _grid.Height - 1 - j;
                        if (i < 0 || s < 0 || i >= _grid.Width || s >= _grid.Height || _grid.Solid(i, s) || !_grid.Walls.ContainsKey(_grid.SubIndex(i, s))) continue;
                        sx = i;
                        sy = s;
                        found = true;
                    }
            }
            if (_grid.Solid(sx, sy) || !_grid.Walls.TryGetValue(_grid.SubIndex(sx, sy), out int wall) || _grid.IsProtected(sx, sy))
            {
                if (native) HammerNativeWall(room, tx, ty);
                return;
            }
            int total = Back.Add(sx, sy, false, (int)(_def.Hammer * 1.5f));
            _toolTime = Mathf.Max(1, _def.UseTime / 2);
            TileSounds.KillWall(room, CellCorner(sx, sy));
            TileFeedback.For(room).SpawnDust(sx, sy, wall == 4 ? 7 : 1, total < 100 ? 3 : 10);
            if (total < 100) { Back.Prune(); return; }
            Back.Clear(sx, sy, false);
            _grid.SetWall(sx, sy, 0);
            int item = ItemForWall(wall);
            if (item > 0) WorldItem.Spawn(room, SubCellCenterT(sx, sy), item, 1);
        }

        private void HammerNativeWall(Room room, int tx, int ty)
        {
            int x = tx * 2, y = ty * 2, target = 400;
            int total = Back.Add(x, y, false, (int)(_def.Hammer * 1.5f), target, true);
            _toolTime = Mathf.Max(1, _def.UseTime / 2);
            TileSounds.KillWall(room, CellCorner(x, y));
            TileFeedback.For(room).SpawnDust(x, y, 1, total < target ? 3 : 10);
            if (total < target) { Back.Prune(); return; }
            Back.Clear(x, y, false, true);
            var drops = NativeMining.WallDrops(_grid, tx, ty);
            _grid.SetWallRemoved(tx, ty, true);
            if (!_grid.RemovedWalls.Contains(_grid.Index(tx, ty))) return;
            foreach (var drop in drops) WorldItem.Spawn(room, SubCellCenterT(x, y), drop.Key, drop.Value);
        }

        private bool HitCrystal(Room room, int sx, int sy)
        {
            LifeCrystal c = LifeCrystals.At(room, sx, sy);
            if (c == null) return false;
            int total = Back.Add(c.Sx, c.Sy, true, PickDamage(12, _def.Pick));
            _toolTime = _def.UseTime;
            // 打碎的声音由 Break 按四格各播一次
            if (total < 100) TileSounds.KillTile(room, CellCorner(sx, sy), 12);
            TileFeedback.For(room).SpawnDust(sx, sy, 12, total < 100 ? 3 : 10);
            if (total < 100) { Back.Prune(); return true; }
            Back.Clear(c.Sx, c.Sy, true);
            LifeCrystals.Break(room, c);
            return true;
        }

        private void UseWorld(PlayerInventory inv)
        {
            if (PlayerSys.Whistles.Is(_def.Type))
            {
                _itemTime = _def.UseTime;
                PlayerSys.Whistles.Blow(_p, _def.Type);
                return;
            }
            if (_def.Type == LifeCrystals.Item)
            {
                if (!LifeCrystals.CanUse(_p)) return;
                _itemTime = _def.UseTime;
                inv.ConsumeHeld();
                LifeCrystals.Use(_p);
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
