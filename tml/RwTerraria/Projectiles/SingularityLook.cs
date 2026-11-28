using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RwTerraria.Common;
using Terraria;

namespace RwTerraria.Projectiles
{
    // 奇点炸弹在空中的样子。
    public sealed class SingularityLook
    {
        private const float ConRad = 10f;
        private static readonly Color CoreDark = Main.hslToRgb(0.6638889f, 0.5f, 0.1f), CoreLit = Main.hslToRgb(0.6638889f, 1f, 0.35f);
        private static readonly Color[] StrandColors = BuildStrandColors();
        private static readonly Point[] Four = { new(-1, 0), new(0, -1), new(1, 0), new(0, 1) };

        private Vector2 _pos, _lastPos, _rot, _lastRot;
        private readonly Vector2[,] _p, _lp, _v;
        private readonly Vector2[] _mesh = new Vector2[8];
        private readonly float[,] _dirPow = new float[12, 3];
        private float _holoFade, _holoTime, _holoStart, _holoEnd;

        private readonly Vert[] _verts;
        private readonly (int a, int b)[] _lines;
        private readonly Changer _mainRot = new(), _height = new(), _shapeA = new(), _shapeB = new(), _errors = new(), _dRotA = new(), _dRotB = new();
        private float _z, _lastZ, _shapeFade;
        private int _dRotAi, _dRotBi;
        private bool _shakeError;

        private static float R => Main.rand.NextFloat();

        public SingularityLook(Vector2 rwPos)
        {
            _pos = _lastPos = rwPos;
            int n = Main.rand.Next(8, 12);
            _p = new Vector2[n, 2];
            _lp = new Vector2[n, 2];
            _v = new Vector2[n, 2];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < 2; i++)
                {
                    _p[j, i] = _lp[j, i] = rwPos + RwSim.RNV();
                    _v[j, i] = RwSim.RNV();
                }

            _verts = new Vert[12];
            _verts[0] = new Vert(new Vector3(0f, 0f, -15f), 0.5f, 1.5f);
            _verts[1] = new Vert(new Vector3(0f, 0f, 15f), 0.5f, 1.5f);
            _lines = new (int, int)[25];
            for (int i = 0; i < 5; i++)
            {
                Vector2 v = RwSim.DegToVec(i / 5f * 360f) * 15f;
                _verts[2 + i * 2] = Vert.Side(new Vector3(v, -15f / 2.2f));
                _verts[3 + i * 2] = Vert.Side(new Vector3(v, 15f / 2.2f));
            }
            for (int j = 0; j < 5; j++)
            {
                int k = (j + 1) % 5;
                _lines[j * 5] = (2 + j * 2, 0);
                _lines[j * 5 + 1] = (2 + j * 2, 2 + k * 2);
                _lines[j * 5 + 2] = (3 + j * 2, 3 + k * 2);
                _lines[j * 5 + 3] = (2 + j * 2, 3 + j * 2);
                _lines[j * 5 + 4] = (3 + j * 2, 1);
            }
        }

        public void Update(Vector2 rwPos, Vector2 rwRotation)
        {
            _lastPos = _pos;
            _pos = rwPos;
            _lastRot = _rot;
            _rot = rwRotation;
            for (int i = 0; i < 12; i++)
            {
                _dirPow[i, 1] = _dirPow[i, 0];
                _dirPow[i, 0] = LerpAndTick(_dirPow[i, 0], _dirPow[i, 2], 0.03f, 1f / 15f);
                _dirPow[i, 2] = 0f;
            }
            _holoTime += 1f;
            _holoFade = _holoTime >= _holoStart ? MathHelper.Lerp(_holoFade, Main.rand.NextFloat(0.2f, 1f), 0.1f) : MathHelper.Lerp(_holoFade, 0f, 0.2f);
            if (_holoTime >= _holoEnd)
            {
                _holoTime = 0f;
                _holoStart = Main.rand.NextFloat(20f, 400f);
                _holoEnd = _holoStart + Main.rand.NextFloat(80f, 600f);
            }
            ShapeUpdate(_holoFade, _pos - _lastPos);

            int n = _p.GetLength(0);
            for (int j = 0; j < n; j++)
            {
                Vector2 n0 = _p[j, 0] + _v[j, 0], n1 = _p[j, 1] + _v[j, 1], v0 = _v[j, 0] * 0.999f, v1 = _v[j, 1] * 0.999f;
                _lp[j, 0] = _p[j, 0];
                _lp[j, 1] = _p[j, 1];
                AwayFromWalls(n0, ref v0);
                float d = Vector2.Distance(n0, n1);
                Vector2 delta = RwSim.Norm(n1 - n0) * ((ConRad - d) * 0.5f);
                n1 += delta;
                v1 += delta;
                n0 -= delta;
                v0 -= delta;
                AwayFromWalls(n1, ref v1);
                _p[j, 0] = _pos;
                _v[j, 0] = Vector2.Zero;
                _p[j, 1] = n1;
                _v[j, 1] = v1 + RwSim.DegToVec(j / (float)n * 360f);
            }
        }

        public void Draw(float timeStacker)
        {
            float ts = timeStacker;
            Vector2 at = Vector2.Lerp(_lastPos, _pos, ts);
            for (int j = 0; j < _p.GetLength(0); j++)
            {
                Vector2 from = _pos;
                for (int i = 0; i < 2; i++)
                {
                    Vector2 to = Vector2.Lerp(_lp[j, i], _p[j, i], ts), dir = RwSim.Norm(from - to), perp = RwSim.Perp(dir) * 0.5f;
                    float stretch = Vector2.Distance(from, to) / 5f;
                    _mesh[i * 4] = from - dir * stretch - perp;
                    _mesh[i * 4 + 1] = from - dir * stretch + perp;
                    _mesh[i * 4 + 2] = to + dir * stretch - perp;
                    _mesh[i * 4 + 3] = to + dir * stretch + perp;
                    from = to;
                }
                RwSim.Mesh(_mesh, StrandColors);
            }
            RwSim.Flush();

            Texture2D circle = RwMesh.Sprite("Circle20");
            float rot = MathHelper.ToRadians(RwSim.VecToDeg(RwSim.Slerp(_lastRot, _rot, ts)));
            void Circle(Vector2 rw, float scale, Color c) =>
                Main.EntitySpriteDraw(circle, RwSim.ToTerra(rw) - Main.screenPosition, null, c, rot, circle.Size() / 2f, scale / RwSim.Px, SpriteEffects.None);
            Color flicker = Main.hslToRgb(Main.rand.NextFloat(0.55f, 0.7f), Main.rand.NextFloat(0.8f, 1f), Main.rand.NextFloat(0.3f, 0.6f));
            Circle(at, 0.7f, CoreDark);
            Circle(at + new Vector2(-2.25f, 2.25f), 0.3f, CoreLit);
            Circle(at + new Vector2(-0.85f, 0.85f), 0.3f, CoreDark);
            Circle(at + new Vector2(-0.75f, 0.75f), 0.15f, flicker);
            ShapeDraw(ts, at, flicker);
        }

        private static Color[] BuildStrandColors()
        {
            var c = new Color[8];
            Color tip = Main.hslToRgb(22f / 45f, 0.5f, 0.2f);
            for (int i = 0; i < 8; i++) c[i] = Color.Lerp(new Color(0f, 0f, 0.1f), tip, i / 7f);
            c[6] = c[7] = new Color(0f, 0f, 1f);
            return c;
        }

        private static int Proximity(Point c)
        {
            for (int d = 0; d < 6; d++)
                for (int dx = -d; dx <= d; dx++)
                {
                    int dy = d - Math.Abs(dx);
                    if (SolidCell(c.X + dx, c.Y + dy) || SolidCell(c.X + dx, c.Y - dy)) return d;
                }
            return 6;
        }

        private static bool SolidCell(int x, int y) =>
            RwSim.Solid(new Vector2(x * 20f + 5f, y * 20f + 5f)) || RwSim.Solid(new Vector2(x * 20f + 15f, y * 20f + 5f)) ||
            RwSim.Solid(new Vector2(x * 20f + 5f, y * 20f + 15f)) || RwSim.Solid(new Vector2(x * 20f + 15f, y * 20f + 15f));

        private static void AwayFromWalls(Vector2 at, ref Vector2 vel)
        {
            Point c = new((int)MathF.Floor(at.X / 20f), (int)MathF.Floor(at.Y / 20f));
            int prox = Proximity(c);
            if (prox >= 4) return;
            Vector2 push = Vector2.Zero;
            foreach (Point d in Four)
            {
                int sum = 0;
                foreach (Point e in Four) sum += Proximity(new Point(c.X + d.X + e.X, c.Y + d.Y + e.Y));
                push += d.ToVector2() * sum;
            }
            vel += RwSim.Norm(push) * RwSim.LerpMap(prox, 0f, 3f, 2f, 0.2f);
        }

        private void ShapeUpdate(float fade, Vector2 movement)
        {
            _lastZ = _z;
            fade = Math.Min(fade, _shapeFade);
            float errors = Math.Max(_errors.Smooth(1f), (1f - fade) * 0.25f);
            if (errors > 0.5f && R < 0.25f) fade *= RwSim.LerpMap(errors * R, 0.5f, 1f, 1f, 0.3f);
            foreach (Changer c in new[] { _mainRot, _height, _shapeA, _shapeB, _errors, _dRotA, _dRotB }) c.Update();
            if (R < 1f / 600f) _mainRot.NewGoal(_mainRot.To + MathHelper.Lerp(-360f, 360f, R), 2f, 60f * MathHelper.Lerp(0.5f, 1.5f, R), 0.3f);
            _z = MathHelper.Lerp(-10f, 10f, _height.Smooth(1f));
            if (R < 1f / 600f) _height.NewGoal(R, 1f / 60f, 60f, 0.5f);
            if (R < 1f / 600f) _shapeA.NewGoal(R < 0.5f ? 0f : MathF.Pow(R, 0.6f), 1f / 60f, 60f * MathHelper.Lerp(0.5f, 1.5f, R), 0.5f);
            if (R < 1f / 600f) _shapeB.NewGoal(PushFromHalf(R, 2f), 1f / 60f, 60f * MathHelper.Lerp(0.5f, 1.5f, R), 0.5f);
            if (R < 1f / 60f)
            {
                _shakeError = R < 0.5f;
                _errors.NewGoal(R < MathHelper.Lerp(0.95f, 0.82f, errors) ? 0f : MathF.Pow(R, 0.75f), 0.025f, 60f * MathHelper.Lerp(0.5f, 1.5f, R), 0.5f);
            }
            _shapeFade = 1f;
            if (R < 1f / 2200f)
            {
                if (R < 0.5f)
                {
                    _dRotAi += R < 0.5f ? -1 : 1;
                    _dRotA.NewGoal(_dRotAi * MathF.PI, 1f / 30f, 30f * MathHelper.Lerp(0.5f, 1.5f, R), 0.5f);
                }
                if (R < 0.5f)
                {
                    _dRotBi += R < 0.5f ? -1 : 1;
                    _dRotB.NewGoal(_dRotBi * MathF.PI, 1f / 30f, 30f * MathHelper.Lerp(0.5f, 1.5f, R), 0.5f);
                }
            }
            float rotat = MathHelper.ToRadians(_mainRot.Smooth(1f)), shapeA = _shapeA.Smooth(1f), shapeB = _shapeB.Smooth(1f);
            Vector3 offset = new(0f, 0f, _lastZ * fade);
            foreach (Vert v in _verts)
            {
                v.LastPos = v.Pos;
                Vector3 b = Rotate(Vector3.Lerp(v.A, Vector3.Lerp(v.B, v.C, shapeB), shapeA), MathF.PI / 2f + _dRotA.Smooth(1f), _dRotB.Smooth(1f), rotat) + offset;
                v.Errors = MathHelper.Lerp(v.Errors, errors, 0.07f);
                if (R < 1f / 14f) v.Errors = errors;
                if (R < 1f / 14f)
                {
                    if (v.Errors > 0.1f && R < 0.1f && fade > 0.3f) v.On = !v.On;
                    else if (v.Errors > 0.45f && R < 0.2f * v.Errors) v.On = false;
                    else if (v.Errors < 0.45f && fade > 0.7f) v.On = true;
                }
                v.Drift *= MathHelper.Lerp(0.4f, 0.8f, v.Errors);
                v.Drift = Vector3.Lerp(v.Drift, v.DriftTarget, 0.1f * R * v.Errors);
                if (R < 0.1f) v.DriftTarget = InsideUnitSphere() * 0.2f;
                if (v.Errors < 0.1f || R < 1f / MathHelper.Lerp(10f, 100f, v.Errors)) v.Pos = b;
                else
                {
                    if (v.Errors > 0.75f) v.Pos = Vector3.Lerp(v.Pos, Vector3.Zero, 0.5f * MathF.Pow(RwSim.InvLerp(0.75f, 1f, v.Errors), 5f) * R);
                    v.Pos += v.Drift - new Vector3(movement, 0f);
                    v.Pos = Slerp(v.Pos, b, RwSim.LerpMap(Vector3.Distance(v.Pos, b), 20f + 35f * R * errors, 7f, 0.1f, MathHelper.Lerp(0.03f, 0.01f, MathF.Pow(v.Errors, 0.5f))));
                }
                v.Pos *= MathF.Pow(fade, 0.2f);
                if (v.On && fade > 0f)
                {
                    int k = (int)Math.Round((360f + RwSim.VecToDeg(new Vector2(v.Pos.X, v.Pos.Y))) * (12f / 360f)) % 12;
                    _dirPow[k, 2] = MathHelper.Lerp(_dirPow[k, 2], 1f, fade * (1f - v.Errors));
                }
            }
        }

        private void ShapeDraw(float ts, Vector2 proj, Color color)
        {
            float fade = Math.Min(_holoFade, _shapeFade), errSmooth = _errors.Smooth(ts);
            float errors = Math.Max(errSmooth, (1f - fade) * 0.25f);
            if (R < 0.5f && R < errSmooth * errSmooth) fade *= R;
            if (fade <= 0f) return;
            Vector2 depthPoint = RwSim.ToRw(Main.screenPosition + new Vector2(Main.screenWidth, Main.screenHeight) / 2f);
            foreach (Vert v in _verts)
            {
                Vector3 a = Vector3.Lerp(v.LastPos, v.Pos, ts) * new Vector3(fade, 3f - 2f * MathF.Pow(fade, 0.4f), MathF.Pow(fade, 0.3f));
                float num = DirPow(new Vector2(a.X, a.Y), ts), k = RwSim.InvLerp(0.4f, 0.6f, num);
                a *= MathHelper.Lerp(k * num + MathF.Sin(k * MathF.PI), 1f, fade * (1f - errors));
                v.DrawPos = (new Vector2(a.X, a.Y) + proj - depthPoint) / ((10f + a.Z / 4f * 0.025f) * 0.1f) + depthPoint;
            }

            SpriteBatch sb = Main.spriteBatch;
            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.Additive, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
            Vector2 RandomEnd() => (R < 0.5f ? _verts[_lines[Main.rand.Next(_lines.Length)].a] : _verts[_lines[Main.rand.Next(_lines.Length)].b]).DrawPos;
            foreach ((int ia, int ib) in _lines)
            {
                Vert va = _verts[ia], vb = _verts[ib];
                float e = (va.Errors + vb.Errors) / 2f;
                if (!(R > 0.2f * e && va.On && vb.On)) continue;
                Vector2 p = va.DrawPos, q = vb.DrawPos;
                if (_shakeError && R < MathF.Pow(e, 3f))
                {
                    if (R < e) p = Vector2.Lerp(p, RandomEnd(), MathF.Pow(R * errors, 4f));
                    if (R < e) q = Vector2.Lerp(q, RandomEnd(), MathF.Pow(R * errors, 4f));
                }
                if (R < e * (0.5f + 0.5f * fade))
                {
                    if (R < 0.5f) p = Vector2.Lerp(Vector2.Lerp(p, q, R), proj, R * Math.Max(e, 1f - fade));
                    else q = Vector2.Lerp(Vector2.Lerp(p, q, R), proj, R * Math.Max(e, 1f - fade));
                }
                sb.Draw(RwMesh.Pixel, RwSim.ToTerra(p) - Main.screenPosition, null, RwMesh.A(color, (0.9f + 0.1f * R) * MathF.Pow(fade, 0.2f)),
                    MathHelper.ToRadians(RwSim.Aim(p, q)), new Vector2(0.5f, 1f), new Vector2(1f, Vector2.Distance(p, q)) / RwSim.Px, SpriteEffects.None, 0f);
            }
            sb.End();
            sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.DefaultSamplerState, DepthStencilState.None, Main.Rasterizer, null, Main.GameViewMatrix.TransformationMatrix);
        }

        private float DirPow(Vector2 v, float ts)
        {
            float num = (360f + RwSim.VecToDeg(v)) * (12f / 360f);
            int n = (int)MathF.Floor(num), a = n % 12, b = (n + 1) % 12;
            float t = num - n;
            return MathHelper.Lerp(MathHelper.Lerp(_dirPow[a, 1], _dirPow[b, 1], t), MathHelper.Lerp(_dirPow[a, 0], _dirPow[b, 0], t), ts);
        }

        private static Vector3 Rotate(Vector3 p, float urX, float urY, float urZ)
        {
            float x = p.X * MathF.Cos(urZ) - p.Y * MathF.Sin(urZ);
            p.Y = p.X * MathF.Sin(urZ) + p.Y * MathF.Cos(urZ);
            p.X = x;
            float y = p.Y * MathF.Cos(urX) - p.Z * MathF.Sin(urX);
            p.Z = p.Y * MathF.Sin(urX) + p.Z * MathF.Cos(urX);
            p.Y = y;
            float z = p.Z * MathF.Cos(urY) - p.X * MathF.Sin(urY);
            p.X = p.Z * MathF.Sin(urY) + p.X * MathF.Cos(urY);
            p.Z = z;
            return p;
        }

        private static Vector3 Slerp(Vector3 a, Vector3 b, float t)
        {
            t = MathHelper.Clamp(t, 0f, 1f);
            float la = a.Length(), lb = b.Length();
            if (la < 1e-5f || lb < 1e-5f) return Vector3.Lerp(a, b, t);
            Vector3 na = a / la, nb = b / lb;
            float dot = MathHelper.Clamp(Vector3.Dot(na, nb), -1f, 1f), ang = MathF.Acos(dot) * t;
            Vector3 rel = nb - na * dot;
            if (rel.LengthSquared() < 1e-10f) return Vector3.Lerp(a, b, t);
            return (na * MathF.Cos(ang) + Vector3.Normalize(rel) * MathF.Sin(ang)) * MathHelper.Lerp(la, lb, t);
        }

        private static Vector3 InsideUnitSphere()
        {
            Vector3 v;
            do v = new Vector3(R * 2f - 1f, R * 2f - 1f, R * 2f - 1f);
            while (v.LengthSquared() > 1f);
            return v;
        }

        private static float LerpAndTick(float from, float to, float lerp, float tick)
        {
            float v = MathHelper.Lerp(from, to, lerp);
            return v < to ? Math.Min(v + tick, to) : Math.Max(v - tick, to);
        }

        private static float PushFromHalf(float v, float exp) =>
            v == 0.5f ? 0.5f : v < 0.5f ? RwSim.LerpMap(v, 0f, 0.5f, 0f, 0.5f, exp) : RwSim.LerpMap(v, 1f, 0.5f, 1f, 0.5f, exp);

        private static float SCurve(float x, float k)
        {
            x = x * 2f - 1f;
            if (x < 0f)
            {
                x = Math.Abs(1f + x);
                return k * x / (k - x + 1f) * 0.5f;
            }
            k = -1f - k;
            return 0.5f + k * x / (k - x + 1f) * 0.5f;
        }

        private sealed class Vert
        {
            public Vector3 A, B, C, Pos, LastPos, Drift, DriftTarget;
            public Vector2 DrawPos;
            public float Errors;
            public bool On;

            public Vert(Vector3 a, float b, float c)
            {
                A = a;
                B = a * b;
                C = a * c;
            }

            public static Vert Side(Vector3 a)
            {
                var v = new Vert(a, 1.2f, 0.8f);
                v.B.Z *= 0.2f;
                v.C.Z *= 2f;
                return v;
            }
        }

        private sealed class Changer
        {
            private float _prog = 1f, _lastProg = 1f, _from, _speed;
            public float To;

            public float Smooth(float ts) => MathHelper.Lerp(_from, To, SCurve(MathHelper.Lerp(_lastProg, _prog, ts), 0.65f));

            public void Update()
            {
                _lastProg = _prog;
                _prog = Math.Min(1f, _prog + _speed);
            }

            public void NewGoal(float goal, float perFrame, float frames, float absTimeFac)
            {
                if (_prog < 1f || _lastProg < 1f || goal == To) return;
                _from = To;
                To = goal;
                _prog = _lastProg = 0f;
                _speed = MathHelper.Lerp(perFrame / Math.Abs(_from - To), 1f / frames, absTimeFac);
            }
        }
    }
}
