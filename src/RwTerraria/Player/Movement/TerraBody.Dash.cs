using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 冲刺：双击左右与克眼盾撞击。
    internal sealed partial class TerraBody
    {
        private void DashMovement(in Controls c)
        {
            DashCore(c);
            TerraPlayerState s = TerraPlayerState.For(_p);
            s.DashDelay = _dashDelay;
            s.EocDash = _eocDash;
        }

        private void DashCore(in Controls c)
        {
            int dash = _stats.DashType;
            if (dash == 0) { _dashTime = 0; _dashDelay = 0; }
            bool mountBlocks = Ridden != null && !Ridden.CanDash;
            if (mountBlocks) _eocDash = 0;
            if (dash == 2 && _eocDash > 0)
            {
                if (_eocHit == null) EocBash();
                else if (!(c.Left && _vel.x < 0f) && !(c.Right && _vel.x > 0f)) _vel.x *= 0.95f;
            }
            if (_dashDelay > 0)
            {
                if (_eocDash > 0) _eocDash--;
                if (_eocDash == 0) _eocHit = null;
                _dashDelay--;
                return;
            }
            if (_dashDelay < 0)
            {
                if (dash <= 0) return;
                DashTrailDust(dash);
                float outer = dash == 2 ? 0.985f : 0.992f, inner = dash == 2 ? 0.94f : 0.96f, cap = _dashCap, fast = 12f;
                if (_vel.x > fast || _vel.x < -fast) { _vel.x *= outer; return; }
                if (_vel.x > cap || _vel.x < -cap) { _vel.x *= inner; return; }
                _dashDelay = dash == 2 ? 30 : 20;
                if (_vel.x < 0f) _vel.x = -cap;
                else if (_vel.x > 0f) _vel.x = cap;
                return;
            }
            if (dash <= 0 || mountBlocks) return;
            if (_dashTime > 0) _dashTime--;
            if (_dashTime < 0) _dashTime++;
            int dir = 0;
            if (c.Right && _releaseRight)
            {
                if (_dashTime > 0) dir = 1; else _dashTime = 15;
            }
            else if (c.Left && _releaseLeft)
            {
                if (_dashTime < 0) dir = -1; else _dashTime = -15;
            }
            if (dir == 0) return;
            _dashTime = 0;
            _vel.x = (dash == 2 ? 14.5f : 16.9f) * dir;
            int i = TerraCollision.Cell(_pos.x + W / 2 + dir * W / 2 + 2);
            if (_t.Solid(i, TerraCollision.Cell(_pos.y + 2f)) || _t.Solid(i, TerraCollision.Cell(_pos.y + H / 2))) _vel.x /= 2f;
            _dashDelay = -1;
            if (dash == 2) _eocDash = 15;
            DashStartFx(dash);
        }

        private void EocBash()
        {
            Room room = _p.room;
            float roomH = FineGrid.For(room).Height * 10f;
            var box = new Rect(_pos.x + _vel.x * 0.5f - 4f, _pos.y + _vel.y * 0.5f - 4f, W + 8, H + 8);
            Vector2 center = RealPos + new Vector2(W / 2, H / 2);
            foreach (Creature cr in Items.ItemUser.Targets(room))
            {
                if (!Items.ItemUser.Overlaps(cr, box, roomH)) continue;
                bool ghost = cr is Creatures.TerraCreature tc && tc.Spec.NoTileCollide;
                if (!ghost && !TerraCollision.CanHit(RealTiles, center, Core.TerraScale.ToTerra(cr.mainBodyChunk.pos, roomH))) continue;
                int hitDir = _vel.x < 0f ? -1 : _vel.x > 0f ? 1 : _dir;
                Items.ItemUser.Strike(_p, cr, (int)(30f * _stats.MeleeDamage), _stats.KbGlove ? 18f : 9f, hitDir, "EoCShield dash", _stats.MeleeCrit);
                _eocDash = 10;
                _dashDelay = 30;
                _vel.x = -hitDir * 9;
                _vel.y = -4f;
                PlayerHealth.For(_p).GiveImmuneTimeForCollisionAttack(4);
                _eocHit = cr;
                return;
            }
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
