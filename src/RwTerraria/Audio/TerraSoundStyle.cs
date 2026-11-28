using System;
using System.Collections.Generic;

namespace RwTerraria.Audio
{
    internal enum TerraSoundType { Sound, Ambient, Music }

    /// <summary>声音风格：SoundId 为类别，Style 在 [style, style + Variations) 里随机；类别 42 时是可追踪声音序号。</summary>
    internal sealed class TerraSoundStyle
    {
        private static readonly Random Random = new Random();

        private readonly int _style;
        internal readonly int SoundId, Variations;
        internal readonly float Volume, PitchVariance;
        internal readonly TerraSoundType Type;

        internal TerraSoundStyle(int soundId, int style, int variations = 1, TerraSoundType type = TerraSoundType.Sound, float volume = 1f, float pitchVariance = 0f)
        {
            SoundId = soundId;
            _style = style;
            Variations = variations;
            Type = type;
            Volume = volume;
            PitchVariance = pitchVariance;
        }

        internal int Style => Variations != 1 ? Random.Next(_style, _style + Variations) : _style;
        internal bool IsTrackable => SoundId == TerraSoundID.Trackable;

        internal float GetRandomPitch() => (float)Random.NextDouble() * PitchVariance - PitchVariance * 0.5f;

        internal TerraSoundStyle WithVolume(float volume) => new TerraSoundStyle(SoundId, _style, Variations, Type, volume, PitchVariance);
        internal TerraSoundStyle WithPitchVariance(float pv) => new TerraSoundStyle(SoundId, _style, Variations, Type, Volume, pv);

        public override string ToString() => IsTrackable ? "Custom/" + TerraSoundID.GetTrackableLegacySoundPath(_style) + (Variations != 1 ? "×" + Variations : "") : SoundId + ":" + _style;

        internal static TerraSoundStyle Parse(object o)
        {
            if (!(o is Dictionary<string, object> d)) return null;
            int id = Core.ContentDb.Int(d, "id", -1), variations = Core.ContentDb.Int(d, "var", 1);
            int style = id == TerraSoundID.Trackable ? TerraSoundID.TrackableIndex(Core.ContentDb.Str(d, "custom"), variations) : Core.ContentDb.Int(d, "style", 1);
            return new TerraSoundStyle(id, style, variations, (TerraSoundType)Core.ContentDb.Int(d, "kind", 0),
                Core.ContentDb.Float(d, "vol", 1f), Core.ContentDb.Float(d, "pv", 0f));
        }
    }
}
