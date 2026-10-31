using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Bosses.FpTrial
{
    // 战斗中接管五块卵石房里的弹珠，按 boss.json 的 pearls.rings 排成圈绕本体转，并负责内圈驱赶、齐射与念力追击；停手时交还雨世界。
    internal sealed class FpMarbles
    {
        internal enum Mode { Orbit, Wing, Fly, Return, Seek }

        internal sealed class M
        {
            internal PebblesPearl P;
            internal Mode Mode;
            internal int Ring, Index, T;
            internal Vector2 Slot;
            internal int Recall;
            internal PhysicalObject OrbitObj;
            internal Vector2? Hover;
            internal float Dist;
            internal int Circle;
            internal Vector2 InVel;
            internal Vector2? Rebound;
            internal Color Color = Color.white;
            internal bool Streaking => Mode == Mode.Fly || Mode == Mode.Seek;
        }

        private sealed class Ring { internal float Radius, Spin, Angle; internal readonly List<M> Ms = new List<M>(); }

        private static readonly ConditionalWeakTable<PebblesPearl, M> Controlled = new ConditionalWeakTable<PebblesPearl, M>();
        private static bool _hooked;
        private static FpMarbles _current;

        private readonly FpTrialBoss _boss;
        private readonly Dictionary<string, object> _d;
        private readonly List<Ring> _rings = new List<Ring>();
        private readonly List<M> _all = new List<M>();
        private int _near, _sweep;
        private bool _pushed;

        internal FpMarbles(FpTrialBoss boss, Dictionary<string, object> d)
        {
            Hook();
            _current = this;
            _boss = boss;
            _d = d ?? new Dictionary<string, object>();
        }

        internal int Count => _all.Count;

        private float F(string key, float def) => ContentDb.Float(_d, key, def);
        private Vector2 Center => _boss.Oracle.firstChunk.pos;

        internal void Claim(Oracle o)
        {
            Release();
            foreach (object r in ContentDb.List(_d, "rings"))
            {
                var rd = r as Dictionary<string, object>;
                _rings.Add(new Ring { Radius = ContentDb.Float(rd, "radius", 60f), Spin = ContentDb.Float(rd, "spin", 1f), Angle = FpTrialBoss.Rng.Next(360) });
            }
            if (_rings.Count == 0) _rings.Add(new Ring { Radius = 60f, Spin = 1f });
            var counts = new List<int>();
            foreach (object r in ContentDb.List(_d, "rings")) counts.Add(ContentDb.Int(r as Dictionary<string, object>, "count", 0));
            int ring = 0;
            foreach (PebblesPearl p in o.marbles ?? new List<PebblesPearl>())
            {
                if (p == null || p.slatedForDeletetion || p.room != o.room || !p.NotCarried) continue;
                while (ring < _rings.Count - 1 && ring < counts.Count && _rings[ring].Ms.Count >= counts[ring]) ring++;
                var m = new M { P = p, Ring = ring, OrbitObj = p.orbitObj, Hover = p.hoverPos, Dist = p.orbitDistance, Circle = p.orbitCircle };
                _rings[ring].Ms.Add(m);
                _all.Add(m);
                Controlled.Add(p, m);
            }
            Reindex();
            Log.Info($"fp: claimed {_all.Count} marbles in rings {string.Join("/", _rings.ConvertAll(r => r.Ms.Count.ToString()).ToArray())}");
        }

        internal void Release()
        {
            foreach (M m in _all) Restore(m);
            _all.Clear();
            _rings.Clear();
            _near = _sweep = 0;
        }

        private void Reindex()
        {
            foreach (Ring r in _rings)
                for (int i = 0; i < r.Ms.Count; i++) r.Ms[i].Index = i;
        }

        private static void Restore(M m)
        {
            Controlled.Remove(m.P);
            m.P.orbitObj = m.OrbitObj;
            m.P.hoverPos = m.Hover;
            m.P.orbitDistance = m.Dist;
            m.P.orbitCircle = m.Circle;
        }

        internal void RecallAll()
        {
            foreach (M m in _all)
                if (m.Mode != Mode.Orbit && m.Mode != Mode.Return) ToReturn(m);
        }

        internal void DropHeld()
        {
            foreach (M m in _all)
                if (m.Mode == Mode.Wing || m.Mode == Mode.Seek) ToReturn(m);
        }

        internal List<M> TakeSeekers(int n)
        {
            var r = new List<M>();
            for (int i = _rings.Count - 1; i >= 1 && r.Count < n; i--)
                foreach (M m in _rings[i].Ms)
                {
                    if (r.Count >= n) break;
                    if (m.Mode != Mode.Orbit || m.Recall > 0 || m.P.slatedForDeletetion) continue;
                    m.Mode = Mode.Seek;
                    m.T = 0;
                    m.P.room.AddObject(new Aura(m));
                    m.P.room.AddObject(new Trail(m));
                    r.Add(m);
                }
            return r;
        }

        internal void Release(M m)
        {
            m.P.room.AddObject(new ForceRing(m, 1));
            m.P.room.PlaySound(SoundID.Slugcat_Throw_Spear, m.P.firstChunk.pos, 0.3f, 1.1f + Random.value * 0.2f);
        }

        internal List<M> TakeWing()
        {
            var r = new List<M>();
            for (int i = 1; i < _rings.Count; i++)
                foreach (M m in _rings[i].Ms)
                {
                    if (m.Mode != Mode.Orbit || m.Recall > 0 || m.P.slatedForDeletetion) continue;
                    m.Mode = Mode.Wing;
                    m.T = 0;
                    m.Slot = m.P.firstChunk.pos;
                    r.Add(m);
                }
            return r;
        }

        internal void Fire(M m, Vector2 at, float speed)
        {
            Room room = m.P.room;
            Vector2 pos = m.P.firstChunk.pos, dir = (at - pos).normalized;
            m.Mode = Mode.Fly;
            m.T = 0;
            m.P.firstChunk.vel = dir * speed;
            room.AddObject(new Trail(m));
            room.AddObject(new Explosion.ExplosionLight(pos, 30f, 0.4f, 3, Color.white));
            room.PlaySound(SoundID.Slugcat_Throw_Spear, pos, 0.45f, 1.5f + Random.value * 0.15f);
            room.game.cameras[0].ScreenMovement(pos, -dir * 0.8f, 0.04f);
        }

        internal void Charge(M m, int lead) => m.P.room?.AddObject(new ForceRing(m, lead));

        internal void Update(Player player, float gather)
        {
            List<M> lost = _all.FindAll(m => m.P.slatedForDeletetion || m.P.room != _boss.Oracle.room || !m.P.NotCarried);
            foreach (M m in lost)
            {
                Restore(m);
                _all.Remove(m);
                _rings[m.Ring].Ms.Remove(m);
            }
            if (lost.Count > 0) Reindex();
            Vector2 c = Center;
            int windLen = Mathf.Max(1, FpTrialBoss.Ticks(F("windup", 0.3f))), sweepLen = Mathf.Max(1, FpTrialBoss.Ticks(F("sweepTime", 0.5f)));
            float reach = F("reach", 90f);
            float playerDist = player != null && player.room == _boss.Oracle.room ? Vector2.Distance(player.mainBodyChunk.pos, c) : float.MaxValue;
            if (gather >= 1f && _sweep == 0)
            {
                _near = playerDist < reach ? _near + 1 : 0;
                if (_near >= FpTrialBoss.Ticks(F("dwell", 0.5f))) { _near = 0; _sweep = 1; _pushed = false; }
            }
            float bulge = 0f, extra = 0f, r0 = _rings.Count > 0 ? _rings[0].Radius : 0f;
            if (_sweep > 0)
            {
                if (_sweep <= windLen)
                {
                    float k = (float)_sweep / windLen;
                    extra = 2f * F("windupTurn", 15f) * k / windLen;
                    bulge = -WindupPull * k;
                }
                else
                {
                    if (_sweep == windLen + 1) SweepFx();
                    float k = (float)(_sweep - windLen) / sweepLen;
                    extra = F("sweepTurns", 1.25f) * 360f / sweepLen;
                    bulge = -WindupPull * (1f - k) + Mathf.Sin(k * Mathf.PI) * (reach + 30f - r0);
                    if (!_pushed && playerDist < reach + 30f && r0 + bulge >= playerDist - 10f)
                    {
                        _pushed = true;
                        Shove(player, c);
                    }
                }
                if (++_sweep > windLen + sweepLen) _sweep = 0;
            }
            for (int ri = 0; ri < _rings.Count; ri++)
            {
                Ring r = _rings[ri];
                r.Angle += r.Spin + (ri == 0 ? extra * Mathf.Sign(r.Spin == 0f ? 1f : r.Spin) : 0f);
                float rad = r.Radius + (ri == 0 ? bulge : 0f);
                foreach (M m in r.Ms)
                {
                    if (m.Mode != Mode.Orbit) continue;
                    Vector2 target = c + Custom.DegToVec(r.Angle + 360f * m.Index / r.Ms.Count) * rad;
                    bool sweeping = ri == 0 && _sweep > 0;
                    float stiff = Mathf.Lerp(0.02f, sweeping ? 0.9f : 0.35f, gather);
                    if (m.Recall > 0) stiff *= 1f - m.Recall-- / (float)FpTrialBoss.Ticks(F("recall", 0.75f));
                    Drive(m.P, target, stiff, sweeping ? 60f : 25f);
                }
            }
            foreach (M m in _all)
            {
                m.T++;
                switch (m.Mode)
                {
                    case Mode.Wing: Drive(m.P, m.Slot, 0.5f); break;
                    case Mode.Fly: FlyUpdate(m, player); break;
                    case Mode.Return:
                        m.P.firstChunk.vel *= 0.82f;
                        if (m.T >= FpTrialBoss.Ticks(F("slow", 0.3f)))
                        {
                            m.Mode = Mode.Orbit;
                            m.Recall = FpTrialBoss.Ticks(F("recall", 0.75f));
                        }
                        break;
                }
            }
        }

        private static Vector2 Spread(Vector2 dir, float deg) => Quaternion.Euler(0f, 0f, deg) * dir;

        internal static void Drive(PebblesPearl p, Vector2 target, float stiff, float max = 25f)
        {
            BodyChunk ch = p.firstChunk;
            ch.vel = Vector2.Lerp(ch.vel, Vector2.ClampMagnitude((target - ch.pos) * 0.3f, max), stiff);
        }

        private const float WindupPull = 8f;

        private void SweepFx()
        {
            Room room = _boss.Oracle.room;
            room.PlaySound(SoundID.SS_AI_Give_The_Mark_Telekenisis, Center, 0.6f, 1.6f);
            room.AddObject(new ShockWave(Center, F("reach", 90f) + 40f, 0.08f, 8));
        }

        private void Shove(Player p, Vector2 from)
        {
            if (p == null || p.room != _boss.Oracle.room) return;
            Vector2 dir = p.mainBodyChunk.pos - from;
            dir = dir.sqrMagnitude < 1f ? Custom.RNV() : dir.normalized;
            float speed = F("push", 5f);
            TerraBody body = TerraBody.Of(p);
            if (body != null && TerraPlayerState.For(p).DrivenByTerraMovement) body.Push(new Vector2(dir.x, -dir.y) * speed);
            else foreach (BodyChunk ch in p.bodyChunks) ch.vel = dir * (speed * TerraScale.Px * TerraScale.FramesPerTick);
            for (int k = 0; k < 8; k++)
                p.room.AddObject(new Spark(p.mainBodyChunk.pos, Spread(dir, Random.Range(-60f, 60f)) * Random.Range(4f, 10f), Color.white, null, 6, 14));
            p.room.PlaySound(SoundID.SS_AI_Marble_Hit_Floor, p.mainBodyChunk.pos, 1f, 0.8f);
            AutoTest.Runner.Trace($"fp: marble sweep pushed player {dir}");
        }

        private void FlyUpdate(M m, Player p)
        {
            if (m.T > FpTrialBoss.Ticks(F("flight", 2f))) ToReturn(m);
            else if (Strike(m, p)) ToReturn(m);
        }

        internal bool Strike(M m, Player p)
        {
            BodyChunk ch = m.P.firstChunk;
            if (p == null || p.room != m.P.room) return false;
            foreach (BodyChunk pc in p.bodyChunks)
            {
                if (Vector2.Distance(Custom.ClosestPointOnLineSegment(ch.lastPos, ch.pos, pc.pos), pc.pos) > pc.rad + ch.rad + 2f) continue;
                _boss.St.Attack(p, "pearl", ch.pos)?.Apply(p);
                Room room = m.P.room;
                Vector2 dir = ch.vel.normalized;
                for (int k = 0; k < 6; k++)
                    room.AddObject(new Spark(pc.pos, Spread(-dir, Random.Range(-70f, 70f)) * Random.Range(4f, 12f), Color.white, null, 5, 12));
                room.PlaySound(SoundID.Rock_Hit_Creature, pc.pos, 0.9f, 1.2f);
                ch.vel = -dir * 4f + Custom.RNV() * 3f;
                return true;
            }
            return false;
        }

        private static void ToReturn(M m)
        {
            m.Mode = Mode.Return;
            m.T = 0;
        }

        // 撞墙：雨世界在 TerrainImpact 之后才改速度，弹开的速度记下来等 Update 结束再设
        private void Impact(M m, IntVector2 dir)
        {
            Room room = m.P.room;
            Vector2 pos = m.P.firstChunk.pos, n = -dir.ToVector2(), v = m.InVel;
            Vector2 bounce = v - 2f * Vector2.Dot(v, n) * n, away = bounce.normalized;
            m.Rebound = m.Mode == Mode.Fly ? bounce * F("rebound", 0.25f) : bounce;
            Vector2 hit = pos + dir.ToVector2() * m.P.firstChunk.rad;
            for (int k = 0; k < 4; k++)
                room.AddObject(new Spark(hit, Spread(away, Random.Range(-35f, 35f)) * Random.Range(6f, 14f), new Color(1f, 0.95f, 0.8f), null, 3, 7));
            room.PlaySound(SoundID.Spear_Bounce_Off_Wall, pos, Custom.LerpMap(v.magnitude, 8f, 30f, 0.4f, 0.8f), 1.3f + Random.value * 0.3f);
            room.PlaySound(SoundID.SS_AI_Marble_Hit_Floor, pos, 0.7f, 1.2f + Random.value * 0.2f);
            room.game.cameras[0].ScreenMovement(pos, dir.ToVector2(), 0.03f);
            if (m.Mode == Mode.Fly) ToReturn(m);
        }

        private static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            // 接管中跳过雨世界的环绕牵引与高速阻尼（它们只在 oracle 非空时生效）
            On.PebblesPearl.Update += (orig, self, eu) =>
            {
                if (!Controlled.TryGetValue(self, out M m)) { orig(self, eu); return; }
                Oracle o = self.oracle;
                self.oracle = null;
                m.InVel = self.firstChunk.vel;
                try { orig(self, eu); }
                finally
                {
                    self.oracle = o;
                    self.abstractPhysicalObject.destroyOnAbstraction = o != null;
                }
                if (m.Rebound.HasValue)
                {
                    self.firstChunk.vel = m.Rebound.Value;
                    m.Rebound = null;
                }
            };
            On.PebblesPearl.TerrainImpact += (orig, self, chunk, direction, speed, firstContact) =>
            {
                orig(self, chunk, direction, speed, firstContact);
                if (Controlled.TryGetValue(self, out M m) && m.Streaking && _current != null) _current.Impact(m, direction);
            };
            On.DataPearl.DrawSprites += (orig, self, sLeaser, rCam, timeStacker, camPos) =>
            {
                orig(self, sLeaser, rCam, timeStacker, camPos);
                if (!(self is PebblesPearl p) || !Controlled.TryGetValue(p, out M m) || self.slatedForDeletetion) return;
                float dim = m.Mode == Mode.Return ? 0.6f : m.Recall > 0 ? 0.8f : 1f;
                if (dim >= 1f) m.Color = sLeaser.sprites[0].color;
                for (int i = 0; i < 2; i++)
                {
                    Color col = sLeaser.sprites[i].color;
                    sLeaser.sprites[i].color = new Color(col.r * dim, col.g * dim, col.b * dim, col.a);
                }
            };
        }

        private sealed class Trail : CosmeticSprite
        {
            private const int Len = 3;
            private const float Alpha = 0.25f;
            private readonly M _m;
            private readonly Vector2[] _pts = new Vector2[Len];
            private float _alpha = 1f, _lastAlpha = 1f;

            internal Trail(M m)
            {
                Creatures.MonsterSprites.Bind(this, "fp_trial");
                _m = m;
                pos = lastPos = m.P.firstChunk.pos;
                for (int i = 0; i < Len; i++) _pts[i] = pos;
            }

            public override void Update(bool eu)
            {
                lastPos = pos;
                _lastAlpha = _alpha;
                pos = _m.P.firstChunk.pos;
                for (int i = Len - 1; i > 0; i--) _pts[i] = _pts[i - 1];
                _pts[0] = pos;
                if (!_m.Streaking) _alpha *= 0.75f;
                if (_alpha < 0.03f || _m.P.slatedForDeletetion || _m.P.room != room) Destroy();
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new FSprite[] { TriangleMesh.MakeLongMesh(Len, false, true) };
                AddToContainer(sLeaser, rCam, null);
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                var mesh = (TriangleMesh)sLeaser.sprites[0];
                float a = Mathf.Lerp(_lastAlpha, _alpha, timeStacker) * Alpha, rad = _m.P.firstChunk.rad * 0.45f;
                Color col = Color.Lerp(_m.Color, Color.white, 0.4f);
                Vector2 prev = Vector2.Lerp(lastPos, pos, timeStacker);
                for (int i = 0; i < Len; i++)
                {
                    Vector2 cur = i == 0 ? prev : _pts[i];
                    Vector2 d = i == 0 ? prev - _pts[1] : prev - cur;
                    Vector2 perp = d.sqrMagnitude > 0.01f ? new Vector2(-d.y, d.x).normalized : Vector2.zero;
                    float k0 = Mathf.Max(0, i - 1) / (float)(Len - 1), k1 = i / (float)(Len - 1);
                    mesh.MoveVertice(i * 4, prev - perp * rad * (1f - k0) - camPos);
                    mesh.MoveVertice(i * 4 + 1, prev + perp * rad * (1f - k0) - camPos);
                    mesh.MoveVertice(i * 4 + 2, cur - perp * rad * (1f - k1) - camPos);
                    mesh.MoveVertice(i * 4 + 3, cur + perp * rad * (1f - k1) - camPos);
                    for (int v = 0; v < 4; v++) mesh.verticeColors[i * 4 + v] = new Color(col.r, col.g, col.b, a * (1f - (v < 2 ? k0 : k1)));
                    prev = cur;
                }
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }

            // 画在关卡图之上：中景层会和关卡一起合成墙上的投影，演算室色板下会透出影子
            public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContainer)
            {
                foreach (FSprite sp in sLeaser.sprites) rCam.ReturnFContainer("Foreground").AddChild(sp);
            }
        }

        private sealed class ForceRing : CosmeticSprite
        {
            private const int Spread = 8;
            private const float Thick = 1.2f, Fade = 0.45f, Wide = 20f, Tight = 9f, Burst = 30f;
            private readonly M _m;
            private readonly int _lead;
            private int _t, _free = -1;
            private float _rad = Wide, _lastRad = Wide, _fade, _lastFade;

            internal ForceRing(M m, int lead)
            {
                Creatures.MonsterSprites.Bind(this, "fp_trial");
                _m = m;
                _lead = Mathf.Max(1, lead);
                pos = lastPos = m.P.firstChunk.pos;
            }

            public override void Update(bool eu)
            {
                lastPos = pos;
                _lastRad = _rad;
                _lastFade = _fade;
                _t++;
                if (_free < 0 && _m.Mode == Mode.Wing)
                {
                    pos = _m.P.firstChunk.pos;
                    float k = Mathf.Clamp01((float)_t / _lead);
                    _rad = Mathf.Lerp(Wide, Tight, k);
                    _fade = Fade * k;
                    return;
                }
                if (_free < 0) _free = _t;
                float f = (float)(_t - _free) / Spread;
                _rad = Mathf.Lerp(Tight, Burst, Mathf.Sqrt(Mathf.Clamp01(f)));
                _fade = Fade * (1f - f);
                if (f >= 1f || _m.P.room != room) Destroy();
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new[] { new FSprite("Futile_White") { shader = rCam.room.game.rainWorld.Shaders["VectorCircleFadable"] } };
                AddToContainer(sLeaser, rCam, null);
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                FSprite sp = sLeaser.sprites[0];
                float r = Mathf.Lerp(_lastRad, _rad, timeStacker);
                sp.SetPosition(Vector2.Lerp(lastPos, pos, timeStacker) - camPos);
                sp.scale = r / 8f;
                sp.alpha = Thick / r;
                // VectorCircleFadable：r 为色表序号（0 白），b 为不透明度
                sp.color = new Color(0f, 0f, Mathf.Lerp(_lastFade, _fade, timeStacker));
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }

            public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContainer)
            {
                foreach (FSprite sp in sLeaser.sprites) rCam.ReturnFContainer("Foreground").AddChild(sp);
            }
        }

        private sealed class Aura : CosmeticSprite
        {
            private const float Rad = 11f, Thick = 1f, Fade = 0.25f;
            private readonly M _m;
            private float _fade, _lastFade, _rad = Rad, _lastRad = Rad;

            internal Aura(M m)
            {
                Creatures.MonsterSprites.Bind(this, "fp_trial");
                _m = m;
                pos = lastPos = m.P.firstChunk.pos;
            }

            public override void Update(bool eu)
            {
                lastPos = pos;
                _lastFade = _fade;
                _lastRad = _rad;
                pos = _m.P.firstChunk.pos;
                bool on = _m.Mode == Mode.Seek;
                _fade = on ? Mathf.Lerp(_fade, Fade * (0.7f + 0.3f * Random.value), 0.3f) : _fade * 0.8f;
                _rad = Rad + Random.Range(-1f, 1f);
                if ((!on && _fade < 0.01f) || _m.P.slatedForDeletetion || _m.P.room != room) Destroy();
            }

            public override void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
            {
                sLeaser.sprites = new[] { new FSprite("Futile_White") { shader = rCam.room.game.rainWorld.Shaders["VectorCircleFadable"] } };
                AddToContainer(sLeaser, rCam, null);
            }

            public override void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
            {
                FSprite sp = sLeaser.sprites[0];
                float r = Mathf.Lerp(_lastRad, _rad, timeStacker);
                sp.SetPosition(Vector2.Lerp(lastPos, pos, timeStacker) - camPos);
                sp.scale = r / 8f;
                sp.alpha = Thick / r;
                sp.color = new Color(0f, 0f, Mathf.Lerp(_lastFade, _fade, timeStacker));
                base.DrawSprites(sLeaser, rCam, timeStacker, camPos);
            }

            public override void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContainer)
            {
                foreach (FSprite sp in sLeaser.sprites) rCam.ReturnFContainer("Foreground").AddChild(sp);
            }
        }
    }
}
