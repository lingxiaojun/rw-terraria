using System;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Audio
{
    /// <summary>
    /// 泰拉音效入口。位置一律用房间坐标；按到镜头中心的距离换成泰拉 px 后线性衰减（2500 px 处为 0）并定声像（±960 px 到两端），
    /// 声源不在镜头所在房间时不播。总音量取雨世界的音效音量（环境类同，失焦时环境类静音）；游戏暂停时压住已在播的声音，取消暂停后接着播。
    /// </summary>
    internal static class TerraSound
    {
        internal static void Enable()
        {
            On.RainWorld.Update += (orig, self) =>
            {
                orig(self);
                Update();
            };
            On.RainWorldGame.ShutDownProcess += (orig, self) =>
            {
                orig(self);
                TrackedSoundPlayer.StopAll();
                SoundPool.StopAll();
            };
        }

        private static bool _held;

        private static void Update()
        {
            SoundPool.Collect();
            bool pause = Game?.GamePaused ?? false;
            if (pause != _held) SoundPool.HoldAll(_held = pause);
            TrackedSoundPlayer.Update();
        }

        internal static RainWorldGame Game => Custom.rainWorld?.processManager?.currentMainLoop as RainWorldGame;

        private static Options Opt => Custom.rainWorld != null && Custom.rainWorld.OptionsReady ? Custom.rainWorld.options : null;

        internal static float SoundVolume => Opt?.soundEffectsVolume ?? 0f;
        /// <summary>失焦静音（雨世界没有单独的环境音量）。</summary>
        internal static float AmbientVolume => Application.isFocused ? SoundVolume : 0f;
        internal static float MusicVolume => Opt?.musicVolume ?? 0f;
        internal static bool GameMenu => Game == null;

        /// <summary>声源减镜头中心，换成泰拉 px（y 向下）；room 为 null 时取镜头所在房间。听不到（无游戏、不同房间）返回 false。</summary>
        internal static bool Delta(Room room, Vector2 pos, out Vector2 delta)
        {
            delta = default;
            RoomCamera cam = Game?.cameras?[0];
            if (cam?.room == null || (room != null && room != cam.room)) return false;
            Vector2 d = pos - (cam.pos + cam.sSize * 0.5f);
            delta = new Vector2(d.x, -d.y) / TerraScale.Px;
            return true;
        }

        internal static SoundInstance Play(TerraSoundStyle style, Room room, Vector2 pos, float pitchOffset = 0f, float volumeScale = 1f) =>
            style == null ? null : Play(style.SoundId, room, pos, style.Style, style.Volume * volumeScale, pitchOffset + style.GetRandomPitch());

        internal static SoundInstance Play(int type, Room room, Vector2 pos, int style = 1, float volumeScale = 1f, float pitchOffset = 0f)
        {
            if (!Delta(room, pos, out Vector2 d)) return null;
            float toPlayer = d.magnitude;
            if (Game.FirstRealizedPlayer?.mainBodyChunk is BodyChunk c) toPlayer = (pos - c.pos).magnitude / TerraScale.Px;
            return LegacySoundPlayer.PlaySound(type, false, d, toPlayer, style, volumeScale, pitchOffset);
        }

        /// <summary>不带位置：界面声，不衰减不偏移。</summary>
        internal static SoundInstance PlayUi(TerraSoundStyle style, float pitchOffset = 0f, float volumeScale = 1f) =>
            style == null ? null : PlayUi(style.SoundId, style.Style, style.Volume * volumeScale, pitchOffset + style.GetRandomPitch());

        internal static SoundInstance PlayUi(int type, int style = 1, float volumeScale = 1f, float pitchOffset = 0f) =>
            LegacySoundPlayer.PlaySound(type, true, Vector2.zero, 0f, style, volumeScale, pitchOffset);

        /// <summary>循环到 condition 返回 false；位置随 ActiveSound.Position 更新。</summary>
        internal static ActiveSound PlayTrackedLooped(TerraSoundStyle style, Room room, Vector2 pos, Func<bool> condition, float? volume = null) =>
            TrackedSoundPlayer.Play(style, room, pos, volume, condition ?? (() => true));
    }
}
