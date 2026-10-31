using System.Collections.Generic;
using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Creatures
{
    // 泰拉风格身体：按泰拉 NPC 的方式在细网格上运动的雨世界 Creature；BodyChunk 铺满碰撞箱，外部对 chunk 的改动并入泰拉状态，雨世界伤害不生效。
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
        /// <summary>绕帧中心旋转（弧度，顺时针为正）。</summary>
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
            Sprite = Spec.PickSprite(new System.Random(ac.ID.RandomSeed).Next(10000) / 10000f);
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

        /// <summary>本身体生成另一只泰拉怪时通知，Boss 框架据此记下随从。</summary>
        internal static event System.Action<TerraCreature, AbstractCreature> NpcSpawned;

        internal void PlaySound(int type, int style = 1)
        {
            if (room != null) Audio.TerraSound.Play(type, room, TerraScale.ToRoom(Position, RoomH), style);
        }

        internal void PlaySound(Audio.TerraSoundStyle s)
        {
            if (room != null) Audio.TerraSound.Play(s, room, TerraScale.ToRoom(Position, RoomH));
        }

        /// <summary>改碰撞箱尺寸（chunk 半径随之）；位置不动，由调用方对齐。</summary>
        internal void Resize(int w, int h)
        {
            Width = Mathf.Max(2, w);
            Height = Mathf.Max(2, h);
            float rad = Mathf.Min(Width, Height) * 0.5f * TerraScale.Px;
            foreach (BodyChunk c in bodyChunks) c.rad = rad;
        }

        /// <summary>碰撞箱按底边中点换成 to 的尺寸（放不下返回 false），换外形与行为，血量不变，状态清零后重新索敌。hitKey 为新形态的接触伤害键。</summary>
        internal bool Transform(TerraSpec to, string hitKey)
        {
            int w = Mathf.Max(2, to.Width), h = Mathf.Max(2, to.Height);
            float x = Position.x, y = Position.y, dh = h - Height, dw = w - Width;
            if (dh > 0f)
            {
                float down = Room(x, y, Width, Height, 0f, 1f, dh), up = Room(x, y, Width, Height, 0f, -1f, dh);
                if (up + down < dh) return false;
                y -= Mathf.Min(dh, up);
            }
            else y -= dh;
            if (dw > 0f)
            {
                float right = Room(x, y, Width, h, 1f, 0f, dw), left = Room(x, y, Width, h, -1f, 0f, dw);
                if (left + right < dw) return false;
                float a = Mathf.Min(dw / 2f, Mathf.Min(left, right)), b = a;
                a += Mathf.Min(dw - a - b, left - a);
                x -= a;
            }
            else x -= dw / 2f;
            Spec = to;
            Ai = NpcAi.For(to.AiStyle);
            Sprite = to.Sprite;
            Scale = to.Scale;
            Color = to.Color;
            HitKey = hitKey;
            Resize(w, h);
            Position = new Vector2(x, y);
            System.Array.Clear(AiState, 0, AiState.Length);
            System.Array.Clear(LocalAi, 0, LocalAi.Length);
            Rotation = 0f;
            Frame = 0;
            FrameCounter = 0.0;
            TargetClosest();
            AutoTest.Runner.Trace($"terra {Monsters.Of(this)}: transform to aiStyle {to.AiStyle} at {Position}");
            return true;
        }

        private float Room(float x, float y, int w, int h, float dx, float dy, float max)
        {
            for (float d = 1f; d <= max; d += 1f)
                if (TerraCollision.SolidCollision(_t, new Vector2(x + dx * d, y + dy * d), w, h)) return d - 1f;
            return max;
        }

        internal bool CanHitLine(Vector2 a, Vector2 b)
        {
            Vector2 d = b - a;
            int n = Mathf.CeilToInt(d.magnitude / 8f);
            for (int i = 1; i < n; i++)
            {
                Vector2 p = a + d * ((float)i / n);
                if (_t.Solid(Mathf.FloorToInt(p.x / 16f), Mathf.FloorToInt(p.y / 16f))) return false;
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
            if (_vanish) { Vanish(); return; }
            if (room == null) return;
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
        }

        /// <summary>放进房间后直接摆到碰撞箱左上角 topLeft（泰拉 px），不经 chunk 换算与避让。</summary>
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

        // 外部改动并入泰拉状态；第一次（刚放进房间）以 chunk 0 为碰撞箱中心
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

        /// <summary>别的身体在本 tick 里改了它的 Position（蠕虫的头拖动各节）：显示位置与 chunk 立即跟上。</summary>
        internal void Dragged()
        {
            Shown = Position;
            Place();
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
            Velocity = TerraCollision.TileCollision(_t, Position, Velocity, Width, Height, fall, fall, out bool up, out _, out _);
            if (up) Velocity.y = 0.01f;
            Vector2 step = Wet ? Velocity * 0.5f : Velocity;
            if (Velocity.x != OldVelocity.x) { step.x = Velocity.x; CollideX = true; }
            if (Velocity.y != OldVelocity.y) { step.y = Velocity.y; CollideY = true; }
            Position += step;
        }

        private bool InWater()
        {
            if (room?.water != true) return false;
            float x = (Position.x + Width * 0.5f) * TerraScale.Px, bottom = RoomH - (Position.y + Height) * TerraScale.Px;
            return bottom + 2f < room.FloatWaterLevel(new Vector2(x, bottom));
        }

        /// <summary>最近的活着的玩家（距离减去玩家 aggro），faceTarget 时面朝它。
        /// 玩家的 npcTypeNoAggro 含本类型且 Direction 非 0 时，该玩家距离 +1000、不面朝它；
        /// 已有目标的非 Boss 在玩家 aggro &lt; 0（腐香囊等）且没在用物品时不转向。</summary>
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

        // 玩家与 NPC 碰撞箱相交即受接触伤害（击退方向背离 NPC），npcTypeNoAggro 里的类型除外；伤害取怪数据的 HitKey（缺省 default），≤0 不伤人。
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

        /// <summary>不死亡、不掉落，下个 tick 移除。</summary>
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

        public override void Violence(BodyChunk source, Vector2? directionAndMomentum, BodyChunk hitChunk, PhysicalObject.Appendage.Pos hitAppendage, DamageType type, float damage, float stunBonus) { }

        public override void Die()
        {
            bool was = dead;
            base.Die();
            if (was) return;
            _vanish = true;
            if (room != null) Ai.OnDeath(this);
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
