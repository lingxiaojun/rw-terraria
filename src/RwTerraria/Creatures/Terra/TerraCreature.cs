using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 泰拉风格身体：按泰拉 NPC 的方式在细网格上运动的雨世界 Creature，外部对 chunk 的改动并入泰拉状态。
    internal sealed class TerraCreature : Creature
    {
        internal TerraSpec Spec { get; private set; }
        internal NpcAi Ai { get; private set; }
        internal string Sprite { get; private set; }
        internal string HitKey = "hit";
        internal int Width { get; private set; }
        internal int Height { get; private set; }
        internal float Scale;
        internal bool Hidden;
        /// <summary>0 不透明，255 透明，初值为 body.alpha。</summary>
        internal int Alpha;
        internal float Rotation;
        internal Vector2 Position, Velocity, OldVelocity, OldPosition;
        internal readonly float[] AiState = new float[4], LocalAi = new float[4];
        internal int Direction = 1, DirectionY = 1, SpriteDirection = -1, AiAction, Frame;
        internal double FrameCounter;
        internal bool CollideX, CollideY, Wet;
        internal bool JustHit;
        internal float Gravity = 0.3f, MaxFall = 10f;
        internal Player Target;
        internal Color32 Color;
        internal Vector2 LastShown, Shown;

        private const float SlugcatMass = 0.7f, SlugcatArea = 20f * 42f;

        private TerraTiles _t;
        private Room _room;
        private float _acc;
        private bool _synced, _vanish, _spawned, _snap;
        private Vector2[] _placed, _lastPlaced;
        private Vector2 _writtenVel;

        internal TerraCreature(AbstractCreature ac, World world) : base(ac, world)
        {
            Spec = MonsterDefs.Of(ac)?.Body?.Terra ?? new TerraSpec { Width = 16, Height = 16 };
            Ai = NpcAi.For(Spec.AiStyle);
            Width = Mathf.Max(2, Spec.Width);
            Height = Mathf.Max(2, Spec.Height);
            Scale = Spec.Scale;
            Alpha = Spec.Alpha;
            Color = Spec.Color;
            Sprite = Spec.Sprite;
            bool wide = Width >= Height;
            int n = Mathf.Max(1, Mathf.CeilToInt(wide ? (float)Width / Height : (float)Height / Width));
            float rad = (wide ? Height : Width) * 0.5f * TerraScale.Px;
            float mass = SlugcatMass * Width * Height / SlugcatArea;
            bodyChunks = new BodyChunk[n];
            for (int i = 0; i < n; i++)
            {
                bodyChunks[i] = new BodyChunk(this, i, Vector2.zero, rad, mass / n) { collideWithTerrain = false, collideWithObjects = false, collideWithSlopes = false };
            }
            bodyChunkConnections = new PhysicalObject.BodyChunkConnection[0];
            _placed = new Vector2[n];
            _lastPlaced = new Vector2[n];
            gravity = 0f;
            airFriction = 1f;
            waterFriction = 1f;
            buoyancy = 0f;
            bounce = 0f;
            surfaceFriction = 0f;
            collisionLayer = 1;
            GoThroughFloors = true;
        }

        internal Dictionary<string, object> AiData => ContentDb.Obj(MonsterDefs.Of(this)?.Raw, "ai") ?? new Dictionary<string, object>();

        internal Vector2 Center => Position + new Vector2(Width * 0.5f, Height * 0.5f);
        internal Rect Hitbox => new Rect(Position.x, Position.y, Width, Height);
        internal TerraTiles Tiles => _t;
        internal float RoomH => _t.HeightPx * TerraScale.Px;

        internal int Life => CreatureHealth.For(this).Life;
        internal int LifeMax => CreatureHealth.For(this).LifeMax;

        internal static event System.Action<TerraCreature, AbstractCreature> NpcSpawned;
        internal int Age;

        internal void PlaySound(int type, int style = 1)
        {
            if (room != null) Audio.TerraSound.Play(type, room, TerraScale.ToRoom(Position, RoomH), style);
        }

        internal void PlaySound(Audio.TerraSoundStyle s)
        {
            if (room != null) Audio.TerraSound.Play(s, room, TerraScale.ToRoom(Position, RoomH));
        }

        internal void Resize(int w, int h)
        {
            Width = Mathf.Max(2, w);
            Height = Mathf.Max(2, h);
            float rad = Mathf.Min(Width, Height) * 0.5f * TerraScale.Px;
            foreach (BodyChunk c in bodyChunks) c.rad = rad;
        }

        internal bool CanHitLine(Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            int n = Mathf.CeilToInt(d.magnitude / 8f);
            for (int i = 1; i < n; i++)
            {
                Vector2 p = a + d * ((float)i / n);
                if (_t.Solid(Mathf.FloorToInt(p.x / TerraTiles.Tile), Mathf.FloorToInt(p.y / TerraTiles.Tile))) return false;
            }
            return true;
        }

        internal TerraCreature SpawnNpc(string monster, Vector2 topLeft)
        {
            AbstractCreature ac = Monsters.Create(monster, room.world, room.GetWorldCoordinate(TerraScale.ToRoom(topLeft, RoomH)), room.game.GetNewID());
            if (ac == null) return null;
            room.abstractRoom.AddEntity(ac);
            ac.RealizeInRoom();
            if (!(ac.realizedCreature is TerraCreature t)) return null;
            t.PlaceAt(topLeft);
            NpcSpawned?.Invoke(this, ac);
            return t;
        }

        public override void InitiateGraphicsModule()
        {
            if (graphicsModule == null) graphicsModule = new TerraCreatureGraphics(this);
        }

        public override void Update(bool eu)
        {
            // 联机时别人掌管的副本由掌管者删除，本机只停在原地等
            if (_vanish) { if (Online.OnlineModule.IsMine(abstractPhysicalObject)) Vanish(); return; }
            if (room == null) return;
            Age++;
            if (_room != room)
            {
                _room = room;
                _t = new TerraTiles(FineGrid.For(room));
                _synced = false;
            }
            Adopt();
            LastShown = _snap ? Position : Shown;
            // 联机时 AI 只在控制者那边跑，别处的副本跟随同步来的位置与外观，只结算对本机玩家的接触伤害
            if (!dead && !Online.OnlineModule.IsMine(abstractPhysicalObject))
                for (_acc += TerraScale.FramesPerTick; _acc >= 1f; _acc -= 1f) Contact();
            else if (!dead)
                for (_acc += TerraScale.FramesPerTick; _acc >= 1f; _acc -= 1f)
                {
                    TerraFrame();
                    if (_vanish || slatedForDeletetion) break;
                }
            Shown = Position;
            Place();
            base.Update(eu);
            if (slatedForDeletetion) return;
            float k = TerraScale.Px * TerraScale.FramesPerTick;
            _writtenVel = new Vector2(Velocity.x * k, -Velocity.y * k);
            for (int i = 0; i < bodyChunks.Length; i++)
            {
                bodyChunks[i].lastPos = _lastPlaced[i];
                bodyChunks[i].pos = _placed[i];
                bodyChunks[i].vel = _writtenVel;
            }
            if (!dead && Online.OnlineModule.IsMine(abstractPhysicalObject)) CreatureFights.Touched(this);
        }

        internal void PlaceAt(Vector2 topLeft)
        {
            if (room == null) return;
            _room = room;
            _t = new TerraTiles(FineGrid.For(room));
            _synced = _snap = true;
            Position = topLeft;
            Velocity = Vector2.zero;
            LastShown = Shown = Position;
            Place();
            if (_spawned) return;
            _spawned = true;
            Ai.OnSpawn(this);
        }

        internal void Shift(float dx)
        {
            float t = dx / TerraScale.Px;
            Position.x += t;
            OldPosition.x += t;
            Shown.x += t;
            LastShown.x += t;
            for (int i = 0; i < _placed.Length; i++)
            {
                _placed[i].x += dx;
                _lastPlaced[i].x += dx;
            }
        }

        private void Adopt()
        {
            BodyChunk c0 = bodyChunks[0];
            float k = TerraScale.Px * TerraScale.FramesPerTick;
            if (!_synced)
            {
                _synced = _snap = true;
                Vector2 c = TerraScale.ToTerra(c0.pos, RoomH);
                Position = FreeSpot(c - new Vector2(Width * 0.5f, Height * 0.5f));
                Velocity = Vector2.zero;
                if (!_spawned)
                {
                    _spawned = true;
                    Ai.OnSpawn(this);
                }
                return;
            }
            if (c0.pos != _placed[0])
            {
                Vector2 d = c0.pos - _placed[0];
                Position += new Vector2(d.x, -d.y) / TerraScale.Px;
                _snap = true;
            }
            if (c0.vel != _writtenVel) Velocity = new Vector2(c0.vel.x, -c0.vel.y) / k;
        }

        private void Place()
        {
            int n = bodyChunks.Length;
            bool wide = Width >= Height;
            float r = (wide ? Height : Width) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                float f = n == 1 ? 0.5f : (float)i / (n - 1);
                Vector2 t = wide
                    ? new Vector2(Position.x + r + (Width - 2f * r) * f, Position.y + Height * 0.5f)
                    : new Vector2(Position.x + Width * 0.5f, Position.y + r + (Height - 2f * r) * f);
                Vector2 at = TerraScale.ToRoom(t, RoomH);
                _lastPlaced[i] = _snap ? at : _placed[i];
                _placed[i] = at;
                bodyChunks[i].pos = _placed[i];
                bodyChunks[i].vel = Vector2.zero;
            }
            _snap = false;
        }

        private void TerraFrame()
        {
            Wet = InWater();
            Gravity = Wet ? 0.2f : 0.3f;
            MaxFall = Wet ? 7f : 10f;
            if (stun <= 0) Ai.AI(this);
            else if (Velocity.y == 0f) Velocity.x *= 0.8f;
            JustHit = false;
            if (!Spec.NoGravity)
            {
                Velocity.y += Gravity;
                if (Velocity.y > MaxFall) Velocity.y = MaxFall;
            }
            if (Velocity.x < 0.005f && Velocity.x > -0.005f) Velocity.x = 0f;
            Move();
            Ai.FindFrame(this);
            Contact();
            if (Position.y > _t.HeightPx + 64f && !Ai.FellOut(this))
            {
                Die();
                _vanish = true;
            }
        }

        private void Move()
        {
            OldVelocity = Velocity;
            OldPosition = Position;
            CollideX = CollideY = false;
            if (Spec.NoTileCollide)
            {
                Position += Velocity;
                return;
            }
            bool fall = Ai.FallThroughPlatforms(this);
            Velocity = TerraCollision.WalkDownSlope(_t, Position, Velocity, Width, Height, Gravity);
            OldVelocity = Velocity;
            Velocity = TerraCollision.TileCollision(_t, Position, Velocity, Width, Height, fall, fall, out bool up, out _, out _);
            if (up) Velocity.y = 0.01f;
            Vector2 step = Wet ? Velocity * 0.5f : Velocity;
            if (Velocity.x != OldVelocity.x) { step.x = Velocity.x; CollideX = true; }
            if (Velocity.y != OldVelocity.y) { step.y = Velocity.y; CollideY = true; }
            Position += step;
            if (fall) _stairFall = true;
            Vector4 s = TerraCollision.SlopeCollision(_t, Position, Velocity, Width, Height, _stairFall, out _, out bool stairFall);
            if (stairFall) _stairFall = true;
            else if (!fall) _stairFall = false;
            Position = new Vector2(s.x, s.y);
            Velocity = new Vector2(s.z, s.w);
        }

        private bool _stairFall;

        private bool InWater()
        {
            if (room?.water != true) return false;
            float x = (Position.x + Width * 0.5f) * TerraScale.Px, bottom = RoomH - (Position.y + Height) * TerraScale.Px;
            return bottom + 2f < room.FloatWaterLevel(new Vector2(x, bottom));
        }

        /// <summary>含 npcTypeNoAggro 与 aggro &lt; 0（腐香囊等）的特例。</summary>
        internal void TargetClosest(bool faceTarget = true)
        {
            bool hadTarget = Target != null;
            Target = null;
            float best = float.MaxValue;
            foreach (Player p in TerraPlayers.All(room.game))
            {
                if (p.room != room || p.dead || PlayerHealth.For(p).Dead) continue;
                float d = (PlayerSys.PlayerBody.For(p).Center - Center).magnitude - PlayerStats.Of(p).Num("aggro");
                if (NoAggro(p) && Direction != 0) d += 1000f;
                if (d < best) { best = d; Target = p; }
            }
            if (Target == null || !faceTarget || (NoAggro(Target) && Direction != 0)) return;
            if (hadTarget && ItemUser.For(Target).ItemAnimation == 0 && PlayerStats.Of(Target).Num("aggro") < 0f && !Bosses.BossDirector.IsBody(this)) return;
            Vector2 tc = PlayerSys.PlayerBody.For(Target).Center;
            Direction = tc.x < Center.x ? -1 : 1;
            DirectionY = tc.y < Center.y ? -1 : 1;
        }

        internal bool NoAggro(Player p) => PlayerStats.Of(p).NpcTypeNoAggro.Contains(Spec.Npc);

        private void Contact()
        {
            if (stun > 0) return;
            CreatureHealth h = CreatureHealth.For(this);
            if (dead || h.Dead || h.Damage == null || !(h.Damage.TryGetValue(HitKey, out int raw) || h.Damage.TryGetValue("default", out raw)) || raw <= 0) return;
            Rect box = Hitbox;
            foreach (AbstractCreature pa in room.game.Players)
            {
                if (!(pa.realizedCreature is Player p) || p.room != room || p.dead || NoAggro(p)) continue;
                ItemUser u = ItemUser.For(p);
                if (!box.Overlaps(u.Hitbox)) continue;
                CreatureAttack a = CreatureAttack.Of(this, HitKey, p);
                a.Dir = Center.x < u.Center.x ? 1 : -1;
                a.Apply(p);
            }
            // 史莱姆只伤玩家，不伤雨世界生物
            if (!(Ai is Ai001Slime)) CreatureFights.Contact(this, box, raw, HitKey);
        }

        internal Vector2 FreeSpot(Vector2 pos)
        {
            if (!TerraCollision.SolidCollision(_t, pos, Width, Height)) return pos;
            for (int r = 4; r <= 64; r += 4)
                for (int a = 0; a < 16; a++)
                {
                    Vector2 p = pos + new Vector2(Mathf.Cos(a * Mathf.PI / 8f), Mathf.Sin(a * Mathf.PI / 8f)) * r;
                    if (!TerraCollision.SolidCollision(_t, p, Width, Height)) return p;
                }
            return pos;
        }

        internal void Despawn()
        {
            Hidden = true;
            _vanish = true;
        }

        public override void Stun(int ticks)
        {
            if (ticks > stun)
            {
                Velocity = Vector2.zero;
                foreach (BodyChunk chunk in bodyChunks) chunk.vel = Vector2.zero;
                _writtenVel = Vector2.zero;
            }
            base.Stun(ticks);
        }

        public override void Violence(BodyChunk source, Vector2? directionAndMomentum, BodyChunk hitChunk, PhysicalObject.Appendage.Pos hitAppendage, DamageType type, float damage, float stunBonus)
        {
            if (type == DamageType.Explosion && PlayerHooks.Blasting) PlayerHooks.BlastCreature(this, hitChunk);
            else CreatureFights.TerraHit(this, source, damage);
        }

        public override void Die()
        {
            bool was = dead;
            base.Die();
            if (was || !dead) return;
            _vanish = true;
            if (room != null && Online.OnlineModule.IsMine(abstractPhysicalObject)) Ai.OnDeath(this);
        }

        private void Vanish()
        {
            AbstractCreature ac = abstractCreature;
            Destroy();
            ac.Room?.RemoveEntity(ac);
            ac.Destroy();
        }
    }
}
