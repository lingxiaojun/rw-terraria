using UnityEngine;

namespace RwTerraria.PlayerSys
{
    internal sealed partial class TerraBody
    {
        private int _wingFrame, _wingFrameCounter, _visWings, _miscCounter;
        private float _mirosFlap;

        private void GrappleWingFrame()
        {
            bool slow = _vel.magnitude < 2f, wetStill = _wet && _vel.y > -0.02f && _vel.y < 0.02f;
            _wingFrame = wetStill || slow || _vel.y == 0f ? 0 : 1;
        }

        private void PulleyWingFrame() => _wingFrame = 0;

        private void GlideWingFrame()
        {
            int w = _visWings;
            if (w == Items.RwItems.MirosWings) { MirosFlap(true); return; }
            if (w == Items.RwItems.CentiwingWings) _wingFrame = 1;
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

        private void WingFrame(bool flap)
        {
            int w = _visWings;
            bool flapping = flap || _jump > 0;
            if (w == Items.RwItems.MirosWings)
            {
                if (flapping) MirosFlap(false);
                else _wingFrame = _vel.y != 0f ? 1 : 0;
                return;
            }
            int delay = 4, count = 4, loopTo = 0;
            if (w == Items.RwItems.CentiwingWings) { count = 6; loopTo = 2; delay = 1; }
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
