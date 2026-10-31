using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Items
{
    // 弹幕 AI 读写的玩家状态，泰拉空间。
    internal sealed partial class ItemUser
    {
        internal Player Player => _p;
        // 身体框的唯一真源在 PlayerBody，这些是只读转发
        private PlayerBody PB => PlayerBody.For(_p);
        internal Vector2 Center => PB.Center;
        internal Vector2 TopLeft => PB.TopLeft;
        internal Rect Hitbox => PB.Hitbox;
        internal Rect Body => PB.Body;
        internal Vector2 Velocity => PB.Velocity;
        internal Vector2 MouseWorld => _mouse;
        internal int Direction => _dir;
        internal float RoomH => _roomH;
        internal bool ControlUseItem => _control;
        internal bool Channel => _channel;
        internal int ItemAnimation => _itemAnimation;
        internal bool Attacking => _itemAnimation > 0 && (_def?.Damage ?? 0) > 0;
        internal int ItemAnimationMax => _itemAnimationMax;
        internal PlayerStats Stats => PlayerStats.Of(_p);

        internal float ItemRotation
        {
            get => _itemRotation;
            set => _itemRotation = value;
        }

        internal void ChangeDir(int dir)
        {
            if (dir != 0) _dir = dir;
        }

        internal void SetDummyItemTime(int frames)
        {
            _itemAnimation = frames;
            _itemTime = frames;
        }

        internal void MatchItemTimeToItemAnimation() => _itemTime = _itemAnimation;

        internal void FaceTowards(Vector2 target)
        {
            Vector2 d = target - Center;
            if (d.sqrMagnitude < 1e-4f) return;
            _itemRotation = Mathf.Atan2(d.y * _dir, d.x * _dir);
        }

        internal Vector2 ArmPosition
        {
            get
            {
                int frame = BodyFrame();
                Vector2 v = OnHand[Mathf.Clamp(frame, 0, OnHand.Length - 1)] * 2f;
                if (_dir != 1) v.x = 40f - v.x;
                v -= new Vector2(40f - TerraScale.PlayerW, 56f - TerraScale.PlayerH) / 2f;
                return _pos + v;
            }
        }

        private static readonly Vector2[] OnHand =
        {
            new Vector2(6, 19), new Vector2(5, 10), new Vector2(12, 10), new Vector2(13, 17), new Vector2(12, 19), new Vector2(5, 10), new Vector2(7, 17),
            new Vector2(6, 16), new Vector2(6, 16), new Vector2(6, 16), new Vector2(6, 17), new Vector2(7, 17), new Vector2(7, 17), new Vector2(7, 17),
            new Vector2(8, 17), new Vector2(9, 16), new Vector2(9, 12), new Vector2(8, 17), new Vector2(7, 17), new Vector2(7, 17),
        };

        // 须与画面层的使用身体帧一致
        private int BodyFrame()
        {
            if (_itemAnimation <= 0 || _def == null) return 0;
            float frac = (float)_itemAnimation / Mathf.Max(1, _itemAnimationMax);
            switch (_def.UseStyle)
            {
                case 1: case 13: return frac < 0.333f ? 3 : frac < 0.666f ? 2 : 1;
                case 2: case 3: return 3;
                case 4: return 2;
                case 5:
                {
                    float r = _itemRotation * _dir;
                    return r < -0.75f ? 2 : r > 0.6f ? 4 : 3;
                }
                default: return 0;
            }
        }
    }
}
