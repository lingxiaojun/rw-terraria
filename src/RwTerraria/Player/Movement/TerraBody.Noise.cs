using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 雨世界生物靠听觉索敌（黑蜥蜴全靠听），泰拉移动不走雨世界的脚步与地形撞击，在这里补发噪音：
    // 着地奔跑每走一步（蛞蝓猫约 7 tick 一步、28 房间 px，折 45 泰拉 px）一次 150；落地按撞击速度照 PhysicalObject.TerrainImpact 的公式。
    internal sealed partial class TerraBody
    {
        private const float StepNoise = 150f, StepPx = 45f;
        private float _stepPx, _fallVel;
        private bool _airborne;

        private void EmitNoise()
        {
            if (_p.room == null) return;
            if (!(_vel.y == 0f && Supported()))
            {
                _airborne = true;
                _fallVel = Mathf.Max(_fallVel, _vel.y * _gravDir);
                _stepPx = 0f;
                return;
            }
            Vector2 feet = _t.ToFeet(_pos, W, H);
            if (_airborne)
            {
                _airborne = false;
                float speed = _fallVel * TerraScale.Px * TerraScale.FramesPerTick, k = speed * Mathf.Lerp(_p.bodyChunks[1].mass, 1f, 0.5f);
                if (speed > 4f && k > 0.5f) _p.room.InGameNoise(new global::Noise.InGameNoise(feet, Mathf.Lerp(350f, Mathf.Lerp(100f, 1500f, Mathf.InverseLerp(0.5f, 20f, k)), 0.5f), _p, 1f));
                _fallVel = 0f;
            }
            if ((_stepPx += Mathf.Abs(_vel.x)) < StepPx) return;
            _stepPx -= StepPx;
            _p.room.InGameNoise(new global::Noise.InGameNoise(feet, StepNoise, _p, 1f));
        }
    }
}
