using System;
using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Audio
{
    /// <summary>从本机泰拉 Content/Sounds 或 mod 内容目录的 wav 读出 AudioClip 并缓存。</summary>
    internal static class SoundBank
    {
        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<int, AudioClip> TrackableClips = new Dictionary<int, AudioClip>();

        internal static AudioClip Get(string asset)
        {
            if (Clips.TryGetValue(asset, out AudioClip c)) return c;
            return Clips[asset] = Load(asset);
        }

        internal static AudioClip Trackable(int id)
        {
            if (TrackableClips.TryGetValue(id, out AudioClip c)) return c;
            if (id < 0 || id >= TerraSoundID.TrackableLegacySoundCount) return null;
            return TrackableClips[id] = Get("Sounds/Custom/" + TerraSoundID.GetTrackableLegacySoundPath(id));
        }

        internal static AudioClip File(string path)
        {
            if (Clips.TryGetValue(path, out AudioClip c)) return c;
            return Clips[path] = LoadWav(path);
        }

        private static AudioClip LoadWav(string path)
        {
            try
            {
                byte[] b = System.IO.File.ReadAllBytes(Path.Combine(ContentDb.Dir, path));
                int channels = BitConverter.ToInt16(b, 22), rate = BitConverter.ToInt32(b, 24), at = 12;
                while (at + 8 <= b.Length && !(b[at] == 'd' && b[at + 1] == 'a' && b[at + 2] == 't' && b[at + 3] == 'a')) at += 8 + BitConverter.ToInt32(b, at + 4);
                int bytes = BitConverter.ToInt32(b, at + 4);
                var samples = new float[bytes / 2];
                for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f;
                AudioClip clip = AudioClip.Create(path, samples.Length / channels, channels, rate, false);
                clip.SetData(samples, 0);
                return clip;
            }
            catch (Exception e)
            {
                Log.Warn($"mod sound: {path}: {e.GetType().Name} {e.Message}");
                return null;
            }
        }

        private static AudioClip Load(string asset)
        {
            string dir = TerrariaInstall.ContentDir;
            if (dir == null) return null;
            string path = Path.Combine(dir, asset.Replace('/', Path.DirectorySeparatorChar) + ".xnb");
            try
            {
                XnbSound s = XnbSoundReader.Read(path);
                AudioClip clip = AudioClip.Create(asset, s.Frames, s.Channels, s.SampleRate, false);
                clip.SetData(s.Samples, 0);
                return clip;
            }
            catch (Exception e)
            {
                Log.Warn($"terra sound: {asset}: {e.GetType().Name} {e.Message}");
                return null;
            }
        }
    }
}
