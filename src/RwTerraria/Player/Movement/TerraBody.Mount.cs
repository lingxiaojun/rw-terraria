using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 坐骑接入泰拉移动：碰撞箱按底边加高 heightBoost，跑速、加速、跳跃换成坐骑的；史莱姆类另有落踩、入水弹跳与空中竖直位移加倍。
    internal sealed partial class TerraBody
    {
        private PlayerMount _mount;
        private MountDef _applied;
        private int _boost;
        private int _wetSlime;

        private int H => Crawling ? CrawlSize : TerraScale.PlayerH + _boost;

        private MountDef Ridden => _mount?.Def;

        private bool SlimeRidden => Ridden != null && Ridden.Slime;

        internal bool SlimeDontHyperJump => SlimeRidden && _wetSlime > 0 && !_jumpHeld;
        private bool _jumpHeld;
        private bool _upTapped;

        internal bool CanMount(MountDef d)
        {
            if (d == null || d.Type == MountDef.Rat || Crawling || _room == null || _gravDir != 1 || !TerraPlayerState.For(_p).DrivenByTerraMovement) return false;
            if (!d.CanUseHooks && !d.Cart && Projectiles.Grapples.Latched(_p, out _, out _)) return false;
            int h = H + d.HeightBoost;
            return !TerraCollision.SolidCollision(_t, new Vector2(_pos.x, _pos.y + H - h) + _vel, W, h);
        }

        private void SyncMount()
        {
            MountDef d = Ridden;
            if (d == _applied) return;
            if (_applied != null) SpawnDust(_applied);
            int w = W, h = H;
            _boost = d?.HeightBoost ?? 0;
            _applied = d;
            var shift = new Vector2((w - W) / 2f, h - H);
            _pos += shift;
            _prevPos += shift;
            _wetSlime = 0;
            if (d == null) return;
            _pulley = false;
            _cling = false;
            SpawnDust(d);
        }

        private void SpawnDust(MountDef d)
        {
            if (d.SpawnDust <= 0) return;
            Vector2 at = RealPos - new Vector2(20f, 0f);
            Items.TileFeedback fx = Items.TileFeedback.For(_room);
            for (int k = 0; k < 100; k++)
            {
                Items.TerraDust dust = fx.NewDustDirect(at, W + 40, H, d.SpawnDust);
                dust.Scale += Random.Range(-10, 21) * 0.01f;
                if (Random.Range(0, 2) == 0)
                {
                    dust.Scale *= 1.3f;
                    dust.NoGravity = true;
                }
                else dust.Velocity *= 0.5f;
                dust.Velocity += _vel * 0.8f;
            }
        }

        private void MountJump(ref int jumpHeight, ref float jumpSpeed)
        {
            jumpHeight = Ridden.JumpHeight;
            jumpSpeed = Ridden.JumpSpeed;
        }

        private void MountRunSpeeds(int wings, ref float max, ref float acc, ref float a)
        {
            MountDef d = Ridden;
            if (d.CanUseWings && wings > 0 && _vel.y != 0f)
            {
                max = Mathf.Max(max, _mount.RunSpeed);
                acc = Mathf.Max(acc, d.DashSpeed);
                a = Mathf.Max(a, d.Acceleration);
            }
            else
            {
                max = _mount.RunSpeed;
                acc = d.DashSpeed;
                a = d.Acceleration;
            }
        }

        private void SlimeStomp()
        {
            if (!SlimeRidden || _wetSlime != 0 || !(_vel.y > 0f)) return;
            var box = new Rect(_pos.x - 12f, _pos.y + H - 1f - 6f, W + 24f, 14f);
            Room room = _p.room;
            float roomH = FineGrid.For(room).Height * 10f;
            foreach (Creature cr in Items.ItemUser.Targets(room))
            {
                CreatureHealth ch = CreatureHealth.For(cr);
                if (ch.DontTakeDamage || ch.Dead || ch.Immune > 0) continue;
                if (!Items.ItemUser.Overlaps(cr, box, roomH)) continue;
                if (!room.VisualContact(_p.mainBodyChunk.pos, cr.mainBodyChunk.pos)) continue;
                int dir = _vel.x < 0f ? -1 : _vel.x > 0f ? 1 : _dir;
                PlayerHits.Direct(_p, cr, (int)(40f * _stats.MinionDamage), 5f, dir, false, "SlimeMount stomp");
                ch.Immune = 10;
                _vel.y = -10f;
                PlayerHealth.For(_p).GiveImmuneTimeForCollisionAttack(6);
                return;
            }
        }

        private void SlimeWater()
        {
            if (_wetSlime > 0) _wetSlime--;
            if (!SlimeRidden || !_wet) return;
            _wetSlime = 30;
            if (_vel.y > 2f) _vel.y *= 0.9f;
            _vel.y -= 0.5f;
            if (_vel.y < -4f) _vel.y = -4f;
        }

        private void SlimeHyperCollide(bool fallThrough, bool ignorePlats)
        {
            if (!SlimeRidden || _vel.y == 0f || SlimeDontHyperJump || WetSlow) return;
            Vector2 r = TerraCollision.TileCollision(_t, _pos, new Vector2(0f, _vel.y), W, H, fallThrough, ignorePlats, out bool up, out float? floorY, out _);
            if (up) _jump = 0;
            _pos.y += r.y;
            if (floorY.HasValue) _pos.y = floorY.Value - H;
            _vel.y = r.y;
        }

        private void MountHoverTakeOff(float gravity)
        {
            if (_vel.y == 0f && Ridden != null && _mount.CanHover && _upTapped) _vel.y = -(Ridden.Acceleration + gravity + 0.001f);
        }

        private void MountHover(in Controls c, float gravity)
        {
            if (!_mount.HoverState)
            {
                _vel.y += gravity;
                return;
            }
            float rate = gravity / Gravity;
            if (rate < 0.25f) rate = 0.25f;
            bool canRise = _mount.SpendHover(rate);
            float f = _mount.FatigueRatio;
            float acc = Ridden.Acceleration;
            float top = 4f * f, bottom = 4f * f;
            if (top == 0f) top = -0.001f;
            if (bottom == 0f) bottom = -0.001f;
            float vy = _vel.y;
            if ((c.Up || c.Jump) && canRise)
            {
                top = -2f - 6f * (1f - f);
                vy -= acc;
            }
            else if (c.Down)
            {
                bottom = 8f;
                vy += acc;
            }
            if (vy < top) vy = top - vy < acc ? top : vy + acc;
            else if (vy > bottom) vy = vy - bottom < acc ? bottom : vy - acc;
            _vel.y = vy;
            if (top == -0.001f && bottom == -0.001f && vy == -0.001f) _pos.y += 0.001f;
            _fallStart = TerraCollision.Cell(_pos.y);
        }

        private void MountFrame(in Controls c, float gravity)
        {
            if (Ridden == null || Crawling) return;
            int state;
            if (_vel.y != 0f && _mount.RunningGraceTime <= 0)
            {
                if (_mount.FlyTime > 0 && _jump == 0 && c.Jump && !_mount.CanHover) state = PlayerMount.StateFlying;
                else if (_wet) state = PlayerMount.StateSwimming;
                else state = PlayerMount.StateInAir;
                if (state != PlayerMount.StateSwimming) TryBeginningFlight(c, state, gravity);
                _mount.UpdateFrame(state, _vel, _justJumped, c.Down);
                if (state != PlayerMount.StateSwimming && !c.Up && !c.Down && !c.Jump
                    && TerraCollision.TileCollision(_t, _pos, new Vector2(0f, 4f), W, H, false, false, out _, out _, out _).y == 0f)
                    _mount.UpdateFrame(GroundedState(), _vel, _justJumped, c.Down);
            }
            else _mount.UpdateFrame(GroundedState(), _vel, _justJumped, c.Down);
        }

        // 悬停坐骑不按键刚进入空中（如走下台阶）时，撤回本帧下落与重力，就地开始悬停
        private void TryBeginningFlight(in Controls c, int state, float gravity)
        {
            if (_mount.FrameState == state || !_mount.CanHover || c.Up || c.Down || c.Jump) return;
            if (TerraCollision.TileCollision(_t, _pos + new Vector2(0f, -0.001f), new Vector2(0f, 1f), W, H, false, false, out _, out _, out _).y == 0f) return;
            _pos.y -= _vel.y;
            _vel.y -= gravity;
        }

        private int GroundedState()
        {
            if (Ridden.CanUseHooks && Projectiles.Grapples.Latched(_p, out _, out _)) return PlayerMount.StateInAir;
            return _vel.x == 0f ? PlayerMount.StateStanding : PlayerMount.StateRunning;
        }

        private void DismountForSpace()
        {
            _mount.Dismount("no room at pipe exit");
            _boost = 0;
            _applied = null;
        }
    }
}
