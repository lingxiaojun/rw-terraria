using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 地面与空中移动：跑动、多段跳、翅膀、火箭靴、水上行走。
    internal sealed partial class TerraBody
    {
        private const int RocketTimeMax = 7;

        private float _wingTime;
        private int _rocketTime, _rocketDelay, _rocketDelay2, _rocketSoundDelay;
        private bool _canRocket, _rocketRelease = true, _justJumped, _flapSound, _wingBuzz;
        private ChunkDynamicSoundLoop _buzzLoop, _wooshLoop;
        private float _woosh, _wooshPitch;
        private bool _doingCloud, _doingFart, _doingSail;
        private bool _onWater;
        private bool _canCarpet;
        private int _carpetTime;
        private float _dashCap;

        private int Wings => Ridden != null && !Ridden.CanUseWings ? 0 : _stats.WingsLogic;
        private int RocketBoots => Ridden != null ? 0 : _stats.RocketBoots;
        private bool AutoJump => Ridden != null ? Ridden.ConstantJump : _stats.AutoJump;

        private void RefreshFlight()
        {
            _wingTime = _stats.WingTimeMax;
            _rocketTime = RocketTimeMax;
            _rocketDelay = 0;
        }

        private void RefreshJumps()
        {
            _canCloud = _stats.JumpCloud;
            _canFart = _stats.JumpFart;
            _canSail = _stats.JumpSail;
            if (Supported() || _sliding || Projectiles.Grapples.Latched(_p, out _, out _))
            {
                _canGas = _stats.JumpGas;
                _gasFrames = 0;
            }
            else _canGas &= _stats.JumpGas;
        }

        private void RefreshDoubleJumps()
        {
            if (Ridden != null && (Ridden.BlockExtraJumps || Crawling))
            {
                _canCloud = _canFart = _canSail = false;
                _canGas = false;
                _gasFrames = 0;
                return;
            }
            if (!_stats.Flag("carpet")) _canCarpet = false;
            else if (_vel.y == 0f || _sliding)
            {
                _canCarpet = true;
                _carpetTime = 0;
            }
            if (_gravDir < 0) _canCarpet = false;
            if (_vel.y == 0f || _sliding)
            {
                RefreshJumps();
                return;
            }
            _canCloud &= _stats.JumpCloud;
            _canFart &= _stats.JumpFart;
            _canSail &= _stats.JumpSail;
            _canGas &= _stats.JumpGas;
            if (!_stats.JumpGas) _gasFrames = 0;
        }

        private void AirMovement(in Controls c, float gravity, float maxFall, int jumpHeight, float jumpSpeed)
        {
            float max = _stats.MaxRunSpeed, acc = _stats.AccRunSpeed, a = _stats.RunAcceleration, slow = _stats.RunSlowdown;
            int wings = Wings, shape = FlightShape(wings);
            if (wings > 0 && _vel.y != 0f && !_stats.Merman) WingAirLogicTweaks(c, wings, ref acc, ref a);
            if (_stats.Flag("hasMagiluminescence") && _vel.y == 0f) { a *= 1.75f; max *= 1.15f; acc *= 1.15f; slow *= 1.75f; }
            if (_stats.ShadowArmor) { a *= 1.75f; max *= 1.15f; acc *= 1.15f; slow *= 1.75f; }
            if (_stats.Flag("sticky"))
            {
                max *= 0.25f;
                a *= 0.25f;
                slow *= 2f;
                _vel.x = Mathf.Clamp(_vel.x, -max, max);
            }
            if (_doingFart && _stats.JumpFart) { a *= 3f; max *= 1.75f; }
            if (_doingSail && _stats.JumpSail) { a *= 1.5f; max *= 1.25f; }
            if (Ridden != null)
            {
                if (!Ridden.CanUseWings) slow = 0.2f;
                if (Crawling) CrawlRunSpeeds(ref max, ref acc, ref a);
                else MountRunSpeeds(wings, ref max, ref acc, ref a);
            }
            _dashCap = Mathf.Max(acc, max);
            HorizontalMovement(c, max, acc, a, slow, wings);
            MountHoverTakeOff(gravity);
            RefreshDoubleJumps();
            JumpMovement(c, jumpHeight, jumpSpeed);
            if (wings == 0) _wingTime = 0f;
            if (RocketBoots == 0) _rocketTime = 0;
            if (_jump == 0) _doingCloud = _doingFart = _doingSail = false;
            if (_gasFrames > 0)
            {
                _gasFrames--;
                _vel.y = Mathf.Min(_vel.y + gravity, maxFall);
                WingFrame(c, false);
                WingFlapSound(false);
                return;
            }
            DashMovement(c);
            WallslideMovement(c, gravity);
            CarpetMovement(c, gravity);
            DoubleJumpVisuals();
            if (_vel.y > -jumpSpeed && _vel.y != 0f) _canRocket = true;

            if ((_vel.y == 0f || _sliding) && _releaseJump || AutoJump && _justJumped)
            {
                _wingTime = _stats.WingTimeMax;
                _mount.ResetFlightTime();
            }
            bool flying = wings > 0 && c.Jump && _wingTime > 0f && _jump == 0 && _vel.y != 0f;
            if (HoverDownWing(shape) && c.Jump && c.Down && _wingTime > 0f) flying = true;
            if (flying) WingMovement(c, shape, jumpSpeed);
            WingFrame(c, flying);
            WingFlapSound(flying);
            if (flying && _visWings == Items.RwItems.CentiwingWings) _wingBuzz = true;
            if (wings > 0 && RocketBoots != 0 && _vel.y != 0f && _rocketTime != 0)
            {
                int add = _rocketTime * 6;
                _wingTime += add;
                if (_wingTime > _stats.WingTimeMax + add) _wingTime = _stats.WingTimeMax + add;
                _rocketTime = 0;
            }
            if (_vel.y == 0f || _sliding || AutoJump && _justJumped) _rocketTime = RocketTimeMax;
            if ((_wingTime == 0f || wings == 0) && RocketBoots != 0 && c.Jump && _rocketDelay == 0 && _canRocket && _rocketRelease)
            {
                if (_rocketTime > 0)
                {
                    _rocketTime--;
                    _rocketDelay = 10;
                    RocketBootSound();
                }
                else _canRocket = false;
            }
            if (_rocketSoundDelay > 0) _rocketSoundDelay--;
            if (_rocketDelay2 > 0) _rocketDelay2--;
            if (_rocketDelay > 0)
            {
                RocketBootVisuals();
                _rocketDelay--;
                _vel.y -= 0.1f;
                if (_vel.y > 0f) _vel.y -= 0.5f;
                else if (_vel.y > -jumpSpeed * 0.5f) _vel.y -= 0.1f;
                if (_vel.y < -jumpSpeed * 1.5f) _vel.y = -jumpSpeed * 1.5f;
            }
            else if (!flying)
            {
                if (_mount.CanHover) MountHover(c, gravity);
                else if (_mount.CanFly && c.Jump && _jump == 0) MountFlight(c, gravity, maxFall, jumpSpeed);
                else if (wings > 0 && c.Jump && _vel.y > 0f)
                {
                    _fallStart = TerraCollision.Cell(_pos.y);
                    GlideWingDust();
                    GlideWingFrame();
                    _vel.y += gravity / 3f;
                    if (_vel.y > maxFall / 3f && !c.Down) _vel.y = maxFall / 3f;
                }
                else _vel.y += gravity;
            }
            if ((Ridden == null || Ridden.Type != 5) && _vel.y > maxFall) _vel.y = maxFall;
            if (HoverDownWing(shape) && c.Down && c.Jump && _wingTime > 0f)
            {
                _vel.y *= 0.9f;
                if (_vel.y > -2f && _vel.y < 1f) _vel.y = 1E-05f;
            }
        }

        private void WingFlapSound(bool flying)
        {
            int w = _visWings;
            if (!flying || w == 0 || w == 4 || w == Items.RwItems.CentiwingWings || w == Items.RwItems.MirosWings) return;
            if (_wingFrame != 3)
            {
                _flapSound = false;
                return;
            }
            if (!_flapSound) Sound(Audio.TerraSoundID.ItemN(32));
            _flapSound = true;
        }

        private void WingBuzz()
        {
            WingLoop(ref _buzzLoop, SoundID.Centiwing_Fly_LOOP, _wingBuzz ? 0.75f : 0f, Mathf.Lerp(1f, 1.4f, Mathf.InverseLerp(0f, -6f, _vel.y * _gravDir)));
            WingLoop(ref _wooshLoop, SoundID.Vulture_Wing_Woosh_LOOP, _woosh, _wooshPitch);
            _wingBuzz = false;
            _woosh = 0f;
        }

        private void WingLoop(ref ChunkDynamicSoundLoop loop, SoundID sound, float volume, float pitch)
        {
            if (volume <= 0f && loop == null) return;
            if (loop == null) loop = new ChunkDynamicSoundLoop(_p.mainBodyChunk) { sound = sound };
            loop.Volume = volume;
            loop.Pitch = pitch;
            loop.Update();
        }

        private void RocketBootSound()
        {
            if (_rocketDelay2 <= 0)
            {
                int r = RocketBoots;
                if (r == 1) _rocketDelay2 = 30;
                else if (r >= 2 && r <= 5) _rocketDelay2 = 15;
            }
            if (_rocketSoundDelay > 0) return;
            RefreshBootFx();
            int v = _vanityRocket;
            if (v == 1)
            {
                _rocketSoundDelay = 30;
                Sound(Audio.TerraSoundID.ItemN(13));
            }
            else if (v == 2)
            {
                _rocketSoundDelay = 15;
                Sound(Audio.TerraSoundID.ItemN(24));
            }
        }

        private void WingRocketSound(int item, int delay)
        {
            if (--_rocketDelay2 > 0) return;
            Sound(Audio.TerraSoundID.ItemN(item));
            _rocketDelay2 = delay;
        }

        private static int FlightShape(int w) => w == Items.RwItems.MirosWings ? 30 : w;

        private static bool HoverDownWing(int w) => w == 30;

        private void WingAirLogicTweaks(in Controls c, int wings, ref float acc, ref float a)
        {
            EquipData.Wing w = EquipData.WingStats(wings);
            if (w.Hover && c.Down && c.Jump && _wingTime > 0f)
            {
                if (w.HoverSpeed != -1f) acc = w.HoverSpeed;
                a *= w.HoverAccel;
            }
            else
            {
                if (w.Speed != -1f && w.Speed > acc) acc = w.Speed;
                a *= w.Accel;
            }
        }

        private void HorizontalMovement(in Controls c, float max, float acc, float a, float slow, int wings)
        {
            if (_stats.Flag("chilled")) acc = max;
            float fastRun = (acc + max) / 2f;
            int want = (c.Right ? 1 : 0) - (c.Left ? 1 : 0);
            if (want != 0 && !PlayerSys.TerraPlayerState.For(_p).LockDirection) _dir = want;
            bool free = _dashDelay >= 0;
            bool fast = !_stats.Flag("slow") && !_stats.Flag("burned");
            if (c.Left && _vel.x > -max && free)
            {
                if (_vel.x > slow) _vel.x -= slow;
                _vel.x -= a;
            }
            else if (c.Right && _vel.x < max && free)
            {
                if (_vel.x < -slow) _vel.x += slow;
                _vel.x += a;
            }
            else if (c.Left && _vel.x > -acc && free && fast)
            {
                if (_vel.y == 0f || wings > 0 || _mount.CanFly)
                {
                    if (_vel.x > slow) _vel.x -= slow;
                    _vel.x -= a * 0.2f;
                    if (wings > 0) _vel.x -= a * 0.2f;
                }
                if (_vel.x < -fastRun && _vel.y == 0f && Ridden == null) SpawnFastRunParticles();
            }
            else if (c.Right && _vel.x < acc && free && fast)
            {
                if (_vel.y == 0f || wings > 0 || _mount.CanFly)
                {
                    if (_vel.x < -slow) _vel.x += slow;
                    _vel.x += a * 0.2f;
                    if (wings > 0) _vel.x += a * 0.2f;
                }
                if (_vel.x > fastRun && _vel.y == 0f && Ridden == null) SpawnFastRunParticles();
            }
            else
            {
                float by = _vel.y == 0f ? slow : slow * 0.5f;
                if (_vel.x > by) _vel.x -= by;
                else if (_vel.x < -by) _vel.x += by;
                else _vel.x = 0f;
            }
        }

        private void JumpMovement(in Controls c, int jumpHeight, float jumpSpeed)
        {
            SlimeStomp();
            if (!c.Jump)
            {
                _jump = 0;
                _releaseJump = true;
                _rocketRelease = true;
                return;
            }
            bool autoJump = AutoJump && !_sliding;
            bool flipper = _wet && _stats.AccFlipper;
            bool slimeWater = SlimeRidden && _wetSlime > 0;
            if (slimeWater) _wetSlime = 0;
            if (_releaseJump)
            {
                _gasFrames = 0;
                if (_canGas && !_sliding && !Supported() && !flipper && !slimeWater)
                {
                    StartGasJump(c);
                    return;
                }
            }
            if (_jump > 0)
            {
                if (_vel.y == 0f) _jump = 0;
                else
                {
                    _vel.y = -jumpSpeed;
                    _jump--;
                }
            }
            else if ((_sliding || _vel.y == 0f || slimeWater || _canCloud || _canFart || _canSail || flipper)
                && (_releaseJump || autoJump && (_vel.y == 0f || _sliding)))
            {
                if (_sliding || _vel.y == 0f) _justJumped = true;
                bool swim = false;
                if (flipper)
                {
                    if (_swimTime == 0) _swimTime = 30;
                    swim = true;
                }
                bool fart = false, sail = false;
                if (!flipper && !slimeWater)
                {
                    if (_canFart) { fart = true; _canFart = false; }
                    else if (_canSail) { sail = true; _canSail = false; }
                    else _canCloud = false;
                }
                _canRocket = false;
                _rocketRelease = false;
                if (_vel.y == 0f || _sliding || autoJump && _justJumped) RefreshJumps();
                if (_vel.y == 0f || swim || _sliding || slimeWater)
                {
                    _vel.y = -jumpSpeed;
                    _jump = jumpHeight;
                    if (_sliding) _vel.x = WallJumpX * -_slideDir;
                }
                else
                {
                    _vel.y = -jumpSpeed;
                    if (sail) { _doingSail = true; _jump = (int)(jumpHeight * 1.25); }
                    else if (fart) { _doingFart = true; _jump = jumpHeight * 2; }
                    else { _doingCloud = true; _jump = (int)(jumpHeight * 0.75); }
                    if (fart) Sound(Audio.TerraSoundID.ItemN(16));
                    else Sound(Audio.TerraSoundID.DoubleJump);
                    DoubleJumpStartFx(!sail && !fart, sail, fart);
                    AutoTest.Runner.Trace($"double jump {(sail ? "sail" : fart ? "fart" : "cloud")} jump {_jump}");
                }
            }
            _releaseJump = false;
        }

        private void CarpetMovement(in Controls c, float gravity)
        {
            if (!_stats.Flag("carpet") || Ridden != null || _canGas || _canCloud || _canFart || _canSail || _jump != 0 || _vel.y == 0f
                || _rocketTime != 0 || _wingTime != 0f || Projectiles.Grapples.Latched(_p, out _, out _)) return;
            if (c.Jump && _canCarpet)
            {
                _canCarpet = false;
                _carpetTime = 300;
            }
            if (_carpetTime <= 0 || !c.Jump) return;
            _fallStart = TerraCollision.Cell(_pos.y);
            _carpetTime--;
            if (_vel.y > -gravity) _vel.y = -(gravity + 1E-06f);
        }

        private void MountFlight(in Controls c, float gravity, float maxFall, float jumpSpeed)
        {
            if (_mount.Flight())
            {
                if (c.Down)
                {
                    _vel.y *= 0.9f;
                    if (_vel.y > -1f && _vel.y < 0.5f) _vel.y = 1E-05f;
                    return;
                }
                float lift = 0.1f, cap = jumpSpeed;
                if (_vel.y > 0f) _vel.y -= lift * 5f;
                else if (_vel.y > -cap * 1.5f) _vel.y -= lift;
                if (_vel.y < -cap * 1.5f) _vel.y = -cap * 1.5f;
                return;
            }
            _vel.y += gravity / 3f;
            if (_vel.y > maxFall / 3f && !c.Down) _vel.y = maxFall / 3f;
        }

        private void WingMovement(in Controls c, int wings, float jumpSpeed)
        {
            if (wings == 4 && c.Up)
            {
                _vel.y -= 0.2f;
                if (_vel.y > 0f) _vel.y -= 1f;
                else if (_vel.y > -jumpSpeed) _vel.y -= 0.2f;
                if (_vel.y < -jumpSpeed * 3f) _vel.y = -jumpSpeed * 3f;
                _wingTime -= 2f;
            }
            else
            {
                float lift = 0.1f, brake = 0.5f, cap = 1.5f, softCap = 0.5f, push = 0.1f;
                if (wings == 12) cap = 1.805f;
                if (wings == 30)
                {
                    softCap = 1f;
                    cap = 2.45f;
                    if (!c.Down) lift = 0.15f;
                }
                _vel.y -= lift;
                if (_vel.y > 0f) _vel.y -= brake;
                else if (_vel.y > -jumpSpeed * softCap) _vel.y -= push;
                if (_vel.y < -jumpSpeed * cap) _vel.y = -jumpSpeed * cap;
                bool hover = wings == 30 && c.Down && !c.Left && !c.Right;
                _wingTime -= hover ? 0.5f : 1f;
            }
        }

        private void WaterWalk(in Controls c)
        {
            _onWater = false;
            if (!_stats.Flag("waterWalk2") || c.Down || _wet || !_room.water || _mirrored) return;
            float surface = _t.ToTerraY(_room.FloatWaterLevel(_t.ToFeet(_pos, W, H)));
            float bottom = _pos.y + H;
            if (bottom <= surface + 0.01f && bottom + _vel.y > surface)
            {
                _vel.y = surface - bottom;
                _onWater = true;
            }
        }
    }
}
