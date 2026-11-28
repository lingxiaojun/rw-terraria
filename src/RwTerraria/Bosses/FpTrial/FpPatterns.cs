using System;
using System.Collections.Generic;
using MoreSlugcats;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.Bosses.FpTrial
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class FpPatternAttribute : Attribute
    {
        internal readonly string Name;
        internal FpPatternAttribute(string name) => Name = name;
    }

    // 五块卵石的招式基类，一个招式对应茅草裂片的一个阶段。
    internal abstract class FpPattern
    {
        internal string Name;
        internal int T, Len;
        protected FpTrialBoss Boss;
        protected Dictionary<string, object> D;

        internal virtual bool Aims => false;

        internal void Init(FpTrialBoss boss, string name, Dictionary<string, object> d)
        {
            Boss = boss;
            Name = name;
            D = d ?? new Dictionary<string, object>();
            float dur = F("duration", 0f);
            Len = dur > 0f ? FpTrialBoss.Ticks(dur) : 0;
        }

        internal virtual void Start() { }
        internal abstract void Tick(Player p);

        protected float F(string key, float def) => ContentDb.Float(D, key, def);
        protected int Ticks(string key, float def) => FpTrialBoss.Ticks(F(key, def));
        protected StShell St => Boss.St;
        protected Vector2 FpPos => Boss.Oracle.firstChunk.pos;
        protected Vector2 Mid => St.B.midPoint;

        // 0 度朝上、顺时针。
        protected static float Deg(Vector2 v) => Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;

        protected bool Every(int interval, int from = 0) => T >= from && (T - from) % interval == 0;

        protected static float Rand => (float)FpTrialBoss.Rng.NextDouble();
        protected static float Range(float lo, float hi) => lo + (hi - lo) * Rand;

        protected STOracleBehavior.Laser Laser(Vector2 from, float dir, float width, int life, STOracleBehavior.Laser.Type type, string key = null) =>
            St.Add(new STOracleBehavior.Laser(St.B, from, dir, width, life, type), key);

        protected void DirectedLaser(Player p) =>
            Laser(FpPos, Deg(p.firstChunk.pos - FpPos), F("width", 12f), Ticks("telegraph", 0.875f), STOracleBehavior.Laser.Type.EXPLODE);

        protected void Grid(int life)
        {
            // 雨世界网格在构造里用 UnityEngine.Random 选交点，临时换上自己的种子。
            UnityEngine.Random.State keep = UnityEngine.Random.state;
            UnityEngine.Random.InitState(FpTrialBoss.Rng.Next());
            var g = new STOracleBehavior.KarmicGrid(St.B, (int)F("lines", 2f), life);
            UnityEngine.Random.state = keep;
            St.Add(g);
            AutoTest.Runner.Trace($"fp {Name}: grid at {T}, explodes in {life + 11}");
        }
    }

    [FpPattern("directedLaser")]
    internal sealed class DirectedLaserPattern : FpPattern
    {
        internal override bool Aims => true;

        internal override void Tick(Player p)
        {
            if (Every(Ticks("interval", 1.5f))) DirectedLaser(p);
        }
    }

    [FpPattern("karmicGrid")]
    internal sealed class KarmicGridPattern : FpPattern
    {
        // 雨世界网格寿命剩 10 tick 时放炸点，炸点再过 21 tick 炸开。
        private const int Fuse = 11;

        private int _next, _life;

        internal override void Tick(Player p)
        {
            int second = Ticks("second", 0.5f);
            if (T == _next)
            {
                _life = Ticks("life", 1.5f) + (T == 0 ? Ticks("firstDelay", 1f) : 0);
                Grid(_life);
            }
            else if (T == _next + second)
            {
                Grid(_life);
                _next = T + _life + Fuse + Ticks("rest", 1.5f);
            }
        }
    }

    [FpPattern("laserFan")]
    internal sealed class LaserFanPattern : FpPattern
    {
        private float _dir, _step, _swept;

        internal override void Tick(Player p)
        {
            int cycle = Ticks("cycle", 10f), t = T % cycle;
            if (t == 0)
            {
                _dir = Rand * 360f;
                _step = (Rand < 0.5f ? 1f : -1f) * F("step", 10f);
                _swept = 0f;
            }
            if (t == cycle - Ticks("move", 2.5f))
            {
                float w = F("wander", 100f);
                Boss.MoveTo(Mid + new Vector2(Range(-w, w), Range(-w, w)));
            }
            if (t % 3 != 0 || _swept >= F("sweep", 580f)) return;
            _dir += _step;
            _swept += Mathf.Abs(_step);
            STOracleBehavior.Laser l = Laser(FpPos, _dir, F("width", 12f), Ticks("telegraph", 3f), STOracleBehavior.Laser.Type.LIGHTNING, "fan");
            l.hideGuides = true;
            l.dirTick = F("turn", -0.2f);
        }
    }

    [FpPattern("directedKGrid")]
    internal sealed class DirectedKGridPattern : FpPattern
    {
        internal override bool Aims => true;

        internal override void Tick(Player p)
        {
            if (Every(Ticks("gridInterval", 2.5f))) Grid(Ticks("life", 1.5f));
            if (Every(Ticks("laserInterval", 1.5f), Ticks("laserFrom", 1.5f))) DirectedLaser(p);
        }
    }

    [FpPattern("pearlVolley")]
    internal sealed class PearlVolleyPattern : FpPattern
    {
        private sealed class Slot { internal FpMarbles.M M; internal int Row, Span; internal float Side; }

        private readonly List<Slot> _order = new List<Slot>();
        private readonly List<int> _at = new List<int>();
        private int _fired;

        internal override bool Aims => true;

        internal override void Start()
        {
            var rows = new SortedDictionary<int, List<FpMarbles.M>>();
            foreach (FpMarbles.M m in Boss.Marbles.TakeWing())
            {
                if (!rows.TryGetValue(m.Ring, out List<FpMarbles.M> l)) rows[m.Ring] = l = new List<FpMarbles.M>();
                l.Add(m);
            }
            int row = 0;
            var tip = new Dictionary<Slot, float>();
            foreach (List<FpMarbles.M> l in rows.Values)
            {
                int perSide = (l.Count + 1) / 2;
                for (int q = 0; q < l.Count; q++)
                {
                    var s = new Slot { M = l[q], Row = row, Span = q / 2, Side = q % 2 == 0 ? 1f : -1f };
                    tip[s] = perSide > 1 ? (float)s.Span / (perSide - 1) : 1f;
                    _order.Add(s);
                }
                row++;
            }
            _order.Sort((a, b) => tip[b] != tip[a] ? tip[b].CompareTo(tip[a]) : a.Row != b.Row ? a.Row.CompareTo(b.Row) : b.Side.CompareTo(a.Side));
            float t = F("form", 0.8f), slow = F("slowInterval", 0.6f), fast = F("interval", 0.25f), ramp = Mathf.Max(1f, F("ramp", 10f));
            for (int i = 0; i < _order.Count; i++)
            {
                _at.Add(Mathf.Max(i == 0 ? 0 : _at[i - 1] + 1, FpTrialBoss.Ticks(t)));
                t += Mathf.Lerp(slow, fast, i / ramp);
            }
            Len = (_at.Count > 0 ? _at[_at.Count - 1] : 0) + Ticks("rest", 0.8f);
        }

        internal override void Tick(Player p)
        {
            Vector2 fwd = (p.firstChunk.pos - FpPos).normalized, side = new Vector2(-fwd.y, fwd.x);
            float gap = F("spacing", 18f), inner = F("inner", 40f), sweep = F("sweep", 1.2f), rowGap = F("rowGap", 22f);
            for (int i = _fired; i < _order.Count; i++)
            {
                Slot s = _order[i];
                float flap = Mathf.Sin((T + s.Span * 4) * 0.25f) * 2f;
                _order[i].M.Slot = FpPos + side * s.Side * (inner + s.Span * gap) - fwd * (s.Span * s.Span * sweep + s.Row * rowGap - flap);
            }
            int lead = Ticks("charge", 0.2f);
            for (int i = _fired; i < _order.Count && _at[i] - lead <= T; i++)
                if (_at[i] - lead == T) Boss.Marbles.Charge(_order[i].M, lead);
            if (_fired < _order.Count && _at[_fired] == T)
            {
                FpMarbles.M m = _order[_fired].M;
                if (m.Mode == FpMarbles.Mode.Wing) Boss.Marbles.Fire(m, p.mainBodyChunk.pos, F("speed", 28f));
                _fired++;
            }
        }
    }

    [FpPattern("pearlSeek")]
    internal sealed class PearlSeekPattern : FpPattern
    {
        private List<FpMarbles.M> _ms = new List<FpMarbles.M>();
        private float[] _ang;

        internal override bool Aims => true;

        internal override void Start()
        {
            _ms = Boss.Marbles.TakeSeekers((int)F("count", 4f));
            _ang = new float[_ms.Count];
            float a0 = Rand * 360f;
            for (int i = 0; i < _ms.Count; i++) _ang[i] = a0 + 360f * i / _ms.Count;
            Len = Out(_ms.Count - 1) + Ticks("hunt", 6f) + Ticks("rest", 0.6f);
        }

        private int Out(int i) => Ticks("lift", 0.6f) + i * Ticks("interval", 0.5f);

        internal override void Tick(Player p)
        {
            int hunt = Ticks("hunt", 6f);
            float speed = F("speed", 5f), turn = F("turn", 3f) * Mathf.Deg2Rad, spread = F("spread", 24f);
            for (int i = 0; i < _ms.Count; i++)
            {
                FpMarbles.M m = _ms[i];
                if (m.Mode != FpMarbles.Mode.Seek) continue;
                BodyChunk ch = m.P.firstChunk;
                int t = T - Out(i);
                if (t < 0)
                {
                    FpMarbles.Drive(m.P, FpPos + RWCustom.Custom.DegToVec(_ang[i]) * F("liftRadius", 70f), 0.15f);
                    ch.vel += RWCustom.Custom.RNV() * 0.8f;
                    continue;
                }
                if (t == hunt) { FpMarbles.ToReturn(m); continue; }
                if (t == 0)
                {
                    Boss.Marbles.Release(m);
                    ch.vel = (ch.pos - FpPos).normalized * speed;
                }
                Vector2 want = (p.mainBodyChunk.pos - ch.pos).normalized;
                for (int k = 0; k < _ms.Count; k++)
                {
                    FpMarbles.M o = _ms[k];
                    Vector2 d = ch.pos - o.P.firstChunk.pos;
                    if (k != i && T > Out(k) && o.Mode == FpMarbles.Mode.Seek && d.sqrMagnitude < spread * spread && d.sqrMagnitude > 0.01f) want += d.normalized * 0.5f;
                }
                Vector3 h = ch.vel.sqrMagnitude > 0.01f ? (Vector3)ch.vel.normalized : (Vector3)want.normalized;
                ch.vel = (Vector2)Vector3.RotateTowards(h, want.normalized, turn, 0f) * speed;
                Boss.Marbles.Strike(m, p);
            }
        }
    }
}
