using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using RwTerraria.Common;
using RwTerraria.Items;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 断节杖的飞蜈蚣：头、身节、尾各是一个弹幕，逐节相连（ai0 为前一节的 UUID），整条画在头上。
    public abstract class CentiwingSegment : ModProjectile
    {
        public const float Gap = 16f;

        public override string Texture => "RwTerraria/Assets/centiwing_staff";

        protected virtual float Slots => 0f;

        public override void SetStaticDefaults()
        {
            Main.projPet[Type] = true;
            ProjectileID.Sets.MinionSacrificable[Type] = true;
            ProjectileID.Sets.NeedsUUID[Type] = true;
            // 召唤栏满时只让身节被顶掉
            ProjectileID.Sets.MinionCannotBeFreed[Type] = Slots == 0f;
        }

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 24;
            Projectile.friendly = true;
            Projectile.minion = true;
            Projectile.minionSlots = Slots;
            Projectile.DamageType = DamageClass.Summon;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = 30;
            Projectile.timeLeft = 18000;
            Projectile.netImportant = true;
        }

        public override bool MinionContactDamage() => true;

        public static bool IsSegment(Projectile p) => p.active && p.ModProjectile is CentiwingSegment;

        public CentiwingHead Head
        {
            get
            {
                foreach (Projectile o in Main.ActiveProjectiles)
                    if (o.owner == Projectile.owner && o.ModProjectile is CentiwingHead h) return h;
                return null;
            }
        }

        public override void AI()
        {
            Player owner = Main.player[Projectile.owner];
            if (owner.dead || !owner.active) owner.ClearBuff(ModContent.BuffType<CentiwingBuff>());
            if (owner.HasBuff<CentiwingBuff>()) Projectile.timeLeft = 2;
            Segment();
        }

        protected virtual void Segment()
        {
            int i = Projectile.GetByUUID(Projectile.owner, Projectile.ai[0]);
            Projectile ahead = i >= 0 ? Main.projectile[i] : null;
            if (ahead == null || !IsSegment(ahead) || ahead.ModProjectile is CentiwingTail)
            {
                Projectile.Kill();
                return;
            }
            if (this is CentiwingTail && ahead.ModProjectile is CentiwingHead)
            {
                ahead.Kill();
                Projectile.Kill();
                return;
            }
            if (Head is { Latched: true }) return;
            Vector2 d = ahead.Center - Projectile.Center;
            if (ahead.rotation != Projectile.rotation) d = d.RotatedBy(MathHelper.WrapAngle(ahead.rotation - Projectile.rotation) * 0.1f);
            Projectile.rotation = d.ToRotation() + MathHelper.PiOver2;
            if (d != Vector2.Zero) Projectile.Center = ahead.Center - Vector2.Normalize(d) * Gap;
            Projectile.velocity = Vector2.Zero;
            Projectile.spriteDirection = d.X > 0f ? 1 : -1;
        }

        public override void OnKill(int timeLeft)
        {
            foreach (Projectile o in Main.ActiveProjectiles)
                if (o.owner == Projectile.owner && IsSegment(o) && (int)o.ai[0] == Projectile.projUUID && this is not CentiwingHead)
                {
                    o.ai[0] = Projectile.ai[0];
                    o.netUpdate = true;
                }
        }

        public override bool? CanHitNPC(NPC target)
        {
            CentiwingHead h = Head;
            return h != null && h.Projectile != Projectile && h.Projectile.localNPCImmunity[target.whoAmI] > 0 ? false : null;
        }

        public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
        {
            CentiwingHead h = Head;
            if (h == null) return;
            modifiers.SourceDamage *= 1f + Math.Clamp(h.Chain().Count - 1, 0, 50) * 0.23f;
            if (h.Shocking && target.whoAmI == h.Target) modifiers.Knockback *= 0f;
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone)
        {
            CentiwingHead h = Head;
            if (h == null) return;
            h.Projectile.localNPCImmunity[target.whoAmI] = Projectile.localNPCHitCooldown;
            if (h.Shocking && target.whoAmI == h.Target) h.Shock(target);
        }

        public override bool PreDraw(ref Color lightColor) => false;
    }

    public class CentiwingBody : CentiwingSegment
    {
        protected override float Slots => 0.5f;
    }

    public class CentiwingBody2 : CentiwingSegment
    {
        protected override float Slots => 0.5f;
    }

    public class CentiwingTail : CentiwingSegment;

    public class CentiwingHead : CentiwingSegment
    {
        private const float TailSpeed = 14f;

        public int Target = -1;
        private bool _headOn, _tailOn;
        private Vector2 _headOff, _tailOff;
        private CentiwingLook _look;

        public bool Latched => _headOn;
        public bool Shocking => _tailOn;

        public override void SetStaticDefaults()
        {
            base.SetStaticDefaults();
            ProjectileID.Sets.MinionTargettingFeature[Type] = true;
        }

        public List<Projectile> Chain()
        {
            var chain = new List<Projectile> { Projectile };
            Projectile cur = Projectile;
            for (int n = 0; n < 200; n++)
            {
                Projectile next = null;
                foreach (Projectile o in Main.ActiveProjectiles)
                    if (o.owner == Projectile.owner && o != Projectile && IsSegment(o) && (int)o.ai[0] == cur.projUUID) { next = o; break; }
                if (next == null) break;
                chain.Add(next);
                cur = next;
            }
            return chain;
        }

        protected override void Segment()
        {
            Player owner = Main.player[Projectile.owner];
            Vector2 center = owner.Center;
            if (Projectile.Distance(center) > 2000f)
            {
                Release();
                Projectile.Center = center;
            }
            if (Target >= 0 && !Keep(owner)) Release();
            if (_headOn) Hold();
            else
            {
                NPC t = Pick(owner, center);
                if (t != null) Chase(t);
                else Idle(center);
                Projectile.rotation = Projectile.velocity.ToRotation() + MathHelper.PiOver2;
                Projectile.direction = Projectile.spriteDirection = Projectile.velocity.X > 0f ? 1 : -1;
            }
            _look ??= new CentiwingLook();
            _look.Follow(this);
        }

        private void Release()
        {
            Target = -1;
            _headOn = _tailOn = false;
        }

        private bool Keep(Player owner)
        {
            NPC c = Main.npc[Target];
            if (!c.active || !c.CanBeChasedBy(this)) return false;
            return !owner.HasMinionAttackTargetNPC || owner.MinionAttackTargetNPC == Target || !Main.npc[owner.MinionAttackTargetNPC].CanBeChasedBy(this);
        }

        private NPC Pick(Player owner, Vector2 center)
        {
            if (owner.HasMinionAttackTargetNPC)
            {
                NPC ot = Main.npc[owner.MinionAttackTargetNPC];
                if (ot.CanBeChasedBy(this) && Projectile.Distance(ot.Center) < 1400f) return ot;
            }
            NPC best = null;
            float bd = 700f;
            foreach (NPC c in Main.ActiveNPCs)
            {
                if (!c.CanBeChasedBy(this)) continue;
                float d = Projectile.Distance(c.Center);
                if (Vector2.Distance(center, c.Center) < 1000f && d < bd) { bd = d; best = c; }
            }
            return best;
        }

        private static bool Touching(NPC c, Vector2 at) => Vector2.Distance(c.Hitbox.ClosestPointInRect(at), at) <= 12f;

        private static Vector2 Offset(NPC c, Vector2 at) => c.Hitbox.ClosestPointInRect(at) - c.Center;

        private void Chase(NPC target)
        {
            Vector2 v = target.Center - Projectile.Center;
            float accel = v.Length() < 300f ? 0.8f : v.Length() < 600f ? 0.6f : 0.4f;
            Projectile.velocity += RwSim.Norm(v) * accel * 1.5f;
            if (Vector2.Dot(Projectile.velocity, v) < 0.25f) Projectile.velocity *= 0.8f;
            if (Projectile.velocity.Length() > 30f) Projectile.velocity = Vector2.Normalize(Projectile.velocity) * 30f;
            for (int s = 0; s <= 4; s++)
            {
                Vector2 at = Projectile.Center + Projectile.velocity * (s / 4f);
                if (!Touching(target, at)) continue;
                Projectile.Center = at;
                Target = target.whoAmI;
                _headOn = true;
                _headOff = Offset(target, at);
                Projectile.velocity = Vector2.Zero;
                RwSound.Play("Centipede_Attach", Projectile.Center);
                return;
            }
        }

        private void Idle(Vector2 center)
        {
            Vector2 v = center - Projectile.Center;
            float accel = v.Length() < 140f ? 0.06f : v.Length() < 200f ? 0.12f : 0.2f;
            if (v.Length() > 100f)
            {
                if (Math.Abs(v.X) > 20f) Projectile.velocity.X += accel * Math.Sign(v.X);
                if (Math.Abs(v.Y) > 10f) Projectile.velocity.Y += accel * Math.Sign(v.Y);
            }
            else if (Projectile.velocity.Length() > 2f) Projectile.velocity *= 0.96f;
            if (Math.Abs(Projectile.velocity.Y) < 1f) Projectile.velocity.Y -= 0.1f;
            if (Projectile.velocity.Length() > 15f) Projectile.velocity = Vector2.Normalize(Projectile.velocity) * 15f;
        }

        private void Hold()
        {
            NPC c = Main.npc[Target];
            Vector2 headAt = c.Center + _headOff;
            List<Projectile> chain = Chain();
            Projectile tail = chain[^1];
            Vector2 tailAt;
            if (_tailOn) tailAt = c.Center + _tailOff;
            else
            {
                Vector2 goal = c.Center - _headOff;
                Vector2 step = goal - tail.Center;
                tailAt = tail.Center + (step.Length() > TailSpeed ? Vector2.Normalize(step) * TailSpeed : step);
                if (chain.Count > 1 && Touching(c, tailAt))
                {
                    _tailOn = true;
                    _tailOff = Offset(c, tailAt);
                }
            }
            Solve(chain, headAt, tailAt);
            Projectile.velocity = Vector2.Zero;
            Projectile.direction = Projectile.spriteDirection = headAt.X > tailAt.X ? 1 : -1;
        }

        private static void Solve(List<Projectile> chain, Vector2 headAt, Vector2 tailAt)
        {
            int n = chain.Count;
            var pts = new Vector2[n];
            for (int i = 0; i < n; i++) pts[i] = chain[i].Center;
            Vector2 Dir(Vector2 v, int i) => v.LengthSquared() > 1e-4f ? Vector2.Normalize(v) : RwSim.DegToVec(i * 47f);
            for (int k = 0; k < 3; k++)
            {
                pts[n - 1] = tailAt;
                for (int i = n - 2; i >= 0; i--) pts[i] = pts[i + 1] + Dir(pts[i] - pts[i + 1], i) * Gap;
                pts[0] = headAt;
                for (int i = 1; i < n; i++) pts[i] = pts[i - 1] + Dir(pts[i] - pts[i - 1], i) * Gap;
            }
            for (int i = 0; i < n; i++)
            {
                chain[i].Center = pts[i];
                chain[i].velocity = Vector2.Zero;
                if (i > 0) chain[i].rotation = (pts[i - 1] - pts[i]).ToRotation() + MathHelper.PiOver2;
            }
            if (n > 1) chain[0].rotation = (pts[0] - pts[1]).ToRotation() + MathHelper.PiOver2;
        }

        public void Shock(NPC target)
        {
            target.AddBuff(BuffID.Slow, 60);
            if (_look != null) _look.LightFlash = 1f;
            RwSound.Play("Centipede_Shock", Projectile.Center);
            List<Projectile> chain = Chain();
            foreach (Projectile end in new[] { Projectile, chain[^1] })
                for (int i = 0; i < 4; i++)
                    RwFx.Spark(end.Center, RwSim.RNV() * MathHelper.Lerp(4f, 14f, Main.rand.NextFloat()), new Color(0.7f, 0.7f, 1f), 8, 14);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            _look?.Draw();
            return false;
        }
    }

    // 飞蜈蚣的画法（雨世界单位、按刻更新）。
    public class CentiwingLook
    {
        private RwSim.Clock _clock;
        private int _n;
        private float _size, _hue, _defaultRotat, _walkCycle, _bodyDir, _lastBodyDir, _flap, _lastFlap;
        private Vector2[] _pos, _last, _vel;
        private float[] _rad, _legLen, _wingLen;
        private RwLimb[,] _legs;
        private readonly RwLimb[,,] _whiskers = new RwLimb[2, 2, 2];
        private readonly Vector2[,] _rot = new Vector2[3, 2];
        private bool _shock;
        private Vector2 _soundAt;
        private string _key;
        public float LightFlash;

        private const float Sat = 0.5f;

        private void Build(List<Projectile> chain)
        {
            _n = chain.Count;
            _size = MathHelper.Lerp(0.5f, 0.65f, Main.rand.NextFloat());
            _hue = MathHelper.Lerp(0.28f, 0.38f, Main.rand.NextFloat());
            _defaultRotat = MathHelper.Lerp(-5f, 5f, Main.rand.NextFloat());
            _pos = new Vector2[_n];
            _last = new Vector2[_n];
            _vel = new Vector2[_n];
            _rad = new float[_n];
            _legLen = new float[_n];
            _wingLen = new float[_n];
            _legs = new RwLimb[_n, 2];
            for (int i = 0; i < _n; i++)
            {
                float t = i / (float)(_n - 1);
                _pos[i] = _last[i] = RwSim.ToRw(chain[i].Center);
                float r = MathHelper.Lerp(MathHelper.Lerp(2f, 3.5f, _size), MathHelper.Lerp(4f, 6.5f, _size), MathF.Pow(Math.Clamp(MathF.Sin(MathF.PI * t), 0f, 1f), MathHelper.Lerp(0.7f, 0.3f, _size)));
                _rad[i] = MathHelper.Lerp(r, MathHelper.Lerp(2f, 3.5f, _size), 0.4f);
                float a = MathF.Sin(MathF.Pow(RwSim.InvLerp(0.5f, 0f, t), 0.75f) * MathF.PI) * (1f - t), b = MathF.Sin(MathF.Pow(RwSim.InvLerp(1f, 0.5f, t), 0.75f) * MathF.PI) * t;
                _wingLen[i] = MathHelper.Lerp(3f, RwSim.LerpMap(_size, 0.5f, 1f, 60f, 80f), Math.Max(0.5f + 0.5f * a, 0.5f + 0.5f * b) - MathF.Sin(t * MathF.PI) * 0.25f);
                _legLen[i] = MathHelper.Lerp(10f, 25f, MathF.Sin(t * MathF.PI)) * MathHelper.Lerp(0.5f, 1.5f, _size) * 0.65f;
                for (int k = 0; k < 2; k++) _legs[i, k] = new RwLimb(_pos[i], 2f, 0.5f, 0.9f, 7f, 0.8f) { Dangle = true };
            }
            for (int e = 0; e < 2; e++)
                for (int p = 0; p < 2; p++)
                    for (int s = 0; s < 2; s++) _whiskers[e, p, s] = new RwLimb(_pos[e == 0 ? 0 : _n - 1], 1f, 0.5f, 0.9f) { Generic = true };
            for (int i = 0; i < 3; i++) _rot[i, 0] = _rot[i, 1] = RwSim.DegToVec(_defaultRotat);
        }

        public void Follow(CentiwingHead head)
        {
            List<Projectile> chain = head.Chain();
            if (chain.Count < 3) return;
            if (_n != chain.Count) Build(chain);
            _shock = head.Shocking;
            _soundAt = head.Projectile.Center;
            _key = "centiwing" + head.Projectile.whoAmI;
            for (int k = _clock.Advance(); k > 0; k--)
            {
                for (int i = 0; i < _n; i++)
                {
                    Vector2 to = RwSim.ToRw(chain[i].Center);
                    _last[i] = _pos[i];
                    _vel[i] = to - _pos[i];
                    _pos[i] = to;
                }
                Tick();
            }
            Sound();
            if (LightFlash > 0f)
            {
                float a = MathF.Pow(LightFlash * Main.rand.NextFloat(), 0.1f) * MathHelper.Lerp(0.5f, 2f, _size);
                Lighting.AddLight(head.Projectile.Center, new Vector3(a * 0.7f, a * 0.7f, a));
            }
        }

        private void Sound()
        {
            float up = RwSim.LerpMap(Vector2.Dot(RwSim.Dir(_pos[1], _pos[0]), new Vector2(0f, 1f)), 0f, 1f, 1f, 1.4f, 1.5f);
            RwSound.Loop("Centipede_Electric_Charge_LOOP", _key + "shock", _soundAt, _shock ? 1f : 0f, 1f);
            RwSound.Loop("Centiwing_Fly_LOOP", _key + "fly", _soundAt, _shock ? 0f : MathHelper.Lerp(0.75f, 1f, _size), RwSim.InvLerp(1.2f, 0.8f, _size) * up);
        }

        private static bool NearTerrain(Vector2 rw)
        {
            Point t = RwSim.Tile(rw);
            for (int x = -4; x <= 4; x++)
                for (int y = -4; y <= 4; y++)
                    if (RwSim.Solid(new Point(t.X + x, t.Y + y))) return true;
            return false;
        }

        private Vector2 BestRotat(int chunk)
        {
            int n = _n;
            Vector2 v = chunk == 0 ? RwSim.Dir(_pos[0], _pos[1]) : chunk != n - 1 ? RwSim.Dir(_pos[n / 2 - 1], _pos[n / 2 + 1]) : RwSim.Dir(_pos[n - 2], _pos[n - 1]);
            v = RwSim.Perp(v);
            float s = (RwSim.Solid(_pos[chunk] + v * 20f) ? 1f : 0f) - (RwSim.Solid(_pos[chunk] - v * 20f) ? 1f : 0f);
            return RwSim.Slerp(Vector2.Normalize(new Vector2(-1f, 0.15f)), Vector2.Normalize(new Vector2(1f, 0.15f)), RwSim.InvLerp(-1f, 1f, s + _defaultRotat * 0.01f));
        }

        private Vector2 RotatAt(int chunk, float ts)
        {
            Vector2 R(int i) => RwSim.Slerp(_rot[i, 1], _rot[i, 0], ts);
            int h = _n / 2;
            return chunk <= h ? RwSim.Slerp(R(0), R(1), RwSim.InvLerp(0f, h, chunk)) : RwSim.Slerp(R(1), R(2), RwSim.InvLerp(h, _n - 1, chunk));
        }

        private float WhiskerLength(int part) => (part == 0 ? 17f : 43f) * MathHelper.Lerp(0.5f, 1.5f, _size);

        private Vector2 At(int i, float ts) => Vector2.Lerp(_last[i], _pos[i], ts);

        private Vector2 WhiskerDir(int end, int side, int part, float ts)
        {
            Vector2 v, r;
            if (end == 0) { v = RwSim.Dir(At(1, ts), At(0, ts)); r = RotatAt(0, ts); }
            else { v = RwSim.Dir(At(_n - 2, ts), At(_n - 1, ts)); r = RotatAt(_n - 1, ts); }
            Vector2 p = RwSim.Perp(v) * (end == 0 ? -1f : 1f);
            return RwSim.Norm(v + RwSim.Slerp(p * ((side == 0 ? -1f : 1f) * r.Y * (part == 0 ? 0.4f : 1.4f)), p * (r.X * (part == 0 ? 0.25f : -0.5f)), Math.Abs(r.X)));
        }

        private void Tick()
        {
            _walkCycle -= 0.1f;
            _lastFlap = _flap;
            _flap += 1f;
            _lastBodyDir = _bodyDir;
            _bodyDir = MathHelper.Lerp(_bodyDir, -1f, 0.1f);
            for (int i = 0; i < 3; i++)
            {
                _rot[i, 1] = _rot[i, 0];
                int c = i == 1 ? _n / 2 : i == 0 ? 0 : _n - 1;
                if (NearTerrain(_pos[i]))
                {
                    _rot[i, 0] = RwSim.Slerp(_rot[i, 0], BestRotat(c), 0.4f);
                    continue;
                }
                Vector2 v = Vector2.Zero;
                if (c > 0) v += RwSim.Dir(_pos[c], _pos[c - 1]);
                if (c < 2) v -= RwSim.Dir(_pos[c], _pos[c + 1]);
                v += new Vector2(0f, c == 0 ? 0.8f : 0.1f);
                _rot[i, 0] = RwSim.Slerp(_rot[i, 0], RwSim.Norm(v), c == 0 ? 0.5f : 0.1f);
            }
            Vector2 front = _pos[0] + RwSim.Dir(_pos[1], _pos[0]);
            for (int j = 0; j < _n; j++)
            {
                float t = j / (float)(_n - 1);
                Vector2 v2 = RwSim.Dir(front, _pos[j]), v3 = RwSim.Perp(v2), v4 = RotatAt(j, 1f);
                float cyc = 0.5f + 0.5f * MathF.Sin((_walkCycle + j / 10f) * MathF.PI * 2f);
                for (int k = 0; k < 2; k++)
                {
                    RwLimb leg = _legs[j, k];
                    float s = k == 0 ? -1f : 1f;
                    leg.Update(_pos[j]);
                    Vector2 v5 = _pos[j] + v3 * (s * v4.Y * _rad[j]);
                    float a = MathHelper.Lerp(MathHelper.Lerp(-1f, 1f, t), -1f, Math.Abs(cyc - 0.5f));
                    Vector2 v6 = RwSim.Norm(RwSim.Slerp(v2 * a, RwSim.Slerp(v3 * (s * v4.Y), v3 * v4.X, Math.Abs(v4.X)), MathHelper.Lerp(0.5f + 0.5f * MathF.Sin(t * MathF.PI), 0f, Math.Abs(cyc - 0.5f) * 2f)));
                    Vector2 v7 = v5 + v6 * _legLen[j];
                    leg.ConnectToPoint(v5, _legLen[j], false, 0f, _vel[j], 0.1f, 0f);
                    leg.Vel += v6 * 6f;
                    leg.Vel = Vector2.Lerp(leg.Vel, v7 - leg.Pos, 0.5f);
                }
            }
            for (int e = 0; e < 2; e++)
            {
                Vector2 root = e == 0 ? _pos[0] : _pos[_n - 1];
                for (int s = 0; s < 2; s++)
                    for (int p = 0; p < 2; p++)
                    {
                        RwLimb w = _whiskers[e, p, s];
                        w.Update(root);
                        w.ConnectToPoint(root, WhiskerLength(p), false, 0f, Vector2.Zero, 0f, 0f);
                        w.Vel += (root + WhiskerDir(e, s, p, 1f) * WhiskerLength(p) - w.Pos) / 30f;
                        w.Vel += WhiskerDir(e, s, p, 1f);
                        w.Vel.Y -= 0.3f;
                    }
            }
            if (LightFlash > 0f) LightFlash = Math.Max(0f, LightFlash - 1f / 30f);
        }

        public void Draw()
        {
            if (_n < 3) return;
            float ts = _clock.Stacker, dark = RwSim.Darkness(At(0, ts));
            Color black = RwSim.Black, secondary = Color.Lerp(Main.hslToRgb(_hue, Sat, 0.3f), black, 0.3f + 0.7f * dark);
            Wings(0, ts, black);

            var tube = new Vector2[_n * 4];
            var segs = new List<(Vector2 pos, float rot, float sx, float sy)>();
            var secs = new List<(Vector2 pos, float rot, float sx, float sy)>();
            var shells = new List<(string el, Vector2 pos, float rot, float sx, float sy, Color c)>();
            var legs = new List<(Vector2 a, Vector2 knee, Vector2 foot, float sx)>();
            Vector2 prevN = Vector2.Zero, v2 = At(0, ts);
            v2 += RwSim.Dir(At(1, ts), v2) * 10f;
            for (int i = 0; i < _n; i++)
            {
                float t = i / (float)(_n - 1), rad = _rad[i];
                Vector2 nrm = RwSim.Norm(RotatAt(i, ts)), v3 = At(i, ts), v4 = i < _n - 1 ? At(i + 1, ts) : v3 + RwSim.Dir(v2, v3) * 10f;
                Vector2 n2 = RwSim.Norm(v2 - v4), v5 = RwSim.Perp(n2);
                float d2 = Vector2.Distance(v3, v2) / 4f, d3 = Vector2.Distance(v3, v4) / 4f, w4 = i == 0 ? 1f : 3f, w5 = i == _n - 1 ? 1f : 3f;
                tube[i * 4] = v3 - v5 * w4 + n2 * d2;
                tube[i * 4 + 1] = v3 + v5 * w4 + n2 * d2;
                tube[i * 4 + 2] = v3 - v5 * w5 - n2 * d3;
                tube[i * 4 + 3] = v3 + v5 * w5 - n2 * d3;
                float k6 = MathHelper.Lerp(0.6f, 0.3f, MathF.Pow(Math.Clamp(MathF.Sin(t * MathF.PI), 0f, 1f), 2f));
                float rotDeg = RwSim.VecToDeg(n2), widen = MathHelper.Lerp(1f, MathHelper.Lerp(1.5f, 0.9f, Math.Abs(nrm.X)), k6);
                segs.Add((v3, rotDeg, rad * widen * 2f * 0.0625f, rad * 1.8f / 12f));
                if (nrm.Y > 0f)
                {
                    float lit = RwSim.InvLerp(-0.5f, 0.5f, Vector2.Dot(n2, RwSim.DegToVec(30f) * nrm.X))
                        * Math.Max(RwSim.InvLerp(0.3f, 0.05f, Math.Abs(-0.5f - nrm.X)), RwSim.InvLerp(0.3f, 0.05f, Math.Abs(0.5f - nrm.X))) * MathF.Pow(1f - dark, 2f);
                    shells.Add(("CentipedeBackShell", v3 + RwSim.Perp(n2) * (nrm.X * rad * 1.1f), rotDeg, rad * widen * 1.8f * nrm.Y / 14f, rad * 1.5f / 11f,
                        Color.Lerp(Main.hslToRgb(_hue, Sat, 0.5f + 0.25f * lit), black, dark)));
                }
                else shells.Add(("CentipedeBellyShell", v3 - RwSim.Perp(n2) * (nrm.X * rad), rotDeg, rad * -1.8f * nrm.Y / 14f, rad * 1.3f / 11f, secondary));
                if (i > 0) secs.Add((Vector2.Lerp(v2, v3, 0.5f), RwSim.VecToDeg(RwSim.Slerp(prevN, n2, 0.5f)), rad * MathHelper.Lerp(0.9f, MathHelper.Lerp(1.1f, 0.8f, Math.Abs(nrm.X)), k6) * 2f, _rad[i - 1]));
                v2 = v3;
                prevN = n2;
                for (int l = 0; l < 2; l++)
                {
                    Vector2 hip = v3 - v5 * ((l == 0 ? -1f : 1f) * nrm.Y * rad), foot = Vector2.Lerp(_legs[i, l].LastPos, _legs[i, l].Pos, ts);
                    float f = MathHelper.Lerp(-1f, 1f, Math.Clamp(t - _bodyDir * 0.4f, 0f, 1f)) * MathHelper.Lerp(l == 0 ? 1f : -1f, -nrm.X, Math.Abs(nrm.X));
                    f = MathF.Pow(Math.Abs(f), 0.2f) * (f >= 0f ? 1f : -1f);
                    legs.Add((hip, RwSim.InverseKinematic(hip, foot, _legLen[i] / 2f, _legLen[i] / 2f, f), foot, f >= 0f ? -1f : 1f));
                }
            }
            var tc = new Color[tube.Length];
            Array.Fill(tc, black);
            RwSim.Mesh(tube, tc);
            Color secColor = Color.Lerp(Main.hslToRgb(_hue, 1f, 0.2f), black, MathHelper.Lerp(0.4f, 1f, dark));
            foreach (var s in secs) RwSim.Sprite("pixel", s.pos, s.rot, s.sx, s.sy, secColor);
            foreach (var s in segs) RwSim.Sprite("CentipedeSegment", s.pos, s.rot, s.sx, s.sy, black);
            Whiskers(ts, black);
            foreach (var l in legs)
            {
                RwSim.Sprite("CentipedeLegA", l.a, RwSim.Aim(l.a, l.knee), l.sx, Vector2.Distance(l.a, l.knee) / 27f, black, 0.5f, 0.1f);
                RwSim.Sprite("CentipedeLegB", l.knee, RwSim.Aim(l.knee, l.foot), l.sx, Vector2.Distance(l.knee, l.foot) / 25f, secondary, 0.5f, 0.1f, black);
            }
            foreach (var s in shells) RwSim.Sprite(s.el, s.pos, s.rot, s.sx, s.sy, s.c);
            Wings(1, ts, black);
            RwSim.Flush();
        }

        private void Whiskers(float ts, Color black)
        {
            var v = new Vector2[15];
            var c = new Color[15];
            Array.Fill(c, black);
            for (int m = 0; m < 2; m++)
            {
                Vector2 root = m == 0 ? At(0, ts) : At(_n - 1, ts), dir = m == 0 ? RwSim.Dir(At(1, ts), root) : RwSim.Dir(At(_n - 2, ts), root);
                for (int side = 0; side < 2; side++)
                    for (int part = 0; part < 2; part++)
                    {
                        RwLimb w = _whiskers[m, part, side];
                        Vector2 tip = Vector2.Lerp(w.LastPos, w.Pos, ts), prev = root;
                        for (int k = 0; k < 4; k++)
                        {
                            Vector2 p = RwSim.Bezier(root, root + dir * (Vector2.Distance(root, tip) * 0.7f), tip, tip, k / 3f), n = RwSim.Norm(p - prev), pp = RwSim.Perp(n);
                            float d = Vector2.Distance(p, prev) / (k == 0 ? 1f : 5f);
                            v[k * 4] = prev - pp + n * d;
                            v[k * 4 + 1] = prev + pp + n * d;
                            if (k < 3)
                            {
                                v[k * 4 + 2] = p - pp - n * d;
                                v[k * 4 + 3] = p + pp - n * d;
                            }
                            else v[k * 4 + 2] = p + n * 2.1f;
                            prev = p;
                        }
                        RwSim.Mesh(v, c);
                    }
            }
        }

        private void Wings(int side, float ts, Color black)
        {
            float flap = MathHelper.Lerp(_lastFlap, _flap, ts);
            for (int w = 0; w < _n; w++)
            {
                Vector2 dr = w == 0 ? RwSim.Dir(At(0, ts), At(1, ts)) : RwSim.Dir(At(w - 1, ts), At(w, ts)), prp = RwSim.Perp(dr), rot = RotatAt(w, ts);
                float t = w / (float)(_n - 1), vf = MathF.Sin((flap + w * 1.8f) * MathF.PI * 0.3f), hf = MathF.Cos((flap + w * RwSim.LerpMap(rot.Y, -1f, 1f, 1.8f, 0.6f)) * MathF.PI * 0.3f);
                Vector2 along = dr * (MathHelper.Lerp(MathHelper.Lerp(-1f, 1f, t), hf * rot.Y, 0.5f * Math.Abs(rot.Y)) * Math.Abs(rot.Y));
                Vector2 a = Vector2.Lerp(prp * ((side == 0 ? -1f : 1f) * rot.Y), prp * (MathF.Pow(Math.Abs(vf), 0.5f) * Math.Sign(vf) * Math.Abs(rot.X)), Math.Abs(rot.X)) + along;
                a = Vector2.Lerp(a, RwSim.Norm(a), rot.Y * rot.Y);
                Vector2 tipAt = At(w, ts) + a * _wingLen[w], baseAt = At(w, ts) + prp * (_rad[w] * (side == 0 ? -1f : 1f) * rot.Y);
                float rd = RwSim.VecToDeg(rot);
                float g1 = RwSim.InvLerp(0.85f, 1f, Vector2.Dot(RwSim.DegToVec(RwSim.Aim(tipAt, baseAt) + rd), RwSim.DegToVec(45f))) * Math.Abs(Vector2.Dot(RwSim.DegToVec(45f + rd), dr));
                float g2 = RwSim.InvLerp(0.85f, 1f, Vector2.Dot(RwSim.DegToVec(RwSim.Aim(baseAt, tipAt) + rd), RwSim.DegToVec(45f))) * Math.Abs(Vector2.Dot(RwSim.DegToVec(45f + rd), -dr));
                float glint = MathF.Pow(Math.Max(g1, g2), 0.5f);
                Color tipC = Color.Lerp(black, Main.hslToRgb(0.99f - 0.4f * glint * glint, 1f, 0.5f + 0.5f * glint), 0.25f + 0.75f * glint) * (0.35f + 0.45f * glint);
                Color baseC = Color.Lerp(black, Color.White, 0.5f * glint) * 0.6f;
                RwSim.Quad("CentipedeWing", tipAt - dr * 2f, tipAt + dr * 2f, baseAt + dr * 2f, baseAt - dr * 2f, tipC, tipC, baseC, baseC);
            }
        }
    }
}
