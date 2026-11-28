using RwTerraria.VanillaDataSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 地面与空中移动：跑动、多段跳、翅膀、水上行走。
    internal sealed partial class TerraBody
    {
        private float _wingTime;

        internal void RefillWings()
        {
            if (_stats != null) _wingTime = _stats.WingTimeMax;
        }
        private bool _justJumped, _flapSound, _wingBuzz;
        private ChunkDynamicSoundLoop _buzzLoop, _wooshLoop;
        private float _woosh, _wooshPitch;
        private enum ExtraJump { None, Sandstorm, Blizzard, Fart, Sail, Cloud }
        private static readonly (ExtraJump kind, string stat, float height)[] ExtraJumps =
        {
            (ExtraJump.Sandstorm, "hasJumpOption_Sandstorm", 3f), (ExtraJump.Blizzard, "hasJumpOption_Blizzard", 1.5f),
            (ExtraJump.Fart, "hasJumpOption_Fart", 2f), (ExtraJump.Sail, "hasJumpOption_Sail", 1.25f), (ExtraJump.Cloud, "hasJumpOption_Cloud", 0.75f),
        };
        private ExtraJump _doing;
        private bool _sandStorm;
        private int _canJump;

        private bool HasJump(ExtraJump k) => _stats.Flag(ExtraJumps[(int)k - 1].stat);
        private bool CanJump(ExtraJump k) => (_canJump & (1 << (int)k)) != 0;
        private bool Doing(ExtraJump k) => _doing == k && HasJump(k) && !CanJump(k);
        private bool _onWater;
        private bool _canCarpet;
        private int _carpetTime;
        private const int RocketTimeMax = 7;
        private int _rocketTime, _rocketDelay, _rocketSoundDelay;
        private bool _canRocket, _rocketRelease;

        private int Wings => Crawling ? 0 : _stats.WingsLogic;
        private bool AutoJump => !Crawling && _stats.AutoJump;

        private void RefreshFlight()
        {
            _wingTime = _stats.WingTimeMax;
            _rocketTime = RocketTimeMax;
        }

        private void RefreshJumps()
        {
            _canJump = 0;
            foreach (var j in ExtraJumps)
                if (_stats.Flag(j.stat)) _canJump |= 1 << (int)j.kind;
            if (Supported() || _sliding || Projectiles.Grapples.Latched(_p, out _, out _))
            {
                _gasLeft = _stats.GasCharges;
                _gasFrames = 0;
            }
            else if (!_stats.JumpGas) _gasLeft = 0;
        }

        private void RefreshDoubleJumps()
        {
            if (Crawling)
            {
                _canJump = 0;
                _gasLeft = 0;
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
            foreach (var j in ExtraJumps)
                if (!_stats.Flag(j.stat)) _canJump &= ~(1 << (int)j.kind);
            if (!_stats.JumpGas) _gasLeft = _gasFrames = 0;
        }

        private void AirMovement(in Controls c, float gravity, float maxFall, int jumpHeight, float jumpSpeed)
        {
            float max = _stats.MaxRunSpeed, acc = _stats.AccRunSpeed, a = _stats.RunAcceleration, slow = _stats.RunSlowdown;
            int wings = Wings, shape = FlightShape(wings);
            if (wings > 0 && _vel.y != 0f) WingAirLogicTweaks(c, wings, ref acc, ref a);
            if (_sandStorm) { a *= 1.5f; max *= 2f; }
            if (_doing == ExtraJump.Blizzard && HasJump(ExtraJump.Blizzard)) { a *= 3f; max *= 1.5f; }
            if (_doing == ExtraJump.Fart && HasJump(ExtraJump.Fart)) { a *= 3f; max *= 1.75f; }
            if (_doing == ExtraJump.Sail && HasJump(ExtraJump.Sail)) { a *= 1.5f; max *= 1.25f; }
            if (Crawling)
            {
                slow = 0.2f;
                CrawlRunSpeeds(ref max, ref acc, ref a);
            }
            HorizontalMovement(c, max, acc, a, slow, wings);
            RefreshDoubleJumps();
            _sandStorm = false;
            JumpMovement(c, jumpHeight, jumpSpeed);
            if (wings == 0) _wingTime = 0f;
            if (_jump == 0) _doing = ExtraJump.None;
            if (_gasFrames > 0)
            {
                _gasFrames--;
                _vel.y = Mathf.Min(_vel.y + gravity, maxFall);
                WingFrame(false);
                WingFlapSound(false);
                return;
            }
            WallslideMovement(c, gravity);
            CarpetMovement(c, gravity);
            DoubleJumpVisuals();
            if (wings > 0) _sandStorm = false;
            if (_sandStorm && _miscCounter % 4 == 0 && Items.ItemUser.For(_p).ItemAnimation == 0) _dir = -_dir;

            if ((_vel.y == 0f || _sliding) && _releaseJump || AutoJump && _justJumped) _wingTime = _stats.WingTimeMax;
            bool flying = wings > 0 && c.Jump && _wingTime > 0f && _jump == 0 && _vel.y != 0f;
            if (HoverDownWing(shape) && c.Jump && c.Down && _wingTime > 0f) flying = true;
            if (flying) WingMovement(c, shape, jumpSpeed);
            WingFrame(flying);
            WingFlapSound(flying);
            if (flying && _visWings == Items.RwItems.CentiwingWings) _wingBuzz = true;
            bool rocketing = RocketMovement(c, wings, jumpSpeed);
            if (!flying && !rocketing)
            {
                if (wings > 0 && c.Jump && _vel.y > 0f && !_feather)
                {
                    _fallStart = TerraCollision.Cell(_pos.y);
                    GlideWingFrame();
                    _vel.y += gravity / 3f;
                    if (_vel.y > maxFall / 3f && !c.Down) _vel.y = maxFall / 3f;
                }
                else _vel.y += gravity;
            }
            if (_vel.y > maxFall) _vel.y = maxFall;
            if (HoverDownWing(shape) && c.Down && c.Jump && _wingTime > 0f)
            {
                _vel.y *= 0.9f;
                if (_vel.y > -2f && _vel.y < 1f) _vel.y = 1E-05f;
            }
        }

        private void WingFlapSound(bool flying)
        {
            int w = _visWings;
            if (!flying || w == 0 || w == Items.RwItems.CentiwingWings || w == Items.RwItems.MirosWings) return;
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
            if (want != 0 && !_sandStorm && !PlayerSys.TerraPlayerState.For(_p).LockDirection) _dir = want;
            bool fast = !_stats.Flag("slow") && !_stats.Flag("burned");
            if (c.Left && _vel.x > -max)
            {
                if (_vel.x > slow) _vel.x -= slow;
                _vel.x -= a;
            }
            else if (c.Right && _vel.x < max)
            {
                if (_vel.x < -slow) _vel.x += slow;
                _vel.x += a;
            }
            else if (c.Left && _vel.x > -acc && fast)
            {
                if (_vel.y == 0f || wings > 0)
                {
                    if (_vel.x > slow) _vel.x -= slow;
                    _vel.x -= a * 0.2f;
                    if (wings > 0) _vel.x -= a * 0.2f;
                }
                if (_vel.x < -fastRun && _vel.y == 0f && !Crawling) SpawnFastRunParticles();
            }
            else if (c.Right && _vel.x < acc && fast)
            {
                if (_vel.y == 0f || wings > 0)
                {
                    if (_vel.x < -slow) _vel.x += slow;
                    _vel.x += a * 0.2f;
                    if (wings > 0) _vel.x += a * 0.2f;
                }
                if (_vel.x > fastRun && _vel.y == 0f && !Crawling) SpawnFastRunParticles();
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
            if (!c.Jump)
            {
                _jump = 0;
                _releaseJump = true;
                _rocketRelease = true;
                return;
            }
            bool autoJump = AutoJump && !_sliding;
            bool flipper = _wet && _stats.AccFlipper;
            if (_releaseJump)
            {
                _gasFrames = 0;
                if (_gasLeft > 0 && !_sliding && !Supported() && !flipper)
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
            else if ((_sliding || _vel.y == 0f || _canJump != 0 || flipper)
                && (_releaseJump || autoJump && (_vel.y == 0f || _sliding)))
            {
                if (_sliding || _vel.y == 0f) _justJumped = true;
                _canRocket = _rocketRelease = false;
                bool swim = false;
                if (flipper)
                {
                    if (_swimTime == 0) _swimTime = 30;
                    swim = true;
                }
                var extra = ExtraJumps[ExtraJumps.Length - 1];
                if (!flipper)
                {
                    foreach (var j in ExtraJumps)
                        if (CanJump(j.kind)) { extra = j; break; }
                    _canJump &= ~(1 << (int)extra.kind);
                }
                if (_vel.y == 0f || _sliding || autoJump && _justJumped) RefreshJumps();
                if (_vel.y == 0f || swim || _sliding)
                {
                    _vel.y = -jumpSpeed;
                    _jump = jumpHeight;
                    if (_sliding) _vel.x = WallJumpX * -_slideDir;
                }
                else
                {
                    _vel.y = -jumpSpeed;
                    _doing = extra.kind;
                    _jump = (int)(jumpHeight * extra.height);
                    if (_doing == ExtraJump.Fart) Sound(2, 16);
                    else Sound(Audio.TerraSoundID.DoubleJump);
                    DoubleJumpStartFx(_doing);
                }
            }
            _releaseJump = false;
        }

        // 火箭靴；返回本帧是否在喷射（喷射代替重力）。
        private bool RocketMovement(in Controls c, int wings, float jumpSpeed)
        {
            int rocket = Crawling ? 0 : (int)_stats.Num("rocketBoots");
            if (wings > 0 && rocket != 0 && _vel.y != 0f && _rocketTime != 0)
            {
                _wingTime = Mathf.Min(_wingTime + _rocketTime * 6, _stats.WingTimeMax + _rocketTime * 6);
                _rocketTime = 0;
            }
            if (_vel.y == 0f || _sliding || AutoJump && _justJumped) _rocketTime = RocketTimeMax;
            if ((_gravDir == 1f && _vel.y > -jumpSpeed || _gravDir == -1f && _vel.y < jumpSpeed) && _vel.y != 0f) _canRocket = true;
            if ((_wingTime == 0f || wings == 0) && rocket != 0 && c.Jump && _rocketDelay == 0 && _canRocket && _rocketRelease)
            {
                if (_rocketTime > 0)
                {
                    _rocketTime--;
                    _rocketDelay = 10;
                    if (_rocketSoundDelay <= 0)
                    {
                        _rocketSoundDelay = rocket == 1 ? 30 : 15;
                        Sound(2, rocket == 1 ? 13 : 24);
                    }
                }
                else _canRocket = false;
            }
            if (_rocketSoundDelay > 0) _rocketSoundDelay--;
            if (_rocketDelay <= 0) return false;
            RocketVisuals(rocket);
            _rocketDelay--;
            _fallStart = TerraCollision.Cell(_pos.y);
            _vel.y -= 0.1f * _gravDir;
            if (_gravDir == 1f)
            {
                if (_vel.y > 0f) _vel.y -= 0.5f;
                else if (_vel.y > -jumpSpeed * 0.5f) _vel.y -= 0.1f;
                if (_vel.y < -jumpSpeed * 1.5f) _vel.y = -jumpSpeed * 1.5f;
            }
            else
            {
                if (_vel.y < 0f) _vel.y += 0.5f;
                else if (_vel.y < jumpSpeed * 0.5f) _vel.y += 0.1f;
                if (_vel.y > jumpSpeed * 1.5f) _vel.y = jumpSpeed * 1.5f;
            }
            return true;
        }

        private void CarpetMovement(in Controls c, float gravity)
        {
            if (!_stats.Flag("carpet") || Crawling || _gasLeft > 0 || _canJump != 0 || _jump != 0 || _vel.y == 0f
                || _wingTime != 0f || Projectiles.Grapples.Latched(_p, out _, out _)) return;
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

        private void WingMovement(in Controls c, int wings, float jumpSpeed)
        {
            float lift = 0.1f, brake = 0.5f, cap = 1.5f, softCap = 0.5f, push = 0.1f;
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

        private void WaterWalk(in Controls c)
        {
            _onWater = false;
            if (!_stats.Flag("waterWalk2") && !_stats.Flag("waterWalk") || c.Down || _wet || !_room.water || _mirrored) return;
            float surface = _t.ToTerraY(_room.FloatWaterLevel(_t.ToFeet(_pos, W, H)));
            float bottom = _pos.y + H;
            if (bottom <= surface + 0.01f && bottom + _vel.y > surface)
            {
                _vel.y = surface - bottom;
                _onWater = true;
                _fallStart = TerraCollision.Cell(_pos.y);
            }
        }
    }
}
