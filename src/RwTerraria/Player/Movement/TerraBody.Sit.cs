using RwTerraria.Core;
using RwTerraria.Items;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal sealed partial class TerraBody
    {
        private const int SnapRange = 40;
        private bool _sitting;
        private Vector2 _seat;
        private int _seatImmune;

        internal bool Sitting => _sitting;

        internal static bool IsSeat(int tile) => tile == 15 || tile == 497 || tile == 89 || tile == 102 || tile == 487;

        /// <summary>返回 false 为够不着或座位放不下人。</summary>
        internal bool SitDown(FurnitureGrid f, int i, int j)
        {
            if (_room == null || Crawling) return false;
            Vector2 bottom0 = _pos + new Vector2(W * 0.5f, H);
            if ((new Vector2(i * TerraTiles.Tile + 8, j * TerraTiles.Tile + 8) - (bottom0 - new Vector2(0f, 16f))).magnitude > SnapRange) return false;
            if (!SeatTarget(f.At(i, j), i, j, _dir, out int dir, out Vector2 bottom, out Vector2 seat)) return false;
            Vector2 at = bottom - new Vector2(TerraScale.PlayerW * 0.5f, TerraScale.PlayerH);
            if (TerraCollision.SolidCollision(_t, at, TerraScale.PlayerW, TerraScale.PlayerH) || !TerraCollision.CanHit(_t, _pos + new Vector2(W, H) * 0.5f, at + new Vector2(TerraScale.PlayerW, TerraScale.PlayerH) * 0.5f)) return false;
            if (_sitting && Mathf.Abs(bottom0.x - bottom.x) < 0.01f && Mathf.Abs(bottom0.y - bottom.y) < 0.01f)
            {
                _sitting = false;
                return true;
            }
            Interrupt();
            _pos = _prevPos = at;
            _vel = Vector2.zero;
            _dir = dir;
            TerraPlayerState.For(_p).Direction = dir;
            _gravDir = 1;
            _cling = _sliding = false;
            _fallStart = TerraCollision.Cell(_pos.y);
            _seat = seat;
            _seatImmune = PlayerHealth.For(_p).Immune;
            _sitting = true;
            return true;
        }

        private void UpdateSitting(in Controls c, bool pushed)
        {
            if (!_sitting) return;
            int immune = PlayerHealth.For(_p).Immune;
            pushed |= immune > _seatImmune;
            _seatImmune = immune;
            Vector2 probe = _pos + new Vector2(W * 0.5f, H - 2f);
            int i = TerraCollision.Cell(probe.x), j = TerraCollision.Cell(probe.y);
            FurnitureGrid.TryGet(_t.Grid, out FurnitureGrid f);
            bool seated = SeatTarget(f?.At(i, j), i, j, _dir, out int dir, out _, out Vector2 seat);
            if (!seated || pushed || c.Left || c.Right || c.Up || c.Down || c.Jump || _pulley || Projectiles.Grapples.Latched(_p, out _, out _) || Crawling || dir != _dir || _vel != Vector2.zero)
            {
                _sitting = false;
                return;
            }
            _seat = seat;
        }

        private void SeatDraw(out Vector2 offset, out int torso)
        {
            offset = _sitting ? new Vector2(_seat.x * _dir, _seat.y) : Vector2.zero;
            torso = _sitting ? -4 + (int)_seat.y : 0;
        }

        private static bool SeatTarget(Items.PlacedObject o, int x, int y, int playerDir, out int dir, out Vector2 bottom, out Vector2 seat)
        {
            dir = 1;
            seat = Vector2.zero;
            bottom = default;
            if (o == null || !IsSeat(o.Tile)) return false;
            Vector2Int fr = o.Frame(x, y);
            int fx = fr.x, fy = fr.y, sx = x, sy = y, side = 6;
            float shiftX = 0f;
            switch (o.Tile)
            {
                case 15:
                case 497:
                    seat.y = o.Tile == 15 && fy / 40 == 27 ? 4f : 0f;
                    if (fy % 40 != 0) sy--;
                    dir = fx != 0 ? 1 : -1;
                    break;
                case 102:
                {
                    int col = fx / 18, row = fy / 18;
                    if (col == 0) sx++;
                    if (col == 2) sx--;
                    if (row == 0) sy += 2;
                    if (row == 1) sy++;
                    if (row == 3) sy--;
                    dir = playerDir;
                    side = 0;
                    break;
                }
                case 487:
                {
                    int col = fx % 72 / 18;
                    if (col == 1) sx--;
                    if (col == 2) sx++;
                    if (fy / 18 != 0) sy--;
                    dir = col <= 1 ? 1 : -1;
                    side = 0;
                    seat.y -= 1f;
                    break;
                }
                case 89:
                {
                    dir = playerDir;
                    side = 0;
                    shiftX = -1f;
                    Vector2 left = new Vector2(-4f, 2f), right = new Vector2(4f, 2f), mid = new Vector2(0f, 2f);
                    switch (fx / 54)
                    {
                        case 0: case 2: case 14: case 15: case 17: case 20: case 21: case 22: case 23: case 25: case 26: case 27: case 28:
                        case 35: case 37: case 38: case 39: case 40: case 41: case 42:
                            mid.y = left.y = right.y = 1f;
                            break;
                        case 1:
                            mid.y = 1f;
                            break;
                        case 3: case 4: case 5: case 7: case 8: case 9: case 10: case 11: case 12: case 13: case 16: case 18: case 19: case 36:
                            mid.y = left.y = right.y = 0f;
                            break;
                        case 6:
                            mid.y = left.y = right.y = -1f;
                            break;
                        case 24:
                            mid.y = 0f;
                            left = new Vector2(0f, -4f);
                            right = new Vector2(0f, -4f);
                            break;
                    }
                    if (fy % 40 != 0) sy--;
                    int col = fx % 54;
                    if (col == 0 && dir == -1 || col == 36 && dir == 1) seat = left;
                    else if (col == 0 && dir == 1 || col == 36 && dir == -1) seat = right;
                    else seat = mid;
                    seat.x += 1f;
                    break;
                }
            }
            bottom = new Vector2(sx * TerraTiles.Tile + 8f + dir * side + shiftX, (sy + 2) * TerraTiles.Tile);
            return true;
        }
    }
}
