using System.Collections.Generic;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using RwTerraria.VanillaDataSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 挖与放方块：镐力、够得着范围、智能光标目标与放置规则。
    internal sealed partial class ItemUser
    {
        internal const int RockTile = 1;
        private const float PlaceNoise = 300f, PickNoise = 500f, BreakNoise = 850f;

        private static int PickDamage(int tile, int pick)
        {
            int n;
            switch (tile)
            {
                case 41: n = pick / 2; break;
                case 226: n = pick / 4; break;
                default: n = pick; break;
            }
            if (pick < MinPick(tile)) return 0;
            switch (tile)
            {
                case 0: n += pick; break;
                case 330: case 331: case 332: case 333: n += 100; break;
            }
            return n;
        }

        internal static int MinPick(int tile)
        {
            switch (tile)
            {
                case 226: return 210;
                case 41: return 100;
                case 37: return 50;
                default: return 0;
            }
        }

        private int TileKind(int sx, int sy, out bool native)
        {
            native = false;
            if (_grid.Placed.TryGetValue(_grid.SubIndex(sx, sy), out int k)) return k;
            int ore = _grid.OrigSolid(sx, sy) ? OreMap.For(_grid.Room).TileAt(sx, sy) : 0;
            if (ore > 0) return ore;
            native = true;
            return NativeTile(_grid.Room);
        }

        /// <summary>原生地形当作的方块，只决定镐力与手感，挖下仍掉石块。</summary>
        internal static int NativeTile(Room room)
        {
            string region = room?.world?.region?.name;
            if (region == null) return RockTile;
            var cfg = Progression.Stages.Region(region);
            string sub = room.abstractRoom.subregionName;
            var subs = ContentDb.Obj(cfg, "nativeTileSubregions");
            if (sub != null && subs != null && subs.TryGetValue(sub, out object t)) return System.Convert.ToInt32(t);
            return ContentDb.Int(cfg, "nativeTile", RockTile);
        }

        internal static int DropFor(int tile)
        {
            int building = BuildingItems.BlockItem(tile);
            if (building > 0) return building;
            int item = OreMap.ItemFor(tile);
            return item > 0 ? item : 3;
        }

        internal static bool IsBlock(ItemDef d)
        {
            if (d.CreateTile < 0 || TileProps.RopeTiles.Contains(d.CreateTile) || Items.Stations.IsFurniture(d)) return false;
            TileProps t = TileProps.Get(d.CreateTile);
            return t == null || (t.Solid && !t.SolidTop);
        }

        /// <summary>雨世界杆子不占格。</summary>
        internal static bool Active(FineGrid g, int sx, int sy) => g.Solid(sx, sy) || g.Rope(sx, sy) || Items.Stations.At(g.Room, sx, g.Height - 1 - sy) != null;

        internal static bool WallAnchored(FineGrid g, int sx, int sy)
        {
            for (int k = 0; k < 4; k++)
            {
                int nx = sx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = sy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (Active(g, nx, ny) || g.Beam(nx, ny) || g.WallBehind(nx, ny)) return true;
            }
            return false;
        }

        private bool BlockAnchored(int sx, int sy)
        {
            if (_grid.WallBehind(sx, sy)) return true;
            for (int k = 0; k < 4; k++)
            {
                int nx = sx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = sy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                if (_grid.Solid(nx, ny) || _grid.Beam(nx, ny) || _grid.Rope(nx, ny) || _grid.WallBehind(nx, ny)) return true;
                if (Items.Stations.At(_p.room, nx, _grid.Height - 1 - ny) is Items.PlacedObject o && (TileProps.Get(o.Tile)?.Solid ?? false)) return true;
            }
            return false;
        }

        private static int DustFor(int tile)
        {
            switch (tile)
            {
                case 0: return 0;
                case 30: return 7;
                case 6: return 8;
                case 7: return 9;
                case 8: return 10;
                case 9: return 11;
                case 63: return 88;
                case 64: return 90;
                case 65: return 89;
                case 66: return 87;
                case 67: return 86;
                case 68: return 91;
                case 37: return Random.Range(0, 2) == 0 ? 6 : 23;
                default: return 1;
            }
        }

        private void Reach(int boost, out int lx, out int hx, out int ly, out int hy) => Items.Stations.Region(_p, _pos, boost, out lx, out hx, out ly, out hy);

        private int PlaceBoost => _def.TileBoost + PlayerStats.Of(_p).BlockRange;

        private bool InReach(int i, int j, int boost)
        {
            Reach(boost, out int lx, out int hx, out int ly, out int hy);
            return i >= lx && i <= hx && j >= ly && j <= hy;
        }

        private Vector2Int? FindSmart(ItemDef held)
        {
            if (!SmartCursor.On) SmartCursor.Unlock();
            if (!SmartCursor.On || TerraInput.UiCapturesMouse || held == null) return null;
            Hooks.Clear();
            if (Projectiles.ProjectileHost.TryGet(_p, out Projectiles.ProjectileHost host))
                foreach (Projectiles.Proj h in host.All)
                    if (h.Active && h.Def.AiStyle == 7 && h.Ai[0] == 2f && h.Room == _p.room) Hooks.Add(new Vector2Int((int)h.Center.x / TerraTiles.Tile, (int)h.Center.y / TerraTiles.Tile));
            var c = new SmartCursor.Context
            {
                Grid = _grid, Tiles = _t, Pos = _pos, Mouse = _mouse, W = TerraScale.PlayerW, H = TerraScale.PlayerH, Use = _control, Hooks = Hooks,
                Occupied = (i, j) => new Rect(i * TerraTiles.Tile, j * TerraTiles.Tile, TerraTiles.Tile, TerraTiles.Tile).Overlaps(Hitbox) || OverlapsCreature(i, _grid.Height - 1 - j),
            };
            Reach(held.TileBoost + (held.CreateTile >= 0 || held.CreateWall >= 0 || held.TileWand > 0 ? PlayerStats.Of(_p).BlockRange : 0), out c.Lx, out c.Hx, out c.Ly, out c.Hy);
            Vector2Int? t = SmartCursor.Find(held, c);
            return t.HasValue ? new Vector2Int(t.Value.x, _grid.Height - 1 - t.Value.y) : (Vector2Int?)null;
        }

        private RectInt TargetBox(ItemDef held, int sx, int sy)
        {
            if (held.Pick > 0 && NativeMining.FloorCell(_grid, sx, sy)) return new RectInt(sx & ~1, sy, 2, 1);
            if (held.Pick > 0 && NativeMining.NativeCell(_grid, sx, sy)) return new RectInt(sx & ~1, sy & ~1, 2, 2);
            if (held.Hammer > 0 && !_grid.Walls.ContainsKey(_grid.SubIndex(sx, sy)) && NativeMining.WallCell(_grid, sx, sy)) return new RectInt(sx & ~1, sy & ~1, 2, 2);
            return new RectInt(sx, sy, 1, 1);
        }

        private static readonly List<Vector2Int> Hooks = new List<Vector2Int>();

        private int _iconItem, _iconTime;

        internal int CursorIcon => _iconTime > 0 ? _iconItem : 0;

        private void UpdateCursorIcon(PlayerInventory inv)
        {
            ItemDef h = inv.Held?.Def;
            int boost = h == null ? 0 : h.TileBoost + (h.CreateTile >= 0 || h.CreateWall >= 0 ? PlayerStats.Of(_p).BlockRange : 0);
            bool on = h != null && inv.Mouse == null && !TerraInput.UiCapturesMouse && Target(boost, out _, out _)
                && (h.IsTool || h.CreateWall > 0 || (h.CreateTile >= 0 && SmartCursor.TargetDesired(_smart.HasValue)));
            if (on) { _iconItem = h.Type; _iconTime = 10; }
            else if (h == null || h.Type != _iconItem || inv.Mouse != null) _iconTime = 0;

            Items.PlacedObject preview = null;
            bool ok = false;
            if (on && _itemAnimation == 0 && Items.Stations.IsFurniture(h) && Target(boost, out int sx, out int sy))
            {
                int i = sx, j = _grid.Height - 1 - sy;
                ok = FurnitureGrid.For(_grid).CanPlace(h, i, j, _dir, out int x0, out int y0, out int fx, out Placement p) == null;
                if (!ok) { p = FurnitureGrid.Facing(h, _dir); x0 = i - p.OriginX; y0 = j - p.OriginY; fx = p.FrameX; }
                preview = new Items.PlacedObject { Item = h.Type, Tile = h.CreateTile, X = x0, Y = y0, W = p.W, H = p.H, FrameX = fx, FrameY = p.FrameY, P = p };
            }
            FurnitureView.SetPreview(_p.room, preview, ok);
        }

        private bool Target(int boost, out int sx, out int sy)
        {
            int i = Mathf.FloorToInt(_mouse.x / TerraTiles.Tile), j = Mathf.FloorToInt(_mouse.y / TerraTiles.Tile);
            if (_smart.HasValue) { i = _smart.Value.x; j = _grid.Height - 1 - _smart.Value.y; }
            sx = i;
            sy = _grid.Height - 1 - j;
            return sx >= 0 && sy >= 0 && sx < _grid.Width && sy < _grid.Height && InReach(i, j, boost);
        }

        internal void ExplodeTiles(Room room, Vector2 at, int radius)
        {
            // 由扔的人在本机改再同步；只认房间控制者会让后进房的人炸不动方块
            if (room != _p.room || _grid.Locked) return;
            float cx = at.x / TerraTiles.Tile, cy = at.y / TerraTiles.Tile;
            int n = 0;
            for (int i = (int)(cx - radius); i <= (int)(cx + radius); i++)
                for (int j = (int)(cy - radius); j <= (int)(cy + radius); j++)
                {
                    int sx = i, sy = _grid.Height - 1 - j;
                    if (sx < 0 || sy < 0 || sx >= _grid.Width || sy >= _grid.Height || (i - cx) * (i - cx) + (j - cy) * (j - cy) >= radius * radius) continue;
                    if (_grid.IsProtected(sx, sy)) continue;
                    Cobwebs.Break(room, sx, sy);
                    Items.PlacedObject furniture = Items.Stations.At(room, i, j);
                    if (furniture != null)
                    {
                        if (!Items.Chests.IsContainer(furniture.Tile)) Items.Stations.Break(room, furniture);
                        continue;
                    }
                    var construction=City.CityDecor.UnitAt(room,sx,sy);
                    if(construction!=null){ConstructionUnits.Break(room,construction);continue;}
                    if (_grid.Rope(sx, sy))
                    {
                        int rope = _grid.Ropes[_grid.SubIndex(sx, sy)];
                        _grid.SetRope(sx, sy, 0);
                        int ropeItem = ItemForTile(rope);
                        if (ropeItem > 0) WorldItem.Spawn(room, SubCellCenterT(sx, sy), ropeItem, 1);
                        continue;
                    }
                    if (NativeMining.TargetCell(_grid, sx, sy))
                    {
                        var plan = NativeMining.Prepare(_grid, sx >> 1, sy >> 1, 999, true);
                        if (!NativeMining.Break(_grid, plan)) continue;
                        foreach (var drop in plan.Drops) WorldItem.Spawn(room, SubCellCenterT(sx, sy), drop.Key, drop.Value);
                        TileDamage.For(_grid).Clear(sx & ~1, sy & ~1, false, true);
                        n += plan.Cells.Count;
                        continue;
                    }
                    if (_grid.Choppable(sx, sy)) { BreakBeam(room, sx, sy); continue; }
                    if (!_grid.Solid(sx, sy) || _grid.IsProtected(sx, sy) || Items.Stations.BlocksKill(room, i, j)) continue;
                    int kind = TileKind(sx, sy, out bool native);
                    if (MinPick(kind) >= 65 || _grid.Dig(sx, sy) != EditResult.Changed) continue;
                    TileDamage.For(_grid).Clear(sx, sy, false);
                    if (n++ < 6) TileSounds.KillTile(room, CellCorner(sx, sy), kind);
                    WorldItem.Spawn(room, SubCellCenterT(sx, sy), DropFor(native ? RockTile : kind), 1);
                }
        }

        private Vector2 SubCellCenterT(int sx, int sy) => new Vector2(sx * TerraTiles.Tile + 8f, (_grid.Height - 1 - sy) * TerraTiles.Tile + 8f);

        private void Noise(int sx, int sy, float strength) => _p.room.InGameNoise(new global::Noise.InGameNoise(ToRoom(SubCellCenterT(sx, sy)), strength, _p, 1f));

        private Vector2 CellCorner(int sx, int sy) => ToRoom(new Vector2(sx * TerraTiles.Tile, (_grid.Height - 1 - sy) * TerraTiles.Tile));

        private void UseTool(Room room)
        {
            if (!Target(_def.TileBoost, out int sx, out int sy)) return;
            TileDamage dmg = TileDamage.For(_grid);
            int ti = sx, tj = _grid.Height - 1 - sy;
            if (Cobwebs.Break(room, sx, sy)) { _toolTime = PlayerStats.Of(_p).ToolTime(_def); return; }
            if (_def.Pick > 0 && RotGrowth.Mine(room, ToRoom(SubCellCenterT(sx, sy))))
            {
                _toolTime = PlayerStats.Of(_p).ToolTime(_def);
                TileSounds.KillTile(room, CellCorner(sx, sy), 0);
                TileFeedback.For(room).SpawnDust(sx, sy, 1, 10);
                return;
            }
            if (_def.Pick > 0 && !_grid.Solid(sx, sy) && HitCrystal(room, sx, sy)) return;
            if (_def.Pick > 0 && _grid.Rope(sx, sy) && !_grid.Locked) { PickRope(room, sx, sy); return; }
            Items.PlacedObject furniture = _def.Pick > 0 && !_grid.Solid(sx, sy) ? Items.Stations.At(room, ti, tj) : null;
            if (furniture != null)
            {
                _toolTime = PlayerStats.Of(_p).ToolTime(_def);
                int fTotal = dmg.Add(sx, sy, false, Items.Chests.HasItems(furniture) ? 0 : PickDamage(furniture.Tile, _def.Pick));
                TileSounds.KillTile(room, CellCorner(sx, sy), furniture.Tile);
                TileFeedback.For(room).SpawnDust(sx, sy, DustFor(30), fTotal < 100 ? 3 : 10);
                if (fTotal < 100) { dmg.Prune(); return; }
                dmg.Clear(sx, sy, false);
                Items.Stations.Break(room, furniture);
                return;
            }
            if(_def.Pick>0 && !_grid.Solid(sx,sy))
            {
                var unit=City.CityDecor.UnitAt(room,sx,sy);
                if(unit!=null){PickConstruction(room,unit);return;}
            }
            if (_def.Pick > 0 && NativeMining.TargetCell(_grid, sx, sy)) { PickNative(room, sx, sy); return; }
            if (_def.Pick > 0 && _grid.Choppable(sx, sy)) { PickBeam(room, sx, sy); return; }
            if (_def.Hammer > 0 && ShapeBlock(room, sx, sy)) return;
            if (_def.Pick > 0 && _grid.Solid(sx, sy))
            {
                if (_grid.IsProtected(sx, sy) || Items.Stations.BlocksKill(room, ti, tj)) return;
                int kind = TileKind(sx, sy, out bool native);
                int hit = PickDamage(kind, _def.Pick);
                _toolTime = PlayerStats.Of(_p).ToolTime(_def);
                if (hit == 0)
                {
                    TileSounds.KillTile(room, CellCorner(sx, sy), kind);
                    return;
                }
                int total = dmg.Add(sx, sy, false, hit);
                TileSounds.KillTile(room, CellCorner(sx, sy), kind);
                TileFeedback.For(room).SpawnDust(sx, sy, DustFor(kind), total < 100 ? 3 : 10);
                if (total < 100)
                {
                    Noise(sx, sy, PickNoise);
                    dmg.Prune();
                    return;
                }
                dmg.Clear(sx, sy, false);
                if (_grid.Dig(sx, sy) != EditResult.Changed) return;
                Noise(sx, sy, BreakNoise);
                int drop = DropFor(native ? RockTile : kind);
                WorldItem.Spawn(room, SubCellCenterT(sx, sy), drop, 1);
            }
            else if (_def.Hammer > 0 && !_grid.Solid(sx, sy)) HammerWall(room, sx, sy);
        }

        private void Place(PlayerInventory inv)
        {
            if (!SmartCursor.TargetDesired(_smart.HasValue)) return;
            if (_def.Type == BuildingItems.Rod) { PlaceBeam(inv); return; }
            if (TileProps.RopeTiles.Contains(_def.CreateTile)) { PlaceRope(inv); return; }
            if (!Target(PlaceBoost, out int sx, out int sy)) { Refuse(sx, sy, "out of reach"); return; }
            if (_grid.Rope(sx, sy)) return;
            int tj = _grid.Height - 1 - sy;
            Items.PlacedObject old = _grid.Solid(sx, sy) ? null : Items.Stations.At(_p.room, sx, tj);
            if (old != null && !SwapFurniture(inv, old)) return;
            if (Items.Stations.IsFurniture(_def))
            {
                if (_grid.Solid(sx, sy)) return;
                string why = Items.Stations.TryPlace(_p.room, _def, sx, tj, _dir, Hitbox);
                if (why != null) { Refuse(sx, sy, why); return; }
                _lastRefusal = null;
                inv.ConsumeHeld();
                if (old == null) _itemTime = PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).TileSpeed);
                TileSounds.PlaceTile(_p.room, CellCorner(sx, sy), _def.CreateTile);
                return;
            }
            TileProps tile = TileProps.Get(_def.CreateTile);
            if (tile != null && !tile.Solid) { Refuse(sx, sy, "not placeable here"); return; }
            if (_grid.Solid(sx, sy)) { if (!inv.BlockReplaceOff) ReplaceBlock(inv, sx, sy); return; }
            if (Items.Stations.At(_p.room, sx, tj) != null) return;
            if (_grid.IsProtected(sx, sy) || City.CityDecor.Footprint(_p.room, sx >> 1, sy >> 1)) { Refuse(sx, sy, "protected"); return; }
            if (_grid.NearDen(sx, sy)) { Refuse(sx, sy, "near a den"); return; }
            if (!BlockAnchored(sx, sy)) { Refuse(sx, sy, "nothing to attach to"); return; }
            Vector2 c = SubCellCenterT(sx, sy);
            if (new Rect(c.x - 8f, c.y - 8f, 16f, 16f).Overlaps(Hitbox)) { Refuse(sx, sy, "overlaps player"); return; }
            if (OverlapsCreature(sx, sy)) { Refuse(sx, sy, "overlaps a creature"); return; }
            var beamDrops = BeamBuilding.Drops(_grid, sx >> 1, sy >> 1);
            if (_grid.Place(sx, sy) != EditResult.Changed) return;
            foreach (var drop in beamDrops) WorldItem.Spawn(_p.room, SubCellCenterT(sx, sy), drop.Key, drop.Value);
            _lastRefusal = null;
            _grid.Placed[_grid.SubIndex(sx, sy)] = _def.CreateTile;
            inv.ConsumeHeld();
            if (old == null) _itemTime = PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).TileSpeed);
            TileSounds.PlaceTile(_p.room, CellCorner(sx, sy), _def.CreateTile);
            Noise(sx, sy, PlaceNoise);
        }

        private void SetKind(int sx, int sy, int kind)
        {
            _grid.Placed[_grid.SubIndex(sx, sy)] = kind;
            _grid.Touch(sx >> 1, sy >> 1);
        }

        private ItemDef BestPick(PlayerInventory inv)
        {
            ItemDef best = null;
            for (int i = 0; i < PlayerInventory.MainSlots; i++)
            {
                ItemDef d = inv.Slots[i]?.Stack > 0 ? inv.Slots[i].Def : null;
                if (d != null && d.Pick > 0 && (best == null || d.Pick > best.Pick)) best = d;
            }
            return best;
        }

        private void ReplaceTime(ItemDef pick, bool placed)
        {
            int t = PlayerStats.Of(_p).ToolTime(pick);
            _itemTime = placed ? t + PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).TileSpeed) : t;
            _itemAnimation = _itemAnimationMax = t;
        }

        private void ReplaceBlock(PlayerInventory inv, int sx, int sy)
        {
            Room room = _p.room;
            if (_grid.OrigSolid(sx, sy) || !_grid.Placed.TryGetValue(_grid.SubIndex(sx, sy), out int kind) || kind == _def.CreateTile || DropFor(kind) == _def.Type) return;
            if (_grid.IsProtected(sx, sy) || City.Structures.Holds(_grid, sx >> 1, sy >> 1)) return;
            ItemDef pick = BestPick(inv);
            int hit = pick == null ? 0 : PickDamage(kind, pick.Pick);
            if (hit == 0) return;
            TileDamage dmg = TileDamage.For(_grid);
            int total = dmg.Add(sx, sy, false, hit);
            TileSounds.KillTile(room, CellCorner(sx, sy), kind);
            TileFeedback.For(room).SpawnDust(sx, sy, DustFor(kind), total < 100 ? 3 : 10);
            ReplaceTime(pick, total >= 100);
            if (total < 100) return;
            dmg.Clear(sx, sy, false);
            WorldItem.Spawn(room, SubCellCenterT(sx, sy), DropFor(kind), 1);
            SetKind(sx, sy, _def.CreateTile);
            inv.ConsumeHeld();
            Noise(sx, sy, PlaceNoise);
        }

        private bool SwapFurniture(PlayerInventory inv, Items.PlacedObject old)
        {
            if (old.W != 1 || old.H != 1 || old.Item == _def.Type) return false;
            bool platform = SmartCursor.PlatformTiles.Contains(old.Tile);
            bool ok = (platform && SmartCursor.PlatformTiles.Contains(_def.CreateTile))
                || (platform && IsBlock(_def) && !new Rect(old.X * TerraTiles.Tile, old.Y * TerraTiles.Tile, TerraTiles.Tile, TerraTiles.Tile).Overlaps(Hitbox));
            ItemDef pick = ok ? BestPick(inv) : null;
            if (pick == null) return false;
            int sx = old.X, sy = _grid.Height - 1 - old.Y;
            TileSounds.KillTile(_p.room, CellCorner(sx, sy), old.Tile);
            TileFeedback.For(_p.room).SpawnDust(sx, sy, DustFor(30), 10);
            Items.Stations.Break(_p.room, old);
            ReplaceTime(pick, true);
            return true;
        }

        private bool OverlapsCreature(int sx, int sy)
        {
            float x0 = sx * 10f, y0 = sy * 10f;
            foreach (AbstractCreature ac in _p.room.abstractRoom.creatures)
            {
                Creature cr = ac.realizedCreature;
                if (cr == null || cr == _p || cr.room != _p.room || cr.inShortcut) continue;
                foreach (BodyChunk ch in cr.bodyChunks)
                {
                    float dx = ch.pos.x - Mathf.Clamp(ch.pos.x, x0, x0 + 10f), dy = ch.pos.y - Mathf.Clamp(ch.pos.y, y0, y0 + 10f);
                    if (dx * dx + dy * dy < ch.rad * ch.rad) return true;
                }
            }
            return false;
        }

        private void Refuse(int sx, int sy, string why)
        {
            string r = $"({sx},{sy}) {why}";
            if (r == _lastRefusal) return;
            _lastRefusal = r;
        }
    }
}
