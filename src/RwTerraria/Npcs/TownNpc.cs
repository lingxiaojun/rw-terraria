using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Npcs
{
    /// <summary>
    /// 泰拉 18×40 碰撞箱在细网格上走：站一会、走一会、遇墙或落差掉头、离家太远往回走；被雨世界生物碰到按其伤害受伤。
    /// 位置为碰撞箱左上角泰拉 px（房间左上原点，y 向下）。
    /// </summary>
    internal sealed class TownNpc : UpdatableAndDeletable, IDrawable
    {
        internal const int W = 18, H = 40;
        private const float Gravity = 0.3f, MaxFall = 10f, HomelessRange = 12 * 16f;
        private const int HurtImmune = 30;

        internal readonly NpcWorld World;
        internal readonly Resident R;
        internal readonly NpcDef Def;
        internal Vector2 Pos, Vel;
        internal int Dir = 1, Life, LifeMax, Immune;
        /// <summary>正在和玩家对话（面朝 TalkX，站着不走）。</summary>
        internal bool Talking;
        internal float TalkX;

        private int _ai0, _frame, _flee;
        private float _ai1, _localAi3, _frameCounter, _acc, _lastX, _stuck, _homeX, _lo, _hi, _stepSpeed = 1f, _gfxOffY;
        private bool _grounded;
        private Items.PlacedObject _door;
        private Vector2 _doorAt;
        private Vector2 _feetRoom, _lastFeetRoom;
        private readonly System.Random _rng;

        internal TownNpc(NpcWorld world, Resident r, NpcDef def, Room room)
        {
            World = world;
            R = r;
            Def = def;
            this.room = room;
            _rng = new System.Random(r.Id.GetHashCode() ^ Time.frameCount);
            LifeMax = def.Life;
            Life = r.Life > 0 ? Mathf.Min(r.Life, LifeMax) : LifeMax;
            Vector2 feet = r.X >= 0f ? new Vector2(r.X, r.Y) : SpawnFeet(room);
            Pos = new Vector2(feet.x - W / 2f, feet.y - H);
            Rebound();
            Dir = _rng.Next(2) == 0 ? -1 : 1;
            _ai1 = _rng.Next(60, 300);
            _lastX = Pos.x;
            _feetRoom = _lastFeetRoom = FeetRoom;
        }

        private FineGrid Grid => FineGrid.For(room);
        private float RoomH => Grid.Height * 10f;
        internal float CenterX => Pos.x + W / 2f;

        /// <summary>脚底中点的房间坐标（y 向上）。</summary>
        internal Vector2 FeetRoom => new Vector2(CenterX * TerraScale.Px, RoomH - (Pos.y + H) * TerraScale.Px);

        /// <summary>重算活动范围：有家时为家所在房间的地面，否则在出生点附近。</summary>
        internal void Rebound()
        {
            if (!R.Homeless)
            {
                _homeX = R.HomeX * 16f + 8f;
                if (Housing.StillHome(Grid, R.HomeX, R.HomeY, R.Id, World.Occupants(room.abstractRoom.name, R.Id)))
                {
                    Housing.WalkSpan(Housing.BestX, Housing.BestY, out int l, out int rt);
                    _lo = l * 16f + W / 2f;
                    _hi = rt * 16f + 16f - W / 2f;
                    return;
                }
                _lo = _homeX - 4 * 16f;
                _hi = _homeX + 4 * 16f;
                return;
            }
            _homeX = CenterX;
            _lo = _homeX - HomelessRange;
            _hi = _homeX + HomelessRange;
        }

        internal void Store()
        {
            R.X = CenterX;
            R.Y = Pos.y + H;
            R.Life = Life;
        }

        private Vector2 SpawnFeet(Room room)
        {
            if (!R.Homeless) return new Vector2(R.HomeX * 16f + 8f, R.HomeY * 16f);
            FineGrid g = FineGrid.For(room);
            Vector2Int near = new Vector2Int(g.Width / 2, g.Height / 2);
            foreach (ShortcutData s in room.shortcuts)
                if (s.shortCutType == ShortcutData.Type.RoomExit && room.WhichRoomDoesThisExitLeadTo(s.DestTile)?.name == NpcWorld.GuideShelter)
                {
                    near = new Vector2Int(s.StartTile.x * 2 + 1, g.Height - 1 - s.StartTile.y * 2);
                    break;
                }
            var t = new TerraTiles(g);
            float best = float.MaxValue;
            Vector2 at = new Vector2(near.x * 16f + 8f, near.y * 16f);
            for (int i = 2; i < g.Width - 2; i++)
                for (int j = 4; j < g.Height - 1; j++)
                {
                    if (!(t.Solid(i, j) || t.Platform(i, j)) || !(t.Solid(i + 1, j) || t.Platform(i + 1, j))) continue;
                    bool clear = true;
                    for (int k = 1; k <= 3 && clear; k++) clear = !t.Solid(i, j - k) && !t.Solid(i + 1, j - k);
                    if (!clear || g.IsProtectedTile(i, g.Height - j)) continue;
                    float d = Mathf.Abs(Mathf.Abs(i - near.x) - 6f) * 2f + Mathf.Abs(j - near.y);
                    if (d < best) { best = d; at = new Vector2((i + 1) * 16f, j * 16f); }
                }
            return at;
        }

        public override void Update(bool eu)
        {
            base.Update(eu);
            if (room == null || slatedForDeletetion) return;
            _lastFeetRoom = _feetRoom;
            for (_acc += TerraScale.FramesPerTick; _acc >= 1f; _acc -= 1f)
            {
                Frame();
                if (slatedForDeletetion) return;
            }
            _feetRoom = FeetRoom;
        }

        private void Frame()
        {
            if (Immune > 0) Immune--;
            Ai();
            Physics();
            Animate();
            if (Immune == 0) Contact();
            if (Pos.y > Grid.Height * 16f + 64f)
            {
                Vector2 f = R.Homeless ? new Vector2(_homeX, -1f) : new Vector2(R.HomeX * 16f + 8f, R.HomeY * 16f);
                if (f.y < 0f) f = SpawnFeet(room);
                Pos = new Vector2(f.x - W / 2f, f.y - H);
                Vel = Vector2.zero;
            }
        }


        private void Ai()
        {
            int talkDir = 0;
            if (Talking)
            {
                _ai0 = 0;
                _ai1 = 300;
                _localAi3 = 100;
                talkDir = TalkX >= CenterX ? 1 : -1;
            }
            if (_flee > 0) _flee--;
            if (_ai0 == 0)
            {
                if (Vel.x > 0.1f) Vel.x -= 0.1f;
                else if (Vel.x < -0.1f) Vel.x += 0.1f;
                else Vel.x = 0f;
                if (talkDir != 0) Dir = talkDir;
                if (_ai1 > 0f) _ai1--;
                if (_localAi3 > 0f) _localAi3--;
                if (_ai1 <= 0f && talkDir == 0 && _grounded)
                {
                    if (Safe(Dir)) { _ai0 = 1; _ai1 = 200 + _rng.Next(300); _stuck = 0; }
                    else { Dir = -Dir; _ai1 = 60 + _rng.Next(120); }
                }
                if (talkDir == 0)
                {
                    if (CenterX < _lo) Dir = 1;
                    else if (CenterX > _hi) Dir = -1;
                    else if (_localAi3 <= 0f && _rng.Next(80) == 0) { Dir = -Dir; _localAi3 = 200; }
                }
            }
            else
            {
                float max = _flee > 0 ? 2f : 1f;
                if (Mathf.Abs(Vel.x) > max) Vel.x *= 0.8f;
                else Vel.x = Mathf.Clamp(Vel.x + 0.07f * Dir, -max, max);
                _ai1--;
                if (_ai1 <= 0f)
                {
                    _ai0 = 0;
                    _ai1 = 300 + _rng.Next(300) + _rng.Next(900);
                    _localAi3 = 60;
                }
                else if (_grounded && !Safe(Dir))
                {
                    _ai0 = 0;
                    _ai1 = 50 + _rng.Next(50);
                    Vel.x = 0f;
                }
            }
            if (_door != null && Mathf.Abs(CenterX - (_door.X + _door.W * 0.5f) * 16f) > 2.5f * 16f)
            {
                if (_door.Tile == 11 && FurnitureGrid.TryGet(Grid, out FurnitureGrid f) && f.Objects.Contains(_door) && f.ToggleDoor(_door, 0))
                    Audio.TerraSound.Play(Audio.TerraSoundID.DoorClosed, room, TerraScale.ToRoom(_doorAt, RoomH));
                _door = null;
            }
        }

        /// <summary>前方一步：仍在活动范围内、脚下有地（最多下一格）、身前没有墙（一格台阶可上，关着的门推开）。</summary>
        private bool Safe(int dir)
        {
            float nx = CenterX + dir * 10f;
            if (nx < _lo - 1f && dir < 0) return false;
            if (nx > _hi + 1f && dir > 0) return false;
            var t = new TerraTiles(Grid);
            int i = Mathf.FloorToInt((CenterX + dir * (W / 2f + 4f)) / 16f);
            int foot = Mathf.FloorToInt((Pos.y + H - 1f) / 16f);
            bool ground = false;
            for (int j = foot + 1; j <= foot + 2 && !ground; j++) ground = t.Solid(i, j) || t.Platform(i, j);
            if (!ground) return false;
            for (int j = foot - 2; j <= foot; j++)
            {
                if (!t.Solid(i, j)) continue;
                Items.PlacedObject o = Stations.At(room, i, j);
                if (o != null && o.Tile == 10)
                {
                    if (FurnitureGrid.TryGet(Grid, out FurnitureGrid f) && f.ToggleDoor(o, dir))
                    {
                        _door = o;
                        _doorAt = new Vector2(i * 16f, o.Y * 16f);
                        Audio.TerraSound.Play(Audio.TerraSoundID.DoorOpen, room, TerraScale.ToRoom(_doorAt, RoomH));
                    }
                    return true;
                }
                if (j == foot && !t.Solid(i, foot - 1) && !t.Solid(i, foot - 2) && !t.Solid(i, foot - 3)) continue;
                return false;
            }
            return true;
        }

        private void Physics()
        {
            var t = new TerraTiles(Grid);
            Vel.y = Mathf.Min(Vel.y + Gravity, MaxFall);
            if (_grounded && Vel.x != 0f) TerraCollision.StepUp(t, ref Pos, Vel, W, H, ref _stepSpeed, ref _gfxOffY, false);
            Vector2 move = TerraCollision.TileCollision(t, Pos, Vel, W, H, false, false, out bool up, out float? floorY, out float? wallX);
            Pos += move;
            _grounded = floorY.HasValue;
            if (_grounded || up) Vel.y = 0f;
            if (wallX.HasValue) Vel.x = 0f;
            _gfxOffY *= 0.8f;
            if (_ai0 == 1 && Mathf.Abs(Pos.x - _lastX) < 0.001f && ++_stuck >= 30) { Dir = -Dir; _stuck = 0; }
            _lastX = Pos.x;
        }

        private void Animate()
        {
            int walkEnd = Def.Frames - Def.Extra;
            if (!_grounded) { _frame = 1; return; }
            if (Vel.x == 0f) { _frame = 0; _frameCounter = 0f; return; }
            _frameCounter += Mathf.Abs(Vel.x) * 2f + 1f;
            if (_frame < 2) _frame = 2;
            if (_frameCounter > 6f) { _frameCounter = 0f; _frame++; }
            if (_frame >= walkEnd) _frame = 2;
        }


        private void Contact()
        {
            var box = new Rect(Pos.x, Pos.y, W, H);
            foreach (AbstractCreature ac in room.abstractRoom.creatures)
            {
                if (!(ac.realizedCreature is Creature c) || c is Player || c.dead || c.room != room) continue;
                if (CreatureHealth.IsCritter(c) || CreatureHealth.For(c).Damage == null) continue;
                foreach (BodyChunk ch in c.bodyChunks)
                {
                    Vector2 p = TerraScale.ToTerra(ch.pos, RoomH);
                    float r = ch.rad / TerraScale.Px;
                    float dx = Mathf.Max(box.xMin - p.x, 0f, p.x - box.xMax), dy = Mathf.Max(box.yMin - p.y, 0f, p.y - box.yMax);
                    if (dx * dx + dy * dy > r * r) continue;
                    Hurt(DamageTable.ForCreature(c, AttackKey(c)), p.x < CenterX ? 1 : -1, Creatures.Monsters.Of(c));
                    return;
                }
            }
        }

        private static string AttackKey(Creature c)
        {
            var d = CreatureHealth.For(c).Damage;
            foreach (string k in new[] { "grab", "shock", "hit" }) if (d.ContainsKey(k)) return k;
            return "default";
        }

        /// <summary>伤害减半防御，至少 1；击退并逃跑一会。返回实际伤害。</summary>
        internal int Hurt(int damage, int hitDir, string source)
        {
            if (Immune > 0 || slatedForDeletetion) return 0;
            int dealt = Mathf.Max(1, damage - Def.Defense / 2);
            Life -= dealt;
            Immune = HurtImmune;
            Vel = new Vector2(hitDir * 3f, -3f);
            Dir = hitDir;
            _ai0 = 1;
            _ai1 = 200;
            _flee = 180;
            room.AddObject(new DamageNumber(FeetRoom + new Vector2(0f, H * TerraScale.Px), dealt, false));
            VanillaDataSys.VanillaNpc vn = VanillaDataSys.VanillaNpc.Get(Def.Npc);
            Vector2 at = TerraScale.ToRoom(Pos, RoomH);
            Audio.TerraSound.Play(vn?.HitSound, room, at);
            Log.Info($"npc {R.Id} hurt by {source}: {dealt}, life {Life}/{LifeMax}");
            if (Life <= 0)
            {
                Audio.TerraSound.Play(vn?.DeathSound, room, at);
                Life = 0;
                World.Died(R);
                Destroy();
            }
            return dealt;
        }


        /// <summary>当前帧的贴图矩形（泰拉 px，房间左上原点）：贴图底边在脚下 4px。</summary>
        internal Rect FrameRect
        {
            get
            {
                Vector2 size = Textures.Size(Def.Sprite);
                float fh = size.y / Mathf.Max(1, Def.Frames);
                return new Rect(CenterX - size.x / 2f, Pos.y + H + 4f - fh, size.x, fh);
            }
        }

        public void InitiateSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
        {
            sLeaser.sprites = new FSprite[3];
            sLeaser.sprites[0] = new FSprite("pixel") { anchorX = 0.5f, anchorY = 0f };
            sLeaser.sprites[1] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f, isVisible = false };
            sLeaser.sprites[2] = new FSprite("pixel") { anchorX = 0f, anchorY = 0f, isVisible = false };
            AddToContainer(sLeaser, rCam, null);
        }

        public void AddToContainer(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, FContainer newContatiner)
        {
            FContainer c = newContatiner ?? rCam.ReturnFContainer("Midground");
            sLeaser.sprites[0].RemoveFromContainer();
            c.AddChild(sLeaser.sprites[0]);
            FContainer hud = rCam.ReturnFContainer("HUD");
            for (int i = 2; i >= 1; i--) hud.AddChildAtIndex(sLeaser.sprites[i], 0);
        }

        public void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room != rCam.room) { sLeaser.CleanSpritesAndRemove(); return; }
            Vector2 feet = Vector2.Lerp(_lastFeetRoom, _feetRoom, timeStacker) - camPos;
            Vector2 size = Textures.Size(Def.Sprite);
            int fh = Mathf.RoundToInt(size.y / Mathf.Max(1, Def.Frames));
            string el = Textures.Element(Def.Sprite, new RectInt(0, fh * _frame, (int)size.x, fh));
            FSprite s = sLeaser.sprites[0];
            if (el != null) s.element = Futile.atlasManager.GetElementWithName(el);
            s.SetPosition(new Vector2(Mathf.Round(feet.x), Mathf.Round(feet.y - 4f * TerraScale.Px)));
            s.scaleX = (Dir == 1 ? -1f : 1f) * TerraScale.Px;
            s.scaleY = TerraScale.Px;
            Vector2 c = _feetRoom + new Vector2(0f, 12f);
            s.color = TerraLight.Tint(room, rCam, c);
            s.alpha = Immune > 0 && Immune % 8 < 4 ? 0.6f : 1f;
            DrawLifeBar(sLeaser, TerraScale.ToScreen(rCam, feet));
        }

        private void DrawLifeBar(RoomCamera.SpriteLeaser sLeaser, Vector2 feet)
        {
            FSprite back = sLeaser.sprites[1], fill = sLeaser.sprites[2];
            if (Life >= LifeMax) { back.isVisible = fill.isVisible = false; return; }
            string b = Textures.Element("Images/HealthBar2");
            Vector2 size = Textures.Size("Images/HealthBar1");
            float frac = Mathf.Clamp01((float)Life / LifeMax);
            int w = Mathf.Clamp((int)(36 * frac), 3, 36);
            string f = Textures.Element("Images/HealthBar1", new RectInt(0, 0, w, (int)size.y));
            if (b == null || f == null) return;
            back.element = Futile.atlasManager.GetElementWithName(b);
            fill.element = Futile.atlasManager.GetElementWithName(f);
            float k = frac - 0.1f, r, g;
            if (k > 0.5f) { g = 1f; r = (1f - k) * 2f; } else { g = k * 2f; r = 1f; }
            var col = new Color(Mathf.Clamp01(r * 0.95f), Mathf.Clamp01(g * 0.95f), 0f, 0.95f);
            Vector2 at = new Vector2(Mathf.Floor(feet.x - 18f * TerraScale.Px), Mathf.Floor(feet.y - (10f + size.y) * TerraScale.Px));
            foreach (FSprite sp in new[] { back, fill })
            {
                sp.SetPosition(at);
                sp.scale = TerraScale.Px;
                sp.color = col;
                sp.isVisible = true;
            }
        }

        public void ApplyPalette(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, RoomPalette palette) { }
    }
}
