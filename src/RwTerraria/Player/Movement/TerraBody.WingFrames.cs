using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 泰拉翅膀动画帧：每泰拉帧按外观翅膀种类、是否在扇动（飞行或 jump 帧内）、空中与否推进。
    internal sealed partial class TerraBody
    {
        private int _wingFrame, _wingFrameCounter, _visWings, _miscCounter;
        private float _mirosFlap;

        private void GrappleWingFrame()
        {
            bool slow = _vel.magnitude < 2f, wetStill = _wet && _vel.y > -0.02f && _vel.y < 0.02f;
            _wingFrame = wetStill || slow || _vel.y == 0f ? 0 : 1;
            if (_visWings == 4) _wingFrame = 3;
        }

        private void PulleyWingFrame() => _wingFrame = _visWings == 4 ? 3 : 0;

        private void GlideWingFrame()
        {
            int w = _visWings;
            if (w == 4)
            {
                if (++_wingFrameCounter > 4)
                {
                    _wingFrame++;
                    _wingFrameCounter = 0;
                    if (_wingFrame >= 3) _wingFrame = 0;
                }
                return;
            }
            if (w == Items.RwItems.MirosWings) { MirosFlap(true); return; }
            if (w == 12) _wingFrame = 3;
            else if (w == Items.RwItems.CentiwingWings) _wingFrame = 1;
            else _wingFrame = 2;
        }

        private void MirosFlap(bool descending)
        {
            float step = (_mirosFlap < 0.5f ? 1f / 30f : 0.02f) - (descending ? 1f / 70f : 0f);
            _mirosFlap = (_mirosFlap + step * 40f / 60f) % 1f;
            _wingFrame = 2 + Mathf.Min(5, (int)(_mirosFlap * 6f));
            float s = Mathf.Sin(Mathf.PI * 2f * _mirosFlap);
            _woosh = Mathf.Abs(s) * (descending ? 0.3f : 0.8f);
            _wooshPitch = Mathf.Lerp(0.8f, 1.4f, (s + 1f) / 2f);
        }

        private void Sequence(int step, int last, params int[] frames)
        {
            _wingFrameCounter++;
            for (int i = 0; i < frames.Length; i++)
                if (_wingFrameCounter < step * (i + 1) - (i == frames.Length - 1 ? 1 : 0)) { _wingFrame = frames[i]; return; }
            _wingFrame = last;
            _wingFrameCounter = 0;
        }

        private void WingFrame(in Controls c, bool flap)
        {
            int w = _visWings;
            bool flapping = flap || _jump > 0;
            if (w == 4)
            {
                if (flapping)
                {
                    WingRocketSound(13, 60);
                    JetpackWingDust(c.Up);
                    if (++_wingFrameCounter > 4)
                    {
                        _wingFrame++;
                        _wingFrameCounter = 0;
                        if (_wingFrame >= 3) _wingFrame = 0;
                    }
                }
                else if (!c.Jump || _vel.y == 0f) _wingFrame = 3;
                return;
            }
            if (w == Items.RwItems.MirosWings)
            {
                if (flapping) MirosFlap(false);
                else _wingFrame = _vel.y != 0f ? 1 : 0;
                return;
            }
            if (w == 12)
            {
                if (flapping) Sequence(5, 2, 1, 2, 3, 2);
                else _wingFrame = _vel.y != 0f ? 2 : 0;
                return;
            }
            int delay = 4, count = 4, loopTo = 0;
            if (w == Items.RwItems.CentiwingWings) { count = 6; loopTo = 2; delay = 2; }
            if (flapping)
            {
                if (++_wingFrameCounter > delay)
                {
                    _wingFrame++;
                    _wingFrameCounter = 0;
                    if (_wingFrame >= count) _wingFrame = loopTo;
                }
            }
            else if (_vel.y != 0f) _wingFrame = 1;
            else _wingFrame = 0;
        }
    }
}
