using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 蛛牙匕首右键扑刺：蓄势后朝光标冲出，撞到的第一个敌人吃三倍伤害并被钉住。
    internal sealed partial class TerraBody
    {
        private const int LungeWind = 30, LungeDash = 18, LungeCooldown = 60, LungeFreeze = 5, LungeKickImmune = 24, PinTicks = 12;
        private const float LungeSpeed = 12f, LungeExit = 0.35f, LungeBack = 0.5f;
        private static readonly Vector2 LungeKick = new Vector2(5f, -4.5f);
        private int _lungeWind, _lungeDash, _lungeFreeze, _lungeCd, _lungeDamage, _lungeCrit;
        private float _lungeKb;
        private Vector2 _lungeDir, _lungeFrom;

        internal bool Lunging => _lungeWind > 0 || _lungeDash > 0 || _lungeFreeze > 0;
        internal Vector2 LungeDir => _lungeDir;
        internal float LungeWindup => _lungeWind > 0 ? 1f - (float)_lungeWind / LungeWind : 1f;

        /// <summary>dir 为泰拉坐标（y 向下）；damage 已是三倍并计入近战加成。</summary>
        internal bool Lunge(Vector2 dir, int damage, float knockBack, int crit)
        {
            if (_lungeCd > 0 || Lunging || Slamming || _steed != null || _sitting || Crawling || _pulley || HeldOrHooked || dir == Vector2.zero) return false;
            _lungeDir = dir.normalized;
            _lungeWind = LungeWind;
            _lungeCd = LungeWind + LungeDash + LungeCooldown;
            _lungeDamage = damage;
            _lungeKb = knockBack;
            _lungeCrit = crit;
            return true;
        }

        private bool HeldOrHooked => PlayerHold.Grabbed(_p) || Projectiles.Grapples.Latched(_p, out _, out _);

        private void StopLunge() => _lungeWind = _lungeDash = _lungeFreeze = 0;

        private void LungeFrame(ref Controls c)
        {
            if (_lungeCd > 0) _lungeCd--;
            if (Lunging && HeldOrHooked) StopLunge();
            if (_lungeWind > 0)
            {
                c = default;
                _vel.x = -Mathf.Sign(_lungeDir.x) * LungeBack;
                if (--_lungeWind == 0)
                {
                    _lungeDash = LungeDash;
                }
                return;
            }
            if (_lungeFreeze > 0)
            {
                c = default;
                _vel = Vector2.zero;
                if (--_lungeFreeze == 0)
                {
                    _vel = new Vector2(-Mathf.Sign(_lungeDir.x) * LungeKick.x, LungeKick.y);
                    PlayerHealth.For(_p).Immune = Mathf.Max(PlayerHealth.For(_p).Immune, LungeKickImmune);
                }
                return;
            }
            if (_lungeDash <= 0) return;
            c = default;
            if (_lungeDash < LungeDash && Vector2.Dot(_pos - _lungeFrom, _lungeDir) < LungeSpeed * 0.5f)
            {
                _lungeDash = 0;
                _vel = _lungeDir * (LungeSpeed * LungeExit);
                return;
            }
            _lungeFrom = _pos;
            _vel = _lungeDir * LungeSpeed;
            PlayerHealth h = PlayerHealth.For(_p);
            h.Immune = Mathf.Max(h.Immune, 2);
            if (LungeHit()) return;
            if (--_lungeDash == 0)
            {
                _vel *= LungeExit;
            }
        }

        private bool LungeHit()
        {
            Room room = _p.room;
            float roomH = WorldSys.FineGrid.For(room).Height * 10f;
            var box = new Rect(_pos.x + _vel.x * 0.5f - 4f, _pos.y + _vel.y * 0.5f - 4f, W + 8, H + 8);
            foreach (Creature cr in Items.ItemUser.Targets(room, Projectiles.Targeting.AimedFriends(_p)))
            {
                if (!Items.ItemUser.Overlaps(cr, box, roomH)) continue;
                int dir = _lungeDir.x < 0f ? -1 : 1;
                Items.ItemUser.Strike(_p, cr, _lungeDamage, _lungeKb, dir, "Spider fang lunge", _lungeCrit, weapon: VanillaDataSys.ItemDef.Get(Items.RwItems.SpiderFangDagger), at: _p.mainBodyChunk.pos);
                if (!Combat.CreatureHealth.For(cr).Boss) cr.Stun(PinTicks);
                _lungeDash = 0;
                _lungeFreeze = LungeFreeze;
                _lungeCd = 0;
                _vel = Vector2.zero;
                PlayerHealth.For(_p).Immune = Mathf.Max(PlayerHealth.For(_p).Immune, LungeFreeze + 2);
                return true;
            }
            return false;
        }
    }
}
