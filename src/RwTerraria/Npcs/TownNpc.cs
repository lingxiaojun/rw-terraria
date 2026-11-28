using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Items;
using RwTerraria.PlayerSys;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.Npcs
{
    /// <summary>城镇 NPC 实体：泰拉 18×40 碰撞箱在细网格上走，位置为碰撞箱左上角泰拉 px（y 向下）。</summary>
    internal sealed class TownNpc : UpdatableAndDeletable, IDrawable
    {
        internal const int W = 18, H = 40;
        private const float Gravity = 0.3f, MaxFall = 10f, HomelessRange = 12 * TerraTiles.Tile;
        private const int HurtImmune = 30;

        internal readonly NpcWorld World;
        internal readonly Resident R;
        internal readonly NpcDef Def;
        internal Vector2 Pos, Vel;
        internal int Dir = 1, Life, LifeMax, Immune;
        internal bool Talking;
        internal float TalkX;

        private int _ai0, _frame, _flee, _regen;
        private float _ai1, _localAi3, _frameCounter, _acc, _lastX, _stuck, _homeX, _lo, _hi, _stepSpeed = 1f, _gfxOffY;
        private bool _grounded, _home, _badWeather;
        private Items.PlacedObject _door;
        private Vector2 _doorAt;
        private Vector2 _feetRoom, _lastFeetRoom;
        private readonly System.Random _rng;
        private readonly NpcAttack _attack;

        internal TownNpc(NpcWorld world, Resident r, NpcDef def, Room room)
        {
            World = world;
            R = r;
            Def = def;
            this.room = room;
            _rng = new System.Random(r.Id.GetHashCode() ^ Time.frameCount);
            _attack = new NpcAttack(def.Npc);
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
        internal Vector2 Center => new Vector2(CenterX, Pos.y + H / 2f);

        /// <summary>脚底中点的房间坐标（y 向上）。</summary>
        internal Vector2 FeetRoom => new Vector2(CenterX * TerraScale.Px, RoomH - (Pos.y + H) * TerraScale.Px);

        internal void Rebound()
        {
            if (!R.Homeless)
            {
                _homeX = R.HomeX * TerraTiles.Tile + 8f;
                if (Housing.StillHome(Grid, R.HomeX, R.HomeY, R.Id, World.Occupants(room.abstractRoom.name, R.Id)))
                {
                    Housing.WalkSpan(Housing.BestX, Housing.BestY, out int l, out int rt);
                    _lo = l * TerraTiles.Tile + W / 2f;
                    _hi = rt * TerraTiles.Tile + TerraTiles.Tile - W / 2f;
                    return;
                }
                _lo = _homeX - 4 * TerraTiles.Tile;
                _hi = _homeX + 4 * TerraTiles.Tile;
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
            if (!R.Homeless) return new Vector2(R.HomeX * TerraTiles.Tile + 8f, R.HomeY * TerraTiles.Tile);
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
            Vector2 at = new Vector2(near.x * TerraTiles.Tile + 8f, near.y * TerraTiles.Tile);
            for (int i = 2; i < g.Width - 2; i++)
                for (int j = 4; j < g.Height - 1; j++)
                {
                    if (!(t.Solid(i, j) || t.Platform(i, j)) || !(t.Solid(i + 1, j) || t.Platform(i + 1, j))) continue;
                    bool clear = true;
                    for (int k = 1; k <= 3 && clear; k++) clear = !t.Solid(i, j - k) && !t.Solid(i + 1, j - k);
                    if (!clear || g.IsProtectedTile(i, g.Height - j)) continue;
                    float d = Mathf.Abs(Mathf.Abs(i - near.x) - 6f) * 2f + Mathf.Abs(j - near.y);
                    if (d < best) { best = d; at = new Vector2((i + 1) * TerraTiles.Tile, j * TerraTiles.Tile); }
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
            if (Life < LifeMax && (_regen += Def.Npc == 22 ? 6 : 1) > 180) { _regen = 0; Life++; }
            if (!_attack.Tick(this, _rng, _grounded, _ai0 < 2 || _ai0 == Cower)) Ai();
            Physics();
            Animate();
            if (Immune == 0) Contact();
            if (Pos.y > Grid.Height * TerraTiles.Tile + 64f)
            {
                Vector2 f = R.Homeless ? new Vector2(_homeX, -1f) : new Vector2(R.HomeX * TerraTiles.Tile + 8f, R.HomeY * TerraTiles.Tile);
                if (f.y < 0f) f = SpawnFeet(room);
                Pos = new Vector2(f.x - W / 2f, f.y - H);
                Vel = Vector2.zero;
            }
        }

        private void Ai()
        {
            int danger = _attack.Flee(this), away = Talking ? 0 : danger, talkDir = 0;
            if (Talking)
            {
                _ai0 = 0;
                _ai1 = 300;
                _localAi3 = 100;
                if (danger == 0) talkDir = TalkX >= CenterX ? 1 : -1;
            }
            if (_flee > 0) _flee--;
            bool home = _home = GoHome();
            if (away != 0 && _grounded)
            {
                if (_ai0 == Cower ? Dir == away : _ai0 != 1 && Safe(away))
                {
                    BreakChat(away);
                    _ai0 = 1;
                    _ai1 = 120 + _rng.Next(120);
                    _localAi3 = 0f;
                    Dir = away;
                    _stuck = 0;
                }
                else if (_ai0 == 1) Dir = away;
            }
            if (_ai0 == Cower)
            {
                Vel.x *= 0.8f;
                if (--_ai1 < 60f && away != 0) _ai1 = 180f;
                if (_ai1 <= 0f) Idle();
            }
            else if (_ai0 == Sitting)
            {
                Vel.x *= 0.8f;
                Items.PlacedObject chair = Stations.At(room, _seatX, _seatY);
                if (--_ai1 <= 0f || chair == null || chair.Tile != 15 && chair.Tile != 497) Idle();
            }
            else if (_ai0 == Chat || _ai0 == Listen)
            {
                Vel.x *= 0.8f;
                if (--_ai1 <= 0f) Idle();
            }
            else if (_ai0 == Greet || _ai0 == React)
            {
                Vel.x *= 0.8f;
                if (!Sees(_player, 200f)) _ai1 = 0f;
                if (--_ai1 > 0f) Dir = PlayerBody.For(_player).Center.x > CenterX ? 1 : -1;
                else Idle();
            }
            else if (_ai0 == 0)
            {
                if (Vel.x > 0.1f) Vel.x -= 0.1f;
                else if (Vel.x < -0.1f) Vel.x += 0.1f;
                else Vel.x = 0f;
                if (talkDir != 0) Dir = talkDir;
                if (_ai1 > 0f) _ai1--;
                if (_localAi3 > 0f) _localAi3--;
                float toHome = RestX() - CenterX;
                if (home && talkDir == 0 && _grounded && Mathf.Abs(toHome) < TerraTiles.Tile) { _ai1 = Mathf.Max(_ai1, 1f); TrySit(); }
                else if (home && away == 0 && talkDir == 0 && _grounded)
                {
                    Dir = toHome > 0f ? 1 : -1;
                    _ai0 = 1;
                    _ai1 = 200 + _rng.Next(200);
                    _stuck = 0;
                }
                else if (_ai1 <= 0f && talkDir == 0 && away == 0 && _grounded)
                {
                    if (Safe(Dir)) { _ai0 = 1; _ai1 = 200 + _rng.Next(300); _stuck = 0; }
                    else { Dir = -Dir; _ai1 = 60 + _rng.Next(120); }
                }
                if (talkDir == 0)
                {
                    if (CenterX < _lo) Dir = 1;
                    else if (CenterX > _hi) Dir = -1;
                    else if (away == 0 && _localAi3 <= 0f && _rng.Next(80) == 0) { Dir = -Dir; _localAi3 = 200; }
                }
            }
            else
            {
                bool scared = _flee > 0 || away != 0;
                float max = scared ? 1.5f + (1f - (float)Life / LifeMax) * 0.9f : 1f, acc = scared ? 0.1f : 0.07f;
                if (Mathf.Abs(Vel.x) > max) Vel.x *= 0.8f;
                else Vel.x = Mathf.Clamp(Vel.x + acc * Dir, -max, max);
                _ai1--;
                if (home && away == 0 && Mathf.Abs(RestX() - CenterX) < TerraTiles.Tile) { _ai0 = 0; _ai1 = 200 + _rng.Next(200); _localAi3 = 60f; }
                else if (_ai1 <= 0f)
                {
                    _ai0 = 0;
                    _ai1 = 300 + _rng.Next(300) + _rng.Next(900);
                    _localAi3 = 60;
                }
                else if (_grounded && (Vel.x < 0f && Dir == -1 || Vel.x > 0f && Dir == 1)) Walk(away != 0);
                if (_ai0 == 1 && away == 0 && _grounded && _rng.Next(300) == 0) TrySit();
            }
            if (_ai0 == 0 && _grounded) Socialize();
            float doorDist = _door == null ? 0f : Mathf.Abs(CenterX - (_door.X + _door.W * 0.5f) * TerraTiles.Tile);
            if (_door != null && Mathf.Abs(Pos.y + H / 2f - _doorAt.y) > 4f * TerraTiles.Tile) _door = null;
            if (_door != null && _ai0 == 1 && doorDist > 2f * TerraTiles.Tile)
            {
                FurnitureGrid f = FurnitureGrid.TryGet(Grid, out FurnitureGrid g) ? g : null;
                bool closed = _door.Tile != 11 || f == null || !f.Objects.Contains(_door);
                if (!closed && f.ToggleDoor(_door, 0))
                {
                    Audio.TerraSound.Play(Audio.TerraSoundID.DoorClosed, room, TerraScale.ToRoom(_doorAt, RoomH));
                    closed = true;
                }
                if (closed || doorDist > 4f * TerraTiles.Tile) _door = null;
            }
        }

        internal void Rest(int frames, int localAi3)
        {
            _ai0 = 0;
            _ai1 = frames;
            _localAi3 = localAi3;
        }

        private void BreakChat(int dir)
        {
            if ((_ai0 != Chat && _ai0 != Listen) || _partner == null || _partner._partner != this || _partner._ai0 != Chat && _partner._ai0 != Listen) return;
            _partner._ai0 = 1;
            _partner._ai1 = 120 + _rng.Next(120);
            _partner.Dir = dir;
        }

        private void Idle()
        {
            _ai0 = 0;
            _ai1 = 60 + _rng.Next(60);
            _localAi3 = 30 + _rng.Next(60);
        }

        private const int Chat = 3, Listen = 4, Greet = 7, React = 19;
        private TownNpc _partner;
        private Player _player;
        private int _socialT;

        private bool Busy => Talking || _flee > 0 || _attack.Frame(this) != null || _attack.Flee(this) != 0;

        private void Socialize()
        {
            bool chat = _rng.Next(300) == 0;
            if (!chat && _rng.Next(1200) != 0 || Busy) return;
            if (!chat)
            {
                Player p = TerraPlayers.Local(room);
                if (Sees(p, 150f)) Social(Greet, 220, null, p);
                return;
            }
            int time = 420 * (_rng.Next(2) != 0 ? _rng.Next(1, 3) : _rng.Next(1, 4));
            var t = new TerraTiles(Grid);
            foreach (TownNpc o in World.Live.Values)
            {
                float d = Vector2.Distance(o.Center, Center);
                if (o == this || o.room != room || d >= 100f || d <= 20f || !o._grounded || o.Busy) continue;
                if (o._ai0 > 1 || o._ai0 == 1 && (o._ai1 > 200f || o._door != null) || !TerraCollision.CanHit(t, Center, o.Center)) continue;
                Social(Chat, time, o, null);
                o.Social(Listen, time, this, null);
                return;
            }
        }

        internal void ReactToEmote(Player p)
        {
            if (_ai0 < 2 && Vector2.Distance(PlayerBody.For(p).Center, Center) < 200f) Social(React, 220, null, p);
        }

        private void Social(int state, int time, TownNpc partner, Player p)
        {
            _ai0 = state;
            _ai1 = time;
            _partner = partner;
            _player = p;
            _socialT = 0;
            Dir = Pos.x < (partner?.Pos.x ?? PlayerBody.For(p).TopLeft.x) ? 1 : -1;
        }

        private bool Sees(Player p, float range)
        {
            if (p == null || p.dead || p.inShortcut || p.room != room) return false;
            Rect b = PlayerBody.For(p).Body;
            var t = new TerraTiles(Grid);
            return Vector2.Distance(b.center, Center) < range && TerraCollision.CanHit(t, new Vector2(CenterX, Pos.y), new Vector2(b.center.x, b.yMin));
        }

        private int SocialFrame()
        {
            int t = ++_socialT, f = Def.Frames - _attack.Frames;
            if (_ai0 == Greet || _ai0 == React)
            {
                if (t == 16) UI.EmoteBubble.Npc(this, 112);
                if (t == 160) UI.EmoteBubble.Npc(this, 60);
                if (t >= 220) _socialT = 0;
                return t > 16 && t < 128 ? (t % 16 < 8 ? f - 2 : 0) : t > 160 && t < 220 ? (t % 12 < 6 ? f - 2 : 0) : 0;
            }
            if (t >= 420) _socialT = 0;
            if (_ai0 == Chat)
            {
                if (t == 216) UI.EmoteBubble.Npc(this, 70);
                if (t == 320) UI.EmoteBubble.Npc(this, 100);
                if (t == 70 && _partner != null && _partner._ai0 == Listen && _partner._grounded) UI.EmoteBubble.Npc(_partner, 90);
                return t < 10 ? 0 : t < 16 ? f - 5 : t < 46 ? f - 4 : t < 60 ? f - 5 : t <= 216 ? 0 : t < 286 ? (t % 12 < 6 ? f - 2 : 0)
                    : t <= 320 ? 0 : t < 420 ? (t % 16 < 8 ? f - 2 : 0) : 0;
            }
            return t <= 70 ? 0 : t < 160 ? (t % 16 < 8 ? f - 2 : 0) : t < 166 ? f - 5 : t < 186 ? f - 4 : t < 200 ? f - 5 : t < 320 ? 0 : t < 326 ? f - 1 : 0;
        }

        private const int Sitting = 5;
        private int _seatX, _seatY;

        internal bool SitsAt(int i, int j) => _ai0 == Sitting && _seatX == i && _seatY == j;

        private void TrySit()
        {
            int i = Mathf.FloorToInt(CenterX / TerraTiles.Tile), j = Mathf.FloorToInt((Pos.y + H - 2f) / TerraTiles.Tile);
            Items.PlacedObject o = Stations.At(room, i, j);
            if (o == null || o.Tile != 15 && o.Tile != 497) return;
            Vector2Int fr = o.Frame(i, j);
            if (o.Tile == 15 && fr.y >= 1080 && fr.y <= 1098) return;
            foreach (TownNpc n in World.Live.Values)
                if (n != this && n.room == room && n.SitsAt(i, j)) return;
            foreach (AbstractCreature ac in room.game.Players)
                if (ac.realizedCreature is Player pl && pl.room == room && TerraPlayerState.For(pl).Pose == TerraPose.Sit
                    && Mathf.FloorToInt(PlayerBody.For(pl).Center.x / TerraTiles.Tile) == i && Mathf.FloorToInt(PlayerBody.For(pl).Center.y / TerraTiles.Tile) == j) return;
            _ai0 = Sitting;
            _ai1 = 900 + _rng.Next(10800);
            _seatX = i;
            _seatY = j;
            Dir = fr.x != 0 ? 1 : -1;
            Pos = new Vector2(i * TerraTiles.Tile + 8f + 2f * Dir - W / 2f, (j + 1) * TerraTiles.Tile - H);
            Vel = Vector2.zero;
            _localAi3 = 0f;
        }

        private bool GoHome()
        {
            RainCycle rc = room.world?.rainCycle;
            _badWeather = rc != null && (rc.TimeUntilRain <= 0 || WorldSys.FallenStars.Night(room.world));
            if (R.Homeless || !_badWeather) return false;
            Vector2 home = new Vector2(RestX(), R.HomeY * TerraTiles.Tile);
            if (_ai0 == Sitting && Mathf.Abs(_seatX - R.HomeX) <= 7) return true;
            if (Mathf.Abs(home.x - CenterX) < TerraTiles.Tile && Mathf.Abs(home.y - (Pos.y + H)) < TerraTiles.Tile) return true;
            if (!Seen(FeetRoom) && !Seen(TerraScale.ToRoom(home, RoomH)))
            {
                Pos = new Vector2(home.x - W / 2f, home.y - H);
                Vel = Vector2.zero;
                _ai0 = 0;
                _ai1 = 0f;
                TrySit();
            }
            return true;
        }

        private float RestX()
        {
            float best = R.HomeX * TerraTiles.Tile + 8f;
            if (!FurnitureGrid.TryGet(Grid, out FurnitureGrid f)) return best;
            int bestD = int.MaxValue;
            foreach (Items.PlacedObject o in f.Objects)
            {
                if (o.Tile != 15 && o.Tile != 497 || o.Y + o.H != R.HomeY) continue;
                int d = Mathf.Abs(o.X - R.HomeX);
                if (d <= 7 && d < bestD) { bestD = d; best = o.X * TerraTiles.Tile + 8f; }
            }
            return best;
        }

        private bool Seen(Vector2 at)
        {
            foreach (RoomCamera cam in room.game.cameras)
                if (cam.room == room && new Rect(cam.pos - new Vector2(100f, 100f), cam.sSize + new Vector2(200f, 200f)).Contains(at)) return true;
            return false;
        }

        private const int Cower = 8;

        private int AheadX(int dir) => Mathf.FloorToInt((CenterX + 15f * dir) / TerraTiles.Tile);
        private int FeetY => Mathf.FloorToInt((Pos.y + H - 16f) / TerraTiles.Tile);

        private bool InBounds(int dir)
        {
            float nx = CenterX + dir * 10f;
            return !(nx < _lo - 1f && dir < 0 || nx > _hi + 1f && dir > 0);
        }

        private bool Falls(int dir)
        {
            int me = Mathf.FloorToInt(CenterX / TerraTiles.Tile);
            if (!R.Homeless && Mathf.Abs(me - R.HomeX) > 35 && dir == System.Math.Sign(R.HomeX - me)) return false;
            var t = new TerraTiles(Grid);
            int x = AheadX(dir), y = FeetY;
            for (int j = -1; j <= 4; j++)
                if (t.Solid(x, y + j) || t.Platform(x, y + j)) return false;
            return true;
        }

        private bool Safe(int dir) => InBounds(dir) && !Falls(dir);

        private void Walk(bool danger)
        {
            var t = new TerraTiles(Grid);
            int x = AheadX(Dir), y = FeetY;
            if (!InBounds(Dir)) { Dir = -Dir; Vel.x = -Vel.x; return; }
            Items.PlacedObject door = Stations.At(room, x, y - 2);
            if (door != null && door.Tile == 10 && (_badWeather || _rng.Next(10) == 0)
                && FurnitureGrid.TryGet(Grid, out FurnitureGrid f) && (f.ToggleDoor(door, Dir) || f.ToggleDoor(door, -Dir)))
            {
                _door = door;
                _doorAt = new Vector2(x * TerraTiles.Tile, door.Y * TerraTiles.Tile);
                Audio.TerraSound.Play(Audio.TerraSoundID.DoorOpen, room, TerraScale.ToRoom(_doorAt, RoomH));
                _ai1 += 80f;
                return;
            }
            bool Any(int x0, int x1, int y0, int y1)
            {
                for (int i = Mathf.Min(x0, x1); i <= Mathf.Max(x0, x1); i++)
                    for (int j = Mathf.Min(y0, y1); j <= Mathf.Max(y0, y1); j++)
                        if (t.Solid(i, j)) return true;
                return false;
            }
            bool blocked = false;
            if (t.Solid(x, y - 2) && t.Solid(x, y - 1))
            {
                if (!Any(x - Dir * 2, x - Dir, y - 5, y - 1) && !Any(x, x, y - 5, y - 3)) Vel.y = -6f;
                else blocked = true;
            }
            else if (t.Solid(x, y - 1))
            {
                if (!Any(x - Dir * 2, x - Dir, y - 4, y - 1) && !Any(x, x, y - 4, y - 2)) Vel.y = -5f;
                else blocked = true;
            }
            else if (Pos.y + H - y * TerraTiles.Tile > 20f && t.Solid(x, y))
            {
                if (!Any(x - Dir * 2, x, y - 3, y - 1)) Vel.y = -4.4f;
                else blocked = true;
            }
            else if (Falls(Dir)) blocked = true;
            if (!blocked) return;
            if (danger)
            {
                Vel.x = 0f;
                _ai0 = Cower;
                _ai1 = 240f;
            }
            Dir = -Dir;
            Vel.x = -Vel.x;
        }

        private void Physics()
        {
            var t = new TerraTiles(Grid);
            Vel.y = Mathf.Min(Vel.y + Gravity, MaxFall);
            Vel = TerraCollision.WalkDownSlope(t, Pos, Vel, W, H, Gravity);
            if (_grounded && Vel.x != 0f) TerraCollision.StepUp(t, ref Pos, Vel, W, H, ref _stepSpeed, ref _gfxOffY, false);
            Vector2 move = TerraCollision.TileCollision(t, Pos, Vel, W, H, false, false, out bool up, out float? floorY, out float? wallX);
            Pos += move;
            Vector4 s = TerraCollision.SlopeCollision(t, Pos, move, W, H, false, out _, out _);
            _grounded = floorY.HasValue || s.y < Pos.y;
            Pos = new Vector2(s.x, s.y);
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
            if (_attack.Frame(this) is int attack) { _frame = attack; return; }
            if (_ai0 == Sitting) { _frame = Def.Frames - _attack.Frames - 3; return; }
            if (_ai0 == Chat || _ai0 == Listen || _ai0 == Greet || _ai0 == React) { _frame = SocialFrame(); return; }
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
                if (CreatureHealth.IsCritter(c) || CreatureHealth.For(c).Damage == null || Projectiles.Targeting.IsFriendly(c)) continue;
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

        internal int Hurt(int damage, int hitDir, string source)
        {
            if (Immune > 0 || slatedForDeletetion) return 0;
            int dealt = Mathf.Max(1, damage - Def.Defense / 2);
            Life -= dealt;
            Immune = HurtImmune;
            Vel = new Vector2(hitDir * 3f, -3f);
            Dir = hitDir;
            BreakChat(hitDir);
            _attack.Cancel();
            _ai0 = 1;
            _ai1 = 300 + _rng.Next(300);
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

        internal Vector2 DrawFeet(float timeStacker) => Vector2.Lerp(_lastFeetRoom, _feetRoom, timeStacker);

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
            // 画在关卡图之上：经过家具和前景时不会被挡掉一部分
            FContainer c = newContatiner ?? rCam.ReturnFContainer("Water");
            sLeaser.sprites[0].RemoveFromContainer();
            c.AddChild(sLeaser.sprites[0]);
            FContainer hud = rCam.ReturnFContainer("HUD");
            for (int i = 2; i >= 1; i--) hud.AddChildAtIndex(sLeaser.sprites[i], 0);
        }

        public void DrawSprites(RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam, float timeStacker, Vector2 camPos)
        {
            if (slatedForDeletetion || room != rCam.room) { sLeaser.CleanSpritesAndRemove(); return; }
            Vector2 feet = DrawFeet(timeStacker) - camPos;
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
            if (Life >= LifeMax || UI.TerraHud.HideUI) { back.isVisible = fill.isVisible = false; return; }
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
