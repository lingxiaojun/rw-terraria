using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 绳索：竖杆即泰拉绳，抓绳、换绳与攀爬。
    internal sealed partial class TerraBody
    {
        private bool _ropeJump;

        private void FindPulley(in Controls c)
        {
            if (!c.Jump) _ropeJump = false;
            if (_ropeJump || !c.Up && !c.Down) return;
            int i = TerraCollision.Cell(_pos.x + W / 2), j = TerraCollision.Cell(_pos.y - 8f);
            if (!_t.Rope(i, j)) return;
            float y = _pos.y;
            if (!_t.Rope(i, j - 1) && !_t.Rope(i, j + 1)) y = j * TerraTiles.Tile + 22f;
            float center = TerraTiles.RopeCenterX(i) - W / 2;
            float[] xs = { center + 6f, center, center - 6f };
            int nearest = 0;
            for (int k = 1; k < 3; k++)
                if (Mathf.Abs(_pos.x - xs[k]) < Mathf.Abs(_pos.x - xs[nearest])) nearest = k;
            if (!TryGrab(xs, nearest, y) && !TryGrab(xs, 0, y)) TryGrab(xs, 2, y);
        }

        private bool TryGrab(float[] xs, int k, float y)
        {
            if (TerraCollision.SolidCollision(_t, new Vector2(xs[k], _pos.y), W, H)) return false;
            _pulley = true;
            _pulleyDir = k == 1 ? 1 : 2;
            if (k != 1) _dir = k == 0 ? 1 : -1;
            _gfxOffY = _pos.y - y;
            _stepSpeed = 2.5f;
            _pos = new Vector2(xs[k], y);
            _vel.x = 0f;
            _jump = 0;
            return true;
        }

        private void PulleyControls(in Controls c, float gravity, int jumpHeight, float jumpSpeed)
        {
            int i = TerraCollision.Cell(_pos.x + W / 2), j = TerraCollision.Cell(_pos.y - 8f);
            bool turned = false;
            if (_pulleyDir == 1)
            {
                if (_dir == -1 && c.Left && (_releaseLeft || _leftTimer == 0)) { _pulleyDir = 2; turned = true; }
                else if ((_dir == 1 && c.Right && _releaseRight) || _rightTimer == 0) { _pulleyDir = 2; turned = true; }
                else
                {
                    if (_dir == 1 && c.Left) { _dir = -1; turned = true; }
                    if (_dir == -1 && c.Right) { _dir = 1; turned = true; }
                }
            }
            else
            {
                float center = TerraTiles.RopeCenterX(i) - W / 2;
                if (_dir == 1 && c.Left)
                {
                    turned = true;
                    if (!TerraCollision.SolidCollision(_t, new Vector2(center, _pos.y), W, H)) { _pulleyDir = 1; _dir = -1; }
                }
                if (_dir == -1 && c.Right)
                {
                    turned = true;
                    if (!TerraCollision.SolidCollision(_t, new Vector2(center, _pos.y), W, H)) { _pulleyDir = 1; _dir = 1; }
                }
            }
            int side = c.Left ? -1 : 1;
            bool hopped = false;
            if (!turned && ((c.Left && (_releaseLeft || _leftTimer == 0)) || (c.Right && (_releaseRight || _rightTimer == 0))))
            {
                int i2 = i + side;
                if ((i2 >> 1) != (i >> 1) && _t.Rope(i2, j))
                {
                    _pulleyDir = 1;
                    _dir = side;
                    float x = TerraTiles.RopeCenterX(i2) - W / 2, y = j * TerraTiles.Tile + 22f;
                    if (TerraCollision.SolidCollision(_t, new Vector2(x, y), W, H))
                    {
                        _pulleyDir = 2;
                        _dir = -side;
                        x += 6f * _dir;
                    }
                    _pos.x = x;
                    _gfxOffY = _pos.y - y;
                    _pos.y = y;
                    hopped = true;
                }
            }
            if (!hopped && !turned && !c.Up && ((c.Left && _releaseLeft) || (c.Right && _releaseRight)))
            {
                _pulley = false;
                if (c.Left && _vel.x == 0f) _vel.x = -1f;
                if (c.Right && _vel.x == 0f) _vel.x = 1f;
            }
            if (_vel.x != 0f) _pulley = false;
            if (!_t.Rope(i, j)) _pulley = false;
            if (!_pulley) _vel.y -= gravity; // 抵消随后这一帧的重力
            // 按着跳也能抓杆，所以跳离要新按一次；跳离后松开跳之前不再抓
            if (!c.Jump) _releaseJump = true;
            else if (_releaseJump)
            {
                _releaseJump = false;
                _ropeJump = true;
                _pulley = false;
                _jump = jumpHeight;
                _vel.y = -jumpSpeed;
            }
        }

        private void Climb(in Controls c, float maxFall)
        {
            _fallStart = TerraCollision.Cell(_pos.y);
            int i = TerraCollision.Cell(_pos.x + W / 2);
            int above = TerraCollision.Cell(_pos.y - 16f), hand = TerraCollision.Cell(_pos.y - 8f);
            bool canUp = true;
            if (!_t.Rope(i, above))
            {
                canUp = false;
                if (_vel.y < 0f) _vel.y = 0f;
            }
            if (_t.Rope(i, hand - 1) || _t.Rope(i, hand + 1))
            {
                if (c.Up && canUp)
                {
                    if (_vel.y > 0f) _vel.y *= 0.7f;
                    _vel.y -= _vel.y > -3f ? 0.2f : 0.02f;
                    if (_vel.y < -8f) _vel.y = -8f;
                }
                else if (c.Down)
                {
                    if (_vel.y < 0f) _vel.y *= 0.7f;
                    _vel.y += _vel.y < 3f ? 0.2f : 0.1f;
                    if (_vel.y > maxFall) _vel.y = maxFall;
                }
                else
                {
                    _vel.y *= 0.7f;
                    if (_vel.y > -0.1f && _vel.y < 0.1f) _vel.y = 0f;
                }
            }
            else if (c.Down)
            {
                _ropeCount = 10;
                _pulley = false;
                _vel.y = 1f;
            }
            else
            {
                _vel.y = 0f;
                _pos.y = above * TerraTiles.Tile + 22f;
            }
            _pos.x = TerraTiles.RopeCenterX(i) - W / 2 + (_pulleyDir == 2 ? 6f * _dir : 0f);
        }

        private void UpdateLeftRightTimers(in Controls c)
        {
            if (c.Right) _releaseRight = false;
            else { _releaseRight = true; _rightTimer = 7; }
            if (c.Left) _releaseLeft = false;
            else { _releaseLeft = true; _leftTimer = 7; }
            if (_rightTimer > 0) _rightTimer--;
            else if (c.Right) _rightTimer = 7;
            if (_leftTimer > 0) _leftTimer--;
            else if (c.Left) _leftTimer = 7;
        }
    }
}
