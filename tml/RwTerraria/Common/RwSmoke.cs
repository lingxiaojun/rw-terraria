using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace RwTerraria.Common
{
    // 雨世界烟雾发射器的移植（墨囊黑雾用）。
    internal abstract class FxSmokeEmitter : Fx
    {
        internal abstract class Seg
        {
            internal FxSmokeEmitter Owner;
            internal Vector2 At, LastAt, Vel, Linger, LastLinger, LingerVel, PrevLinger, LastPrevLinger, PrevLingerVel;
            internal float Life, LastLife, LifeTime;
            internal bool Gone;
            private float _prevLingerRad;
            private Color _lingerColor;
            private Seg _next, _prev;

            internal Seg Next
            {
                get => _next is { Gone: false } ? _next : null;
                set
                {
                    _next = value;
                    if (value != null) value._prev = this;
                }
            }

            internal Seg Prev => _prev is { Gone: false } ? _prev : null;

            internal virtual void Reset(Vector2 pos, Vector2 vel, float lifeTime)
            {
                Vel = LingerVel = PrevLingerVel = vel;
                LifeTime = lifeTime;
                At = LastAt = pos;
                Linger = LastLinger = pos + RwSim.RNV();
                PrevLinger = LastPrevLinger = pos + RwSim.RNV();
                Life = LastLife = 1f;
            }

            internal virtual void Update()
            {
                LastPrevLinger = PrevLinger;
                LastLife = Life;
                LastLinger = Linger;
                LastAt = At;
                At += Vel;
                Life = Math.Max(0f, Life - 1f / LifeTime);
                if (Life <= 0f && LastLife <= 0f)
                {
                    Gone = true;
                    return;
                }
                WindAndDrag(ref Vel, At);
                if (RwSim.Solid(At) && !RwSim.Solid(LastAt))
                {
                    if (!RwSim.Solid(new Vector2(LastAt.X, At.Y)))
                    {
                        Vel.X = (At.X > LastAt.X ? -1f : 1f) * Math.Abs(Vel.X) * 0.4f;
                        At.X = LastAt.X;
                    }
                    else
                    {
                        Vel.Y = (At.Y > LastAt.Y ? -1f : 1f) * Math.Abs(Vel.Y) * 0.4f;
                        At.Y = LastAt.Y;
                    }
                    Life -= 0.02f;
                }
                Seg next = Next;
                if (next != null)
                {
                    Seg s = next;
                    for (int i = 0; i < Owner.PushApartSegments && s != null; i++, s = s.Next)
                    {
                        if (Vector2.Distance(At, s.At) >= ConDist(1f)) continue;
                        Vector2 push = RwSim.Dir(At, s.At) * (Vector2.Distance(At, s.At) - ConDist(1f)) * (0.5f / (1f + i));
                        Vel += push;
                        At += push;
                        s.Vel -= push;
                        s.At -= push;
                    }
                    LingerVel = next.Vel;
                }
                else
                {
                    Linger += LingerVel;
                    WindAndDrag(ref LingerVel, Linger);
                }
                if (Prev != null) PrevLingerVel = Prev.Vel;
                else
                {
                    PrevLinger += PrevLingerVel;
                    WindAndDrag(ref PrevLingerVel, PrevLinger);
                }
            }

            protected virtual float ConDist(float t) => 1f;
            protected virtual void WindAndDrag(ref Vector2 v, Vector2 p) { }
            internal virtual float MyRad(float t) => 1f;
            internal virtual float MyOpacity(float t) => 1f;
            internal virtual Color MyColor(float t) => Color.White;
            protected virtual void HybridDraw(Vector2 a, Vector2 b, Color ca, float alphaA, Color cb, float alphaB, float radA, float radB) { }

            protected float L(float t) => MathHelper.Lerp(LastLife, Life, t);

            protected Vector2 NextPos(float t)
            {
                if (Next != null)
                {
                    LastLinger = Next.LastAt;
                    Linger = Next.At;
                }
                return Vector2.Lerp(LastLinger, Linger, t);
            }

            private Vector2 PrevPos(float t)
            {
                if (Prev != null)
                {
                    LastPrevLinger = Prev.LastAt;
                    PrevLinger = Prev.At;
                }
                return Vector2.Lerp(LastPrevLinger, PrevLinger, t);
            }

            internal void Draw(float t)
            {
                Vector2 v = Vector2.Lerp(LastAt, At, t), next = NextPos(t), prev = PrevPos(t);
                float rad = MyRad(t);
                if (Prev != null) _prevLingerRad = Prev.MyRad(t);
                if (Next != null) _lingerColor = Next.MyColor(t);
                Vector2 pa = RwSim.Perp(v - prev), pb = RwSim.Perp(next - v);
                Vector2 a = Vector2.Lerp(v, prev, 0.2f), b = Vector2.Lerp(v, next, 0.2f), c = Vector2.Lerp(next, v, 0.2f);
                float op = MyOpacity(t), opA = Math.Min(Prev?.MyOpacity(t) ?? 0f, op), opC = Math.Min(op, Next?.MyOpacity(t) ?? 0f);
                Color col = MyColor(t);
                float radB = (_prevLingerRad + rad) * 0.5f;
                Band(a, pa * _prevLingerRad, col * opA, b, pb * radB, col * op);
                Band(b, pb * radB, col * op, c, pb * rad, _lingerColor * opC);
                HybridDraw(a, b, col, opA, col, op, _prevLingerRad, radB);
            }

            private static void Band(Vector2 a, Vector2 sa, Color ca, Vector2 b, Vector2 sb, Color cb)
            {
                Vector2 A = RwSim.ToTerra(a), B = RwSim.ToTerra(b), A1 = RwSim.ToTerra(a - sa), A2 = RwSim.ToTerra(a + sa), B1 = RwSim.ToTerra(b - sb), B2 = RwSim.ToTerra(b + sb);
                Color ea = Color.Transparent, eb = Color.Transparent;
                FxDraw.Tri(FxDraw.White, BlendState.NonPremultiplied, A1, ea, Vector2.Zero, A, ca, Vector2.Zero, B, cb, Vector2.Zero);
                FxDraw.Tri(FxDraw.White, BlendState.NonPremultiplied, A1, ea, Vector2.Zero, B, cb, Vector2.Zero, B1, eb, Vector2.Zero);
                FxDraw.Tri(FxDraw.White, BlendState.NonPremultiplied, A, ca, Vector2.Zero, A2, ea, Vector2.Zero, B2, eb, Vector2.Zero);
                FxDraw.Tri(FxDraw.White, BlendState.NonPremultiplied, A, ca, Vector2.Zero, B2, eb, Vector2.Zero, B, cb, Vector2.Zero);
            }

            protected static float Clock => Main.GameUpdateCount / 1.5f;

            protected static Vector2 PerlinWind(Vector2 p) => new(
                -0.075f + 0.17f * FxDraw.Noise(23413f + p.X / 41.5f, 521f - p.Y / 41.5f + Clock / 25.344f),
                -0.075f + 0.17f * FxDraw.Noise(2341.235f - p.X / 41.5f, 88712.11f + p.Y / 41.5f + Clock / 25.344f));

            private static int Proximity(Vector2 p)
            {
                Point c = RwSim.Tile(p);
                for (int r = 0; r < 3; r++)
                    for (int x = -2 * r - 1; x <= 2 * r + 1; x++)
                        for (int y = -2 * r - 1; y <= 2 * r + 1; y++)
                            if (RwSim.Solid(new Point(c.X + x, c.Y + y))) return r;
                return 3;
            }

            protected static void AwayFromTerrain(ref Vector2 v, Vector2 p, float force)
            {
                int prox = Proximity(p);
                if (prox >= 3) return;
                Vector2 away = Vector2.Zero;
                foreach (Point d in RwSim.EightAndZero)
                    if (d != Point.Zero && Proximity(p + new Vector2(d.X, -d.Y) * 20f) > prox) away += new Vector2(d.X, -d.Y);
                if (away.Length() > 1f) away.Normalize();
                v += away * force;
            }
        }

        protected readonly List<Seg> Particles = new();
        internal Vector2 At, LastAt;
        protected bool Stopped;
        private int _counter;
        private readonly int _connectTime, _maxFrameSpawn;
        private readonly float _minDist, _maxDist;
        private readonly bool _autoSpawn;

        protected FxSmokeEmitter(Vector2 rwPos, int connectTime, float minDist, bool autoSpawn, float maxDist, int maxFrameSpawn)
        {
            At = LastAt = rwPos;
            _connectTime = connectTime;
            _minDist = minDist;
            _autoSpawn = autoSpawn;
            _maxDist = maxDist;
            _maxFrameSpawn = maxFrameSpawn;
        }

        protected abstract Seg Create();
        protected virtual float ParticleLifeTime => 1f;
        protected virtual int PushApartSegments => 5;

        internal void Disconnect() => _counter = _connectTime;

        public override void Update()
        {
            _counter++;
            Particles.RemoveAll(p => p.Gone);
            Emit();
            foreach (Seg p in Particles.ToArray()) p.Update();
            Dead = Stopped && Particles.TrueForAll(p => p.Gone);
        }

        protected virtual void Emit()
        {
            LastAt = At;
            if (!_autoSpawn || Stopped) return;
            if (Vector2.Distance(LastAt, At) < _maxDist)
            {
                Add(At, RwSim.RNV() * (Main.rand.NextFloat() * 0.01f), ParticleLifeTime);
                return;
            }
            int n = Math.Clamp((int)(Vector2.Distance(LastAt, At) / _maxDist), 2, _maxFrameSpawn);
            for (int i = 0; i < n; i++) Add(Vector2.Lerp(LastAt, At, (i + 1f) / n), RwSim.RNV() * (Main.rand.NextFloat() * 0.01f), ParticleLifeTime);
        }

        protected virtual Seg Add(Vector2 point, Vector2 force, float lifeTime)
        {
            if (Stopped) return null;
            bool connect = _counter < _connectTime;
            _counter = 0;
            if (_minDist > 0f && Particles.Count > 0 && Vector2.Distance(point, Particles[^1].At) < _minDist) return null;
            Seg s = Create();
            s.Owner = this;
            Particles.Add(s);
            s.Reset(point, force, lifeTime);
            if (connect && Particles.Count > 2) s.Next = Particles[^2];
            return s;
        }

        internal void EmitWithMyLifeTime(Vector2 at, Vector2 vel) => Add(at, vel + RwSim.RNV() * (Main.rand.NextFloat() * 0.01f), ParticleLifeTime);

        public override void Draw(float t)
        {
            foreach (Seg p in Particles)
                if (!p.Gone) p.Draw(t);
        }

        protected static bool Submerged(Vector2 rw)
        {
            Point t = RwSim.Tile(rw);
            return WorldGen.InWorld(t.X, t.Y) && Main.tile[t.X, t.Y].LiquidAmount > 0;
        }

        internal static void Explosion(Vector2 rwPos, float rad, float force)
        {
            float r = MathHelper.Lerp(rad, Math.Min(rad, 90f), 0.5f);
            foreach (Fx f in RwFxSystem.Active)
            {
                if (f is not FxSmokeEmitter e) continue;
                int seen = 0;
                foreach (Seg p in e.Particles)
                {
                    float d = Vector2.Distance(p.At, rwPos);
                    if (d > r * 3f) continue;
                    if (seen < 15)
                    {
                        if (!Collision.CanHitLine(RwSim.ToTerra(p.At), 1, 1, RwSim.ToTerra(rwPos), 1, 1)) d /= 4f;
                        seen++;
                    }
                    Vector2 dir = RwSim.Dir(rwPos, p.At);
                    p.At += dir * ((float)Math.Pow(RwSim.InvLerp(r * 3f, r * 1.5f, d), 0.3) * (10f + force * 6f));
                    p.Vel += dir * ((float)Math.Pow(RwSim.InvLerp(r * 2f, r * 0.2f, d), 2) * force * 22.2f);
                }
            }
        }
    }

    internal sealed class FxInk : FxSmokeEmitter
    {
        private sealed class Haze : Seg
        {
            internal float Power;
            private Vector2 _drift;
            private int _age;

            internal override void Reset(Vector2 pos, Vector2 vel, float lifeTime)
            {
                base.Reset(pos, vel, lifeTime);
                _drift = RwSim.RNV();
                _age = 0;
                Power = 0f;
            }

            internal override void Update()
            {
                base.Update();
                if (Gone) return;
                _age++;
                Vel += _drift * ((float)Math.Sin(RwSim.InvLerp(0.55f, 0.75f, Life) * Math.PI) * 0.6f * Power);
            }

            protected override void WindAndDrag(ref Vector2 v, Vector2 p)
            {
                if (v.Length() > 0f) v *= 0.5f + 0.5f / (float)Math.Pow(v.Length(), 0.5);
                v += PerlinWind(p) * 2f;
                AwayFromTerrain(ref v, p, 0.035f);
            }

            protected override float ConDist(float t) => RwSim.LerpMap(L(t), 1f, 0.7f, 4f, 20f, 3f) * Power;

            internal override float MyRad(float t) =>
                Math.Min(RwSim.LerpMap(L(t), 1f, 0.7f, 4f, 20f, 3f) + (float)Math.Sin(RwSim.InvLerp(0.7f, 0f, L(t)) * Math.PI) * 8f, 5f + 25f * Power) * (2f - MyOpacity(t));

            private float Strength => 0.5f + 0.5f * RwSim.InvLerp(0.2f, 0.4f, Power);

            internal override float MyOpacity(float t) => Gone ? 0f :
                RwSim.InvLerp(0f, 0.7f, L(t)) * MathHelper.Lerp(RwSim.LerpMap(Vector2.Distance(Vector2.Lerp(LastAt, At, t), NextPos(t)), 20f, 250f, 1f, 0f, 1.5f), 1f, RwSim.InvLerp(0.9f, 1f, L(t))) * Strength;

            internal override Color MyColor(float t)
            {
                float x = RwSim.InvLerp(1f, 5f + 15f * Power, _age + t);
                return x < 0.8f ? Color.Lerp(new Color(0.1f, 0.1f, 0.2f), new Color(0.05f, 0.05f, 0.1f), RwSim.InvLerp(0f, 0.5f, x))
                    : Color.Lerp(new Color(0.05f, 0.05f, 0.1f), Color.Lerp(FxSmoke.Black, FxSmoke.Fog, 0.5f), RwSim.InvLerp(0.8f, 1f, x) * 0.1f);
            }

            protected override void HybridDraw(Vector2 a, Vector2 b, Color ca, float alphaA, Color cb, float alphaB, float radA, float radB)
            {
                Puff(a, ca, alphaA, radA);
                Puff(b, cb, alphaB, radB);
            }

            private void Puff(Vector2 at, Color c, float alpha, float rad)
            {
                float a = (float)Math.Pow(alpha, 0.6) * Strength;
                if (a <= 0f) return;
                float d = rad * (2f - alpha) * 2f * P * (float)Math.Sqrt(a);
                FxDraw.Quad(FxDraw.Smoke, BlendState.NonPremultiplied, RwSim.ToTerra(at), new Vector2(d), 0f, c);
            }
        }

        private float _ink = 1f;
        private int _clouds;
        private Vector2 _dir = Vector2.UnitY, _toDir = Vector2.UnitY;

        internal FxInk(Vector2 rwPos) : base(rwPos, 2, 0f, false, -1f, -1) { }

        protected override Seg Create() => new Haze();

        public override void Update()
        {
            if (!Stopped)
            {
                _ink = Math.Max(0f, _ink - 1f / 220f);
                _dir = RwSim.Slerp(_dir, _toDir, 0.2f);
                if (Main.rand.NextFloat() < 0.1f) _toDir = RwSim.DegToVec(-90f + 180f * Main.rand.NextFloat());
                if (Add(At, _dir * 20f, RwSim.LerpMap(1f, 0.3f, 0f, MathHelper.Lerp(20f, 60f, Main.rand.NextFloat()), MathHelper.Lerp(60f, 100f, Main.rand.NextFloat()))) is Haze h) h.Power = 1f;
                if ((1f - _ink) * 3f > _clouds) RwFxSystem.Add(new FxBigHaze(At, this, RwSim.InvLerp(2f, 0f, _clouds++)));
                if (_ink <= 0f) Stopped = true;
            }
            base.Update();
            for (int i = 0; i < Particles.Count; i++)
            {
                if (PushPow(i) <= 0f) continue;
                for (int j = i - 1; j >= 0; j--)
                {
                    float d = Vector2.Distance(Particles[i].At, Particles[j].At);
                    if (d >= 60f) continue;
                    float share = PushPow(j) / (PushPow(i) + PushPow(j)), k = RwSim.InvLerp(60f, 30f, d);
                    Vector2 mid = (Particles[i].Vel + Particles[j].Vel) / 2f;
                    Particles[i].Vel = Vector2.Lerp(Particles[i].Vel, mid, share * k);
                    Particles[j].Vel = Vector2.Lerp(Particles[j].Vel, mid, (1f - share) * k);
                }
            }
        }

        private float PushPow(int i) => RwSim.InvLerp(0.65f, 0.85f, Particles[i].Life) * ((Haze)Particles[i]).Power;

        internal IEnumerable<(Vector2 at, float life)> Puffs()
        {
            foreach (Seg p in Particles) yield return (p.At, p.Life);
        }
    }

    internal sealed class FxBigHaze : Fx
    {
        private readonly FxInk _smoke;
        private readonly float _size;
        private Vector2 _at, _lastAt;
        private float _rad, _lastRad, _independent, _alpha, _lastAlpha;
        private int _age;
        public override int Layer => 2;

        internal FxBigHaze(Vector2 rwPos, FxInk smoke, float size)
        {
            _at = _lastAt = rwPos;
            _smoke = smoke;
            _size = size;
        }

        private float Rad(float t) => MathHelper.Lerp(_lastRad, _rad, t) * MathHelper.Lerp(500f, 600f, _size);

        public override void Update()
        {
            _lastAt = _at;
            _lastRad = _rad;
            float to = MathHelper.Lerp(_rad, 1f, 0.01f), step = 1f / MathHelper.Lerp(75f, 620f, _rad);
            _rad = to < 1f ? Math.Min(1f, to + step) : to;
            _lastAlpha = _alpha;
            _independent = Math.Min(1f, _independent + 1f / 90f);
            _alpha = (float)Math.Pow(_rad, 0.5) * RwSim.InvLerp(MathHelper.Lerp(1600f, 800f, _size), 250f, _age);
            Vector2 b = _at;
            float w = 1f;
            foreach ((Vector2 at, float life) in _smoke.Puffs())
            {
                float k = (float)Math.Sin(life * Math.PI);
                b += at * k;
                w += k;
            }
            b /= w;
            _age++;
            _at = Vector2.Lerp(_at, b, 0.15f * RwSim.InvLerp(1f, 0.5f, _independent) * RwSim.InvLerp(150f, 0f, Vector2.Distance(_at, b)));
            if (_alpha == 0f && _lastAlpha == 0f) Dead = true;
        }

        public override void Draw(float t)
        {
            float a = MathHelper.Lerp(_lastAlpha, _alpha, t), r = Rad(t);
            if (a <= 0f) return;
            FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, RwSim.ToTerra(Vector2.Lerp(_lastAt, _at, t)), new Vector2(r * 1.35f, r) * P, 0f, new Color(0.05f, 0.05f, 0.1f) * a);
        }
    }
}
