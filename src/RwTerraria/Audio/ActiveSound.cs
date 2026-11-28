using System;
using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Audio
{
    /// <summary>可追踪声音；Position 为房间坐标。</summary>
    internal sealed class ActiveSound
    {
        internal readonly TerraSoundStyle Style;
        internal readonly Room Room;
        internal Vector2 Position;
        internal float Volume = 1f, Pitch;
        internal Func<bool> Condition;
        internal SoundInstance Sound { get; private set; }

        internal bool IsPlaying => Sound != null && Sound.State == SoundState.Playing;

        internal ActiveSound(TerraSoundStyle style, Room room, Vector2 position, float? volume, Func<bool> loopCondition)
        {
            Style = style;
            Room = room;
            Position = position;
            if (volume.HasValue) Volume = volume.Value;
            AudioClip clip = SoundBank.Trackable(style.Style);
            if (clip == null) return;
            Sound = new SoundInstance(clip);
            Sound.Pitch += style.GetRandomPitch();
            Pitch = Sound.Pitch;
            if (loopCondition != null)
            {
                Sound.IsLooped = true;
                Condition = loopCondition;
            }
            else Sound.Volume = DetermineIntendedVolume();
            Sound.Play();
            Update();
        }

        internal void Stop() => Sound?.Stop();

        internal void Update()
        {
            if (Sound == null) return;
            if (Condition != null && !Condition())
            {
                Sound.Stop();
                return;
            }
            Sound.Volume = DetermineIntendedVolume();
            Sound.Pitch = Pitch;
        }

        private float DetermineIntendedVolume()
        {
            float v = 0f;
            if (TerraSound.Delta(Room, Position, out Vector2 d))
            {
                Sound.Pan = Mathf.Clamp(d.x / (LegacySoundPlayer.MaxWorldViewWidth * 0.5f), -1f, 1f);
                v = Mathf.Clamp01(1f - d.magnitude / LegacySoundPlayer.SoundAttenuationDistance);
            }
            v *= Style.Volume * Volume;
            switch (Style.Type)
            {
                case TerraSoundType.Sound: v *= TerraSound.SoundVolume; break;
                case TerraSoundType.Ambient: v *= TerraSound.AmbientVolume; break;
                case TerraSoundType.Music: v *= TerraSound.MusicVolume; break;
            }
            return Mathf.Clamp01(v);
        }
    }

    internal static class TrackedSoundPlayer
    {
        private static readonly List<ActiveSound> Tracked = new List<ActiveSound>();

        internal static ActiveSound Play(TerraSoundStyle style, Room room, Vector2 position, float? volume, Func<bool> loopCondition)
        {
            if (style == null || !style.IsTrackable) return null;
            if (!TerraSound.Delta(room, position, out Vector2 d) || d.sqrMagnitude > 100000000f) return null;
            return Add(new ActiveSound(style, room, position, volume, loopCondition));
        }

        private static ActiveSound Add(ActiveSound s)
        {
            if (s.Sound == null) return null;
            Tracked.Add(s);
            return s;
        }

        internal static void Update()
        {
            for (int i = Tracked.Count - 1; i >= 0; i--)
            {
                ActiveSound s = Tracked[i];
                try
                {
                    s.Update();
                    if (!s.IsPlaying) Tracked.RemoveAt(i);
                }
                catch (Exception) { Tracked.RemoveAt(i); }
            }
        }

        internal static void Shift(Room room, float dx)
        {
            foreach (ActiveSound s in Tracked)
                if (s.Room == room) s.Position.x += dx;
        }

        internal static void StopAll()
        {
            foreach (ActiveSound s in Tracked) s.Stop();
            Tracked.Clear();
        }
    }
}
