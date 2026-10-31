using UnityEngine;

namespace RwTerraria.Core
{
    // 泰拉贴图按满亮度画，再按房间暗度（扣除光源照亮）向调色板黑色压暗；夜视时暗度 ×0.8。世界物体另走 Object。
    // 黑暗减益（blind）：泰拉全局亮度 1.2 降为 1，整个画面乘 1/1.2（Senses 盖层）。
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

        // 世界物体（家具、掉落物等）仿雨世界物体 ApplyPalette：Lerp(底色, 调色板黑色, 暗度) 并混入雾色。
        // 精灵颜色只能与贴图相乘，雾色与前景深度处的调色板色只取色相；底压让亮房间里的物体也沉进调色板，被光源照到的部分减免。
        private const float BaseDark = 0.3f, MaxDark = 0.85f, ItemBaseDark = 0.12f, ItemMaxDark = 0.6f, HueMix = 0.3f, FogMix = 0.3f;
        private const int ObjectDepth = 5;
        private static int _frame = -1;
        private static RoomCamera _cam;
        private static Color _ambient;

        /// <summary>item：掉落物，压暗上限更低以免找不到。</summary>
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
