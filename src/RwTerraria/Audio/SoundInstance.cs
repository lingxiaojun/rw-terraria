using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Audio
{
    internal enum SoundState { Playing, Stopped }

    /// <summary>Pitch 以八度计，Unity 播放速率 = 2^Pitch。</summary>
    internal sealed class SoundInstance
    {
        internal readonly AudioClip Clip;
        private float _volume = 1f, _pan, _pitch;
        private bool _looped;
        private SoundPool.Slot _slot;

        internal SoundInstance(AudioClip clip) { Clip = clip; }

        internal float Volume { get => _volume; set { _volume = Mathf.Clamp01(value); Apply(); } }
        internal float Pan { get => _pan; set { _pan = Mathf.Clamp(value, -1f, 1f); Apply(); } }
        internal float Pitch { get => _pitch; set { _pitch = Mathf.Clamp(value, -1f, 1f); Apply(); } }
        internal bool IsLooped { get => _looped; set { _looped = value; if (Owned) _slot.Source.loop = value; } }

        private bool Owned => _slot != null && _slot.Owner == this;

        internal SoundState State
        {
            get
            {
                if (!Owned) return SoundState.Stopped;
                if (!_slot.Source.isPlaying && !_slot.HeldByPause) { SoundPool.Release(_slot); return SoundState.Stopped; }
                return SoundState.Playing;
            }
        }

        internal void Play()
        {
            if (Owned) return;
            _slot = SoundPool.Acquire(this);
            if (_slot == null) return;
            AudioSource src = _slot.Source;
            src.clip = Clip;
            src.loop = _looped;
            src.time = 0f;
            Apply();
            src.Play();
        }

        internal void Stop()
        {
            if (!Owned) return;
            _slot.Source.Stop();
            SoundPool.Release(_slot);
        }

        private void Apply()
        {
            if (!Owned) return;
            AudioSource src = _slot.Source;
            src.volume = _volume;
            src.panStereo = _pan;
            src.pitch = Mathf.Pow(2f, _pitch);
        }
    }

    internal static class SoundPool
    {
        internal sealed class Slot
        {
            internal AudioSource Source;
            internal SoundInstance Owner;
            internal float Started;
            internal bool HeldByPause;
        }

        internal const int Max = 64;
        private static readonly List<Slot> Slots = new List<Slot>();
        private static GameObject _root;

        internal static Slot Acquire(SoundInstance owner)
        {
            Slot free = null, oldest = null;
            foreach (Slot s in Slots)
            {
                if (s.Owner == null || s.Owner.State == SoundState.Stopped) { free = s; break; }
                if (!s.Source.loop && (oldest == null || s.Started < oldest.Started)) oldest = s;
            }
            if (free == null && Slots.Count < Max) free = Create();
            if (free == null && oldest != null) { oldest.Owner.Stop(); free = oldest; }
            if (free == null) return null;
            free.Owner = owner;
            free.Started = Time.unscaledTime;
            free.HeldByPause = false;
            return free;
        }

        internal static void Release(Slot s)
        {
            s.Owner = null;
            s.HeldByPause = false;
            s.Source.clip = null;
        }

        internal static void HoldAll(bool hold)
        {
            foreach (Slot s in Slots)
            {
                if (s.Owner == null) continue;
                if (hold && !s.HeldByPause && s.Source.isPlaying) { s.Source.Pause(); s.HeldByPause = true; }
                else if (!hold && s.HeldByPause)
                {
                    s.HeldByPause = false;
                    if (s.Owner.State == SoundState.Playing) s.Source.UnPause();
                }
            }
        }

        internal static void StopAll()
        {
            foreach (Slot s in Slots) s.Owner?.Stop();
        }

        internal static void Collect()
        {
            foreach (Slot s in Slots) if (s.Owner != null) _ = s.Owner.State;
        }

        private static Slot Create()
        {
            if (_root == null)
            {
                _root = new GameObject("RwTerraria.Sounds");
                Object.DontDestroyOnLoad(_root);
            }
            var go = new GameObject("TerraSound" + Slots.Count);
            go.transform.SetParent(_root.transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            var s = new Slot { Source = src };
            Slots.Add(s);
            return s;
        }
    }
}
