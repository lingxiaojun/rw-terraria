using System;
using Microsoft.Xna.Framework;
using RwTerraria.Buffs;
using RwTerraria.Common;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 毒针：扎满 4 根麻痹并震掉全部针；外观是一只雨世界飞针蛆。
    public class PoisonNeedleProj : ModProjectile
    {
        public override string Texture => "RwTerraria/Assets/poison_needle";

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 6;
            Projectile.friendly = true;
            Projectile.DamageType = DamageClass.Ranged;
            Projectile.extraUpdates = 1;
            Projectile.timeLeft = 600;
        }

        private PoisonDart Dart => Projectile.localAI[0] > 0f && Main.projectile[(int)Projectile.localAI[0] - 1].ModProjectile is PoisonDart d ? d : null;

        public override void OnSpawn(IEntitySource source)
        {
            RwSound.Play("Dart_Maggot_Whizz_By", Projectile.Center);
            if (Projectile.owner != Main.myPlayer) return;
            int i = Projectile.NewProjectile(Projectile.GetSource_FromThis(), Projectile.Center, Vector2.Zero, ModContent.ProjectileType<PoisonDart>(), 0, 0f, Projectile.owner, Projectile.whoAmI);
            Projectile.localAI[0] = i + 1;
        }

        public override void AI()
        {
            if (++Projectile.ai[0] * Projectile.velocity.Length() > 1280f) Projectile.velocity.Y += 0.1f;
            Projectile.rotation = Projectile.velocity.ToRotation();
        }

        public override bool OnTileCollide(Vector2 oldVelocity)
        {
            Dart?.StickInTerrain();
            return true;
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone) => Dart?.StickIn(target);

        public override void OnKill(int timeLeft) => Dart?.Release();

        public override bool PreDraw(ref Color lightColor) => false;
    }

    public class NeedleNPC : GlobalNPC
    {
        public const int PinFrames = 120, PinCooldown = 420;
        private static readonly float[] SlowByCount = { 1f, 0.93f, 0.85f, 0.78f };

        public override bool InstancePerEntity => true;

        public int Stuck;
        public uint PinnedAt, PinUntil;

        public static bool Boss(NPC n) => (n.realLife >= 0 ? Main.npc[n.realLife] : n).boss;

        public void TryPin(NPC n)
        {
            if (Stuck < 4 || Boss(n) || n.buffImmune[BuffID.Frozen] || Main.GameUpdateCount < PinUntil) return;
            PinUntil = Main.GameUpdateCount + PinCooldown;
            PinnedAt = Main.GameUpdateCount;
            n.AddBuff(ModContent.BuffType<Paralyzed>(), PinFrames);
        }

        public override void PostAI(NPC npc)
        {
            int c = Math.Min(Stuck, SlowByCount.Length - 1);
            if (Boss(npc)) c = Math.Min(c, 1);
            float k = SlowByCount[c];
            if (k >= 1f) return;
            if (npc.HasBuff(BuffID.Slow)) k = k < 0.85f ? k / 0.85f : 1f;
            npc.velocity.X *= k;
            if (npc.velocity.Y < 0f) npc.velocity.Y *= k;
        }
    }

    // 飞针蛆的画法（雨世界单位、按刻更新）。
    public class PoisonDart : ModProjectile
    {
        private enum Mode { Shot, Free, InChunk, InTerrain }

        private const int Segs = 9, StickTicks = 200;
        private const float Gravity = 0.9f;
        private static readonly Color Fog = new(0.55f, 0.55f, 0.6f);

        public override string Texture => "RwTerraria/Assets/poison_needle";

        private Mode _mode = Mode.Shot;
        private RwSim.Clock _clock;
        private bool _init;
        private Vector2 _pos, _lastPos, _lastLastPos, _vel, _needleDir, _lastNeedleDir, _wiggle, _wiggleGetTo, _stuckPos, _stuckDir;
        private readonly Vector2[,] _body = new Vector2[2, 3];
        private readonly float[,] _squirm = new float[Segs, 2];
        private float _sizeFac, _age, _lifeTime, _newAndPink = 1f, _squirmOffset, _squirmAdd, _squirmAddGetTo, _squirmWidth, _squirmWidthGetTo, _squirmAmp, _squirmAmpGetTo;
        private int _left = StickTicks, _npc = -1;
        private uint _stuckAt;

        private float Life => RwSim.InvLerp(0.65f, 0.55f, _age);
        private float Rot => Math.Max(RwSim.InvLerp(0.65f, 0.75f, _age), -0.1f);
        private float Dissapear => RwSim.InvLerp(0.75f, 1f, _age);
        private bool Stuck => _mode == Mode.InChunk || _mode == Mode.InTerrain;

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 4;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 7200;
        }

        private Projectile Needle => Main.projectile[(int)Projectile.ai[0]] is { active: true } p && p.ModProjectile is PoisonNeedleProj ? p : null;

        private void Init()
        {
            _init = true;
            _sizeFac = MathHelper.Clamp(0.8f + (Main.rand.NextFloat() - 0.5f) * 0.4f, 0f, 1f);
            _lifeTime = MathHelper.Lerp(1100f, 2100f, Main.rand.NextFloat());
            _wiggle = _wiggleGetTo = RwSim.RNV() * Main.rand.NextFloat();
            _pos = _lastPos = _lastLastPos = RwSim.ToRw(Projectile.Center);
            Projectile needle = Needle;
            _needleDir = _lastNeedleDir = needle != null ? RwSim.Norm(new Vector2(needle.velocity.X, -needle.velocity.Y)) : new Vector2(1f, 0f);
            for (int i = 0; i < 2; i++) _body[i, 0] = _body[i, 1] = _pos - _needleDir * i;
        }

        public override void AI()
        {
            if (!_init) Init();
            for (int n = _clock.Advance(); n > 0 && Projectile.active; n--) Tick();
            Projectile.Center = RwSim.ToTerra(_pos);
        }

        private void Tick()
        {
            _lastNeedleDir = _needleDir;
            if (_mode == Mode.Shot)
            {
                Projectile needle = Needle;
                if (needle == null) { Release(); return; }
                Follow(needle);
            }
            else
            {
                _lastLastPos = _lastPos;
                _lastPos = _pos;
                if (_mode == Mode.Free)
                {
                    float impact = RwSim.Move(ref _pos, ref _vel, 2.6f * _sizeFac, Gravity, 0.999f, 0.4f);
                    if (impact > 6f) RwSound.Play("Dart_Maggot_Bounce_Off_Wall", Projectile.Center, RwSim.InvLerp(4f, 20f, impact));
                }
                NormalUpdate();
            }
            if (_mode == Mode.InChunk)
            {
                NPC n = Main.npc[_npc];
                if (!n.active || n.GetGlobalNPC<NeedleNPC>().PinnedAt > _stuckAt) { Unstuck(true); return; }
                _needleDir = RwSim.Rotate(_stuckDir, MathHelper.ToDegrees(n.rotation));
                _pos = RwSim.ToRw(n.Center) + RwSim.Rotate(_stuckPos, MathHelper.ToDegrees(n.rotation));
                _vel = Vector2.Zero;
            }
            else if (_mode == Mode.InTerrain)
            {
                _needleDir = _stuckDir;
                _pos = _stuckPos;
                _vel = Vector2.Zero;
            }
            if (Stuck && --_left <= 0) Unstuck(true);
            _newAndPink = Math.Max(0f, _newAndPink - 0.025f);
        }

        private void Follow(Projectile needle)
        {
            _lastLastPos = _lastPos;
            _lastPos = _pos;
            _pos = RwSim.ToRw(needle.Center);
            _vel = _pos - _lastPos;
            _needleDir = RwSim.Norm(new Vector2(needle.velocity.X, -needle.velocity.Y));
            for (int i = 0; i < 2; i++)
            {
                _body[i, 1] = _body[i, 0];
                _body[i, 2] = _vel * 0.5f;
            }
            Vector2 a = (_lastPos + _pos) / 2f, b = (_lastLastPos + _lastPos) / 2f;
            _body[0, 0] = Vector2.Lerp(_body[0, 0], a, RwSim.InvLerp(0f, 50f, Vector2.Distance(a, _body[0, 0])));
            _body[1, 0] = Vector2.Lerp(_body[1, 0], b, RwSim.InvLerp(0f, 50f, Vector2.Distance(b, _body[1, 0])));
        }

        private void NormalUpdate()
        {
            for (int j = 0; j < 2; j++)
            {
                _body[j, 1] = _body[j, 0];
                _body[j, 2] *= 0.999f;
                _body[j, 2].Y -= Gravity;
                RwSim.Step(ref _body[j, 0], ref _body[j, 2], (2.5f - j * 0.5f) * _sizeFac, 0.4f);
                Vector2 to = j == 0 ? _pos : _body[0, 0];
                Vector2 v = RwSim.Dir(_body[j, 0], to) * (Vector2.Distance(_body[j, 0], to) - 5f * _sizeFac);
                _body[j, 0] += v * 0.5f;
                _body[j, 2] += v * 0.5f;
                if (j == 0) { _pos -= v * 0.5f; _vel -= v * 0.5f; }
                else { _body[0, 0] -= v * 0.5f; _body[0, 2] -= v * 0.5f; }
            }
            float bend = MathF.Pow(RwSim.InvLerp(0.25f, -0.75f, Vector2.Dot(RwSim.Norm(_pos - _body[0, 0]), RwSim.Norm(_body[0, 0] - _body[1, 0]))), 2f);
            Vector2 push = RwSim.Dir(_body[1, 0], _pos) * (bend * 1.5f * _sizeFac);
            _vel += push;
            _pos += push;
            _body[1, 2] -= push;
            _body[1, 0] -= push;
            if (Main.rand.NextFloat() < Life / 20f) _wiggleGetTo = RwSim.RNV() * Main.rand.NextFloat();
            _wiggleGetTo += RwSim.RNV() * (Main.rand.NextFloat() * 0.05f);
            _wiggle = Vector2.Distance(_wiggle, _wiggleGetTo) < 0.02f ? _wiggleGetTo : _wiggle + RwSim.Dir(_wiggle, _wiggleGetTo) * 0.02f;
            if (Stuck)
            {
                _body[0, 2] -= (_wiggle * (2.3f * Life) + _needleDir * 1.2f) * _sizeFac;
                _body[1, 2] += _wiggle * (4.6f * Life * _sizeFac);
            }
            else
            {
                _vel += _wiggle * (2.3f * Life * _sizeFac);
                _body[0, 2] -= _wiggle * (4.6f * Life * _sizeFac);
                _body[1, 2] += _wiggle * (2.3f * Life * _sizeFac);
                _needleDir = RwSim.Norm(_needleDir + RwSim.Dir(_body[0, 0], _pos) * 0.2f);
            }
            if (Life > 0f)
            {
                _squirmOffset += _squirmAdd * 0.2f * Life;
                if (Main.rand.NextFloat() < Life / 50f) _squirmAddGetTo = MathHelper.Lerp(-1f, 1f, Main.rand.NextFloat());
                _squirmAdd = LerpAndTick(_squirmAdd, _squirmAddGetTo, 0.03f, 0.0125f);
                if (Main.rand.NextFloat() < Life / 50f) _squirmWidthGetTo = Main.rand.NextFloat();
                _squirmWidth = LerpAndTick(_squirmWidth, _squirmWidthGetTo, 0.03f, 0.0125f);
                if (Main.rand.NextFloat() < Life / 50f) _squirmAmpGetTo = Main.rand.NextFloat();
                _squirmAmp = LerpAndTick(_squirmAmp, _squirmAmpGetTo, 0.03f, 0.0125f);
            }
            for (int k = 0; k < Segs; k++)
            {
                _squirm[k, 1] = _squirm[k, 0];
                _squirm[k, 0] = MathF.Sin(_squirmOffset + k * MathHelper.Lerp(0.5f, 2f, _squirmWidth)) * _squirmAmp * Life;
            }
            _age += _age < 0.65f ? 1f / _lifeTime : 0.0014285714f;
            if (_mode == Mode.InTerrain && Main.rand.NextFloat() < 1f / MathHelper.Lerp(240f, 80f, 0.5f * Rot + 0.5f * Dissapear) && Main.rand.NextFloat() < Rot) Unstuck(false);
            if (_age > 1f) Projectile.Kill();
        }

        private static float LerpAndTick(float from, float to, float lerp, float tick)
        {
            float v = MathHelper.Lerp(from, to, lerp);
            return v < to ? Math.Min(v + tick, to) : Math.Max(v - tick, to);
        }

        public void Release()
        {
            if (_mode == Mode.Shot) _mode = Mode.Free;
        }

        public void StickInTerrain()
        {
            if (_mode != Mode.Shot) return;
            _stuckPos = _pos;
            _stuckDir = _needleDir;
            _mode = Mode.InTerrain;
            RwSound.Play("Dart_Maggot_Stick_In_Wall", Projectile.Center);
        }

        public void StickIn(NPC n)
        {
            if (_mode != Mode.Shot) return;
            float back = -MathHelper.ToDegrees(n.rotation);
            _npc = n.whoAmI;
            _stuckPos = RwSim.Rotate(_pos - RwSim.ToRw(n.Center), back);
            _stuckDir = RwSim.Rotate(_needleDir, back);
            _stuckAt = Main.GameUpdateCount;
            _mode = Mode.InChunk;
            RwSound.Play("Dart_Maggot_Stick_In_Creature", Projectile.Center);
            NeedleNPC g = n.GetGlobalNPC<NeedleNPC>();
            g.Stuck++;
            g.TryPin(n);
        }

        private void Unstuck(bool dying)
        {
            _vel = RwSim.RNV() * (Main.rand.NextFloat() * 2f);
            if (_mode == Mode.InChunk)
            {
                NPC n = Main.npc[_npc];
                _vel += new Vector2(n.velocity.X, -n.velocity.Y) * RwSim.Px;
                n.GetGlobalNPC<NeedleNPC>().Stuck--;
            }
            _mode = Mode.Free;
            if (dying) _age = Math.Max(_age, 0.75f);
        }

        public override void OnKill(int timeLeft)
        {
            if (_mode == Mode.InChunk) Main.npc[_npc].GetGlobalNPC<NeedleNPC>().Stuck--;
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (!_init) return false;
            float ts = _clock.Stacker;
            Vector2 v = Vector2.Lerp(_lastPos, _pos, ts), v2 = Vector2.Lerp(_body[0, 1], _body[0, 0], ts), v3 = Vector2.Lerp(_body[1, 1], _body[1, 0], ts);
            Vector2 v4 = -RwSim.Slerp(_lastNeedleDir, _needleDir, ts), v5 = RwSim.Dir(v, v2), v6 = RwSim.Dir(v2, v3);
            v -= v4 * (7f * _sizeFac);
            v3 += v5 * (3f * _sizeFac);
            Vector2 v7 = v - v4 * 18f, prev = v7;
            float num = 0f, width = RwSim.LerpMap(Vector2.Distance(v, v2) + Vector2.Distance(v2, v3), 20f, 140f, 1f, 0.3f, 2f), fade = 1f;
            if (Dissapear > 0f) fade *= MathF.Pow(1f - Dissapear, 0.2f);
            Vector2 v8 = RwSim.DegToVec(-45f);
            var m0 = new Vector2[Segs * 4];
            var m1 = new Vector2[(Segs - 3) * 4];
            for (int i = 0; i < Segs; i++)
            {
                float f = RwSim.InvLerp(1f, Segs - 1, i);
                float w = (i < 2 ? 0.5f + i : RwSim.LerpMap(f, 0.5f, 1f, MathHelper.Lerp(3f, 2.5f, f), 1f, 3f) * width) * fade * _sizeFac;
                Vector2 v9 = i == 0 ? v - v4 * 4f : f < 0.5f ? RwSim.Bezier(v, v + v4 * 2f, v2, v2 - v5 * 4f, RwSim.InvLerp(0f, 0.5f, f)) : RwSim.Bezier(v2, v2 + v5 * 4f, v3, v3 - v6 * 2f, RwSim.InvLerp(0.5f, 1f, f));
                Vector2 v10 = v9;
                v9 += RwSim.Perp(v10 - prev) * (MathHelper.Lerp(_squirm[i, 1], _squirm[i, 0], ts) * w * (f * 0.3f + MathF.Sin(f * MathF.PI)));
                Vector2 v12 = RwSim.Perp(v9 - v7), v13 = v12 * ((w + num) * 0.5f);
                m0[i * 4] = (v7 + v9) / 2f - v13;
                m0[i * 4 + 1] = (v7 + v9) / 2f + v13;
                m0[i * 4 + 2] = v9 - v12 * w;
                m0[i * 4 + 3] = v9 + v12 * w;
                if (i > 1 && i < Segs - 1)
                {
                    float k = MathHelper.Lerp(0.2f, 0.5f, MathF.Sin(MathF.PI * MathF.Pow(RwSim.InvLerp(2f, Segs - 2, i), 0.5f)));
                    Vector2 v14 = v8 * (w * k), v15 = v8 * (num * k), v16 = v12 * (w * k), v17 = v12 * ((w + num) * 0.5f * k);
                    m1[(i - 2) * 4] = (v7 + v15 + v9 + v14) / 2f - v17;
                    m1[(i - 2) * 4 + 1] = (v7 + v15 + v9 + v14) / 2f + v17;
                    m1[(i - 2) * 4 + 2] = v9 + v14 - v16;
                    m1[(i - 2) * 4 + 3] = v9 + v14 + v16;
                }
                v7 = v9;
                prev = v10;
                num = w;
            }

            float dark = RwSim.Darkness(v2), rot = Math.Max(0f, Rot), dis = Dissapear;
            Color yellow = Color.Lerp(new Color(0.95f, 0.8f, 0.55f), Fog, 0.2f), red = new(1f, 0f, 0f), white = Color.White;
            if (rot > 0f)
            {
                yellow = Color.Lerp(yellow, new Color(0.6f, 0.4f, 0.2f), rot);
                red = Color.Lerp(red, new Color(0.7f, 0.2f, 0.2f), rot);
                white = Color.Lerp(white, new Color(0.9f, 0.5f, 0.5f), rot * 0.5f);
            }
            if (dis > 0f)
            {
                Color gone = Color.Lerp(RwSim.Black, Fog, 0.4f * MathF.Pow(dis, 3f));
                yellow = Color.Lerp(yellow, gone, dis);
                red = Color.Lerp(red, gone, dis);
                white = Color.Lerp(white, gone, dis);
            }
            yellow = Color.Lerp(yellow, RwSim.Black, dark);
            red = Color.Lerp(red, RwSim.Black, dark);
            white = Color.Lerp(white, RwSim.Black, MathF.Pow(dark, 1.5f));
            var c0 = new Color[m0.Length];
            for (int i = 0; i < c0.Length; i++) c0[i] = Color.Lerp(red, yellow, 0.25f + RwSim.InvLerp(0f, 0.2f + 0.8f * _newAndPink, i / (c0.Length - 1f)) * 0.75f);
            c0[0] = c0[1] = white;
            var c1 = new Color[m1.Length];
            for (int i = 0; i < c1.Length; i++) c1[i] = white * (RwSim.InvLerp(0f, 0.2f, i / (c1.Length - 1f)) * (1f - 0.75f * rot - 0.25f * dis));
            RwSim.Mesh(m0, c0);
            RwSim.Mesh(m1, c1);
            RwSim.Flush();
            return false;
        }
    }
}
