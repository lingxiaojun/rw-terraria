using UnityEngine;

namespace RwTerraria.Core
{
    // 泰拉贴图按满亮度画，再按房间暗度向调色板黑色压暗。
    internal static class TerraLight
    {
        private const float NightVisionDark = 0.8f;
        private static int _tick = -1;
        private static Room _room;
        private static bool _nightVision, _blind;

        private static void Refresh(Room room)
        {
            if (_tick == TerraInput.Ticks && _room == room) return;
            _tick = TerraInput.Ticks;
            _room = room;
            _nightVision = PlayerSys.Senses.NightVision(room);
            _blind = PlayerSys.Senses.Blind(room);
        }

        internal static bool NightVision(Room room)
        {
            Refresh(room);
            return _nightVision;
        }

        internal static bool Blind(Room room)
        {
            Refresh(room);
            return _blind;
        }

        internal static float DecayScale(Room room) => (NightVision(room) ? 1.03f : 1f) * (Blind(room) ? 0.95f : 1f);

        internal static float Darkness(Room room, Vector2 roomPos) =>
            room.Darkness(roomPos) * (1f - room.LightSourceExposure(roomPos)) * (NightVision(room) ? NightVisionDark : 1f);

        internal static Color Tint(Room room, RoomCamera rCam, Vector2 roomPos) =>
            Color.Lerp(Color.white, rCam.currentPalette.blackColor, Mathf.Min(0.72f, 0.6f * Darkness(room, roomPos)));

        // 精灵颜色只能与贴图相乘，雾色只取色相。
        private const float BaseDark = 0.3f, MaxDark = 0.85f, ItemBaseDark = 0.12f, ItemMaxDark = 0.6f, HueMix = 0.3f, FogMix = 0.3f;
        private const int ObjectDepth = 5;
        private static int _frame = -1;
        private static RoomCamera _cam;
        private static Color _ambient;

        internal static Color Object(Room room, RoomCamera rCam, Vector2 roomPos, bool item = false)
        {
            RoomPalette p = rCam.currentPalette;
            if (_frame != Time.frameCount || _cam != rCam)
            {
                _frame = Time.frameCount;
                _cam = rCam;
                _ambient = Color.Lerp(Color.white, Hue(p.texture.GetPixel(ObjectDepth, 4)), HueMix);
                _ambient = Color.Lerp(_ambient, Hue(p.fogColor), FogMix * p.fogAmount);
            }
            float exposure = room.LightSourceExposure(roomPos);
            float dark = room.Darkness(roomPos) * (1f - exposure) * (NightVision(room) ? NightVisionDark : 1f);
            float k = Mathf.Lerp((item ? ItemBaseDark : BaseDark) * (1f - exposure), item ? ItemMaxDark : MaxDark, dark);
            Color c = Color.Lerp(_ambient, p.blackColor, k);
            c.a = 1f;
            return c;
        }

        private static Color Hue(Color c)
        {
            float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            return m < 0.01f ? Color.white : new Color(c.r / m, c.g / m, c.b / m);
        }
    }
}
