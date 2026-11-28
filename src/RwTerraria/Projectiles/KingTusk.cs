using RWCustom;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Projectiles
{
    internal sealed class KingTusk : SharedPhysics.IProjectileTracer
    {
        internal const float FastSpeed = 32f, SlowSpeed = 20f, SlowFrames = 12f;
        internal const int FlightFrames = 30, WetFlightFrames = 18;
        internal const float RangeOverReach = 1.1f, MinLength = 40f, ReelSpeed = 3f;
        internal const int ImpaleDamage = 30, ImpaleCooldownTicks = 10;

        private sealed class LastImpale { internal int Until; }

        private static readonly GameTable<Player, LastImpale> Impaled = new GameTable<Player, LastImpale>();
        private const float ImpaleImpulse = 12f, ImpaleHitRadius = 5f;

        internal Vector2 Dir;
        internal int Counter;
        internal float Length;
        internal float Elasticity = 0.2f;
        internal float Stuck;
        internal BodyChunk Chunk;
        private Vector2 _chunkDir;
        internal readonly CornerRope Rope;
        private readonly Proj _p;

        private KingTusk(Proj p)
        {
            _p = p;
            Dir = Proj.SafeNormalize(p.Velocity, Vector2.right);
            p.Velocity = Vector2.zero;
            Length = Reach;
            Rope = new CornerRope(p.Host.OwnerBody.Center, p.Center);
        }

        private float Reach => GrappleSpec.ForProj(_p.Type)?.Reach ?? 800f;
        private TerraTiles Tiles => new TerraTiles(WorldSys.FineGrid.For(_p.Room));

        public bool HitThisObject(PhysicalObject obj) => obj is Creature c && !Targeting.IsFriendly(c);
        public bool HitThisChunk(BodyChunk chunk) => true;

        internal static void Start(Proj p)
        {
            p.Tusk = new KingTusk(p);
            p.Room.PlaySound(SoundID.King_Vulture_Tusk_Shoot, p.Host.ToRoom(p.Center));
            p.Room.AddObject(new KingTuskView(p));
        }

        internal void Update()
        {
            Counter++;
            if (_p.Ai[0] == 0f) Fly();
            else if (_p.Ai[0] == 1f) Retract();
            else
            {
                Elasticity = Mathf.Min(0.9f, Elasticity + 0.025f / TerraScale.FramesPerTick);
                if (_p.Ai[0] == 2f) HoldWall();
                else HoldCreature();
            }
        }

        private void Fly()
        {
            Vector2 owner = _p.Host.OwnerBody.Center, from = _p.Center;
            Vector2 to = from + Dir * Custom.LerpMap(Counter, 0f, SlowFrames, FastSpeed, SlowSpeed, 3f);
            bool wall = TraceTerrain(from, ref to, out Vector2 into, out int ci, out int cj);
            Vector2 roomTo = _p.Host.ToRoom(to);
            SharedPhysics.CollisionResult hit = SharedPhysics.TraceProjectileAgainstBodyChunks(this, _p.Room, _p.Host.ToRoom(from), ref roomTo, ImpaleHitRadius, 1, _p.Host.Player, false);
            if (hit.chunk != null)
            {
                Impale(hit.chunk, hit.collisionPoint);
                return;
            }
            if (wall)
            {
                _p.Center = to - Dir * 2f;
                if (Vector2.Dot(Dir, into) > Custom.LerpMap(Counter, TerraScale.FramesPerTick, SlowFrames, 0.45f, 0.8f) && Ai007Hook.CanLatch(_p, ci, cj)) Stick();
                else
                {
                    _p.Room.PlaySound(SoundID.King_Vulture_Tusk_Bounce_Off_Terrain, _p.Host.ToRoom(_p.Center));
                    StartRetract();
                }
                return;
            }
            _p.Velocity = to - from;
            Rope.Update(Tiles, owner, to);
            bool wet = _p.Room.PointSubmerged(_p.Host.ToRoom(from));
            if (Counter > (wet ? WetFlightFrames : FlightFrames) || Rope.TotalLength > Reach * RangeOverReach)
            {
                _p.Room.PlaySound(SoundID.King_Vulture_Tusk_Wire_End, _p.Host.ToRoom(to));
                StartRetract();
            }
        }

        private bool TraceTerrain(Vector2 from, ref Vector2 to, out Vector2 into, out int ci, out int cj)
        {
            TerraTiles t = Tiles;
            into = Vector2.zero;
            int pi = TerraCollision.Cell(from.x), pj = TerraCollision.Cell(from.y);
            float dist = Vector2.Distance(from, to);
            for (float s = 2f; s <= dist + 1e-3f; s += 2f)
            {
                Vector2 at = from + Dir * Mathf.Min(s, dist);
                ci = TerraCollision.Cell(at.x);
                cj = TerraCollision.Cell(at.y);
                if (!t.Solid(ci, cj)) { pi = ci; pj = cj; continue; }
                bool xFace = ci != pi && (cj == pj || t.Solid(ci, pj));
                into = xFace ? new Vector2(Mathf.Sign(ci - pi), 0f) : new Vector2(0f, Mathf.Sign(cj - pj));
                to = at;
                return true;
            }
            ci = cj = 0;
            return false;
        }

        private void Stick()
        {
            _p.Velocity = Vector2.zero;
            SwitchTo(2f);
            Stuck = 1f;
            Rope.Update(Tiles, _p.Host.OwnerBody.Center, _p.Center);
            Length = Mathf.Clamp(Rope.TotalLength, MinLength, Reach);
            _p.Room.PlaySound(SoundID.King_Vulture_Tusk_Stick_In_Terrain, _p.Host.ToRoom(_p.Center));
        }

        private void Impale(BodyChunk chunk, Vector2 point)
        {
            var c = (Creature)chunk.owner;
            Vector2 dir = new Vector2(Dir.x, -Dir.y);
            chunk.vel = Vector2.ClampMagnitude(chunk.vel + dir * ImpaleImpulse / chunk.mass, 50f);
            _p.Room.PlaySound(SoundID.King_Vulture_Tusk_Impale_Creature, point);
            LastImpale last = Impaled.GetValue(_p.Host.Player, x => new LastImpale());
            int now = _p.Room.game.clock;
            if (now >= last.Until)
            {
                last.Until = now + ImpaleCooldownTicks;
                Combat.PlayerHits.Direct(_p.Host.Player, c, ImpaleDamage, 0f, Dir.x < 0f ? -1 : 1, false, "proj " + _p.Type, at: point);
            }
            _p.Center = _p.Host.ToTerra(chunk.pos);
            if (Bosses.BossDirector.IsBody(c))
            {
                StartRetract();
                return;
            }
            Chunk = chunk;
            _chunkDir = Vector3.Slerp(dir, (chunk.pos - point).normalized, 0.4f);
            if (chunk.rotationChunk != null) _chunkDir = Geom.Rotate(_chunkDir, -Geom.Angle(chunk.rotationChunk.pos - chunk.pos));
            _p.Velocity = Vector2.zero;
            SwitchTo(3f);
            Stuck = 1f;
            Rope.Update(Tiles, _p.Host.OwnerBody.Center, _p.Center);
            Length = Mathf.Clamp(Rope.TotalLength, MinLength, Reach);
        }

        private void HoldWall()
        {
            Vector2 tip = _p.Center + Dir * 4f;
            if (Stuck > 0f && Ai007Hook.CanLatch(_p, TerraCollision.Cell(tip.x), TerraCollision.Cell(tip.y))) return;
            _p.Room.PlaySound(SoundID.King_Vulture_Tusk_Out_Of_Terrain, _p.Host.ToRoom(_p.Center));
            StartRetract();
        }

        private void HoldCreature()
        {
            var c = Chunk?.owner as Creature;
            if (c == null || c.slatedForDeletetion || c.room != _p.Room || c.enteringShortCut.HasValue || c.inShortcut || Stuck <= 0f
                || (GrabbedExclusively(c) && Random.value < 0.05f / TerraScale.FramesPerTick))
            {
                StartRetract();
                return;
            }
            _p.Center = _p.Host.ToTerra(Chunk.pos);
        }

        private static bool GrabbedExclusively(Creature c)
        {
            foreach (Creature.Grasp g in c.grabbedBy)
                if (g.shareability != Creature.Grasp.Shareability.NonExclusive) return true;
            return false;
        }

        private void Retract()
        {
            GrappleSpec spec = GrappleSpec.ForProj(_p.Type);
            Vector2 d = _p.Host.OwnerBody.Center - _p.Center;
            float dist = d.magnitude;
            if (dist < 24f) { _p.Kill(); return; }
            _p.Velocity = d * ((spec?.Retract ?? 11f) / dist);
            Rope.Update(Tiles, _p.Host.OwnerBody.Center, _p.Center);
        }

        private void StartRetract()
        {
            Chunk = null;
            SwitchTo(1f);
        }

        private void SwitchTo(float mode)
        {
            _p.Ai[0] = mode;
            Counter = 0;
        }

        internal bool Reel(bool up, bool down)
        {
            if (up) Length -= ReelSpeed;
            else if (down) Length = Mathf.Max(Length, Mathf.Min(Length, Rope.TotalLength) + ReelSpeed);
            Length = Mathf.Clamp(Length, MinLength, Reach);
            return !up && down && Length < Reach;
        }

        internal void Strain() =>
            Stuck -= Mathf.InverseLerp(30f, 90f, Counter / TerraScale.FramesPerTick) * Random.value
                / Custom.LerpMap(Rope.TotalLength / Length, 1f, 1.3f, 120f, 10f, 0.7f) / TerraScale.FramesPerTick;

        internal Vector2 RoomDir()
        {
            if (_p.Ai[0] == 3f && Chunk != null)
                return Chunk.rotationChunk != null
                    ? Geom.Rotate(_chunkDir, Geom.Angle(Chunk.rotationChunk.pos - Chunk.pos))
                    : (Chunk.pos - _p.Host.ToRoom(Rope.BConnect)).normalized;
            if (_p.Ai[0] == 1f) return (_p.Host.ToRoom(_p.Center) - _p.Host.ToRoom(_p.Host.OwnerBody.Center)).normalized;
            return new Vector2(Dir.x, -Dir.y);
        }
    }

    [AiType(RwItems.KingTuskHook)]
    internal sealed class KingTuskAi : ProjAi
    {
        internal override void OnSpawn(Proj p) => KingTusk.Start(p);
        internal override bool? AutoDirection => false;
        internal override bool Anchored(Proj p) => p.Ai[0] >= 2f;
        internal override bool CanDamage(Proj p) => false;

        internal override void AI(Proj p)
        {
            if (p.Host.Player.room != p.Room || p.Distance(p.Host.OwnerBody.Center) > 2500f) { p.Kill(); return; }
            p.Tusk.Update();
        }

        internal override void Draw(Proj p, ProjDraw g) { }
    }

    internal sealed class KingTuskView : CosmeticSprite
    {
        private const int Segs = 15, WirePoints = 20;
        private const float TuskScale = 0.5f;
        private static readonly HSLColor ColorA = new HSLColor(0.95f, 0.6f, 0.45f), ColorB = new HSLColor(0.05f, 0.8f, 0.55f);
        private static readonly Color Armor = new Color(0.85f, 0.83f, 0.78f);

        private readonly Proj _p;
        private readonly Vector2[,] _wire = new Vector2[WirePoints, 3];
        private readonly bool[] _pinned = new bool[WirePoints];
        private Vector2 _tip, _lastTip, _dir, _lastDir, _hand, _lastHand;

        internal void Shift(float dx)
        {
            _tip.x += dx;
            _lastTip.x += dx;
            _hand.x += dx;
            _lastHand.x += dx;
        }
        private float _extraSlack = 1f;
        private SharedPhysics.TerrainCollisionData _scratch;

        internal KingTuskView(Proj p)
        {
            _p = p;
            _hand = _lastHand = p.Host.ToRoom(p.Host.OwnerBody.Center);
            _tip = _lastTip = p.Host.ToRoom(p.Center);
            _dir = _lastDir = p.Tusk.RoomDir();
            for (int i = 0; i < WirePoints; i++) _wire[i, 0] = _wire[i, 1] = Vector2.Lerp(_hand, _tip, i / (WirePoints - 1f));
        }

        private Vector2 Attach => _tip - _dir * (40f * TuskScale);

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (!_p.Active || _p.Room != room)
            {
                Destroy();
                return;
            }
            KingTusk k = _p.Tusk;
            _lastTip = _tip;
            _lastDir = _dir;
            _lastHand = _hand;
            _dir = k.RoomDir();
            _tip = _p.Host.ToRoom(_p.Center) + (_p.Ai[0] == 2f ? _dir * 6f : Vector2.zero);
            _hand = _p.Host.ToRoom(_p.Host.OwnerBody.Center);
            UpdateWire(k);
        }

        private void UpdateWire(KingTusk k)
        {
            float ropeLen = k.Rope.TotalLength * TerraScale.Px, len = k.Length * TerraScale.Px;
            float range = len * KingTusk.RangeOverReach;
            if (_p.Ai[0] == 0f) _extraSlack = Mathf.InverseLerp(range * 0.8f, range * 0.5f, ropeLen);
            else _extraSlack = _p.Ai[0] == 1f ? 0f : Mathf.Max(0f, _extraSlack - 1f / 30f);
            float seg = ropeLen / WirePoints * 0.5f + 10f * _extraSlack;
            float taut = _p.Ai[0] == 1f ? 1f : Mathf.InverseLerp(len * 0.75f, len, ropeLen) * (1f - _extraSlack);
            for (int i = 0; i < WirePoints; i++)
            {
                _wire[i, 1] = _wire[i, 0];
                _wire[i, 0] += _wire[i, 2];
                if (room.PointSubmerged(_wire[i, 0]))
                {
                    _wire[i, 2] *= 0.7f;
                    _wire[i, 2].y += 0.2f;
                }
                else
                {
                    _wire[i, 2] *= Mathf.Lerp(0.98f, 1f, _extraSlack);
                    _wire[i, 2].y -= 0.9f * (1f - _extraSlack);
                }
                Vector2 pull = (OnRope(k, i / (WirePoints - 1f)) - _wire[i, 0]) * (1f - _extraSlack) / Mathf.Lerp(60f, 2f, taut);
                _wire[i, 2] += pull;
                _wire[i, 0] += pull;
                if (!_pinned[i] && (_wire[i, 0] - _wire[i, 1]).sqrMagnitude < 500f * 500f)
                {
                    SharedPhysics.TerrainCollisionData cd = _scratch.Set(_wire[i, 0], _wire[i, 1], _wire[i, 2], 3f, new IntVector2(0, 0), true);
                    cd = SharedPhysics.HorizontalCollision(room, SharedPhysics.VerticalCollision(room, cd));
                    _wire[i, 0] = cd.pos;
                    _wire[i, 2] = cd.vel;
                }
                _pinned[i] = false;
            }
            for (int i = 1; i < WirePoints; i++)
            {
                float dist = Vector2.Distance(_wire[i, 0], _wire[i - 1, 0]);
                if (dist < seg) continue;
                Vector2 d = (_wire[i - 1, 0] - _wire[i, 0]) / dist * (dist - seg);
                _wire[i, 0] += d / 2f;
                _wire[i, 2] += d / 2f;
                _wire[i - 1, 0] -= d / 2f;
                _wire[i - 1, 2] -= d / 2f;
            }
            if (k.Rope.Count >= 3) AlignToBends(k);
            Pin(0, _hand, seg);
            Pin(WirePoints - 1, Attach, seg);
        }

        private void Pin(int i, Vector2 to, float seg)
        {
            float dist = Vector2.Distance(_wire[i, 0], to);
            if (dist < seg) return;
            Vector2 d = (to - _wire[i, 0]) / dist * (dist - seg);
            _wire[i, 0] += d;
            _wire[i, 2] += d;
        }

        private void AlignToBends(KingTusk k)
        {
            float total = Mathf.Max(1f, k.Rope.TotalLength), along = 0f;
            for (int i = 0; i < k.Rope.Count; i++)
            {
                if (i > 0) along += Vector2.Distance(k.Rope.Position(i - 1), k.Rope.Position(i));
                int n = Custom.IntClamp((int)(along / total * WirePoints), 0, WirePoints - 1);
                _wire[n, 1] = _wire[n, 0];
                _wire[n, 0] = i == k.Rope.Count - 1 ? Attach : _p.Host.ToRoom(k.Rope.Position(i));
                _wire[n, 2] *= 0f;
                _pinned[n] = true;
            }
        }

        private Vector2 OnRope(KingTusk k, float f)
        {
            if (f >= 1f) return Attach;
            CornerRope r = k.Rope;
            float want = f * r.TotalLength, along = 0f;
            for (int i = 1; i < r.Count; i++)
            {
                Vector2 a = r.Position(i - 1), b = r.Position(i);
                float seg = Vector2.Distance(a, b);
                if (along + seg >= want) return _p.Host.ToRoom(seg > 0f ? Vector2.Lerp(a, b, (want - along) / seg) : a);
                along += seg;
            }
            return Attach;
        }

        private static float Bend(float f) => Mathf.Sin(Mathf.Pow(f, 0.85f) * Mathf.PI * 2f) * Mathf.Pow(1f - f, 2f);
        private static float Rad(float f) => 0.5f + 2f * Mathf.Pow(Mathf.Clamp01(Mathf.Sin(Mathf.Pow(f, 0.65f) * Mathf.PI)), 1.2f);

        public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[3];
            sLeaser.sprites[0] = TriangleMesh.MakeLongMesh(WirePoints, false, true);
            sLeaser.sprites[1] = TriangleMesh.MakeLongMesh(Segs, true, true);
            sLeaser.sprites[2] = TriangleMesh.MakeLongMesh(Segs, true, true);
            sLeaser.sprites[2].shader = rCam.game.rainWorld.Shaders["KingTusk"];
            AddToContainer(sLeaser, rCam, null);
        }

        public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room != rCam.room)
            {
                sLeaser.CleanSpritesAndRemove();
                return;
            }
            RoomPalette palette = rCam.currentPalette;
            Vector2 tip = Vector2.Lerp(_lastTip, _tip, timeStacker);
            Vector2 dir = ((Vector2)Vector3.Slerp(_lastDir, _dir, timeStacker)).normalized;
            Vector2 perp = Geom.Perp(dir);
            float side = dir.x < 0f ? -1f : 1f;
            Vector2 mid = tip - dir * (60f * TuskScale);
            var tusk = (TriangleMesh)sLeaser.sprites[1];
            var detail = (TriangleMesh)sLeaser.sprites[2];
            Vector2 prev = mid - dir * (35f * TuskScale);
            float prevRad = 0f;
            for (int i = 0; i < Segs; i++)
            {
                float f = i / (Segs - 1f);
                Vector2 pt = mid + dir * (Mathf.Lerp(-30f, 60f, f) * TuskScale) + perp * (Bend(f) * 20f * TuskScale * side);
                Vector2 n = (pt - prev).normalized, w = Geom.Perp(n);
                float step = Vector2.Distance(pt, prev) / 5f, rad = Rad(f);
                tusk.MoveVertice(i * 4, prev - w * ((rad + prevRad) * 0.5f) + n * step - camPos);
                tusk.MoveVertice(i * 4 + 1, prev + w * ((rad + prevRad) * 0.5f) + n * step - camPos);
                if (i == Segs - 1) tusk.MoveVertice(i * 4 + 2, pt + n * step - camPos);
                else
                {
                    tusk.MoveVertice(i * 4 + 2, pt - w * rad - n * step - camPos);
                    tusk.MoveVertice(i * 4 + 3, pt + w * rad - n * step - camPos);
                }
                prevRad = rad;
                prev = pt;
            }
            Color armor = Color.Lerp(Armor, palette.blackColor, palette.darkness);
            for (int i = 0; i < tusk.vertices.Length; i++)
            {
                detail.MoveVertice(i, tusk.vertices[i]);
                float f = i / (tusk.vertices.Length - 1f);
                tusk.verticeColors[i] = Color.Lerp(Color.Lerp(armor, Color.white, f * f), palette.blackColor, palette.darkness);
                detail.verticeColors[i] = Color.Lerp(Color.Lerp(Color.Lerp(HSLColor.Lerp(ColorA, ColorB, f).rgb, palette.blackColor, 0.65f - 0.4f * f), armor, f * f), palette.blackColor, palette.darkness);
            }
            var wire = (TriangleMesh)sLeaser.sprites[0];
            Color wireColor = Color.Lerp(palette.blackColor, new Color(0.5f, 0.5f, 0.5f), 0.25f);
            Vector2 last = Vector2.Lerp(_lastHand, _hand, timeStacker);
            for (int i = 0; i < WirePoints; i++)
            {
                Vector2 pt = i == WirePoints - 1 ? tip - dir * (40f * TuskScale) : Vector2.Lerp(_wire[i, 1], _wire[i, 0], timeStacker);
                Vector2 n = (pt - last).normalized, w = Geom.Perp(n);
                float step = i == WirePoints - 1 ? 0f : Vector2.Distance(pt, last) / 5f;
                wire.MoveVertice(i * 4, last - w + n * step - camPos);
                wire.MoveVertice(i * 4 + 1, last + w + n * step - camPos);
                wire.MoveVertice(i * 4 + 2, pt - w - n * step - camPos);
                wire.MoveVertice(i * 4 + 3, pt + w - n * step - camPos);
                last = pt;
            }
            for (int i = 0; i < wire.verticeColors.Length; i++) wire.verticeColors[i] = wireColor;
        }
    }
}
