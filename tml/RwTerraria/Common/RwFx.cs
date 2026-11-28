using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Graphics.Effects;
using Terraria.ModLoader;

namespace RwTerraria.Common
{
    // 雨世界特效的移植：位置用泰拉世界坐标，其余长度、速度、时长用雨世界单位（像素、像素/刻、刻）。
    public static class RwFx
    {
        public static void Spark(Vector2 pos, Vector2 vel, Color color, int standardLifeTime, int exceptionalLifeTime) => RwFxSystem.Add(new FxSpark(pos, vel, color, standardLifeTime, exceptionalLifeTime));

        public static void ShockWave(Vector2 pos, float size, float intensity, int lifeTime, bool highLayer = false) => RwFxSystem.Add(new FxShockWave(pos, size, intensity, lifeTime));

        public static void ExplosionLight(Vector2 pos, float rad, float alpha, int lifeTime, Color color) => RwFxSystem.Add(new FxExplosionLight(pos, rad, alpha, lifeTime, color));

        public static void SparkFlash(Vector2 pos, float size, Color color) => RwFxSystem.Add(new FxSparkFlash(pos, size, color, false, false));

        public static void LightningImpact(Vector2 pos, float size, Color color, bool circle) => RwFxSystem.Add(new FxSparkFlash(pos, size, color, true, circle));



        public static void SporeCloud(Vector2 pos, Vector2 vel, Color color, float size) => RwFxSystem.Add(new FxSpore(pos, vel, color, size));

        public static void ExplosionSpikes(Vector2 pos, int spikes, float innerRad, float lifeTime, float width, float length, Color color) => RwFxSystem.Add(new FxSpikes(pos, spikes, innerRad, lifeTime, width, length, color));

        public static void MouseSpark(Vector2 pos, Vector2 vel, float maxLifeTime, Color color) => RwFxSystem.Add(new FxMouseSpark(pos, vel, maxLifeTime, color));

        public static void CentipedeShell(Vector2 pos, Vector2 vel, float hue, float saturation, float scaleX, float scaleY) => RwFxSystem.Add(new FxShell(pos, vel, hue, saturation, scaleX, scaleY));

        public static void PuffBallSkin(Vector2 pos, Vector2 vel, Color color, Color color2) => RwFxSystem.Add(new FxPuffSkin(pos, vel, color, color2));



        public static void InkSpray(Vector2 pos) => RwFxSystem.Add(new FxInk(RwSim.ToRw(pos)));

        public static void SmokeExplosion(Vector2 pos, float rad, float force)
        {
            if (!Main.dedServ) FxSmokeEmitter.Explosion(RwSim.ToRw(pos), rad, force);
        }

        public static void FlareBurn(Vector2 pos, Color color) => RwFxSystem.Add(new FxFlare(pos, color));

        public static void BombFragment(Vector2 pos, Vector2 vel) => RwFxSystem.Add(new FxFragment(pos, vel));

        /// <summary>type 1（常亮）只存在一刻，要每刻重发。</summary>
        public static void LightningBolt(Vector2 from, Vector2 to, int type, float width, float lifeTime, float lightningParam, float lightningType, bool light, Color? color = null) =>
            RwFxSystem.Add(new FxLightning(from, to, type, width, lifeTime, lightningType, light, color));

        public static void ScreenMovement(Vector2 pos, float shake) => RwFxSystem.Shake(pos, shake);

        public static void FlashingOrb(Vector2 pos) => RwFxSystem.Add(new FxOrb(pos));
    }

    internal abstract class Fx
    {
        // 雨世界像素换泰拉像素
        protected const float P = 1.6f;
        public Vector2 Pos, LastPos, Vel;
        public bool Dead;
        /// <summary>0 Midground、1 Foreground、2 Water、3 Bloom。</summary>
        public virtual int Layer => 0;
        public abstract void Update();
        public abstract void Draw(float t);
        public virtual void Light() { }

        protected static float Rnd => Main.rand.NextFloat();
        protected static Vector2 RNV() => Main.rand.NextFloat(MathHelper.TwoPi).ToRotationVector2();
        protected static float Lerp(float a, float b, float t) => MathHelper.Lerp(a, b, MathHelper.Clamp(t, 0f, 1f));
        protected static float InvLerp(float a, float b, float v) => a == b ? 0f : MathHelper.Clamp((v - a) / (b - a), 0f, 1f);
        protected static bool Solid(Vector2 p)
        {
            Point q = p.ToTileCoordinates();
            if (!WorldGen.InWorld(q.X, q.Y)) return true;
            Tile t = Main.tile[q.X, q.Y];
            return t.HasUnactuatedTile && Main.tileSolid[t.TileType] && !Main.tileSolidTop[t.TileType];
        }
    }

    // 按雨世界刻更新特效、按插值绘制。
    public class RwFxSystem : ModSystem
    {
        private static readonly List<Fx> All = new();
        internal static IEnumerable<Fx> Active => All;
        private static float _acc, _shake;
        private static bool _capturing;

        internal static void Add(Fx f)
        {
            if (Main.dedServ) return;
            All.Add(f);
        }

        internal static void Shake(Vector2 pos, float shake)
        {
            Vector2 c = Main.screenPosition + new Vector2(Main.screenWidth, Main.screenHeight) / 2f;
            Vector2 half = new Vector2(Main.screenWidth, Main.screenHeight) / 2f;
            Vector2 d = pos - c;
            float off = new Vector2(Math.Max(0f, Math.Abs(d.X) - half.X), Math.Max(0f, Math.Abs(d.Y) - half.Y)).Length() * 0.625f;
            _shake = Math.Max(_shake, shake / (1f + MathHelper.Lerp(off, 1f, 0.95f)));
        }

        public override void Load()
        {
            if (Main.dedServ) return;
            Terraria.On_Main.DrawDust += (orig, self) =>
            {
                orig(self);
                if (All.Count > 0) DrawWorld();
            };
        }

        public override void Unload()
        {
            All.Clear();
            if (_capturing) Filters.Scene.OnPostDraw -= DrawShockWaves;
            _capturing = false;
        }

        public override void OnWorldUnload() => All.Clear();

        public override void PostUpdateEverything()
        {
            if (Main.dedServ) return;
            for (_acc += 1f / 1.5f; _acc >= 1f; _acc -= 1f)
            {
                for (int i = 0; i < All.Count; i++) All[i].Update();
                All.RemoveAll(f => f.Dead);
                _shake = _shake > 1f ? Math.Max(_shake - 0.7f, 1f) : Math.Max(_shake - 0.025f, 0f);
            }
            foreach (Fx f in All) f.Light();
            bool waves = All.Exists(f => f is FxShockWave);
            if (waves != _capturing)
            {
                if (waves) Filters.Scene.OnPostDraw += DrawShockWaves;
                else Filters.Scene.OnPostDraw -= DrawShockWaves;
                _capturing = waves;
            }
        }

        public override void ModifyScreenPosition()
        {
            if (_shake > 0f) Main.screenPosition += Main.rand.NextVector2Unit() * (8f * _shake * 1.6f);
        }

        private static void DrawWorld()
        {
            FxDraw.Begin(true);
            for (int layer = 0; layer < 4; layer++)
                foreach (Fx f in All)
                    if (f.Layer == layer && f is not FxShockWave) f.Draw(_acc);
            FxDraw.Flush();
        }

        private static void DrawShockWaves()
        {
            if (Main.screenTarget == null || Main.gameMenu) return;
            FxDraw.Begin(false);
            foreach (Fx f in All)
                if (f is FxShockWave w) w.Distort(_acc);
            FxDraw.Flush();
        }
    }

    // 雨世界着色器在 tML 里用不了，用代码生成的贴图加混合模拟。
    internal static class FxDraw
    {
        private static BasicEffect _fx;
        private static readonly VertexPositionColorTexture[] V = new VertexPositionColorTexture[6000];
        private static int _n;
        private static Texture2D _tex;
        private static BlendState _blend;
        private static SamplerState _sampler;
        internal static Texture2D White, FlatLight, LightSource, Smoke, Fragment;

        internal static void Begin(bool world)
        {
            GraphicsDevice g = Main.instance.GraphicsDevice;
            if (_fx == null) Init(g);
            _fx.World = world ? Matrix.CreateTranslation(-Main.screenPosition.X, -Main.screenPosition.Y, 0f) : Matrix.Identity;
            _fx.View = world ? Main.GameViewMatrix.TransformationMatrix : Matrix.Identity;
            _fx.Projection = Matrix.CreateOrthographicOffCenter(0, g.Viewport.Width, g.Viewport.Height, 0, -1, 1);
            _sampler = world ? SamplerState.LinearClamp : SamplerState.PointClamp;
        }

        /// <summary>颜色按 XNA 习惯传 color * 透明度。</summary>
        internal static void Tri(Texture2D t, BlendState b, Vector2 a, Color ca, Vector2 ua, Vector2 c, Color cc, Vector2 uc, Vector2 d, Color cd, Vector2 ud)
        {
            if (t != _tex || b != _blend || _n + 3 > V.Length) { Flush(); _tex = t; _blend = b; }
            if (b != BlendState.Opaque) { ca = Straight(ca); cc = Straight(cc); cd = Straight(cd); }
            V[_n++] = new VertexPositionColorTexture(new Vector3(a, 0f), ca, ua);
            V[_n++] = new VertexPositionColorTexture(new Vector3(c, 0f), cc, uc);
            V[_n++] = new VertexPositionColorTexture(new Vector3(d, 0f), cd, ud);
        }

        private static Color Straight(Color c) => c.A is 0 or 255 ? c : new Color(Math.Min(255, c.R * 255 / c.A), Math.Min(255, c.G * 255 / c.A), Math.Min(255, c.B * 255 / c.A), c.A);

        /// <summary>size 为全宽高。</summary>
        internal static void Quad(Texture2D t, BlendState b, Vector2 center, Vector2 size, float rot, Color col)
        {
            Vector2 x = new Vector2((float)Math.Cos(rot), (float)Math.Sin(rot)) * size.X / 2f, y = new Vector2(-x.Y, x.X) * (size.Y / size.X);
            Vector2 p0 = center - x - y, p1 = center + x - y, p2 = center - x + y, p3 = center + x + y;
            Tri(t, b, p0, col, Vector2.Zero, p1, col, Vector2.UnitX, p2, col, Vector2.UnitY);
            Tri(t, b, p1, col, Vector2.UnitX, p3, col, Vector2.One, p2, col, Vector2.UnitY);
        }

        internal static void Flush()
        {
            if (_n == 0 || _tex == null) { _n = 0; return; }
            GraphicsDevice g = Main.instance.GraphicsDevice;
            g.BlendState = _blend;
            g.SamplerStates[0] = _sampler;
            g.RasterizerState = RasterizerState.CullNone;
            g.DepthStencilState = DepthStencilState.None;
            _fx.Texture = _tex;
            foreach (EffectPass p in _fx.CurrentTechnique.Passes)
            {
                p.Apply();
                g.DrawUserPrimitives(PrimitiveType.TriangleList, V, 0, _n / 3);
            }
            _n = 0;
        }

        private static void Init(GraphicsDevice g)
        {
            _fx = new BasicEffect(g) { TextureEnabled = true, VertexColorEnabled = true };
            White = Make(g, 1, 1, (_, _) => 1f);
            // LightSource 用叠加混合，保留画面细节
            FlatLight = Make(g, 64, 64, (u, v) => (float)Math.Pow(Math.Max(0f, 1f - C2(u, v)), 3.5));
            LightSource = Make(g, 64, 64, (u, v) => 0.35f * (float)Math.Pow(Math.Max(0f, 1f - C2(u, v)), 5.6));
            Smoke = Make(g, 64, 64, (u, v) => (1f - (float)Math.Sqrt(C2(u, v))) * 1.6f - Noise(u * 3f, v * 3f) * 0.9f > 0.35f ? 1f : 0f);
            // 碎片图 3×19
            string frag = "x..xx.xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx.xx..x.";
            Fragment = Make(g, 3, 19, (u, v) => frag[(int)(v * 19) * 3 + (int)(u * 3)] == 'x' ? 1f : 0f);
        }

        private static float C2(float u, float v) => Math.Min(1f, ((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 4f);

        private static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }

        internal static float Noise(float x, float y)
        {
            int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return MathHelper.Lerp(MathHelper.Lerp(Hash(ix, iy), Hash(ix + 1, iy), fx), MathHelper.Lerp(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx), fy);
        }

        private static Texture2D Make(GraphicsDevice g, int w, int h, Func<float, float, float> alpha)
        {
            var data = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    data[y * w + x] = new Color(1f, 1f, 1f, alpha((x + 0.5f) / w, (y + 0.5f) / h));
            var t = new Texture2D(g, w, h);
            t.SetData(data);
            return t;
        }
    }

    internal sealed class FxSpark : Fx
    {
        private float _life = 1f;
        private readonly float _lifeTime, _gravity;
        private Vector2 _last2, _last3;
        private readonly Color _color;

        public FxSpark(Vector2 pos, Vector2 vel, Color color, int std, int exc)
        {
            _color = color;
            LastPos = _last2 = _last3 = pos;
            Vel = new Vector2(vel.X, -vel.Y) * P;
            Pos = pos + Vel.SafeNormalize(Vector2.Zero) * (30f * P * Rnd);
            _gravity = Lerp(0.4f, 0.9f, Rnd) * P;
            _lifeTime = Main.rand.Next(0, Math.Max(1, std));
            if (Rnd < 0.1f && exc > std) _lifeTime = Main.rand.Next(std, exc);
        }

        public override void Update()
        {
            _last3 = _last2;
            _last2 = LastPos;
            Vel.Y += _gravity;
            _life -= _lifeTime > 0 ? 1f / _lifeTime : 1f;
            if (Solid(Pos))
            {
                if (Vel.Y > 0f && !Solid(Pos - new Vector2(0f, 16f)))
                {
                    Pos.Y = (float)Math.Floor(Pos.Y / 16f) * 16f;
                    Vel.Y *= -0.5f;
                    if (Math.Abs(Vel.Y) < 3f * P) _life -= 1f / 3f;
                }
                else Dead = true;
            }
            if (_life <= 0f) Dead = true;
            LastPos = Pos;
            Pos += Vel;
        }

        public override void Draw(float t)
        {
            Vector2 a = Vector2.Lerp(LastPos, Pos, t), b = Vector2.Lerp(_last3, _last2, t);
            if (Vector2.Distance(a, b) < 9f * P) b = a + (b - a).SafeNormalize(Vector2.Zero) * 9f * P;
            b = Vector2.Lerp(a, b, InvLerp(0f, 0.1f, _life));
            Vector2 n = (a - b).SafeNormalize(Vector2.UnitY);
            Vector2 perp = new Vector2(-n.Y, n.X) * P;
            FxDraw.Tri(FxDraw.White, BlendState.NonPremultiplied, a + perp, _color, Vector2.Zero, a - perp, _color, Vector2.Zero, b, _color, Vector2.Zero);
        }
    }

    internal sealed class FxShockWave : Fx
    {
        private readonly float _size, _intensity, _lifeTime;
        private float _life, _lastLife;
        private const int Seg = 48;

        public FxShockWave(Vector2 pos, float size, float intensity, int lifeTime)
        {
            Pos = pos;
            _size = size;
            _intensity = intensity;
            _lifeTime = Math.Max(1, lifeTime);
        }

        public override void Update()
        {
            _lastLife = _life;
            _life += 1f / _lifeTime;
            if (_lastLife > 1f) Dead = true;
        }

        public override void Draw(float t) { }

        public void Distort(float t)
        {
            float num = Math.Min(1f, MathHelper.Lerp(_lastLife, _life, t));
            if (num <= 0f || num >= 1f) return;
            float x = (float)Math.Pow(num, 0.1), y = _intensity, z = num;
            float zoom = Main.GameViewMatrix.Zoom.X;
            Vector2 c = Vector2.Transform(Pos - Main.screenPosition, Main.GameViewMatrix.TransformationMatrix);
            float r = (float)Math.Sqrt(num) * _size * P * zoom;
            Vector2 scr = new Vector2(Main.screenTarget.Width, Main.screenTarget.Height);
            // 雨世界屏幕尺寸
            Vector2 uvPx = new Vector2(1366f, 768f) * P * zoom;
            var rings = new List<float>();
            for (int i = 0; i <= 24; i++) rings.Add(i / 24f);
            float edge = z;
            foreach (float e in new[] { edge - 0.01f, edge - 0.002f, edge, edge + 0.002f, edge + 0.01f })
                if (e > 0f && e < 1f) rings.Add(e);
            rings.Sort();
            Vector2 Grab(float rr, float ang, out Vector2 at)
            {
                Vector2 dir = ang.ToRotationVector2();
                at = c + dir * rr * r;
                float dist = 1f - rr;
                float diff = (float)Math.Pow(Math.Abs(dist - (1f - z)), y) * dist * (1f - z);
                Vector2 g = at - dir * x * y * diff * uvPx;
                return new Vector2(g.X / scr.X, g.Y / scr.Y);
            }
            for (int k = 0; k + 1 < rings.Count; k++)
                for (int s = 0; s < Seg; s++)
                {
                    float a0 = s * MathHelper.TwoPi / Seg, a1 = (s + 1) * MathHelper.TwoPi / Seg;
                    Vector2 u00 = Grab(rings[k], a0, out Vector2 p00), u01 = Grab(rings[k], a1, out Vector2 p01);
                    Vector2 u10 = Grab(rings[k + 1], a0, out Vector2 p10), u11 = Grab(rings[k + 1], a1, out Vector2 p11);
                    FxDraw.Tri(Main.screenTarget, BlendState.Opaque, p00, Color.White, u00, p10, Color.White, u10, p11, Color.White, u11);
                    FxDraw.Tri(Main.screenTarget, BlendState.Opaque, p00, Color.White, u00, p11, Color.White, u11, p01, Color.White, u01);
                }
        }
    }

    // 暗晕最多 0.4，免得整屏糊成纯色
    internal sealed class FxExplosionLight : Fx
    {
        private readonly float _rad, _alpha, _lifeTime;
        private float _life = 1f, _lastLife;
        private readonly Color _color;
        public override int Layer => 3;

        public FxExplosionLight(Vector2 pos, float rad, float alpha, int lifeTime, Color color)
        {
            Pos = pos;
            _rad = rad;
            _alpha = alpha;
            _lifeTime = Math.Max(1, lifeTime);
            _color = color;
        }

        public override void Update()
        {
            _lastLife = _life;
            _life -= 1f / _lifeTime;
            if (_lastLife < 0f) Dead = true;
        }

        public override void Light()
        {
            float k = (float)Math.Sqrt(Math.Max(0f, _life)) * _alpha * Math.Min(3f, _rad / 100f);
            Lighting.AddLight(Pos, _color.ToVector3() * k);
        }

        public override void Draw(float t)
        {
            float num = MathHelper.Lerp(_lastLife, _life, t);
            if (num <= 0f) return;
            float s = (float)Math.Sqrt(num), d = 2f * s * _rad * P;
            FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, Pos, new Vector2(d), 0f, Color.Black * Math.Min(0.4f, num * _alpha * 0.5f));
            FxDraw.Quad(FxDraw.LightSource, BlendState.Additive, Pos, new Vector2(d), 0f, _color * Math.Min(1f, s * _alpha));
            FxDraw.Quad(FxDraw.LightSource, BlendState.Additive, Pos, new Vector2(d), 0f, Color.Lerp(_color, Color.White, Rnd * s) * Math.Min(1f, s * _alpha));
        }
    }

    internal sealed class FxSparkFlash : Fx
    {
        private readonly float _size, _lifeTime;
        private float _life = 1f, _lastLife = 1f;
        private readonly Color _color;
        private readonly bool _impact, _circle;
        public override int Layer => 2;

        public FxSparkFlash(Vector2 pos, float size, Color color, bool impact, bool circle)
        {
            Pos = pos;
            _size = size;
            _color = color;
            _impact = impact;
            _circle = circle;
            _lifeTime = Lerp(2f, 16f, size * Rnd);
        }

        public override void Update()
        {
            RwFx.Spark(Pos, RNV() * (60f * Rnd), _color, 4, 50);
            if (_life <= 0f && _lastLife <= 0f) { Dead = true; return; }
            _lastLife = _life;
            _life = Math.Max(0f, _life - 1f / _lifeTime);
        }

        public override void Light() => Lighting.AddLight(Pos, _color.ToVector3() * 2f * _life);

        public override void Draw(float t)
        {
            float sn = (float)Math.Sin(MathHelper.Lerp(_lastLife, _life, t) * Math.PI);
            if (sn <= 0f) return;
            float sq = (float)Math.Sqrt(sn), num2 = Lerp(20f, 120f, (float)Math.Pow(_size, 1.5)) * P;
            FxDraw.Quad(FxDraw.LightSource, BlendState.Additive, Pos, new Vector2(sq * Lerp(0.8f, 1.2f, Rnd) * num2 * 8f), 0f, _color * (sq * Lerp(0.6f, 1f, Rnd)));
            FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, Pos, new Vector2(sq * Lerp(0.8f, 1.2f, Rnd) * num2 * 8f), 0f, _color * (sq * Lerp(0.6f, 1f, Rnd) * 0.2f));
            Flare(Pos, Lerp(0.5f, 1f, sn) * Lerp(0.8f, 1.2f, Rnd) * num2 * 2f, sn * Rnd);
            if (_impact)
            {
                float d = sq * Lerp(0.8f, 1.2f, Rnd) * num2 * 0.05f * 4f / 5f * 16f, a = sq * Lerp(0.9f, 1f, Rnd);
                if (_circle) Flare(Pos, d, a);
                else FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, Pos, new Vector2(d), 0f, _color * a);
            }
        }

        private void Flare(Vector2 at, float d, float a)
        {
            FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, at, new Vector2(d), 0f, _color * Math.Min(1f, a * 2f));
            FxDraw.Quad(FxDraw.LightSource, BlendState.Additive, at, new Vector2(d * 0.6f), 0f, Color.White * Math.Max(0f, a * 2f - 1f) * 2f);
        }
    }

    internal abstract class FxSmoke : Fx
    {
        protected float _life, _lastLife, _rot, _lastRot;
        protected readonly float _rad;
        private readonly float _lifeTime, _rotVel;
        private readonly Vector2 _getTo;
        internal static readonly Color Black = new(10, 9, 12), Fog = new(40, 41, 46);

        protected FxSmoke(Vector2 pos, Vector2 vel, float size)
        {
            _life = _lastLife = size;
            LastPos = pos;
            Vel = new Vector2(vel.X, -vel.Y) * P;
            _getTo = pos + new Vector2(Lerp(-50f, 50f, Rnd), -Lerp(-100f, 400f, Rnd)) * P;
            Pos = pos + Vel.SafeNormalize(Vector2.Zero) * (60f * P * Rnd);
            _rad = Lerp(0.6f, 1.5f, Rnd) * size;
            _rot = _lastRot = Rnd * MathHelper.TwoPi;
            _rotVel = MathHelper.ToRadians(Lerp(-6f, 6f, Rnd));
            _lifeTime = Lerp(170f, 400f, Rnd);
        }

        public override void Update()
        {
            Vel *= 0.9f;
            Vel += (_getTo - Pos).SafeNormalize(Vector2.Zero) * (Rnd * 0.04f * P);
            _lastRot = _rot;
            _rot += _rotVel * Vel.Length() / P;
            _lastLife = _life;
            _life -= 1f / _lifeTime;
            if (Solid(Pos + Vel)) Vel = -Vel * 0.5f;
            if (_lastLife <= 0f) Dead = true;
            LastPos = Pos;
            Pos += Vel;
        }
    }

    internal sealed class FxFragment : Fx
    {
        private float _rot, _lastRot, _rotVel;
        private readonly Vector2 _flip;
        private int _age;

        public FxFragment(Vector2 pos, Vector2 vel)
        {
            Vel = new Vector2(vel.X, -vel.Y) * P;
            Pos = pos + Vel * 2f;
            LastPos = pos;
            _rot = _lastRot = Rnd * MathHelper.TwoPi;
            _rotVel = MathHelper.ToRadians(Lerp(-26f, 26f, Rnd));
            _flip = new Vector2(Main.rand.NextBool() ? -1f : 1f, (Main.rand.NextBool() ? -1f : 1f) * 0.4f);
        }

        public override void Update()
        {
            Vel *= 0.998f;
            Vel.Y += 0.9f * P;
            _lastRot = _rot;
            _rot += _rotVel * Vel.Length() / P;
            if (Vector2.Distance(LastPos, Pos) > 18f * P && Solid(Pos) && !Solid(LastPos))
            {
                bool hitX = Solid(new Vector2(Pos.X, LastPos.Y)), hitY = Solid(new Vector2(LastPos.X, Pos.Y));
                Pos = LastPos;
                if (hitX || !hitY) Vel.X = -Vel.X * Lerp(0.15f, 0.7f, Rnd);
                if (hitY) Vel.Y = -Vel.Y * Lerp(0.15f, 0.7f, Rnd);
                _rotVel = _rotVel * 0.8f + MathHelper.ToRadians(Lerp(-1f, 1f, Rnd) * 4f * Rnd);
            }
            if ((Solid(Pos) && Solid(LastPos)) || ++_age > 600) Dead = true;
            LastPos = Pos;
            Pos += Vel;
        }

        public override void Draw(float t) =>
            FxDraw.Quad(FxDraw.Fragment, BlendState.NonPremultiplied, Vector2.Lerp(LastPos, Pos, t), new Vector2(3f * _flip.X, 19f * _flip.Y) * P, MathHelper.Lerp(_lastRot, _rot, t), new Color(15, 14, 18));
    }

    internal sealed class FxLightning : Fx
    {
        private readonly Vector2 _from, _to;
        private readonly float _width, _lifeTime;
        private float _life = 1f, _lastLife;
        private readonly int _type;
        private readonly bool _light;
        private readonly Color _color;
        private readonly float _offset = Rnd * 10f;
        public override int Layer => 1;

        public FxLightning(Vector2 from, Vector2 to, int type, float width, float lifeTime, float lightningType, bool light, Color? color)
        {
            _from = from;
            _to = to;
            _type = type;
            _width = width * 30f;
            _lifeTime = Math.Max(1f, lifeTime * 30f);
            _light = light;
            _color = color ?? Main.hslToRgb((lightningType - 0.0001f + 1f) % 1f, 1f, 0.6f);
        }

        public override void Update()
        {
            _lastLife = _life;
            if (_type == 1) { if (_lastLife < 1f) Dead = true; _life = 0.99f; return; }
            _life -= 1f / _lifeTime;
            if (_lastLife <= 0f) Dead = true;
        }

        public override void Light()
        {
            Vector2 d = _to - _from;
            for (float k = 0f; k <= 1f; k += 0.2f) Lighting.AddLight(_from + d * k, _color.ToVector3() * 0.6f * Math.Max(0f, _life));
        }

        public override void Draw(float t)
        {
            float input = MathHelper.Clamp(_life, 0f, 1f);
            if (input <= 0f) return;
            Vector2 d = _to - _from;
            float len = d.Length() / P * 0.075f;
            if (len <= 0f) return;
            float p = len / 50f, ease = 1f - (1f - p) * (1f - p);
            float half = _width * ease * 8f * P;
            Vector2 along = d / d.Length(), perp = new Vector2(-along.Y, along.X);
            float time = (float)Main.timeForVisualEffects / 60f / 5f + _offset;
            const int n = 40;
            Vector2 prevCore = default, prevSoft = default;
            float prevF = 0f;
            for (int i = 0; i <= n; i++)
            {
                // 精灵比两点长 3%
                float uy = -1.03f + 2.06f * i / n;
                Vector2 basePt = (_from + _to) / 2f + along * (uy * d.Length() / 2f);
                Vector2 s = (basePt - Main.screenPosition) / new Vector2(Main.screenWidth, Main.screenHeight);
                float nx = s.X * 1.75f * 6f + time * 2f, ny = s.Y * 6f + (time * 0.4f) % 1f;
                float big = FxDraw.Noise(nx, ny), noise = big * 2f - 1f;
                noise -= (FxDraw.Noise(nx + (float)Math.Sin(noise + time) * 3f, ny + (float)Math.Cos(noise + time * 2f) * 3f) * 2f - 1f) * 0.3f;
                float f = MathHelper.SmoothStep(0f, 1f, 1f - Math.Abs(uy));
                Vector2 core = basePt - perp * half * (noise * big * f + noise * f * 0.3f);
                Vector2 soft = basePt - perp * half * (noise * big * f * f * 0.3f);
                float fade = MathHelper.SmoothStep(0f, 1f, f / 0.6f);
                float start = MathHelper.SmoothStep(0f, 1f, InvLerp(1f - input * 2f, 1f, input - f + 2.4f * input - MathHelper.Clamp(uy, 0f, 1f) * 5f));
                if (Solid(basePt)) start = 0f;
                if (i > 0 && (start > 0f || prevF > 0f))
                {
                    float b = Math.Min(start, prevF);
                    Line(prevCore, core, 1.4f * P, Color.White * (b * (fade + 1f)));
                    Line(prevCore, core, half * 0.4f, _color * (0.1f * b * (1f + input) * 2f * fade));
                    Line(prevSoft, soft, half * 1.6f, _color * (0.06f * b * (1f + input) * 2f * fade));
                }
                prevCore = core;
                prevSoft = soft;
                prevF = start;
            }
            if (_light && _width > 0f)
            {
                float rot = (float)Math.Atan2(along.Y, along.X);
                FxDraw.Quad(FxDraw.LightSource, BlendState.Additive, (_from + _to) / 2f, new Vector2(len * (1f + input) * 16f * P, (half / P / 8f + len * 0.3f) * (1f + input) * 16f * P), rot, _color * input);
            }
        }

        private static void Line(Vector2 a, Vector2 b, float w, Color c)
        {
            Vector2 n = (b - a).SafeNormalize(Vector2.UnitX);
            Vector2 o = new Vector2(-n.Y, n.X) * (w / 2f);
            Color e = c * 0f;
            if (w <= 3f * P)
            {
                FxDraw.Tri(FxDraw.White, BlendState.Additive, a - o, c, Vector2.Zero, a + o, c, Vector2.Zero, b + o, c, Vector2.Zero);
                FxDraw.Tri(FxDraw.White, BlendState.Additive, a - o, c, Vector2.Zero, b + o, c, Vector2.Zero, b - o, c, Vector2.Zero);
                return;
            }
            FxDraw.Tri(FxDraw.White, BlendState.Additive, a, c, Vector2.Zero, a + o, e, Vector2.Zero, b + o, e, Vector2.Zero);
            FxDraw.Tri(FxDraw.White, BlendState.Additive, a, c, Vector2.Zero, b + o, e, Vector2.Zero, b, c, Vector2.Zero);
            FxDraw.Tri(FxDraw.White, BlendState.Additive, a, c, Vector2.Zero, a - o, e, Vector2.Zero, b - o, e, Vector2.Zero);
            FxDraw.Tri(FxDraw.White, BlendState.Additive, a, c, Vector2.Zero, b - o, e, Vector2.Zero, b, c, Vector2.Zero);
        }
    }

    internal sealed class FxSpore : FxSmoke
    {
        private readonly Color _spore;

        public FxSpore(Vector2 pos, Vector2 vel, Color color, float size) : base(pos, vel, size) => _spore = color;

        public override void Draw(float t)
        {
            float num = MathHelper.Lerp(_lastLife, _life, t);
            if (num <= 0f) return;
            float grow = num > 0.5f ? MathHelper.Lerp(0.5f, 1f, InvLerp(1f, 0.5f, num)) : (float)Math.Sin(num * Math.PI);
            FxDraw.Quad(FxDraw.FlatLight, BlendState.NonPremultiplied, Vector2.Lerp(LastPos, Pos, t), new Vector2(7f * _rad * grow * 16f * P), MathHelper.Lerp(_lastRot, _rot, t), _spore * (float)Math.Pow(num, 1.2));
        }
    }

    internal sealed class FxSpikes : Fx
    {
        private readonly Vector2[] _dirs;
        private readonly float[,] _v;
        private readonly float _innerRad, _lifeTime;
        private readonly Color _color;
        private int _time;
        public override int Layer => 1;

        public FxSpikes(Vector2 pos, int spikes, float innerRad, float lifeTime, float width, float length, Color color)
        {
            Pos = pos;
            _innerRad = innerRad;
            _lifeTime = lifeTime;
            _color = color;
            int n = (int)(spikes * Lerp(0.8f, 1.2f, Rnd));
            _dirs = new Vector2[n];
            _v = new float[n, 3];
            float start = Rnd * MathHelper.TwoPi;
            for (int i = 0; i < n; i++)
            {
                _dirs[i] = (i / (float)n * MathHelper.TwoPi + start + Lerp(-0.5f, 0.5f, Rnd) * MathHelper.TwoPi / n).ToRotationVector2();
                float k = Solid(pos + _dirs[i] * (innerRad + length * 0.4f) * P) ? 0.5f : 1f;
                _v[i, 2] = lifeTime * Lerp(0.5f, 1.5f, Rnd) * k;
                _v[i, 0] = length * Lerp(0.6f, 1.4f, Rnd) * k;
                _v[i, 1] = width * Lerp(0.6f, 1.4f, Rnd);
            }
        }

        public override void Update()
        {
            if (++_time > _lifeTime * 2f) Dead = true;
        }

        public override void Draw(float t)
        {
            float value = _time + t;
            for (int i = 0; i < _dirs.Length; i++)
            {
                float num = InvLerp(0f, _v[i, 2], value);
                float num2 = _time == 0 ? t : InvLerp(_v[i, 2], 0f, value);
                float num3 = MathHelper.Lerp(_v[i, 0] * 0.1f, _v[i, 0], (float)Math.Pow(num, 0.45));
                float num4 = _v[i, 1] * (0.5f + 0.5f * (float)Math.Sin(num * Math.PI)) * (float)Math.Pow(num2, 0.3);
                Color col = Color.Lerp(_color, Color.White, (float)Math.Pow(num2, Lerp(0.2f, 1.5f, num)));
                Vector2 tip = Pos + _dirs[i] * (_innerRad + num3) * P;
                if (Solid(tip)) num2 *= 0.5f;
                Vector2 b = Pos + _dirs[i] * (_innerRad + num3 * 0.1f) * P, side = new Vector2(-_dirs[i].Y, _dirs[i].X) * (num4 * 0.5f * P);
                FxDraw.Tri(FxDraw.White, BlendState.NonPremultiplied, tip, col * (float)Math.Pow(num2, 0.75), Vector2.Zero, b - side, Color.Transparent, Vector2.Zero, b + side, Color.Transparent, Vector2.Zero);
            }
        }
    }

    internal sealed class FxMouseSpark : Fx
    {
        private float _life = 1f, _dir;
        private readonly float _lifeTime;
        private readonly Color _color;
        private bool _graphic;

        public FxMouseSpark(Vector2 pos, Vector2 vel, float maxLifeTime, Color color)
        {
            Pos = LastPos = pos;
            Vel = new Vector2(vel.X, -vel.Y) * P;
            _dir = Vel.ToRotation();
            _lifeTime = Lerp(5f, maxLifeTime, Rnd);
            _color = color;
            _graphic = Rnd < 0.5f;
        }

        public override void Update()
        {
            LastPos = Pos;
            Pos += Vel;
            _life -= 1f / _lifeTime;
            if (_life < 0f) Dead = true;
            Vel = Vel * 0.7f + _dir.ToRotationVector2() * (Rnd * 2f * P);
            _dir += MathHelper.ToRadians(Lerp(-17f, 17f, Rnd));
            _graphic = !_graphic;
            if (!Solid(Pos)) return;
            if (Solid(LastPos)) Dead = true;
            else
            {
                Vel = Vector2.Zero;
                Pos = LastPos;
            }
        }

        public override void Draw(float t)
        {
            Texture2D tex = Rnd < 0.01f ? RwMesh.Sprite("mouseSparkB") : _graphic ? RwMesh.Sprite("mouseSparkA") : FxDraw.White;
            FxDraw.Quad(tex, BlendState.AlphaBlend, Vector2.Lerp(LastPos, Pos, t), new Vector2(tex.Width, tex.Height) * P, 0f, Rnd < 0.125f ? Color.White : _color);
        }
    }

    internal sealed class FxOrb : Fx
    {
        private float _life = 1f, _lastLife = 1f;

        public FxOrb(Vector2 pos) => Pos = pos;

        public override void Update()
        {
            _lastLife = _life;
            _life -= 1f / 4f;
            if (_life <= 0f) Dead = true;
        }

        public override void Draw(float t)
        {
            float num = MathHelper.Lerp(_lastLife, _life, t);
            Texture2D c = RwMesh.Sprite("Circle20");
            FxDraw.Quad(c, BlendState.AlphaBlend, Pos + RNV() * (Rnd * 10f * num * P), new Vector2(c.Width, c.Height) * (P * (float)Math.Pow(Rnd * num, 0.1)), 0f, Color.Lerp(new Color(0.5f, 0.5f, 0.5f), Color.White, Rnd));
        }
    }

    internal sealed class FxShell : Fx
    {
        private static readonly Color Black = new(10, 9, 12);
        private float _rot, _lastRot, _rotVel, _z, _lastZ, _zVel;
        private readonly float _hue, _sat, _scaleX, _scaleY;
        private int _counter, _resting;

        public FxShell(Vector2 pos, Vector2 vel, float hue, float saturation, float scaleX, float scaleY)
        {
            Vel = new Vector2(vel.X, -vel.Y) * P;
            Pos = pos + Vel;
            LastPos = pos;
            _hue = (hue + 1f) % 1f;
            _sat = saturation;
            _scaleX = scaleX;
            _scaleY = scaleY;
            float speed = InvLerp(0f, 18f, vel.Length());
            _rot = _lastRot = Rnd * 360f;
            _rotVel = Lerp(-1f, 1f, Rnd) * MathHelper.Lerp(5f, 26f, speed);
            _z = _lastZ = Rnd * 360f;
            _zVel = Lerp(-1f, 1f, Rnd) * MathHelper.Lerp(2f, 16f, speed);
        }

        public override void Update()
        {
            _counter++;
            Vel = Vel * 0.999f + new Vector2(0f, 0.9f * P);
            float moved = Vector2.Distance(LastPos, Pos) / P;
            _lastRot = _rot;
            _rot += _rotVel * moved;
            _lastZ = _z;
            _z += _zVel * moved;
            Vector2 v = Collision.TileCollision(Pos - new Vector2(3f * P), Vel, (int)(6f * P), (int)(6f * P), true, true);
            bool hitX = v.X != Vel.X, hitY = v.Y != Vel.Y, floor = hitY && Vel.Y > 0f;
            if ((hitX || hitY) && Vel.Length() > 3f * P)
            {
                if (hitX) v.X = -Vel.X * 0.15f;
                if (hitY) v.Y = -Vel.Y * 0.15f;
                _rotVel *= 0.8f;
                _zVel *= 0.8f;
                _rotVel += Lerp(-1f, 1f, Rnd) * 4f * Rnd * Math.Abs(_rotVel / 15f);
                _zVel += Lerp(-1f, 1f, Rnd) * 4f * Rnd * Math.Abs(_rotVel / 15f);
            }
            LastPos = Pos;
            Pos += v;
            if (hitX) v.Y *= 0.6f;
            if (hitY) v.X *= 0.6f;
            Vel = v;
            if (floor)
            {
                _rotVel *= 0.7f;
                _zVel *= 0.7f;
                if (Vel.Length() < P && ++_resting > 30) _counter = Math.Max(_counter, 300);
            }
            if (_resting > 390 || _counter > 900) Dead = true;
        }

        public override void Draw(float t)
        {
            float num = InvLerp(305f, 380f, _counter + t), num2 = (float)Math.Pow(1f - num, 0.25);
            if (num2 <= 0f) return;
            Vector2 at = Vector2.Lerp(LastPos, Pos, t) + new Vector2(0f, 20f * P * num * num * num);
            float deg = MathHelper.Lerp(_lastRot, _rot, t), rot = MathHelper.ToRadians(deg), z = MathHelper.ToRadians(MathHelper.Lerp(_lastZ, _z, t));
            float zx = (float)Math.Sin(z), zy = (float)Math.Cos(z);
            Texture2D tex = RwMesh.Sprite("CentipedeBackShell");
            Vector2 size = new Vector2(tex.Width * (Math.Abs(zx) < 0.1f ? (zx < 0f ? -0.1f : 0.1f) : zx) * _scaleX, tex.Height * _scaleY) * (num2 * P);
            Color c0 = Color.Lerp(Main.hslToRgb(_hue, _sat, 0.5f), Black, 0.7f), c1;
            if (zy > 0f)
            {
                float d = MathHelper.ToRadians(deg - 45f), shine = (float)Math.Pow(InvLerp(0.5f, 1f, Math.Abs(zx * (float)Math.Sin(d) + zy * (float)Math.Cos(d))), 2) * (1f - num);
                c1 = Main.hslToRgb(_hue, _sat, 0.5f + 0.25f * shine);
            }
            else c1 = Color.Lerp(Main.hslToRgb(_hue, _sat * 0.8f, 0.4f), Black, 0.4f);
            if (num > 0.3f)
            {
                float sink = (float)Math.Pow(InvLerp(0.3f, 1f, num), 1.6);
                c0 = Color.Lerp(c0, Black, sink);
                c1 = Color.Lerp(c1, Black, sink);
            }
            FxDraw.Quad(tex, BlendState.AlphaBlend, at + new Vector2((float)Math.Sin(rot), -(float)Math.Cos(rot)) * (1.5f * num2 * P), size, rot, c0);
            FxDraw.Quad(tex, BlendState.AlphaBlend, at, size, rot, c1);
        }
    }

    internal sealed class FxFlare : Fx
    {
        private float _burning = 0.01f, _alpha, _lastAlpha, _rad, _lastRad;
        private Vector2 _flicker, _lastFlicker;
        private readonly Color _color;
        public override int Layer => 2;

        public FxFlare(Vector2 pos, Color color)
        {
            Pos = pos;
            _color = color;
        }

        private float Intensity => (float)Math.Pow(Math.Sin(_burning * Math.PI), 0.4);

        public override void Update()
        {
            _burning += 1f / 60f;
            if (_burning > 1f) { Dead = true; return; }
            _lastFlicker = _flicker;
            _flicker = RNV() * (50f * Intensity * P);
            _lastAlpha = _alpha;
            _alpha = (float)Math.Pow(Rnd, 0.3) * Intensity;
            _lastRad = _rad;
            _rad = (float)Math.Pow(Rnd, 0.3) * Intensity * 200f * 16f;
        }

        public override void Light() => Lighting.AddLight(Pos, new Vector3(0.7f, 0.6f, 1f) * 3f * Intensity);

        public override void Draw(float t)
        {
            float a = MathHelper.Lerp(_lastAlpha, _alpha, t), d = MathHelper.Lerp(_lastRad, _rad, t) * P;
            Vector2 at = Pos + Vector2.Lerp(_lastFlicker, _flicker, t);
            FxDraw.Quad(FxDraw.FlatLight, BlendState.Additive, at, new Vector2(d), 0f, _color * a);
            FxDraw.Quad(FxDraw.LightSource, BlendState.Additive, at, new Vector2(d * 0.25f), 0f, Color.White * a);
        }
    }

    internal sealed class FxPuffSkin : Fx
    {
        private Vector2 _rot, _lastRot, _randomDir;
        private float _life = 1f, _lastLife = 1f, _flip, _lastFlip;
        private readonly float _lifeTime, _randomRotat, _flipDir;
        private readonly Color _color, _color2;
        private readonly int _sprite = Main.rand.Next(4);

        public FxPuffSkin(Vector2 pos, Vector2 vel, Color color, Color color2)
        {
            LastPos = pos;
            Vel = new Vector2(vel.X, -vel.Y) * P;
            Pos = pos + Vel.SafeNormalize(Vector2.Zero) * (60f * P * Rnd);
            _color = color;
            _color2 = color2;
            _rot = RNV();
            _lastRot = RNV();
            _randomDir = RNV();
            _lifeTime = Lerp(140f, 160f, Rnd);
            _randomRotat = Rnd * 360f;
            _flipDir = Main.rand.NextBool() ? -1f : 1f;
        }

        public override void Update()
        {
            Vel *= RwSim.LerpMap(Vel.Length() / P, 1f, 10f, 0.999f, 0.8f);
            Vel.Y += 0.1f * P;
            Vel += _randomDir * (0.17f * P);
            _randomDir = Vector2.Normalize(_randomDir + RNV() * 0.8f);
            _lastRot = _rot;
            _rot = (_lastRot + (LastPos - Pos).SafeNormalize(Vector2.UnitY) * 0.3f).SafeNormalize(Vector2.UnitY);
            _lastFlip = _flip;
            _flip += _flipDir / Lerp(6f, 80f, Rnd);
            _lastLife = _life;
            _life -= 1f / _lifeTime;
            if (Solid(Pos)) _life -= 0.05f;
            if (_lastLife <= 0f) Dead = true;
            LastPos = Pos;
            Pos += Vel;
        }

        public override void Draw(float t)
        {
            float flip = (float)Math.Sin(MathHelper.Lerp(_lastFlip, _flip, t) * Math.PI * 2f);
            if (Math.Abs(flip) < 0.01f) return;
            Texture2D tex = RwMesh.Sprite(new[] { "Cicada2shield", "Cicada3shield", "Cicada4shield", "Cicada5shield" }[_sprite]);
            Vector2 r = RwSim.Slerp(_lastRot, _rot, t);
            float rot = MathHelper.ToRadians(RwSim.VecToDeg(new Vector2(r.X, -r.Y)) + _randomRotat);
            Vector2 size = new Vector2(tex.Width * flip, tex.Height * 0.7f * RwSim.InvLerp(0f, 0.3f, MathHelper.Lerp(_lastLife, _life, t))) * P;
            FxDraw.Quad(tex, BlendState.AlphaBlend, Vector2.Lerp(LastPos, Pos, t), size, rot, flip > 0f ? _color : _color2);
        }
    }
}
