using System.Collections.Generic;
using Microsoft.Xna.Framework;
using RwTerraria.Common;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace RwTerraria.Projectiles
{
    // 王秃鹫鱼叉钩。ai[0]：0 飞、1 收回、2 扎墙、3 扎生物。
    public class KingTuskHookProj : ModProjectile
    {
        private const float Px = 0.625f, FramesPerTick = 1.5f;
        private const float FastSpeed = 32f, SlowSpeed = 20f, SlowFrames = 12f;
        private const int FlightFrames = 30, WetFlightFrames = 18;
        internal const float RangeOverReach = 1.1f, MinLength = 40f, ReelSpeed = 3f;
        private const int ImpaleDamage = 30, ImpaleCooldownTicks = 10;
        private const float ImpaleImpulse = 12f, ImpaleHitRadius = 5f / Px;

        internal Vector2 Dir;
        internal int Counter;
        internal float Length;
        internal float Elasticity = 0.2f;
        internal float Stuck;
        private int _npc = -1;
        private Vector2 _npcDir;
        private float _npcRot;
        internal CornerRope Rope;

        public override string Texture => "Terraria/Images/Projectile_13";

        private Player Owner => Main.player[Projectile.owner];
        private float Reach => RopeSpec.Of(Type).Reach;
        internal NPC Impaled => Projectile.ai[0] == 3f && _npc >= 0 ? Main.npc[_npc] : null;

        public override void SetDefaults()
        {
            Projectile.width = Projectile.height = 10;
            Projectile.aiStyle = ProjAIStyleID.Hook;
            Projectile.tileCollide = false;
            Projectile.ignoreWater = true;
            Projectile.penetrate = -1;
            Projectile.timeLeft = 36000;
        }

        public override bool? CanUseGrapple(Player player) => true;

        public override void OnSpawn(IEntitySource source)
        {
            Dir = Projectile.velocity.SafeNormalize(Vector2.UnitX);
            Projectile.velocity = Vector2.Zero;
            Length = Reach;
            Rope = new CornerRope(Owner.Center, Projectile.Center);
            RwSound.Play("King_Vulture_Tusk_Shoot", Projectile.Center);
            InitView();
        }

        public override bool PreAI()
        {
            if (Rope == null) OnSpawn(null);
            if (Owner.dead || !Owner.active || Projectile.Distance(Owner.Center) > 2500f) { Projectile.Kill(); return false; }
            Counter++;
            if (Projectile.ai[0] == 0f) Fly();
            else if (Projectile.ai[0] == 1f) Retract();
            else
            {
                Elasticity = System.Math.Min(0.9f, Elasticity + 0.025f / FramesPerTick);
                if (Projectile.ai[0] == 2f) HoldWall();
                else HoldCreature();
            }
            return false;
        }

        public override void PostAI() => UpdateView();

        private static float LerpMap(float v, float a, float b, float from, float to, float exp = 1f) =>
            MathHelper.Lerp(from, to, (float)System.Math.Pow(Utils.GetLerpValue(a, b, v, true), exp));

        private void Fly()
        {
            Vector2 from = Projectile.Center;
            Vector2 to = from + Dir * LerpMap(Counter, 0f, SlowFrames, FastSpeed, SlowSpeed, 3f);
            bool wall = TraceTerrain(from, ref to, out Vector2 into, out int ci, out int cj);
            if (TraceNpc(from, to, out NPC hit, out Vector2 point))
            {
                Impale(hit, point);
                return;
            }
            if (wall)
            {
                Projectile.Center = to - Dir * 2f;
                if (Vector2.Dot(Dir, into) > LerpMap(Counter, FramesPerTick, SlowFrames, 0.45f, 0.8f) && RopeSpec.CanLatch(ci, cj)) Stick();
                else
                {
                    RwSound.Play("King_Vulture_Tusk_Bounce_Off_Terrain", Projectile.Center);
                    StartRetract();
                }
                return;
            }
            Projectile.velocity = to - from;
            Rope.Update(Owner.Center, to);
            bool wet = Collision.WetCollision(from - Vector2.One, 2, 2);
            if (Counter > (wet ? WetFlightFrames : FlightFrames) || Rope.TotalLength > Reach * RangeOverReach)
            {
                RwSound.Play("King_Vulture_Tusk_Wire_End", to);
                StartRetract();
            }
        }

        private bool TraceTerrain(Vector2 from, ref Vector2 to, out Vector2 into, out int ci, out int cj)
        {
            into = Vector2.Zero;
            int pi = RopeSpec.Cell(from.X), pj = RopeSpec.Cell(from.Y);
            float dist = Vector2.Distance(from, to);
            for (float s = 2f; s <= dist + 1e-3f; s += 2f)
            {
                Vector2 at = from + Dir * System.Math.Min(s, dist);
                ci = RopeSpec.Cell(at.X);
                cj = RopeSpec.Cell(at.Y);
                if (!RopeSpec.Solid(ci, cj)) { pi = ci; pj = cj; continue; }
                bool xFace = ci != pi && (cj == pj || RopeSpec.Solid(ci, pj));
                into = xFace ? new Vector2(System.Math.Sign(ci - pi), 0f) : new Vector2(0f, System.Math.Sign(cj - pj));
                to = at;
                return true;
            }
            ci = cj = 0;
            return false;
        }

        private bool TraceNpc(Vector2 from, Vector2 to, out NPC hit, out Vector2 point)
        {
            hit = null;
            point = to;
            float best = float.MaxValue, dist = Vector2.Distance(from, to);
            foreach (NPC n in Main.ActiveNPCs)
            {
                if (n.friendly || n.dontTakeDamage || n.life <= 0) continue;
                Rectangle box = n.Hitbox;
                box.Inflate((int)ImpaleHitRadius, (int)ImpaleHitRadius);
                for (float s = 0f; s < best && s <= dist; s += 2f)
                {
                    Vector2 at = from + Dir * s;
                    if (!box.Contains(at.ToPoint())) continue;
                    best = s;
                    hit = n;
                    point = at;
                    break;
                }
            }
            return hit != null;
        }

        private void Stick()
        {
            Projectile.velocity = Vector2.Zero;
            SwitchTo(2f);
            Stuck = 1f;
            Rope.Update(Owner.Center, Projectile.Center);
            Length = MathHelper.Clamp(Rope.TotalLength, MinLength, Reach);
            RwSound.Play("King_Vulture_Tusk_Stick_In_Terrain", Projectile.Center);
        }

        private void Impale(NPC n, Vector2 point)
        {
            float mass = Players.HookPlayer.Mass(n);
            if (mass < float.PositiveInfinity)
                n.velocity = Vector2.Clamp(n.velocity + Dir * (ImpaleImpulse / mass / Px / FramesPerTick), new Vector2(-50f / Px / FramesPerTick), new Vector2(50f / Px / FramesPerTick));
            RwSound.Play("King_Vulture_Tusk_Impale_Creature", point);
            Players.HookPlayer hooks = Owner.GetModPlayer<Players.HookPlayer>();
            if (Projectile.owner == Main.myPlayer && Main.GameUpdateCount >= hooks.ImpaleUntil)
            {
                hooks.ImpaleUntil = Main.GameUpdateCount + (uint)(ImpaleCooldownTicks * FramesPerTick);
                Owner.ApplyDamageToNPC(n, ImpaleDamage, 0f, Dir.X < 0f ? -1 : 1);
            }
            Projectile.Center = n.Center;
            NPC root = n.realLife >= 0 ? Main.npc[n.realLife] : n;
            if (root.boss || NPCID.Sets.ShouldBeCountedAsBoss[root.type] || !n.active)
            {
                StartRetract();
                return;
            }
            _npc = n.whoAmI;
            _npcDir = Vector2.Lerp(Dir, (n.Center - point).SafeNormalize(Dir), 0.4f).SafeNormalize(Dir);
            _npcRot = n.rotation;
            Projectile.velocity = Vector2.Zero;
            SwitchTo(3f);
            Stuck = 1f;
            Rope.Update(Owner.Center, Projectile.Center);
            Length = MathHelper.Clamp(Rope.TotalLength, MinLength, Reach);
        }

        private void HoldWall()
        {
            Vector2 tip = Projectile.Center + Dir * 4f;
            if (Stuck > 0f && RopeSpec.CanLatch(tip)) return;
            RwSound.Play("King_Vulture_Tusk_Out_Of_Terrain", Projectile.Center);
            StartRetract();
        }

        private void HoldCreature()
        {
            NPC n = Impaled;
            if (n == null || !n.active || n.life <= 0 || Stuck <= 0f)
            {
                StartRetract();
                return;
            }
            Projectile.Center = n.Center;
        }

        private void Retract()
        {
            Vector2 d = Owner.Center - Projectile.Center;
            float dist = d.Length();
            if (dist < 24f) { Projectile.Kill(); return; }
            Projectile.velocity = d * (RopeSpec.Of(Type).Retract / dist);
            Rope.Update(Owner.Center, Projectile.Center);
        }

        internal void StartRetract()
        {
            _npc = -1;
            SwitchTo(1f);
        }

        private void SwitchTo(float mode)
        {
            Projectile.ai[0] = mode;
            Counter = 0;
        }

        internal bool Reel(bool up, bool down)
        {
            if (up) Length -= ReelSpeed;
            else if (down) Length = System.Math.Max(Length, System.Math.Min(Length, Rope.TotalLength) + ReelSpeed);
            Length = MathHelper.Clamp(Length, MinLength, Reach);
            return !up && down && Length < Reach;
        }

        internal void Strain() =>
            Stuck -= Utils.GetLerpValue(30f, 90f, Counter / FramesPerTick, true) * Main.rand.NextFloat()
                / LerpMap(Rope.TotalLength / Length, 1f, 1.3f, 120f, 10f, 0.7f) / FramesPerTick;

        private Vector2 TuskDir()
        {
            NPC n = Impaled;
            if (n != null) return _npcDir.RotatedBy(n.rotation - _npcRot);
            if (Projectile.ai[0] == 1f) return (Projectile.Center - Owner.Center).SafeNormalize(Dir);
            return Dir;
        }

        private const int Segs = 15, WirePoints = 20;
        private const float TuskScale = 0.5f;

        private readonly Vector2[] _wire = new Vector2[WirePoints], _wireLast = new Vector2[WirePoints], _wireVel = new Vector2[WirePoints];
        private readonly bool[] _pinned = new bool[WirePoints];
        private Vector2 _tip, _dir, _hand;
        private float _extraSlack = 1f, _tick;

        private Vector2 Attach => _tip - _dir * (40f * TuskScale / Px);

        private void InitView()
        {
            _hand = Owner.Center;
            _tip = Projectile.Center;
            _dir = TuskDir();
            for (int i = 0; i < WirePoints; i++) _wire[i] = _wireLast[i] = Vector2.Lerp(_hand, _tip, i / (WirePoints - 1f));
        }

        private void UpdateView()
        {
            if (!Projectile.active || Main.dedServ) return;
            _dir = TuskDir();
            _tip = Projectile.Center + (Projectile.ai[0] == 2f ? _dir * (6f / Px) : Vector2.Zero);
            _hand = Owner.Center;
            for (_tick += 1f / FramesPerTick; _tick >= 1f; _tick--) UpdateWire();
        }

        // 坐标为泰拉像素，雨世界的长度与速度常数都除以 Px
        private void UpdateWire()
        {
            float ropeLen = Rope.TotalLength, len = Length, range = len * RangeOverReach;
            if (Projectile.ai[0] == 0f) _extraSlack = Utils.GetLerpValue(range * 0.8f, range * 0.5f, ropeLen, true);
            else _extraSlack = Projectile.ai[0] == 1f ? 0f : System.Math.Max(0f, _extraSlack - 1f / 30f);
            float seg = ropeLen / WirePoints * 0.5f + 10f / Px * _extraSlack;
            float taut = Projectile.ai[0] == 1f ? 1f : Utils.GetLerpValue(len * 0.75f, len, ropeLen, true) * (1f - _extraSlack);
            for (int i = 0; i < WirePoints; i++)
            {
                _wireLast[i] = _wire[i];
                _wire[i] += _wireVel[i];
                if (Collision.WetCollision(_wire[i] - Vector2.One, 2, 2))
                {
                    _wireVel[i] *= 0.7f;
                    _wireVel[i].Y -= 0.2f / Px;
                }
                else
                {
                    _wireVel[i] *= MathHelper.Lerp(0.98f, 1f, _extraSlack);
                    _wireVel[i].Y += 0.9f / Px * (1f - _extraSlack);
                }
                Vector2 pull = (OnRope(i / (WirePoints - 1f)) - _wire[i]) * (1f - _extraSlack) / MathHelper.Lerp(60f, 2f, taut);
                _wireVel[i] += pull;
                _wire[i] += pull;
                if (!_pinned[i] && Vector2.DistanceSquared(_wire[i], _wireLast[i]) < 500f / Px * 500f / Px) Collide(i);
                _pinned[i] = false;
            }
            for (int i = 1; i < WirePoints; i++)
            {
                float dist = Vector2.Distance(_wire[i], _wire[i - 1]);
                if (dist < seg) continue;
                Vector2 d = (_wire[i - 1] - _wire[i]) / dist * (dist - seg);
                _wire[i] += d / 2f;
                _wireVel[i] += d / 2f;
                _wire[i - 1] -= d / 2f;
                _wireVel[i - 1] -= d / 2f;
            }
            if (Rope.Count >= 3) AlignToBends();
            Pin(0, _hand, seg);
            Pin(WirePoints - 1, Attach, seg);
        }

        private void Collide(int i)
        {
            const float r = 3f / Px;
            Vector2 p = _wire[i], last = _wireLast[i];
            if (RopeSpec.Solid(RopeSpec.Cell(last.X), RopeSpec.Cell(p.Y + System.Math.Sign(p.Y - last.Y) * r)))
            {
                int j = RopeSpec.Cell(p.Y + System.Math.Sign(p.Y - last.Y) * r);
                p.Y = p.Y > last.Y ? j * 16f - r : (j + 1) * 16f + r;
                _wireVel[i].Y = 0f;
            }
            if (RopeSpec.Solid(RopeSpec.Cell(p.X + System.Math.Sign(p.X - last.X) * r), RopeSpec.Cell(p.Y)))
            {
                int c = RopeSpec.Cell(p.X + System.Math.Sign(p.X - last.X) * r);
                p.X = p.X > last.X ? c * 16f - r : (c + 1) * 16f + r;
                _wireVel[i].X = 0f;
            }
            _wire[i] = p;
        }

        private void Pin(int i, Vector2 to, float seg)
        {
            float dist = Vector2.Distance(_wire[i], to);
            if (dist < seg) return;
            Vector2 d = (to - _wire[i]) / dist * (dist - seg);
            _wire[i] += d;
            _wireVel[i] += d;
        }

        private void AlignToBends()
        {
            float total = System.Math.Max(1f, Rope.TotalLength), along = 0f;
            for (int i = 0; i < Rope.Count; i++)
            {
                if (i > 0) along += Vector2.Distance(Rope.Position(i - 1), Rope.Position(i));
                int n = System.Math.Clamp((int)(along / total * WirePoints), 0, WirePoints - 1);
                _wireLast[n] = _wire[n];
                _wire[n] = i == Rope.Count - 1 ? Attach : Rope.Position(i);
                _wireVel[n] = Vector2.Zero;
                _pinned[n] = true;
            }
        }

        private Vector2 OnRope(float f)
        {
            if (f >= 1f) return Attach;
            float want = f * Rope.TotalLength, along = 0f;
            for (int i = 1; i < Rope.Count; i++)
            {
                Vector2 a = Rope.Position(i - 1), b = Rope.Position(i);
                float seg = Vector2.Distance(a, b);
                if (along + seg >= want) return seg > 0f ? Vector2.Lerp(a, b, (want - along) / seg) : a;
                along += seg;
            }
            return Attach;
        }

        private static float Bend(float f) => (float)(System.Math.Sin(System.Math.Pow(f, 0.85f) * System.Math.PI * 2f) * System.Math.Pow(1f - f, 2f));
        private static float Rad(float f) => 0.5f + 2f * (float)System.Math.Pow(MathHelper.Clamp((float)System.Math.Sin(System.Math.Pow(f, 0.65f) * System.Math.PI), 0f, 1f), 1.2f);

        public override bool PreDrawExtras() => false;

        public override bool PreDraw(ref Color lightColor)
        {
            if (Rope == null) return false;
            DrawWire();
            DrawTusk();
            return false;
        }

        private static Color Lit(Color c, Vector2 at) => c.MultiplyRGB(Lighting.GetColor(at.ToTileCoordinates()));

        private void DrawWire()
        {
            float frac = _tick;
            var verts = new Vector2[Mesh.LongVerts(WirePoints, false)];
            var colors = new Color[verts.Length];
            Color wire = Color.Lerp(Color.Black, new Color(0.5f, 0.5f, 0.5f), 0.25f);
            Vector2 last = _hand;
            for (int i = 0; i < WirePoints; i++)
            {
                Vector2 pt = i == WirePoints - 1 ? Attach : Vector2.Lerp(_wireLast[i], _wire[i], frac);
                Vector2 n = (pt - last).SafeNormalize(Vector2.UnitY), w = new Vector2(-n.Y, n.X) / Px;
                float step = i == WirePoints - 1 ? 0f : Vector2.Distance(pt, last) / 5f;
                verts[i * 4] = last - w + n * step;
                verts[i * 4 + 1] = last + w + n * step;
                verts[i * 4 + 2] = pt - w - n * step;
                verts[i * 4 + 3] = pt + w - n * step;
                for (int k = 0; k < 4; k++) colors[i * 4 + k] = Lit(wire, verts[i * 4 + k]);
                last = pt;
            }
            Mesh.DrawLong(verts, colors, WirePoints, false);
        }

        private void DrawTusk()
        {
            Vector2 dir = _dir, perp = new(dir.Y, -dir.X);
            float side = dir.X < 0f ? -1f : 1f, k = TuskScale / Px;
            Vector2 mid = _tip - dir * (60f * k);
            Vector2 prev = mid - dir * (35f * k);
            float prevRad = 0f;
            var verts = new Vector2[Mesh.LongVerts(Segs, true)];
            for (int i = 0; i < Segs; i++)
            {
                float f = i / (Segs - 1f);
                Vector2 pt = mid + dir * (MathHelper.Lerp(-30f, 60f, f) * k) + perp * (Bend(f) * 20f * k * side);
                Vector2 n = (pt - prev).SafeNormalize(dir), w = new Vector2(-n.Y, n.X);
                float step = Vector2.Distance(pt, prev) / 5f, rad = Rad(f) / Px;
                verts[i * 4] = prev - w * ((rad + prevRad) * 0.5f) + n * step;
                verts[i * 4 + 1] = prev + w * ((rad + prevRad) * 0.5f) + n * step;
                if (i == Segs - 1) verts[i * 4 + 2] = pt + n * step;
                else
                {
                    verts[i * 4 + 2] = pt - w * rad - n * step;
                    verts[i * 4 + 3] = pt + w * rad - n * step;
                }
                prevRad = rad;
                prev = pt;
            }
            var colors = new Color[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                float f = i / (verts.Length - 1f);
                Color bone = Color.Lerp(new Color(241, 188, 191), new Color(255, 240, 240), f * f);
                Color stripe = Color.Lerp(new Color(94, 52, 56), new Color(122, 70, 72), f);
                colors[i] = Lit((i / 4) % 2 == 1 ? stripe : bone, verts[i]);
            }
            Mesh.DrawLong(verts, colors, Segs, true);
        }
    }

    // 绕墙角的线：A 端人物、B 端獠牙，扫过实心块外角就折一下。
    internal sealed class CornerRope
    {
        private struct Corner
        {
            internal Vector2 Pos;
            internal int Dx, Dy;
        }

        private const float Thickness = 1f;

        internal Vector2 A, B;
        private Vector2 _lastA, _lastB;
        internal float TotalLength;
        private readonly List<Corner> _bends = new();

        internal CornerRope(Vector2 a, Vector2 b)
        {
            A = _lastA = a;
            B = _lastB = b;
            TotalLength = Vector2.Distance(a, b);
        }

        internal int Count => 2 + _bends.Count;
        internal Vector2 Position(int i) => i == 0 ? A : i - 1 >= _bends.Count ? B : _bends[i - 1].Pos;
        internal Vector2 AConnect => _bends.Count == 0 ? B : _bends[0].Pos;
        internal Vector2 BConnect => _bends.Count == 0 ? A : _bends[^1].Pos;

        internal void Update(Vector2 a, Vector2 b)
        {
            _lastA = A;
            _lastB = B;
            A = a;
            B = b;
            if (_bends.Count == 0) Collide(_lastA, A, _lastB, B, 0, 0);
            else
            {
                Collide(BConnect, BConnect, _lastB, B, _bends.Count, 0);
                Collide(_lastA, A, AConnect, AConnect, 0, 0);
            }
            var unwrapped = new List<int>();
            for (int i = 0; i < _bends.Count; i++)
                if (!Overlaps(i > 0 ? _bends[i - 1].Pos : A, i < _bends.Count - 1 ? _bends[i + 1].Pos : B, _bends[i])) unwrapped.Add(i);
            for (int i = unwrapped.Count - 1; i >= 0; i--) _bends.RemoveAt(unwrapped[i]);
            TotalLength = 0f;
            for (int i = 1; i < Count; i++) TotalLength += Vector2.Distance(Position(i - 1), Position(i));
            if (_bends.Count > 50) _bends.Clear();
        }

        private void Collide(Vector2 la, Vector2 a, Vector2 lb, Vector2 b, int bend, int recursion)
        {
            if (recursion > 10) return;
            int x0 = RopeSpec.Cell(System.Math.Min(System.Math.Min(la.X, a.X), System.Math.Min(lb.X, b.X))) - 1, x1 = RopeSpec.Cell(System.Math.Max(System.Math.Max(la.X, a.X), System.Math.Max(lb.X, b.X))) + 1;
            int y0 = RopeSpec.Cell(System.Math.Min(System.Math.Min(la.Y, a.Y), System.Math.Min(lb.Y, b.Y))) - 1, y1 = RopeSpec.Cell(System.Math.Max(System.Math.Max(la.Y, a.Y), System.Math.Max(lb.Y, b.Y))) + 1;
            Corner? best = null;
            float f = float.MaxValue;
            for (int i = x0; i <= x1; i++)
                for (int j = y0; j <= y1; j++)
                {
                    if (!RopeSpec.Solid(i, j)) continue;
                    for (int dx = -1; dx <= 1; dx += 2)
                    {
                        if (RopeSpec.Solid(i + dx, j)) continue;
                        for (int dy = -1; dy <= 1; dy += 2)
                        {
                            if (RopeSpec.Solid(i, j + dy) || RopeSpec.Solid(i + dx, j + dy)) continue;
                            const float r = 8f + Thickness;
                            var c = new Corner { Pos = new Vector2(i * 16f + 8f + dx * r, j * 16f + 8f + dy * r), Dx = dx, Dy = dy };
                            if (Overlaps(a, b, c) && c.Pos != la && c.Pos != a && c.Pos != lb && c.Pos != b
                                && (InTriangle(c.Pos, a, la, b) || InTriangle(c.Pos, a, lb, b) || InTriangle(c.Pos, a, la, lb) || InTriangle(c.Pos, la, lb, b))
                                && LineDistance(c.Pos, la, lb) < f)
                            {
                                best = c;
                                f = LineDistance(c.Pos, _lastA, _lastB);
                            }
                        }
                    }
                }
            if (!best.HasValue) return;
            Vector2 pos = best.Value.Pos;
            _bends.Insert(bend, best.Value);
            Vector2 cross = ClosestOnLine(la, lb, pos);
            Collide(cross, pos, lb, b, bend + 1, recursion + 1);
            Collide(la, a, cross, pos, bend, recursion + 1);
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f, pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }

        private static float Cross(Vector2 p, Vector2 a, Vector2 b) => (p.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (p.Y - b.Y);

        private static Vector2 ClosestOnLine(Vector2 a, Vector2 b, Vector2 p)
        {
            Vector2 d = b - a;
            return d.LengthSquared() < 1e-6f ? a : a + d * (Vector2.Dot(p - a, d) / d.LengthSquared());
        }

        private static float LineDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            float len = d.Length();
            return len < 1e-4f ? Vector2.Distance(p, a) : System.Math.Abs(d.X * (p.Y - a.Y) - d.Y * (p.X - a.X)) / len;
        }

        private static bool Overlaps(Vector2 l1, Vector2 l2, Corner c)
        {
            if (l1.Y != l2.Y)
            {
                float x = l1.X + (c.Pos.Y - l1.Y) * (l2.X - l1.X) / (l2.Y - l1.Y);
                if ((c.Dx < 0 && x < c.Pos.X) || (c.Dx > 0 && x > c.Pos.X)) return false;
            }
            if (l1.X != l2.X)
            {
                float y = l1.Y + (c.Pos.X - l1.X) * (l2.Y - l1.Y) / (l2.X - l1.X);
                if ((c.Dy < 0 && y < c.Pos.Y) || (c.Dy > 0 && y > c.Pos.Y)) return false;
            }
            return true;
        }
    }
}
