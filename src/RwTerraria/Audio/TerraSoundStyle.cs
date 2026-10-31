using System;
using System.Collections.Generic;
using System.Globalization;

namespace RwTerraria.Audio
{
    internal enum TerraSoundType { Sound, Ambient, Music }

    /// <summary>
    /// 声音风格（含音量与随机音调）：SoundId 为声音类别 type，
    /// Style 在 [style, style + Variations) 里随机；SoundId 42 时 Style 是 Sounds/Custom 下的可追踪声音序号。
    /// </summary>
    internal sealed class TerraSoundStyle
    {
        private static readonly Random Random = new Random();

        private readonly int _style;
        internal readonly int SoundId, Variations, MaxTrackedInstances;
        internal readonly float Volume = 1f, PitchVariance;
        internal readonly TerraSoundType Type;

        internal TerraSoundStyle(int soundId, int style, TerraSoundType type = TerraSoundType.Sound, int maxTrackedInstances = 0)
            : this(soundId, style, 1, type, maxTrackedInstances) { }

        internal TerraSoundStyle(int soundId, int style, int variations, TerraSoundType type = TerraSoundType.Sound, int maxTrackedInstances = 0)
            : this(soundId, style, variations, type, 1f, 0f, maxTrackedInstances) { }

        private TerraSoundStyle(int soundId, int style, int variations, TerraSoundType type, float volume, float pitchVariance, int maxTrackedInstances)
        {
            SoundId = soundId;
            _style = style;
            Variations = variations;
            Type = type;
            Volume = volume;
            PitchVariance = pitchVariance;
            MaxTrackedInstances = maxTrackedInstances;
        }

        internal int Style => Variations != 1 ? Random.Next(_style, _style + Variations) : _style;
        internal bool IsTrackable => SoundId == TerraSoundID.Trackable;

        internal float GetRandomPitch() => (float)Random.NextDouble() * PitchVariance - PitchVariance * 0.5f;

        internal TerraSoundStyle WithVolume(float volume) => new TerraSoundStyle(SoundId, _style, Variations, Type, volume, PitchVariance, MaxTrackedInstances);
        internal TerraSoundStyle WithPitchVariance(float pv) => new TerraSoundStyle(SoundId, _style, Variations, Type, Volume, pv, MaxTrackedInstances);

        private string Key => string.Format(CultureInfo.InvariantCulture, "{0}/{1}/{2}/{3}/{4}/{5}/{6}", SoundId, _style, Variations, Volume, PitchVariance, MaxTrackedInstances, (int)Type);

        public override string ToString() => IsTrackable ? "Custom/" + TerraSoundID.GetTrackableLegacySoundPath(_style) + (Variations != 1 ? "×" + Variations : "") : SoundId + ":" + _style;

        private static Dictionary<string, TerraSoundStyle> _interned;

        /// <summary>
        /// 原版数据导出的声音（{ id, style | custom, var, vol, pv, max, kind }）；null 为无声音。
        /// 与 TerraSoundID 中等值的取同一实例，使按实例计的并发上限共用。
        /// </summary>
        internal static TerraSoundStyle Parse(object o)
        {
            if (!(o is Dictionary<string, object> d)) return null;
            int id = Core.ContentDb.Int(d, "id", -1), style;
            if (id == TerraSoundID.Trackable)
            {
                style = TerraSoundID.TrackableIndex(Core.ContentDb.Str(d, "custom"));
                if (style < 0) { Core.Log.Warn("terra sound: unknown custom sound " + Core.ContentDb.Str(d, "custom")); return null; }
            }
            else style = Core.ContentDb.Int(d, "style", 1);
            var s = new TerraSoundStyle(id, style, Core.ContentDb.Int(d, "var", 1), (TerraSoundType)Core.ContentDb.Int(d, "kind", 0),
                Core.ContentDb.Float(d, "vol", 1f), Core.ContentDb.Float(d, "pv", 0f), Core.ContentDb.Int(d, "max", 0));
            if (_interned == null)
            {
                _interned = new Dictionary<string, TerraSoundStyle>();
                foreach (TerraSoundStyle k in TerraSoundID.AllStatic())
                    if (!_interned.ContainsKey(k.Key)) _interned[k.Key] = k;
            }
            if (_interned.TryGetValue(s.Key, out TerraSoundStyle same)) return same;
            return _interned[s.Key] = s;
        }
    }
}
