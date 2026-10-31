using System.Runtime.CompilerServices;
using RWCustom;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 在 40Hz 宿主里以 60Hz 子步运行泰拉玩家移动，与细网格碰撞。内部用泰拉单位（px、px/帧，y 向下）。
    // 雨世界的两个 BodyChunk 每 tick 摆到碰撞箱上（关地形碰撞），相机、切屏、索敌、抓取照常读它们。
    // 出管落在半空时停在管口，等任意移动键再放开。
    internal sealed partial class TerraBody
    {
        // 数值取自 game.json 的 balance；KnockbackY 与 PlayerHealth 共用同一组 knockbackX/knockbackY（这里取负号）。
        private static System.Collections.Generic.Dictionary<string, object> Bal => ContentDb.Obj(ContentDb.Game, "balance");
        private static float Gravity => ContentDb.Float(Bal, "gravity", 0.4f);
        private static float MaxFall => ContentDb.Float(Bal, "maxFall", 10f);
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

        private static readonly ConditionalWeakTable<Player, TerraBody> Table = new ConditionalWeakTable<Player, TerraBody>();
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
        private bool _canCloud, _canFart, _canSail;
        // dashDelay > 0 冷却、< 0 冲刺中；dashTime 为双击计时（正右负左）
        private int _dashDelay, _dashTime, _eocDash;
        private Creature _eocHit;
        private bool _releaseLeft = true, _releaseRight = true;
        private int _leftTimer, _rightTimer;
        private float _gfxOffY, _stepSpeed = 1f, _frameAcc, _walk;

        private TerraBody(Player p) => _p = p;

        internal bool RopeSide => _pulley && _pulleyDir == 2;
        internal bool Wet => _wet;
        internal string Debug => $"terra pos ({_pos.x:0.0},{_pos.y:0.0}) vel ({_vel.x:0.00},{_vel.y:0.00}) crawl={Crawling} jump {_jump} wet={_wet} rope={_pulley} slide={_sliding}/{_slideDir} cling={_cling} vanillaFall={RwLanding.Active(_p)} claws {_stats?.SpikedBoots} flipper={_stats?.AccFlipper} dash {_dashDelay} fallStart {_fallStart}";

        internal Vector2 Velocity => _vel;

        /// <summary>直接改速度（泰拉 px/帧，y 向下），不经受击与击退免疫。</summary>
        internal void Push(Vector2 vel)
        {
            _vel = vel;
            _fallStart = TerraCollision.Cell(_pos.y);
            _cling = false;
        }

        internal void RequestResync() => _needsSync = true;

        internal Rect Box => new Rect(_pos.x, _pos.y, W, H);
        internal int GravDir => _gravDir;

        /// <summary>瞬移到 topLeft（泰拉 px）并改速度，如穿过传送门。</summary>
        internal void Teleport(Vector2 topLeft, Vector2 vel)
        {
            _pos = _prevPos = topLeft;
            _vel = vel;
            _fallStart = TerraCollision.Cell(_pos.y);
            _cling = _pulley = _sliding = false;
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
            _mount = PlayerMount.For(_p);
            _mount.Update();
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
            if (HeldByWormGrass())
            {
                YieldToWormGrass(s);
                return;
            }
            bool resumed = _wormHeld;
            _wormHeld = false;
            if (_p.room != _room) _needsSync = true;
            if (_needsSync) Resync(s);
            if (resumed) TakeChunkVelocity();
            if (Ridden != null && !Ridden.CanUseHooks && Projectiles.Grapples.Latched(_p, out _, out _))
            {
                if (Crawling) Projectiles.Grapples.ReleaseAll(_p);
                else _mount.Dismount("grappling");
            }
            SyncMount();

            int kb = PlayerHealth.For(_p).TakeKnockback(out float kbScale);
            if (kb != 0)
            {
                _vel = new Vector2(KnockbackX * kb, KnockbackY * _gravDir) * kbScale;
                _fallStart = TerraCollision.Cell(_pos.y);
                _cling = false;
            }
            TakeHold();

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
            if (!_p.Sleeping) Crawl(Afflicted(c));
            _frameAcc += TerraScale.FramesPerTick;
            int frames = (int)_frameAcc;
            _frameAcc -= frames;
            // 进管前就按住的键不算，要新按下
            if (_cling && (TerraInput.Pressed(TerraAction.Left) || TerraInput.Pressed(TerraAction.Right) || TerraInput.Pressed(TerraAction.Up)
                || TerraInput.Pressed(TerraAction.Down) || TerraInput.Pressed(TerraAction.Jump))) _cling = false;
            if (_p.Sleeping || _cling)
            {
                _prevPos = _pos;
                _vel = Vector2.zero;
                _releaseJump = _cling;
                _fallStart = TerraCollision.Cell(_pos.y);
                frames = 0;
            }
            for (int f = 0; f < frames; f++)
            {
                _prevPos = _pos;
                Frame(Afflicted(c));
                ApplyTether();
                c.Left = TerraInput.IsHeld(TerraAction.Left);
                c.Right = TerraInput.IsHeld(TerraAction.Right);
                c.Jump = TerraInput.IsHeld(TerraAction.Jump);
            }
            WingBuzz();
            Publish(s);
        }

        // 雨世界控制效果的拖拽：速度增量直接加上（合速度至多一格每帧，防穿墙），位移带碰撞走完（每步至多 8 泰拉 px）；被拖期间不算摔落
        private void TakeHold()
        {
            if (!PlayerHold.For(_p).Take(out Vector2 dpos, out Vector2 dvel)) return;
            float m = TerraScale.Px * TerraScale.FramesPerTick;
            _vel = Vector2.ClampMagnitude(_vel + new Vector2(dvel.x / m, -dvel.y / m), 16f);
            Vector2 d = new Vector2(dpos.x, -dpos.y) / TerraScale.Px;
            int steps = Mathf.Min(64, Mathf.CeilToInt(d.magnitude / 8f));
            for (int i = 0; i < steps; i++)
            {
                Vector2 r = TerraCollision.TileCollision(_t, _pos, d / steps, W, H, false, false, out _, out float? floorY, out float? wallX);
                _pos += r;
                if (floorY.HasValue) _pos.y = floorY.Value - H;
                if (wallX.HasValue) _pos.x = wallX.Value;
            }
            _fallStart = TerraCollision.Cell(_pos.y);
            _cling = false;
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
            _jumpHeld = c.Jump;
            if (_vel.y == 0f) _mount.FatigueRecovery();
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
                if (_stats.Flag("gravControl2") && !_floating && Ridden == null)
                {
                    if (c.Up && _releaseUp)
                    {
                        _gravDir = -_gravDir;
                        _fallStart = TerraCollision.Cell(_pos.y);
                        _jump = 0;
                        Sound(Audio.TerraSoundID.ItemN(8));
                        AutoTest.Runner.Trace($"gravity flipped to {_gravDir}");
                    }
                }
                else _gravDir = 1;
            }
            _upTapped = c.Up && _releaseUp;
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
            _fallStart = TerraCollision.Cell(h - _fallStart * 16f - H);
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

        private bool WetSlow => _wet && (Crawling || !_stats.Merman && !_stats.Flag("ignoreWater") && !_stats.Flag("trident"));

        private void MoveFrame(in Controls c)
        {
            float g = RoomGravity();
            _floating = !_wet && g < FloatBelowGravity;
            float gravity = Gravity, maxFall = MaxFall, jumpSpeed = JumpSpeed;
            int jumpHeight = JumpHeight;
            if (_wet)
            {
                if (_stats.Merman) { gravity = 0.3f; maxFall = 7f; }
                else if (_stats.Flag("trident") && !Crawling)
                {
                    gravity = 0.25f;
                    maxFall = 6f;
                    jumpHeight = 25;
                    jumpSpeed = 5.51f;
                    if (c.Up) { gravity = 0.1f; maxFall = 2f; }
                }
                else { gravity = WetGravity; maxFall = WetMaxFall; jumpHeight = WetJumpHeight; jumpSpeed = WetJumpSpeed; }
                if (_stats.Merman) _releaseJump = true;
            }
            gravity *= g;
            if (_stats.Flag("vortexDebuff")) { gravity = 0f; _vel.y = _vel.y * 0.8f + Mathf.Cos((_pos.x + W * 0.5f) % 120f / 120f * Mathf.PI * 2f) * 5f * 0.2f; }
            maxFall += 0.01f;
            if (Combat.PlayerShield.For(_p).Raised && _vel.y == 0f && Mathf.Abs(_vel.x) > 3f) _vel.x /= 2f;
            if (Ridden != null && !Crawling) MountJump(ref jumpHeight, ref jumpSpeed);
            _stats.Jump(ref jumpHeight, ref jumpSpeed, Ridden == null);
            _justJumped = false;
            _visWings = PlayerSys.AccessoryLook.VisibleWings(_p);
            if (++_miscCounter >= 300) _miscCounter = 0;
            MoveFxFrame();

            FallDamage();
            EmitNoise();
            if (_swimTime > 0) _swimTime = _wet ? _swimTime - 1 : 0;

            if (_ropeCount > 0) _ropeCount--;
            bool grapple = Projectiles.Grapples.Latched(_p, out Vector2 hook, out float pull, out bool hold);
            bool swing = grapple && SwingAttached();
            if (grapple) _pulley = false;
            if (_mirrored) hook.y = _t.HeightPx - hook.y;
            if (grapple && hold) hook = HoldTarget(c, hook);
            if (!grapple && !_pulley && !c.Jump && _ropeCount == 0 && !_mirrored && Ridden == null) FindPulley(c);
            if (_pulley) PulleyControls(c, gravity, jumpHeight, jumpSpeed);
            if (grapple)
            {
                _sliding = false;
                if (swing)
                {
                    if (Supported()) AirMovement(c, gravity, maxFall, jumpHeight, jumpSpeed);
                    else { GrappleWingFrame(); SwingMovement(c, gravity); }
                    RotReel(c);
                }
                else { GrappleWingFrame(); GrappleMovement(c, hook, pull, jumpHeight, jumpSpeed); }
            }
            else if (_pulley)
            {
                _sliding = false;
                PulleyWingFrame();
                RefreshFlight();
                _canRocket = _rocketRelease = false;
                Climb(c, maxFall);
            }
            else if (_floating)
            {
                FloatMovement(c, gravity);
                WingFrame(c, false);
            }
            else AirMovement(c, gravity, maxFall, jumpHeight, jumpSpeed);
            WaterWalk(c);
            StickyMovement();

            bool wet = WetNow();
            if (_wet && !wet && _jump > jumpHeight / 5 && _wetSlime == 0) _jump = jumpHeight / 5;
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
            SlimeWater();

            float settle = 1f + Mathf.Abs(_vel.x) / 3f;
            if (_gfxOffY > 0f) _gfxOffY = Mathf.Max(0f, _gfxOffY - settle * _stepSpeed);
            else if (_gfxOffY < 0f) _gfxOffY = Mathf.Min(0f, _gfxOffY + settle * _stepSpeed);
            _gfxOffY = Mathf.Clamp(_gfxOffY, -32f, 32f);
            if (!_floating && !grapple && _vel.y == gravity) TerraCollision.StepDown(_t, ref _pos, _vel, W, H, ref _stepSpeed, ref _gfxOffY);
            if (!_floating && !swing && _vel.y >= gravity && !c.Down) TerraCollision.StepUp(_t, ref _pos, _vel, W, H, ref _stepSpeed, ref _gfxOffY, c.Up);

            if (_pulley || _sliding || (grapple && !swing)) RwLanding.Cancel(_p);
            float oldX = _pos.x;
            Collide(c.Down || _pulley || _floating || (grapple && !swing), _pulley || (grapple && !swing));
            if (swing) SolveRotRopes(gravity, Supported());
            SolveTusks(c);
            SlimeHyperCollide(c.Down || _pulley || _floating || grapple, _pulley || grapple);
            if (WetSlow && !_mirrored) FloatInFluid();
            if (_vel.y == 0f && !_pulley) _walk += Mathf.Abs(_pos.x - oldX) * TerraScale.Px;
            UpdateLeftRightTimers(c);
            MountFrame(c, gravity);
        }

        private void GrappleMovement(in Controls c, Vector2 hook, float pull, int jumpHeight, float jumpSpeed)
        {
            RefreshJumps();
            RefreshFlight();
            _fallStart = TerraCollision.Cell(_pos.y);
            bool slow = _vel.magnitude < 2f;
            bool wetStill = _wet && _vel.y > -0.02f && _vel.y < 0.02f;
            Vector2 pref = hook - (_pos + new Vector2(W * 0.5f, H * 0.5f));
            float len = pref.magnitude;
            if (len > pull) pref *= pull / len;
            if (c.Jump) _jump = jumpHeight;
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

        private Vector2 HoldTarget(in Controls c, Vector2 hook)
        {
            Vector2 center = _pos + new Vector2(W * 0.5f, H * 0.5f), rope = hook - center, n = rope.normalized;
            Vector2 input = new Vector2((c.Right ? 1f : 0f) - (c.Left ? 1f : 0f), (c.Down ? 1f : 0f) - (c.Up ? 1f : 0f)).normalized;
            Vector2 along = n * Vector2.Dot(n, input);
            float speed = Vector2.Dot(along, rope) < 0f && rope.magnitude >= 600f ? 0f : 6f;
            return center + along * speed;
        }

        private void FallDamage()
        {
            int row = TerraCollision.Cell(_pos.y);
            if (_mirrored) RwLanding.Cancel(_p);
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
                bool mounted = Ridden != null && !Crawling;
                int fallen = row - _fallStart, safe = SafeFallTiles + _stats.ExtraFall + (mounted ? Ridden.ExtraFall : 0);
                if (_mount.CanFly) fallen = 0;
                int dmg = (fallen - safe) * FallDamagePerTile;
                if (mounted) dmg = (int)(dmg * Ridden.FallDamage);
                if (fallen > safe && dmg > 0 && !_wet && !WetNow() && !_stats.NoFallDmg && _stats.WingsLogic == 0)
                    PlayerHealth.For(_p).Hit("Fall", dmg, 0, false, true);
                _fallStart = row;
            }
            if (_jump > 0 || (_gasFrames > 0 && _vel.y < 0f) || _rocketDelay > 0 || _wet) _fallStart = row;
        }

        private void WallslideMovement(in Controls c, float gravity)
        {
            _sliding = false;
            if (_slideDir == 0 || _stats.SpikedBoots <= 0 || Ridden != null || !(c.Left && _slideDir == -1 || c.Right && _slideDir == 1)) return;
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
            else if (up && !_stats.Merman) _jump = 0;
            _pos += d;
            if (floorY.HasValue) _pos.y = floorY.Value - H;
            if (wallX.HasValue) _pos.x = wallX.Value;
            _vel = r;
            if (_gasFrames > 0 && (r.x != v0.x || r.y != v0.y)) _gasFrames = 0;
        }
    }
}
