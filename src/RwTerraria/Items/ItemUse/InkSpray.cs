using RWCustom;
using Smoke;
using UnityEngine;

namespace RwTerraria.Items
{
    // 墨囊弹落点喷一次墨：约 220 tick 的黑雾，其中三团大黑雾遮挡视野。
    internal sealed class InkSpray : UpdatableAndDeletable
    {
        private readonly Vector2 _pos;
        private BlackHaze _smoke;
        private float _ink = 1f;
        private int _clouds;
        private Vector2 _dir = Vector2.up, _toDir = Vector2.up;

        internal InkSpray(Vector2 pos) => _pos = pos;

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (_smoke == null)
            {
                _smoke = new BlackHaze(room, _pos);
                room.AddObject(_smoke);
            }
            _ink = Mathf.Max(0f, _ink - 1f / 220f);
            _dir = Vector3.Slerp(_dir, _toDir, 0.2f);
            if (Random.value < 0.1f) _toDir = Custom.DegToVec(-90f + 180f * Random.value);
            _smoke.MoveTo(_pos, eu);
            _smoke.EmitSmoke(_dir * 20f, 1f);
            if ((1f - _ink) * 3f > _clouds)
            {
                _smoke.EmitBigSmoke(Mathf.InverseLerp(2f, 0f, _clouds));
                _clouds++;
            }
            if (_ink <= 0f) Destroy();
        }
    }
}
