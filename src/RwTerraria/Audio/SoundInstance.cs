using System.Collections.Generic;
using UnityEngine;

namespace RwTerraria.Audio
{
    internal enum SoundState { Playing, Paused, Stopped }

    /// <summary>
    /// 对应 XNA SoundEffectInstance：Volume 0~1（线性）、Pan -1~1、Pitch 以八度计 -1~1（Unity 播放速率 = 2^Pitch）。
    /// 播放时才从池里借一个 AudioSource，停止或播完即归还。
    /// </summary>
    internal sealed class SoundInstance
    {
        internal readonly AudioClip Clip;
        private float _volume = 1f, _pan, _pitch;
        private bool _looped, _paused;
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
                if (_paused) return SoundState.Paused;
                if (!_slot.Source.isPlaying && !_slot.HeldByPause) { SoundPool.Release(_slot); return SoundState.Stopped; }
                return SoundState.Playing;
            }
        }

        internal void Play()
        {
            if (Owned)
            {
                if (_paused) Resume();
                return;
            }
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
            _paused = false;
        }

        internal void Pause()
        {
            if (State != SoundState.Playing) return;
            _slot.Source.Pause();
            _paused = true;
        }

        internal void Resume()
        {
            if (!Owned || !_paused) return;
            _paused = false;
            if (!_slot.HeldByPause) _slot.Source.UnPause();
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

    /// <summary>复用的 AudioSource 池；满了时挤掉最早开始的非循环声音。</summary>
    internal static class SoundPool
    {
        internal sealed class Slot
        {
            internal AudioSource Source;
            internal SoundInstance Owner;
            internal float Started;
            /// <summary>被游戏暂停压住（恢复时继续）。</summary>
            internal bool HeldByPause;
        }

        internal const int Max = 64;
        private static readonly List<Slot> Slots = new List<Slot>();
        private static GameObject _root;

        internal static int Active
        {
            get
            {
                int n = 0;
                foreach (Slot s in Slots) if (s.Owner != null && s.Owner.State != SoundState.Stopped) n++;
                return n;
            }
        }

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

        /// <summary>游戏暂停时压住正在播的声音，取消暂停时放开；暂停期间新播的（界面声）不受影响。</summary>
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

        /// <summary>归还播完的。</summary>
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
