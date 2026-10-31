using System;
using System.Collections.Generic;
using System.IO;
using RwTerraria.Core;
using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.Audio
{
    /// <summary>从本机泰拉 Content/Sounds 按需读出 AudioClip 并缓存（读不出的也记下，不再重试）。</summary>
    internal static class SoundBank
    {
        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>();
        private static readonly Dictionary<int, AudioClip> TrackableClips = new Dictionary<int, AudioClip>();

        /// <summary>asset 为泰拉资源名，如 "Sounds/Item_1"；取不到返回 null。</summary>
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
