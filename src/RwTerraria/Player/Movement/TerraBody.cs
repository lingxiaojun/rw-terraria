using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 在 40Hz 宿主里以 60Hz 子步运行泰拉玩家移动（泰拉单位，y 向下），每 tick 把两个 BodyChunk 摆到碰撞箱上。
    internal sealed partial class TerraBody
    {
        private static System.Collections.Generic.Dictionary<string, object> Bal => ContentDb.Obj(ContentDb.Game, "balance");
        private static float Gravity => ContentDb.Float(Bal, "gravity", 0.4f);
        private static float MaxFall => ContentDb.Float(Bal, "maxFall", 10f);
        private const float CapeMaxFall = 3f;
        private static float JumpSpeed => ContentDb.Float(Bal, "jumpSpeed", 5.01f);
        private static int JumpHeight => ContentDb.Int(Bal, "jumpHeight", 15);
        private static float WetGravity => ContentDb.Float(Bal, "wetGravity", 0.2f);
        private static float WetMaxFall => ContentDb.Float(Bal, "wetMaxFall", 5f);
        private static float WetJumpSpeed => ContentDb.Float(Bal, "wetJumpSpeed", 6.01f);
        private static float WetMove => ContentDb.Float(Bal, "wetMove", 0.5f);
        private static int WetJumpHeight => ContentDb.Int(Bal, "wetJumpHeight", 30);
        private static int SafeFallTiles => ContentDb.Int(Bal, "safeFallTiles", 25);
        private static int FallDamagePerTile => ContentDb.Int(Bal, "fallDamagePerTile", 10);
        private static float KnockbackX => ContentDb.Float(Bal, "knockbackX", 4.5f);
        private static float KnockbackY => -ContentDb.Float(Bal, "knockbackY", 3.5f);
        private static float SlideSpeed => ContentDb.Float(Bal, "slideSpeed", 0.5f);
        private static float SlideDownSpeed => ContentDb.Float(Bal, "slideDownSpeed", 4f);
        private static float WallJumpX => ContentDb.Float(Bal, "wallJumpX", 3f);
        private static float ExternalMoveTolerance => ContentDb.Float(Bal, "externalMoveTolerance", 30f);

        private static readonly GameTable<Player, TerraBody> Table = new GameTable<Player, TerraBody>();
        private static readonly Vector2[] SearchOffsets = BuildSearchOffsets();

        internal static TerraBody Of(Player p) =>
            TerraPlayers.IsLocal(p) ? Table.GetValue(p, x => new TerraBody(x)) : null;

        private readonly Player _p;
        private Room _room;
        private TerraTiles _t;
        private bool _needsSync = true;
        private Vector2 _placedMain;

        private Vector2 _pos, _prevPos, _vel;
        private int _dir = 1, _swimTime, _jump, _fallStart, _ropeCount, _pulleyDir = 1, _slideDir;
        private bool _releaseJump = true, _wet, _pulley, _sliding, _cling;
        private int _wetCount;
        private PlayerStats _stats;
        private int _gravDir = 1;
        private bool _releaseUp = true, _mirrored;
        private bool _releaseLeft = true, _releaseRight = true;
        private int _leftTimer, _rightTimer;
        private float _gfxOffY, _stepSpeed = 1f, _frameAcc, _walk;

        private TerraBody(Player p) => _p = p;

        internal bool RopeSide => _pulley && _pulleyDir == 2;
        internal bool Wet => _wet;
        internal string Debug => $"terra pos ({_pos.x:0.0},{_pos.y:0.0}) vel ({_vel.x:0.00},{_vel.y:0.00}) crawl={Crawling} jump {_jump} wet={_wet} rope={_pulley} slide={_sliding}/{_slideDir} cling={_cling} vanillaFall={RwLanding.Active(_p)} claws {_stats?.SpikedBoots} flipper={_stats?.AccFlipper} fallStart {_fallStart}";

        internal Vector2 Velocity => _vel;

        internal void Push(Vector2 vel)
        {
            _vel = vel;
            _fallStart = TerraCollision.Cell(_pos.y);
            _cling = false;
        }

        internal void RequestResync() => _needsSync = true;

        internal Rect Box => new Rect(_pos.x, _pos.y, W, H);
        internal int GravDir => _gravDir;

        internal void Teleport(Vector2 topLeft, Vector2 vel)
        {
            _pos = _prevPos = topLeft;
            _vel = vel;
            _fallStart = TerraCollision.Cell(_pos.y);
            _cling = _pulley = _sliding = _sitting = false;
        }

        internal void Interrupt()
        {
            if (Slamming) EndSlam("interrupted");
            StopLunge();
            Items.ItemUser.For(_p).StopUse();
            Projectiles.Grapples.ReleaseAll(_p);
            _pulley = false;
            if (_steed != null) Riding.Dismount(_p);
        }

        internal void Shift(float dx)
        {
            _pos.x += dx / TerraScale.Px;
            _prevPos.x += dx / TerraScale.Px;
            _placedMain.x += dx;
        }

        internal int ExternalMoves { get; private set; }

        internal void BeforeUpdate()
        {
            if (!_needsSync && !Custom.DistLess(_p.mainBodyChunk.pos, _placedMain, ExternalMoveTolerance))
            {
                _needsSync = true;
                ExternalMoves++;
            }
            if (_p.enteringShortCut.HasValue)
            {
                _lastEntered = _p.enteringShortCut.Value;
                _lastEnteredRoom = _p.room;
            }
        }

        internal void Tick()
        {
            TerraPlayerState s = TerraPlayerState.For(_p);
            if (_p.dead || _p.room == null)
            {
                _gasFrames = 0;
                Release(s);
                return;
            }
            if (_p.enteringShortCut.HasValue || _p.inShortcut)
            {
                _gasFrames = 0;
                s.DrivenByTerraMovement = false;
                _needsSync = true;
                return;
            }
            string by = HeldByGuard() ? "guard" : null;
            if (by != null)
            {
                YieldToVanilla(s, by);
                return;
            }
            if (_steed != null)
            {
                PlayerHealth.For(_p).TakeKnockback(out _);
                RideTick(s);
                return;
            }
            string released = _heldBy;
            _heldBy = null;
            if (_p.room != _room) _needsSync = true;
            if (_needsSync) Resync(s);
            if (released != null) TakeChunkVelocity(released);
            if (Crawling && Projectiles.Grapples.Latched(_p, out _, out _)) Projectiles.Grapples.ReleaseAll(_p);

            int kb = PlayerHealth.For(_p).TakeKnockback(out float kbScale);
            if (kb != 0)
            {
                _vel = new Vector2(KnockbackX * kb, KnockbackY * _gravDir) * kbScale;
                _fallStart = TerraCollision.Cell(_pos.y);
                _cling = false;
            }
            TakeHold();
            Unstick();
            bool grabbed = PlayerHold.Grabbed(_p);
            if (grabbed)
            {
                Projectiles.Grapples.ReleaseAll(_p);
                _pulley = false;
            }

            var c = new Controls
            {
                Left = TerraInput.IsHeld(TerraAction.Left) || TerraInput.Pressed(TerraAction.Left),
                Right = TerraInput.IsHeld(TerraAction.Right) || TerraInput.Pressed(TerraAction.Right),
                Up = TerraInput.IsHeld(TerraAction.Up),
                Down = TerraInput.IsHeld(TerraAction.Down),
                Jump = TerraInput.IsHeld(TerraAction.Jump) || TerraInput.Pressed(TerraAction.Jump),
            };
            // 雨世界睡醒只认它的输入（已清零），这里由任意泰拉键唤醒
            if (_p.sleepCounter == 99 && TerraInput.IdleTicks == 0) _p.sleepCounter = _p.Malnourished ? 40 : 17;

            _stats = PlayerStats.Of(_p);
            _dir = s.Direction;
            UpdateSitting(Afflicted(c), kb != 0 || grabbed);
            if (!_p.Sleeping && !_sitting) Crawl(Afflicted(c));
            _frameAcc += TerraScale.FramesPerTick * EchoPowers.TimeScale(_p);
            int frames = (int)_frameAcc;
            _frameAcc -= frames;
            if (_cling && (TerraInput.Pressed(TerraAction.Left) || TerraInput.Pressed(TerraAction.Right) || TerraInput.Pressed(TerraAction.Up)
                || TerraInput.Pressed(TerraAction.Down) || TerraInput.Pressed(TerraAction.Jump))) _cling = false;
            if (_p.Sleeping || _cling || _sitting)
            {
                _prevPos = _pos;
                _vel = Vector2.zero;
                _releaseJump = _cling || _sitting;
                _fallStart = TerraCollision.Cell(_pos.y);
                frames = 0;
            }
            for (int f = 0; f < frames; f++)
            {
                _prevPos = _pos;
                Frame(Afflicted(c));
                if (grabbed) _vel = new Vector2(Mathf.Clamp(_vel.x, -PlayerStats.BaseMaxRunSpeed, PlayerStats.BaseMaxRunSpeed), Mathf.Max(_vel.y * _gravDir, -PlayerStats.BaseMaxRunSpeed) * _gravDir);
                ApplyTether();
                c.Left = TerraInput.IsHeld(TerraAction.Left);
                c.Right = TerraInput.IsHeld(TerraAction.Right);
                c.Jump = TerraInput.IsHeld(TerraAction.Jump);
            }
            WingBuzz();
            Publish(s);
        }

        private bool _pulledDown;
        private int _embedded;

        // 碰撞只挡在格外、不会把嵌进去的推出来，所以这里另行挪出
        private void Unstick()
        {
            if (_sitting || !TerraCollision.SolidCollision(_t, _pos + Vector2.one, W - 2, H - 2)) { _embedded = 0; return; }
            if (++_embedded < 2) return;
            Vector2 to = FreeSpot(_pos, 2 * TerraTiles.Tile);
            if (to == _pos) return;
            _pos = _prevPos = to;
            _vel = Vector2.zero;
            _fallStart = TerraCollision.Cell(_pos.y);
            _embedded = 0;
        }

        // 雨世界控制效果的拖拽：合速度至多一格每帧防穿墙；往下拖时穿过平台。
        private void TakeHold()
        {
            _pulledDown = false;
            if (!PlayerHold.For(_p).Take(out Vector2 dpos, out Vector2 dvel)) return;
            _pulledDown = dpos.y * _gravDir < 0f || dvel.y * _gravDir < 0f;
            float m = TerraScale.Px * TerraScale.FramesPerTick;
            _vel = Vector2.ClampMagnitude(_vel + new Vector2(dvel.x / m, -dvel.y / m), 16f);
            MoveStepped(new Vector2(dpos.x, -dpos.y) / TerraScale.Px, _pulledDown);
            _fallStart = TerraCollision.Cell(_pos.y);
            _cling = false;
        }

        /// <summary>每步至多 8px 走碰撞，免得一步跨过整格穿墙；返回实际挪动。</summary>
        private Vector2 MoveStepped(Vector2 d, bool fall = false)
        {
            Vector2 start = _pos;
            int steps = Mathf.CeilToInt(d.magnitude / 8f);
            for (int i = 0; i < steps; i++)
            {
                Vector2 r = TerraCollision.TileCollision(_t, _pos, d / steps, W, H, fall, fall, out _, out float? floorY, out float? wallX);
                _pos += r;
                if (floorY.HasValue) _pos.y = floorY.Value - H;
                if (wallX.HasValue) _pos.x = wallX.Value;
            }
            return _pos - start;
        }

        private Controls Afflicted(Controls c)
        {
            if (_stats.Flag("confused"))
            {
                bool left = c.Left, up = c.Up;
                c.Left = c.Right;
                c.Right = left;
                c.Up = c.Right;
                c.Down = up;
            }
            if (_stats.CCed) c = default;
            return c;
        }

        private struct Controls
        {
            internal bool Left, Right, Up, Down, Jump;
        }

        private void Frame(Controls c)
        {
            LungeFrame(ref c);
            SlamFrame(ref c);
            GravityControl(c);
            bool flip = _gravDir < 0;
            if (flip) Mirror();
            MoveFrame(c);
            if (flip) Mirror();
        }

        private void GravityControl(in Controls c)
        {
            bool grapple = Projectiles.Grapples.Latched(_p, out _, out _);
            if (!grapple && !_pulley)
            {
                if (_stats.Flag("gravControl2") && !_floating && !Crawling)
                {
                    if (c.Up && _releaseUp)
                    {
                        _gravDir = -_gravDir;
                        _fallStart = TerraCollision.Cell(_pos.y);
                        _jump = 0;
                        Sound(Audio.TerraSoundID.ItemN(8));
                    }
                }
                else _gravDir = 1;
            }
            _releaseUp = !c.Up;
        }

        private void Mirror()
        {
            float h = _t.HeightPx;
            _mirrored = !_mirrored;
            _t = _t.Mirrored;
            _pos.y = h - _pos.y - H;
            _vel.y = -_vel.y;
            _gfxOffY = -_gfxOffY;
            _fallStart = TerraCollision.Cell(h - _fallStart * TerraTiles.Tile - H);
        }

        private Vector2 RealPos => _mirrored ? new Vector2(_pos.x, _t.HeightPx - _pos.y - H) : _pos;

        private TerraTiles RealTiles => _mirrored ? _t.Mirrored : _t;

        private void WaterSplash(bool enter)
        {
            Vector2 p = RealPos;
            for (int i = 0; i < 50; i++)
            {
                Items.TerraDust d = Fx.NewDustDirect(new Vector2(p.x - 6f, p.y + H / 2 - (enter ? 8f : 0f)), W + 12, 24, 33);
                d.Velocity.y -= enter ? 3f : 4f;
                d.Velocity.x *= 2.5f;
                d.Scale = 0.8f;
                d.Alpha = 100;
                d.NoGravity = true;
            }
            PlayerSound.At(_p, 19, 0);
        }

        internal bool WetSlowed => WetSlow;
        private bool _feather;
        private bool WetSlow => _wet && (Crawling || !_stats.Flag("ignoreWater") && !Trident);

        private bool Trident => !Crawling && Items.PlayerInventory.For(_p).Held?.Type == 277;

        private void MoveFrame(in Controls c)
        {
            float g = RoomGravity();
            _levitating = EchoPowers.Floating(_p);
            if (_levitating) _pulley = false;
            _floating = _levitating || !_wet && g < FloatBelowGravity;
            float gravity = Gravity, maxFall = MaxFall, jumpSpeed = JumpSpeed;
            int jumpHeight = JumpHeight;
            if (_wet && Trident)
            {
                gravity = c.Up ? 0.1f : 0.25f; maxFall = c.Up ? 2f : 6f; jumpHeight = 25; jumpSpeed = 5.51f;
            }
            else if (_wet) { gravity = WetGravity; maxFall = WetMaxFall; jumpHeight = WetJumpHeight; jumpSpeed = WetJumpSpeed; }
            gravity *= _levitating ? 0f : g;
            bool feather = _feather = _stats.Flag("slowFall") && !c.Down && !_stats.CCed && _slam != SlamPhase.Fall;
            if (_stats.Flag("slowFall")) _fallStart = TerraCollision.Cell(_pos.y);
            bool glide = !feather && _stats.Flag("featherCape") && !_wet && !c.Down && _vel.y > 0f && !Supported() && _slam != SlamPhase.Fall;
            TerraPlayerState.For(_p).CapeGlide = glide;
            if (feather || glide)
            {
                gravity /= c.Up ? 10f : 3f;
                maxFall = Mathf.Min(maxFall, glide ? CapeMaxFall : maxFall / (c.Up ? 10f : 3f));
                _fallStart = TerraCollision.Cell(_pos.y);
                RwLanding.Cancel(_p);
            }
            if (_slam == SlamPhase.Fall) maxFall = SlamSpeed;
            if (_stats.Flag("vortexDebuff")) { gravity = 0f; _vel.y = _vel.y * 0.8f + Mathf.Cos((_pos.x + W * 0.5f) % 120f / 120f * Mathf.PI * 2f) * 5f * 0.2f; }
            maxFall += 0.01f;
            if (Combat.PlayerShield.For(_p).Raised && _vel.y == 0f && Mathf.Abs(_vel.x) > 3f) _vel.x /= 2f;
            _stats.Jump(ref jumpHeight, ref jumpSpeed, !Crawling);
            _justJumped = false;
            _visWings = PlayerSys.AccessoryLook.VisibleWings(_p);
            if (++_miscCounter >= 300) _miscCounter = 0;
            MoveFxFrame();

            FallDamage();
            EmitNoise();
            if (_swimTime > 0) _swimTime = _wet ? _swimTime - 1 : 0;

            if (_ropeCount > 0) _ropeCount--;
            bool grapple = Projectiles.Grapples.Latched(_p, out Vector2 hook, out float pull);
            bool swing = grapple && SwingAttached();
            if (grapple) _pulley = false;
            else _grappleStall = 0;
            if (_mirrored) hook.y = _t.HeightPx - hook.y;
            if (!grapple && !_pulley && _ropeCount == 0 && !_mirrored && !Crawling && !_levitating) FindPulley(c);
            if (_pulley) PulleyControls(c, gravity, jumpHeight, jumpSpeed);
            if (grapple)
            {
                _sliding = _sandStorm = false;
                _doing = ExtraJump.None;
                if (swing)
                {
                    if (Supported()) AirMovement(c, gravity, maxFall, jumpHeight, jumpSpeed);
                    else { GrappleWingFrame(); SwingMovement(c, gravity, maxFall, jumpHeight, jumpSpeed); }
                    RotReel(c);
                }
                else { GrappleWingFrame(); GrappleMovement(c, hook, pull, jumpHeight, jumpSpeed); }
            }
            else if (_pulley)
            {
                _sliding = _sandStorm = false;
                _doing = ExtraJump.None;
                PulleyWingFrame();
                RefreshFlight();
                Climb(c, maxFall);
            }
            else if (_floating)
            {
                if (_levitating) Levitate(c);
                else FloatMovement(c, gravity);
                WingFrame(false);
            }
            else AirMovement(c, gravity, maxFall, jumpHeight, jumpSpeed);
            WaterWalk(c);
            StickyMovement();

            bool wet = WetNow();
            if (_wet && !wet && _jump > jumpHeight / 5) _jump = jumpHeight / 5;
            if (!_wet && wet && _stats.ShouldFloatInWater && !_mirrored)
            {
                _vel.y /= 2f;
                if (_vel.y > 3f) _vel.y = 3f;
            }
            if (wet != _wet && _wetCount == 0)
            {
                _wetCount = 10;
                WaterSplash(wet);
            }
            if (_wetCount > 0) _wetCount--;
            _wet = wet;

            float settle = 1f + Mathf.Abs(_vel.x) / 3f;
            if (_gfxOffY > 0f) _gfxOffY = Mathf.Max(0f, _gfxOffY - settle * _stepSpeed);
            else if (_gfxOffY < 0f) _gfxOffY = Mathf.Min(0f, _gfxOffY + settle * _stepSpeed);
            _gfxOffY = Mathf.Clamp(_gfxOffY, -32f, 32f);
            if (!_floating) _vel = TerraCollision.WalkDownSlope(_t, _pos, _vel, W, H, gravity);
            if (!_floating && !grapple && _vel.y == gravity) TerraCollision.StepDown(_t, ref _pos, _vel, W, H, ref _stepSpeed, ref _gfxOffY);
            if (!_floating && !swing && _vel.y >= gravity && !c.Down) TerraCollision.StepUp(_t, ref _pos, _vel, W, H, ref _stepSpeed, ref _gfxOffY, c.Up);

            if (_pulley || _sliding || (grapple && !swing)) RwLanding.Cancel(_p);
            float oldX = _pos.x;
            bool fallThrough = c.Down || _pulley || _floating || _pulledDown || (grapple && !swing), ignorePlats = _pulley || _pulledDown || (grapple && !swing);
            Collide(fallThrough, ignorePlats);
            SlopingCollision(fallThrough, ignorePlats || c.Down || grapple || _mirrored);
            if (swing) SolveRotRopes(gravity, Supported() && !c.Up);
            SolveTusks(c);
            if (WetSlow && !_mirrored) FloatInFluid();
            if (_vel.y == 0f && !_pulley) _walk += Mathf.Abs(_pos.x - oldX) * TerraScale.Px;
            UpdateLeftRightTimers(c);
        }

        private int _grappleStall;
        internal bool GrappleStalled => _grappleStall > 6;

        private void GrappleMovement(in Controls c, Vector2 hook, float pull, int jumpHeight, float jumpSpeed)
        {
            RefreshJumps();
            RefreshFlight();
            _canCarpet = true;
            _fallStart = TerraCollision.Cell(_pos.y);
            bool slow = _vel.magnitude < 2f;
            _grappleStall = slow ? _grappleStall + 1 : 0;
            bool wetStill = _wet && _vel.y > -0.02f && _vel.y < 0.02f;
            Vector2 pref = hook - (_pos + new Vector2(W * 0.5f, H * 0.5f));
            float len = pref.magnitude;
            if (len > pull) pref *= pull / len;
            bool goingDownOnGround = pref.y > 0f && _vel.y == 0f;
            _vel = pref;
            if (!TerraPlayerState.For(_p).LockDirection)
            {
                if (_vel.x > 0f) _dir = 1;
                else if (_vel.x < 0f) _dir = -1;
            }
            if (!c.Jump) { _releaseJump = true; return; }
            if (!_releaseJump) return;
            bool jump = (wetStill || slow) && !c.Down && !(goingDownOnGround && !c.Up);
            if (jump)
            {
                _vel.y = -jumpSpeed;
                _jump = jumpHeight;
            }
            else _vel.y += 0.01f;
            _releaseJump = false;
            Projectiles.Grapples.ReleaseAll(_p);
        }

        private void FallDamage()
        {
            int row = TerraCollision.Cell(_pos.y);
            if (_mirrored || _stats.NoFallDmg) RwLanding.Cancel(_p);
            if (RwLanding.Active(_p))
            {
                float feetY = _t.ToFeet(_pos, W, H).y;
                RwLanding.Track(_p, feetY);
                if (_wet || _pulley || _sliding) RwLanding.Cancel(_p);
                else if (_vel.y == 0f && Supported())
                {
                    if (WetNow()) RwLanding.Cancel(_p);
                    else RwLanding.Land(_p, feetY);
                }
                _fallStart = row;
            }
            else if (_vel.y == 0f)
            {
                int fallen = row - _fallStart, safe = SafeFallTiles + _stats.ExtraFall;
                int dmg = (fallen - safe) * FallDamagePerTile;
                if (_stats.Flag("stoned"))
                {
                    if (fallen > 2) PlayerHealth.For(_p).Hit("Petrified", (fallen - 2) * 20, 0, false, false);
                }
                else if (fallen > safe && dmg > 0 && !_wet && !WetNow() && !_stats.NoFallDmg && _stats.WingsLogic == 0)
                    PlayerHealth.For(_p).Hit("Fall", dmg, 0, false, true);
                _fallStart = row;
            }
            if (_jump > 0 || (_gasFrames > 0 && _vel.y < 0f) || _wet) _fallStart = row;
        }

        private void WallslideMovement(in Controls c, float gravity)
        {
            _sliding = false;
            if (_slideDir == 0 || _stats.SpikedBoots <= 0 || Crawling || !(c.Left && _slideDir == -1 || c.Right && _slideDir == 1)) return;
            int i = TerraCollision.Cell(_pos.x + (_slideDir == 1 ? W : 0) + _slideDir);
            int j = TerraCollision.Cell(_pos.y + H + 1f);
            if (!_t.Solid(i, j) || !_t.Solid(i, j - 1)) return;
            if (_stats.SpikedBoots >= 2)
            {
                if (!(_vel.y > 0f)) return;
                _vel.y = c.Down ? SlideDownSpeed : -gravity + 1E-05f;
                if (c.Down) WallslideDust();
            }
            else
            {
                if (!(_vel.y > SlideSpeed)) return;
                _vel.y = c.Down ? SlideDownSpeed : SlideSpeed;
                WallslideDust();
            }
            _fallStart = TerraCollision.Cell(_pos.y);
            _sliding = true;
        }

        private bool WetNow()
        {
            if (!_room.water) return false;
            Vector2 pos = RealPos;
            TerraTiles t = RealTiles;
            float surface = t.ToTerraY(_room.FloatWaterLevel(t.ToFeet(pos, W, H)));
            return surface < pos.y + (Crawling ? H * 3 / 4 : 32f);
        }

        private void FloatInFluid()
        {
            if (!_stats.ShouldFloatInWater) return;
            float line = _t.ToTerraY(_room.FloatWaterLevel(_t.ToFeet(_pos, W, H)));
            float center = _pos.y + H / 2f, below = center + 8f;
            if (below + _vel.y < line) return;
            if (center > line)
            {
                _vel.y = Mathf.Max(-6f, _vel.y - 0.4f);
                return;
            }
            _vel.y = Mathf.Max(-3f, line - below);
            if (_vel.y == 0f) _vel.y = float.Epsilon;
        }

        private bool _stairFall;

        private void SlopingCollision(bool fallThrough, bool fall)
        {
            if (fall) _stairFall = true;
            Vector4 r = TerraCollision.SlopeCollision(_t, _pos, _vel, W, H, _stairFall, out bool stair, out bool stairFall);
            if (stairFall) _stairFall = true;
            else if (!fallThrough) _stairFall = false;
            if (stair && Mathf.Abs(r.y - _pos.y) > 8f + Mathf.Abs(_vel.x))
            {
                _gfxOffY -= r.y - _pos.y;
                _stepSpeed = 4f;
            }
            _pos = new Vector2(r.x, r.y);
            _vel = new Vector2(r.z, r.w);
            if (_mirrored && _vel.y == 0.0101f) _vel.y = 0f;
        }

        private void Collide(bool fallThrough, bool ignorePlats)
        {
            Vector2 v0 = _vel;
            Vector2 r = TerraCollision.TileCollision(_t, _pos, _vel, W, H, fallThrough, ignorePlats, out bool up, out float? floorY, out float? wallX);
            _slideDir = r.x != v0.x ? (v0.x < 0f ? -1 : v0.x > 0f ? 1 : 0) : 0;
            Vector2 d = r;
            if (WetSlow)
            {
                d = r * WetMove;
                if (r.x != v0.x) d.x = r.x;
                if (r.y != v0.y) d.y = r.y;
            }
            else if (up) _jump = 0;
            _pos += d;
            if (floorY.HasValue) _pos.y = floorY.Value - H;
            if (wallX.HasValue) _pos.x = wallX.Value;
            _vel = r;
            if (_gasFrames > 0 && (r.x != v0.x || r.y != v0.y)) _gasFrames = 0;
        }
    }
}
