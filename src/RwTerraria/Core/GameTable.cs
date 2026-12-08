using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RwTerraria
{
    // 替代 ConditionalWeakTable（雨世界的 Boehm GC 下它不放键）的普通表，定期删去不再用到的条目。
    internal sealed class GameTable<TKey, TValue> : GameTable.ISweep where TKey : class where TValue : class
    {
        private readonly Dictionary<TKey, TValue> _map = new Dictionary<TKey, TValue>(GameTable.Same<TKey>.Instance);
        private readonly List<TKey> _gone = new List<TKey>();

        internal GameTable() { lock (GameTable.All) GameTable.All.Add(this); }

        internal bool TryGetValue(TKey key, out TValue value) { lock (_map) return _map.TryGetValue(key, out value); }

        internal void Add(TKey key, TValue value) { lock (_map) _map.Add(key, value); }

        internal bool Remove(TKey key) { lock (_map) return _map.Remove(key); }

        internal TValue GetValue(TKey key, Func<TKey, TValue> create)
        {
            lock (_map) if (_map.TryGetValue(key, out TValue v)) return v;
            TValue made = create(key);
            lock (_map)
            {
                if (_map.TryGetValue(key, out TValue v)) return v;
                _map.Add(key, made);
                return made;
            }
        }

        internal TValue GetOrCreateValue(TKey key) => GetValue(key, k => (TValue)Activator.CreateInstance(typeof(TValue), true));

        void GameTable.ISweep.Sweep(RainWorldGame live)
        {
            lock (_map)
            {
                foreach (TKey k in _map.Keys) if (GameTable.Gone(k, live)) _gone.Add(k);
                foreach (TKey k in _gone) _map.Remove(k);
                _gone.Clear();
            }
        }
    }

    internal static class GameTable
    {
        internal interface ISweep { void Sweep(RainWorldGame live); }

        internal static readonly List<ISweep> All = new List<ISweep>();
        private static RainWorldGame _last;
        private static int _timer;

        internal sealed class Same<T> : IEqualityComparer<T> where T : class
        {
            internal static readonly Same<T> Instance = new Same<T>();
            public bool Equals(T a, T b) => ReferenceEquals(a, b);
            public int GetHashCode(T o) => RuntimeHelpers.GetHashCode(o);
        }

        internal static void Enable()
        {
            On.RainWorldGame.Update += (orig, self) =>
            {
                orig(self);
                if (self == _last && ++_timer < 400) return;
                _last = self;
                _timer = 0;
                lock (All) foreach (ISweep t in All) t.Sweep(self);
            };
        }

        internal static bool Gone(object key, RainWorldGame live)
        {
            switch (key)
            {
                case RainWorldGame g: return g != live;
                // 原版建区域地图数据时会临时载入不带 game 的房间，用完即弃，同样按“不是当前载入的那份”清掉
                case Room r: return r.abstractRoom?.realizedRoom != r || (r.game ?? r.world?.game) is RainWorldGame rg && rg != live;
                case World w: return w.game != null && w.game != live;
                case AbstractRoom a: return a.world?.game != null && a.world.game != live;
                case PhysicalObject p:
                    return p.slatedForDeletetion || p.abstractPhysicalObject != null && (p.abstractPhysicalObject.realizedObject != p || Gone(p.abstractPhysicalObject, live));
                case UpdatableAndDeletable u: return u.slatedForDeletetion || u.room != null && Gone(u.room, live);
                case AbstractPhysicalObject a: return a.slatedForDeletion || a.world?.game != null && a.world.game != live;
                case RoomCamera c: return c.game != live;
                case RoomCamera.SpriteLeaser s: return s.deleteMeNextFrame || s.drawableObject is UpdatableAndDeletable d && Gone(d, live);
                case Tracker.CreatureRepresentation c:
                    return c.deleteMeNextFrame || c.representedCreature != null && Gone(c.representedCreature, live)
                        || c.parent?.AI?.creature?.abstractAI is AbstractCreatureAI owner && owner.RealAI != c.parent.AI;
                case OracleBehavior o: return o.oracle != null && Gone(o.oracle, live);
                case Tentacle t: return t.owner != null && Gone(t.owner, live);
                case SaveState s: return s != (live?.session as StoryGameSession)?.saveState;
                case Projectiles.Proj p: return !p.Active || p.Room != null && Gone(p.Room, live);
                case WorldSys.FineGrid f: return f.Room != null && Gone(f.Room, live);
                default: return false;
            }
        }
    }
}
