using System;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Audio
{
    /// <summary>泰拉音效入口：位置用房间坐标，声源不在镜头所在房间时不播。</summary>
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
        internal static float AmbientVolume => Application.isFocused ? SoundVolume : 0f;
        internal static float MusicVolume => Opt?.musicVolume ?? 0f;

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

        internal static SoundInstance Play(int type, Room room, Vector2 pos, int style = 1, float volumeScale = 1f, float pitchOffset = 0f) =>
            Delta(room, pos, out Vector2 d) ? LegacySoundPlayer.PlaySound(type, false, d, style, volumeScale, pitchOffset) : null;

        internal static SoundInstance PlayFile(string path, Room room, Vector2 pos, float volumeScale = 1f) =>
            Delta(room, pos, out Vector2 d) ? LegacySoundPlayer.PlayClip(SoundBank.File(path), d, volumeScale) : null;

        internal static SoundInstance PlayUi(TerraSoundStyle style, float pitchOffset = 0f, float volumeScale = 1f) =>
            style == null ? null : PlayUi(style.SoundId, style.Style, style.Volume * volumeScale, pitchOffset + style.GetRandomPitch());

        internal static SoundInstance PlayUi(int type, int style = 1, float volumeScale = 1f, float pitchOffset = 0f) =>
            LegacySoundPlayer.PlaySound(type, true, Vector2.zero, style, volumeScale, pitchOffset);

        internal static ActiveSound PlayTrackedLooped(TerraSoundStyle style, Room room, Vector2 pos, Func<bool> condition) =>
            TrackedSoundPlayer.Play(style, room, pos, null, condition ?? (() => true));
    }
}
