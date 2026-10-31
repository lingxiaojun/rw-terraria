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
        internal const int PoleWood = 9, RockTile = 1;
        private const int TreeTile = 5;
        /// <summary>挖放给雨世界生物听的噪音强度；谁听得见由雨世界听觉决定。</summary>
        private const float PlaceNoise = 300f, PickNoise = 500f, BreakNoise = 850f;

        private static int PickDamage(int tile, int pick)
        {
            int n;
            switch (tile)
            {
                case 58: case 107: case 221: case 41: n = pick / 2; break;
                case 108: case 222: n = pick / 3; break;
                case 111: case 223: case 226: n = pick / 4; break;
                default: n = pick; break;
            }
            if (pick < MinPick(tile)) return 0;
            if (tile == 0 || tile == 57) n += pick;
            return n;
        }

        internal static int MinPick(int tile)
        {
            switch (tile)
            {
                case 226: return 210;
                case 111: case 223: return 150;
                case 108: case 222: return 110;
                case 107: case 221: case 41: return 100;
                case 58: return 65;
                case 22: case 56: return 55;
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

        /// <summary>原生地形当作的方块：子区域设置优先，其次区域，缺省石头。只决定镐力与挖掘手感，挖下仍掉石块。</summary>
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
            int item = OreMap.ItemFor(tile);
            return item > 0 ? item : 3;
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
                case 22: return 14;
                case 63: return 88;
                case 64: return 90;
                case 65: return 89;
                case 66: return 87;
                case 67: return 86;
                case 68: return 91;
                case 37: return Random.Range(0, 2) == 0 ? 6 : 23;
                case 56: return 37;
                case 58: return Random.Range(0, 2) == 0 ? 6 : 25;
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

        /// <summary>光标在界面上时为 null；细网格坐标。</summary>
        private Vector2Int? FindSmart(ItemDef held)
        {
            if (!SmartCursor.On || TerraInput.UiCapturesMouse || held == null) return null;
            var c = new SmartCursor.Context { Grid = _grid, Pos = _pos, Mouse = _mouse, W = TerraScale.PlayerW, H = TerraScale.PlayerH, PlayerBox = Hitbox };
            Reach(held.TileBoost + (held.CreateTile >= 0 || held.CreateWall >= 0 ? PlayerStats.Of(_p).BlockRange : 0), out c.Lx, out c.Hx, out c.Ly, out c.Hy);
            Vector2Int? t = SmartCursor.Find(held, c);
            return t.HasValue ? new Vector2Int(t.Value.x, _grid.Height - 1 - t.Value.y) : (Vector2Int?)null;
        }

        /// <summary>细网格坐标，y 向上；不在够得着范围内返回 false。</summary>
        private bool Target(int boost, out int sx, out int sy)
        {
            int i = Mathf.FloorToInt(_mouse.x / 16f), j = Mathf.FloorToInt(_mouse.y / 16f);
            if (_smart.HasValue) { i = _smart.Value.x; j = _grid.Height - 1 - _smart.Value.y; }
            sx = i;
            sy = _grid.Height - 1 - j;
            return sx >= 0 && sy >= 0 && sx < _grid.Width && sy < _grid.Height && InReach(i, j, boost);
        }

        private Vector2 SubCellCenterT(int sx, int sy) => new Vector2(sx * 16f + 8f, (_grid.Height - 1 - sy) * 16f + 8f);

        private void Noise(int sx, int sy, float strength) => _p.room.InGameNoise(new global::Noise.InGameNoise(ToRoom(SubCellCenterT(sx, sy)), strength, _p, 1f));

        /// <summary>小格左上角的房间坐标（泰拉声音位置 i * 16, j * 16）。</summary>
        private Vector2 CellCorner(int sx, int sy) => ToRoom(new Vector2(sx * 16f, (_grid.Height - 1 - sy) * 16f));

        private void UseTool(Room room)
        {
            if (!Target(_def.TileBoost, out int sx, out int sy)) return;
            TileDamage dmg = TileDamage.For(_grid);
            int ti = sx, tj = _grid.Height - 1 - sy;
            if (Cobwebs.Break(room, sx, sy)) { _toolTime = PlayerStats.Of(_p).ToolTime(_def); return; }
            // 灰腐化镐一下清掉，先于挖它背后的墙
            if (_def.Pick > 0 && RotGrowth.Mine(room, ToRoom(SubCellCenterT(sx, sy))))
            {
                _toolTime = PlayerStats.Of(_p).ToolTime(_def);
                TileSounds.KillTile(room, CellCorner(sx, sy), 0, false);
                TileFeedback.For(room).SpawnDust(sx, sy, 1, 10);
                return;
            }
            if (_def.Pick > 0 && !_grid.Solid(sx, sy) && (HitCrystal(room, sx, sy) || HitLifeFruit(room, sx, sy))) return;
            if (_def.Pick > 0 && _grid.Rope(sx, sy) && !_grid.Locked) { PickRope(room, sx, sy); return; }
            Items.PlacedObject furniture = _def.Pick > 0 && !_grid.Solid(sx, sy) ? Items.Stations.At(room, ti, tj) : null;
            if (furniture != null)
            {
                _toolTime = _def.UseTime;
                TileSounds.KillTile(room, CellCorner(sx, sy), furniture.Tile, false);
                TileFeedback.For(room).SpawnDust(sx, sy, DustFor(30), 10);
                Items.Stations.Break(room, furniture);
                return;
            }
            if (_def.Pick > 0 && _grid.Solid(sx, sy))
            {
                if (_grid.IsProtected(sx, sy) || Items.Stations.Supports(room, ti, tj)) return;
                int kind = TileKind(sx, sy, out bool native);
                int hit = PickDamage(kind, _def.Pick);
                _toolTime = PlayerStats.Of(_p).ToolTime(_def);
                if (hit == 0)
                {
                    TileSounds.KillTile(room, CellCorner(sx, sy), kind, true);
                    AutoTest.Runner.Trace($"pick ({sx},{sy}) kind {kind}: pick power {_def.Pick} too low");
                    return;
                }
                int total = dmg.Add(sx, sy, false, hit);
                TileSounds.KillTile(room, CellCorner(sx, sy), kind, total < 100);
                AutoTest.Runner.Trace($"pick ({sx},{sy}) kind {kind} damage {total}");
                TileFeedback.For(room).SpawnDust(sx, sy, DustFor(kind), total < 100 ? 3 : 10);
                if (total < 100) { Noise(sx, sy, PickNoise); dmg.Prune(); return; }
                dmg.Clear(sx, sy, false);
                if (_grid.Dig(sx, sy) != EditResult.Changed) return;
                Noise(sx, sy, BreakNoise);
                int drop = DropFor(native ? RockTile : kind);
                WorldItem.Spawn(room, SubCellCenterT(sx, sy), drop, 1);
                AutoTest.Runner.Trace($"mined ({sx},{sy}) -> drop {drop}");
            }
            else if (_def.Axe > 0 && _grid.Choppable(sx, sy))
            {
                int tx = sx >> 1, ty = sy >> 1;
                int life = Core.ContentDb.Int(Core.ContentDb.Game, "poleLife", 100);
                int total = dmg.Add(tx, ty, true, (int)(_def.Axe * 1.2f));
                _toolTime = PlayerStats.Of(_p).ToolTime(_def);
                TileSounds.KillTile(room, CellCorner(sx, sy), TreeTile, total < life);
                AutoTest.Runner.Trace($"chop tile ({tx},{ty}) damage {total}");
                TileFeedback.For(room).SpawnDust(sx, sy, DustFor(30), total < life ? 3 : 10);
                if (total < life) { dmg.Prune(); return; }
                dmg.Clear(tx, ty, true);
                if (!_grid.RemoveBeam(tx, ty)) return;
                int n = Random.Range(1, 3);
                WorldItem.Spawn(room, SubCellCenterT(sx, sy), PoleWood, n);
                AutoTest.Runner.Trace($"chopped tile ({tx},{ty}) -> drop wood x{n}");
            }
            else if (_def.Hammer > 0 && !_grid.Solid(sx, sy)) HammerWall(room, sx, sy);
        }

        private void Place(PlayerInventory inv)
        {
            if (TileProps.RopeTiles.Contains(_def.CreateTile)) { PlaceRope(inv); return; }
            if (!Target(PlaceBoost, out int sx, out int sy)) { Refuse(sx, sy, "out of reach"); return; }
            if (_grid.Solid(sx, sy) || _grid.Rope(sx, sy)) return;
            if (Items.Stations.IsFurniture(_def))
            {
                string why = Items.Stations.TryPlace(_p.room, _def, sx, _grid.Height - 1 - sy, Hitbox);
                if (why != null) { Refuse(sx, sy, why); return; }
                _lastRefusal = null;
                inv.ConsumeHeld();
                _itemTime = PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).TileSpeed);
                TileSounds.PlaceTile(_p.room, CellCorner(sx, sy), _def.CreateTile);
                return;
            }
            TileProps tile = TileProps.Get(_def.CreateTile);
            if (tile != null && !tile.Solid) { Refuse(sx, sy, "not placeable here"); return; }
            if (Items.Stations.At(_p.room, sx, _grid.Height - 1 - sy) != null) return;
            if (_grid.IsProtected(sx, sy)) { Refuse(sx, sy, "protected"); return; }
            if (_grid.NearDen(sx, sy)) { Refuse(sx, sy, "near a den"); return; }
            bool anchor = _grid.WallBehind(sx, sy);
            for (int k = 0; k < 4 && !anchor; k++)
            {
                int nx = sx + (k == 0 ? 1 : k == 1 ? -1 : 0), ny = sy + (k == 2 ? 1 : k == 3 ? -1 : 0);
                anchor = _grid.Solid(nx, ny) || _grid.Beam(nx, ny) || _grid.WallBehind(nx, ny);
            }
            if (!anchor) { Refuse(sx, sy, "nothing to attach to"); return; }
            Vector2 c = SubCellCenterT(sx, sy);
            if (new Rect(c.x - 8f, c.y - 8f, 16f, 16f).Overlaps(Hitbox)) { Refuse(sx, sy, "overlaps player"); return; }
            if (OverlapsCreature(sx, sy)) { Refuse(sx, sy, "overlaps a creature"); return; }
            if (_grid.Place(sx, sy) != EditResult.Changed) return;
            _lastRefusal = null;
            _grid.Placed[_grid.SubIndex(sx, sy)] = _def.CreateTile;
            inv.ConsumeHeld();
            _itemTime = PlayerStats.ScaledTime(_def.UseTime, PlayerStats.Of(_p).TileSpeed);
            TileSounds.PlaceTile(_p.room, CellCorner(sx, sy), _def.CreateTile);
            Noise(sx, sy, PlaceNoise);
            AutoTest.Runner.Trace($"placed {_def.Type} at ({sx},{sy})");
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
            AutoTest.Runner.Trace($"place refused at {r} | player tile ({(int)(_pos.x / 16f)},{_grid.Height - 1 - (int)(_pos.y / 16f)}) mouse screen {TerraInput.MouseScreen}");
        }
    }
}
