using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using RwTerraria.Common;
using RwTerraria.Items;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    public class SpiderEggProj : ModProjectile
    {
        public override string Texture => "RwTerraria/Assets/spider_egg";

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 12;
            Projectile.friendly = true;
            Projectile.DamageType = DamageClass.Ranged;
            Projectile.timeLeft = 300;
        }

        public override void AI()
        {
            Projectile.velocity.Y = Math.Min(Projectile.velocity.Y + 0.2f, 12f);
            Projectile.rotation += Projectile.velocity.X * 0.05f;
        }

        public override void OnKill(int timeLeft)
        {
            if (Projectile.owner != Main.myPlayer) return;
            Vector2 at = Projectile.Center - Projectile.velocity;
            for (int n = Main.rand.Next(3, 6); n > 0; n--)
                Projectile.NewProjectile(Projectile.GetSource_FromThis(), at, Vector2.Zero, ModContent.ProjectileType<EggSpider>(), Projectile.damage, 0f, Projectile.owner);
        }
    }

    public class EggSpider : RwSpider
    {
        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.DamageType = DamageClass.Ranged;
            Projectile.timeLeft = 300;
        }
    }

    public class SwarmSpider : RwSpider
    {
        public override void SetStaticDefaults()
        {
            Main.projPet[Type] = true;
            ProjectileID.Sets.MinionTargettingFeature[Type] = true;
            ProjectileID.Sets.MinionSacrificable[Type] = true;
        }

        public override void SetDefaults()
        {
            base.SetDefaults();
            Projectile.DamageType = DamageClass.Summon;
            Projectile.minion = true;
            Projectile.minionSlots = 1f / 3f;
            Projectile.timeLeft = 18000;
        }

        public override bool MinionContactDamage() => true;

        public override void AI()
        {
            Player owner = Main.player[Projectile.owner];
            if (owner.dead || !owner.active) owner.ClearBuff(ModContent.BuffType<SpiderSwarmBuff>());
            if (owner.HasBuff<SpiderSwarmBuff>()) Projectile.timeLeft = 2;
            base.AI();
        }
    }

    // 雨世界小蜘蛛的移植，只接管往哪走、咬谁、怎么伤；不结队、不怕光、不回巢。
    public abstract class RwSpider : ModProjectile
    {
        private const float Gravity = 0.8f, Seek = 300f, Home = 80f, Leash = 1200f, Reach = 4f, Pounce = 60f;
        private const int BiteTicks = 16, SharedBiteFrames = 3;
        private static readonly uint[] BittenUntil = new uint[Main.maxNPCs];
        private static readonly float[,] LegSpriteSizes = { { 19f, 20f }, { 26f, 20f }, { 21f, 23f }, { 26f, 17f } };
        private static readonly float[,] LimbLengths = { { 0.85f, 0.5f }, { 1f, 0.6f }, { 0.95f, 0.5f }, { 0.9f, 0.65f } };

        public override string Texture => "RwTerraria/Assets/spider_egg";

        private RwSim.Clock _clock;
        private bool _init, _idle, _grabbed, _biteNow, _legsPosition, _lastLegsPosition;
        private float _size, _rad, _limbLength, _walkCycle;
        private int _idleCounter, _bite, _target = -1, _held = -1;
        private Vector2 _pos, _lastPos, _vel, _dragPos, _bodyDir, _lastBodyDir;
        private Vector2? _goal;
        private (Point from, Point to)? _following;
        private List<(Point from, Point to)> _path = new(), _scratch = new();
        private readonly RwLimb[,] _limbs = new RwLimb[4, 2];
        private readonly float[,] _limbGoal = new float[4, 2];
        private readonly Vector2[,] _deathLeg = new Vector2[4, 2];

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 10;
            Projectile.friendly = true;
            Projectile.tileCollide = false;
            Projectile.penetrate = -1;
            Projectile.usesLocalNPCImmunity = true;
            Projectile.localNPCHitCooldown = 10;
        }

        private void Init()
        {
            _init = true;
            _size = Main.rand.NextFloat();
            _rad = MathHelper.Lerp(2f, 9f, _size);
            _limbLength = MathHelper.Lerp(10f, 40f, _size);
            Point t = Projectile.Center.ToTileCoordinates();
            _pos = _lastPos = _dragPos = RwSim.ToRw(RwSim.Solid(new Point(t.X, t.Y)) ? Main.player[Projectile.owner].Center : Projectile.Center);
            _bodyDir = _lastBodyDir = RwSim.RNV();
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 2; j++)
                {
                    _deathLeg[i, j] = RwSim.RNV();
                    _limbs[i, j] = new RwLimb(_pos, 1f, 0.5f, 0.98f, 15f, 0.95f) { Dangle = true, PushOut = false };
                }
            _legsPosition = Main.rand.NextBool();
        }

        public override void AI()
        {
            if (!_init) Init();
            _biteNow = false;
            for (int n = _clock.Advance(); n > 0; n--)
            {
                Tick();
                Graphics();
            }
            Projectile.Center = RwSim.ToTerra(_pos);
            Projectile.velocity = Vector2.Zero;
        }

        private NPC Target => _target >= 0 ? Main.npc[_target] : null;
        private Vector2 OwnerPos => RwSim.ToRw(Main.player[Projectile.owner].Center);
        private static Vector2 ChunkPos(NPC n) => RwSim.ToRw(n.Center);
        private static float ChunkRad(NPC n) => Math.Min(n.width, n.height) / 2f * RwSim.Px;
        private Point TileHere => RwSim.Tile(_pos);

        private static bool Accessible(Point t)
        {
            if (RwSim.Solid(t)) return false;
            return RwSim.Solid(new Point(t.X - 1, t.Y)) || RwSim.Solid(new Point(t.X + 1, t.Y)) || RwSim.Solid(new Point(t.X, t.Y - 1)) || RwSim.Solid(new Point(t.X, t.Y + 1))
                || RwSim.Floor(t) || RwSim.Floor(new Point(t.X, t.Y + 1));
        }

        private void Tick()
        {
            _lastPos = _pos;
            RwSim.Move(ref _pos, ref _vel, _rad, Gravity, 0.99f, 0.87f);
            Steer();
            _dragPos = _pos + RwSim.Dir(_pos, _dragPos) * MathHelper.Lerp(6f, 12f, _size);
            Point here = TileHere;
            bool accessible = Accessible(here);
            if (_grabbed)
            {
                Bite();
                return;
            }
            if (_following == null && !accessible)
                foreach (Point d in new[] { new Point(-1, 0), new Point(1, 0), new Point(0, -1), new Point(0, 1) })
                    if (Accessible(new Point(here.X + d.X, here.Y + d.Y)))
                    {
                        _vel += new Vector2(d.X, -d.Y) * 0.5f;
                        break;
                    }
            if (accessible)
            {
                _vel *= 0.7f;
                _vel.Y += Gravity;
                Crawl();
            }
            else
            {
                _following = null;
                _path.Clear();
            }
            if (Target != null) Close(Target);
        }

        private void Steer()
        {
            _target = PickTarget();
            Vector2 goal = Target != null ? ChunkPos(Target) : OwnerPos;
            _goal = Target != null || Vector2.Distance(_pos, goal) >= Home ? goal : null;
            if (Vector2.Distance(_pos, OwnerPos) >= Leash) _pos = _lastPos = OwnerPos;
        }

        private int PickTarget()
        {
            Player owner = Main.player[Projectile.owner];
            if (owner.HasMinionAttackTargetNPC && Main.npc[owner.MinionAttackTargetNPC].CanBeChasedBy(this)) return owner.MinionAttackTargetNPC;
            int best = -1;
            float limit = Seek;
            Vector2 o = OwnerPos;
            foreach (NPC n in Main.ActiveNPCs)
            {
                float d = Vector2.Distance(ChunkPos(n), o);
                if (d < limit && n.CanBeChasedBy(this)) { best = n.whoAmI; limit = d; }
            }
            return best;
        }

        private void Crawl()
        {
            if (_goal == null)
            {
                if (++_idleCounter > 10) _idle = true;
            }
            else if (Main.rand.NextFloat() <= 0.15f)
            {
                _idleCounter = 0;
                _idle = false;
            }
            Point here = TileHere;
            if (_idle)
            {
                if (_following is { } f)
                {
                    Move(f.to);
                    if (here == f.to) _following = null;
                }
                else if (Main.rand.NextFloat() < 1f / 12f)
                {
                    List<Point> next = Outgoing(here);
                    if (next.Count > 0) _following = (here, next[Main.rand.Next(next.Count)]);
                }
                return;
            }
            if (_goal != null)
            {
                RandomPath(_scratch);
                if (Score(_scratch) > Score(_path)) (_path, _scratch) = (_scratch, _path);
            }
            if (_path.Count > 0)
            {
                _following = null;
                for (int i = _path.Count - 1; i >= 0; i--)
                    if (_path[i].from == here) { _following = _path[i]; break; }
                if (_following == null) _path.Clear();
            }
            if (_following is { } g) Move(g.to);
        }

        private float Score(List<(Point from, Point to)> path) =>
            path.Count == 0 || _goal == null ? float.MinValue : -Vector2.Distance(RwSim.Middle(path[^1].to), _goal.Value);

        private static List<Point> Outgoing(Point t)
        {
            var l = new List<Point>();
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    Point n = new(t.X + x, t.Y + y);
                    if ((x != 0 || y != 0) && Accessible(n) && (x == 0 || y == 0 || !RwSim.Solid(new Point(t.X + x, t.Y)) || !RwSim.Solid(new Point(t.X, t.Y + y)))) l.Add(n);
                }
            return l;
        }

        private void RandomPath(List<(Point from, Point to)> path)
        {
            path.Clear();
            Point cur = TileHere;
            if (!Accessible(cur))
                foreach (Point d in new[] { new Point(-1, 0), new Point(1, 0), new Point(0, -1), new Point(0, 1) })
                    if (Accessible(new Point(cur.X + d.X, cur.Y + d.Y))) { cur = new Point(cur.X + d.X, cur.Y + d.Y); break; }
            if (!Accessible(cur)) return;
            Point prev = TileHere;
            for (int j = 0; j < Main.rand.Next(5, 16); j++)
            {
                List<Point> next = Outgoing(cur);
                if (next.Count == 0) continue;
                Point to = next[Main.rand.Next(next.Count)];
                if (to == prev || path.Exists(c => c.from == to || c.to == to)) continue;
                prev = cur;
                path.Add((cur, to));
                cur = to;
            }
        }

        private void Move(Point dest) => _vel += RwSim.Dir(_pos, RwSim.Middle(dest)) * 2f + RwSim.RNV() * (MathHelper.Lerp(0.8f, 1.2f, _size) * 2f);

        private void Close(NPC t)
        {
            float d = Vector2.Distance(_pos, ChunkPos(t));
            if (d < _rad + ChunkRad(t) + Reach)
            {
                _grabbed = true;
                _held = t.whoAmI;
            }
            else if (d < Pounce && Main.rand.NextFloat() < 0.2f) _vel += RwSim.Dir(_pos, ChunkPos(t)) * 4f;
        }

        private void Bite()
        {
            NPC t = Main.npc[_held];
            if (_held != _target || !t.active)
            {
                _grabbed = false;
                return;
            }
            Vector2 c = ChunkPos(t), dir = RwSim.Dir(_pos, c);
            _pos += dir * (Vector2.Distance(_pos, c) - (_rad + ChunkRad(t)));
            _vel = new Vector2(t.velocity.X, -t.velocity.Y) * RwSim.Px * 1.5f;
            if (--_bite > 0) return;
            if (Main.GameUpdateCount < BittenUntil[_held])
            {
                _bite = 1;
                return;
            }
            BittenUntil[_held] = Main.GameUpdateCount + SharedBiteFrames;
            _bite = BiteTicks;
            _biteNow = true;
        }

        public override bool? CanHitNPC(NPC target) => _biteNow && target.whoAmI == _target ? null : false;

        public override bool? Colliding(Rectangle projHitbox, Rectangle targetHitbox) => _biteNow;

        public override void ModifyHitNPC(NPC target, ref NPC.HitModifiers modifiers)
        {
            modifiers.Knockback *= 0f;
            modifiers.DisableCrit();
        }

        public override void OnHitNPC(NPC target, NPC.HitInfo hit, int damageDone) => _biteNow = false;

        private void Graphics()
        {
            NPC held = _grabbed ? Main.npc[_held] : null;
            _lastBodyDir = _bodyDir;
            if (held != null) _bodyDir = RwSim.Dir(_pos, ChunkPos(held));
            else
            {
                _bodyDir -= RwSim.Dir(_pos, _dragPos);
                _bodyDir += _vel * 0.2f;
                _bodyDir = RwSim.Norm(_bodyDir);
            }
            float speed = _vel.Length();
            if (speed > 1f)
            {
                _walkCycle += Math.Max(0f, (speed - 1f) / 30f);
                if (_walkCycle > 1f) _walkCycle -= 1f;
            }
            _lastLegsPosition = _legsPosition;
            _legsPosition = _walkCycle > 0.5f;
            Vector2 perp = RwSim.Perp(_bodyDir), vel = _vel;
            bool onTerrain = Accessible(TileHere);
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 2; j++)
                {
                    RwLimb l = _limbs[i, j];
                    bool step = i % 2 == j == _legsPosition;
                    float side = -1 + 2 * j;
                    Vector2 dir = RwSim.DegToVec(RwSim.VecToDeg(_bodyDir) + (MathHelper.Lerp(30f, 140f, i / 3f) + (i == 3 ? 20f : 0f) + 15f * (step ? -1f : 1f) * RwSim.InvLerp(0.5f, 5f, speed)) * side);
                    float len = LimbLengths[i, 0] * _limbLength;
                    Vector2 ideal = _pos + dir * (len * 0.85f) + RwSim.Norm(vel) * (len * 0.4f * RwSim.InvLerp(0.5f, 5f, speed));
                    if (i == 0) l.Pos += RwSim.RNV() * Main.rand.NextFloat();
                    bool placed = false, wasDangling = l.Dangle;
                    l.Dangle = false;
                    if (!onTerrain)
                    {
                        placed = true;
                        l.Dangle = true;
                        l.Vel += RwSim.RNV() * (Main.rand.NextFloat() * 3f);
                    }
                    else if (i == 0 && held != null)
                    {
                        placed = true;
                        l.HuntPos = l.Pos = ChunkPos(held) + perp * (side * ChunkRad(held) * 0.5f);
                    }
                    if (!l.Dangle)
                    {
                        if (!placed)
                        {
                            float off = Vector2.Distance(l.Pos, ideal);
                            if (wasDangling) FindGrip(i, j, ideal, len, speed);
                            else if (speed < 1f) { if (Main.rand.NextFloat() < 0.05f && off >= len / 6f) FindGrip(i, j, ideal, len, speed); }
                            else if (step && (_lastLegsPosition != _legsPosition || i == 3) && off >= len * 0.5f) FindGrip(i, j, ideal, len, speed);
                        }
                    }
                    else
                    {
                        l.Vel += RwSim.Rotate(_deathLeg[i, j], RwSim.Aim(-_bodyDir, _bodyDir)) * 0.65f;
                        l.Vel += dir * 0.7f;
                        l.Vel.Y -= 0.8f;
                        _limbGoal[i, j] = 0f;
                    }
                    l.HuntSpeed = 15f * RwSim.InvLerp(-0.05f, 2f, speed);
                    // 泰拉方块画在前面，垂着的腿要推出地形
                    l.PushOut = l.Dangle;
                    l.Update(_pos);
                    l.ConnectToPoint(_pos, len, false, 0f, vel, 1f, 0.5f);
                }
        }

        private void FindGrip(int i, int j, Vector2 ideal, float rad, float speed)
        {
            RwLimb l = _limbs[i, j];
            if (RwSim.WallBehind(RwSim.Tile(ideal))) l.HuntPos = ideal;
            else l.FindGrip(_pos, ideal, rad, ideal + _bodyDir * MathHelper.Lerp(speed * 2f, rad / 2f, 0.5f), true);
            _limbGoal[i, j] = Vector2.Distance(l.Pos, l.HuntPos);
        }

        public override bool PreDraw(ref Color lightColor)
        {
            if (!_init) return false;
            float ts = _clock.Stacker;
            Vector2 at = Vector2.Lerp(_lastPos, _pos, ts), bd = RwSim.Slerp(_lastBodyDir, _bodyDir, ts), side = -RwSim.Perp(bd);
            Color black = RwSim.Black;
            RwSim.Sprite("SpiderBody", at, RwSim.VecToDeg(bd), MathHelper.Lerp(0.2f, 1f, _size), MathHelper.Lerp(0.2f, 1f, _size), black);
            for (int l = 0; l < 4; l++)
                for (int m = 0; m < 2; m++)
                {
                    RwLimb limb = _limbs[l, m];
                    Vector2 hip = at + bd * ((7f - l * 0.5f - (l == 3 ? 1.5f : 0f)) * _size) + side * ((3f + l * 0.5f - (l == 3 ? 5.5f : 0f)) * (-1 + 2 * m) * _size);
                    Vector2 foot = Vector2.Lerp(limb.LastPos, limb.Pos, ts);
                    foot = Vector2.Lerp(foot, hip + bd * (_limbLength * 0.1f), MathF.Sin(RwSim.InvLerp(0f, _limbGoal[l, m], Vector2.Distance(foot, limb.HuntPos)) * MathF.PI) * 0.4f);
                    float a = LimbLengths[l, 0] * LimbLengths[l, 1] * _limbLength, b = LimbLengths[l, 0] * (1f - LimbLengths[l, 1]) * _limbLength;
                    float d = Vector2.Distance(hip, foot), flip = (l < 3 ? 1f : -1f) * (l == 2 ? 0.7f : 1f) * (-1f + 2f * m);
                    float bend = MathF.Acos(MathHelper.Clamp((d * d + a * a - b * b) / (2f * d * a), 0.2f, 0.98f)) * (180f / MathF.PI) * flip;
                    Vector2 knee = hip + RwSim.DegToVec(RwSim.Aim(hip, foot) + bend) * a;
                    float sx = (m == 0 ? 1f : -1f) * MathHelper.Lerp(0.45f, 0.65f, _size);
                    RwSim.Sprite($"SpiderLeg{l}A", hip, RwSim.Aim(hip, knee), sx, a / LegSpriteSizes[l, 0], black, 0.5f, 1f / LegSpriteSizes[l, 0]);
                    RwSim.Sprite($"SpiderLeg{l}B", knee, RwSim.Aim(knee, foot), sx, a / LegSpriteSizes[l, 1], black, 0.5f, 1f / LegSpriteSizes[l, 1]);
                }
            RwSim.Flush();
            return false;
        }
    }
}
