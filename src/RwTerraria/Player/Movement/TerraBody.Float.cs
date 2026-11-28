using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 重力随房间重力缩放，低于 FloatBelowGravity 为漂浮；被守卫念力罩住时交还雨世界物理。
    internal sealed partial class TerraBody
    {
        private const float FloatBelowGravity = 0.1f;
        private const float FloatThrust = 0.06f, FloatMaxSpeed = 3f, FloatDrag = 0.985f, FloatHardMax = 8f, PushOffSpeed = 5f;

        private bool _floating, _levitating;
        private string _heldBy;
        private TempleGuard _guard;
        private Vector2 _prevWant;

        internal bool GuardHeld => _heldBy == "guard";

        private float RoomGravity() => Mathf.Clamp01(_p.EffectiveRoomGravity);

        private void FloatMovement(in Controls c, float gravity)
        {
            _jump = 0;
            _sliding = false;
            _fallStart = TerraCollision.Cell(_pos.y);
            var want = new Vector2((c.Right ? 1 : 0) - (c.Left ? 1 : 0), (c.Down ? 1 : 0) - (c.Up ? 1 : 0));
            if (want.x != 0f && !TerraPlayerState.For(_p).LockDirection) _dir = want.x > 0f ? 1 : -1;
            if (want != Vector2.zero)
            {
                want.Normalize();
                Vector2 v = _vel + want * FloatThrust;
                if (v.magnitude > FloatMaxSpeed && v.magnitude > _vel.magnitude) v = v.normalized * Mathf.Max(FloatMaxSpeed, _vel.magnitude);
                _vel = v;
            }
            _vel *= FloatDrag;

            Vector2 n = SurfaceNormal();
            if (n != Vector2.zero)
            {
                bool jumpPressed = c.Jump && _releaseJump;
                bool awayPressed = Vector2.Dot(want, n) > 0.5f && Vector2.Dot(_prevWant, n) <= 0.5f;
                if (jumpPressed || awayPressed)
                {
                    Vector2 d = Vector2.Dot(want, n) > 0f ? (want + n).normalized : n;
                    _vel = d * PushOffSpeed;
                }
            }
            _releaseJump = !c.Jump;
            _prevWant = want;
            _vel.y += gravity;
            _vel = Vector2.ClampMagnitude(_vel, FloatHardMax);
        }

        internal bool CanLevitate => !_sitting && !_cling && !Crawling && !_wet && _steed == null && !_p.Sleeping && !PlayerHold.Grabbed(_p) && !PlayerHold.For(_p).Tethered;

        internal bool CanBlink => !_sitting && !Crawling && _steed == null && !_p.Sleeping && !PlayerHold.For(_p).Tethered;

        private void Levitate(in Controls c)
        {
            _jump = 0;
            _sliding = false;
            _fallStart = TerraCollision.Cell(_pos.y);
            RwLanding.Cancel(_p);
            var want = new Vector2((c.Right ? 1 : 0) - (c.Left ? 1 : 0), (c.Down ? 1 : 0) - (c.Up || c.Jump ? 1 : 0));
            if (EchoPowers.Lingering(_p))
            {
                if (want.x != 0f && !TerraPlayerState.For(_p).LockDirection) _dir = want.x > 0f ? 1 : -1;
                _vel.x = want.x != 0f ? Mathf.Clamp((want.x * _vel.x < 0f ? _vel.x * 0.9f : _vel.x) + want.x * 0.2f, -7f, 7f) : Mathf.Abs(_vel.x) > 0.2f ? _vel.x * 0.9f : 0f;
                _vel.y = want.y != 0f ? Mathf.Clamp((want.y * _vel.y < 0f ? _vel.y * 0.9f : _vel.y) + want.y * 0.2f, -7f, 7f) : Mathf.Abs(_vel.y) > 0.2f ? _vel.y * 0.9f : 0f;
                _releaseJump = !c.Jump;
                return;
            }
            if (EchoPowers.For(_p).Holding) want = Vector2.zero;
            if (want.x != 0f && !TerraPlayerState.For(_p).LockDirection) _dir = want.x > 0f ? 1 : -1;
            _vel = Vector2.MoveTowards(_vel, want.normalized * EchoPowers.Speed, 0.15f);
            _releaseJump = !c.Jump;
        }

        /// <summary>dir 为泰拉坐标；返回实际位移。</summary>
        internal Vector2 Blink(Vector2 dir, float dist)
        {
            Vector2 from = _pos;
            dir.Normalize();
            float maxX = _room.TileWidth * 20f / TerraScale.Px - W, maxY = _t.HeightPx - H;
            if (_room.abstractRoom.gate)
            {
                int steps = Mathf.CeilToInt(dist / 8f);
                for (int i = 0; i < steps; i++)
                {
                    Vector2 r = TerraCollision.TileCollision(_t, _pos, dir * (dist / steps), W, H, true, true, out _, out float? floorY, out float? wallX);
                    if (r == Vector2.zero) break;
                    _pos += r;
                    if (floorY.HasValue) _pos.y = floorY.Value - H;
                    if (wallX.HasValue) _pos.x = wallX.Value;
                }
            }
            else
                for (float k = dist; k > 0f; k -= 4f)
                {
                    Vector2 at = from + dir * k;
                    if (at.x < 0f || at.y < 0f || at.x > maxX || at.y > maxY || TerraCollision.SolidCollision(_t, at, W, H)) continue;
                    _pos = at;
                    break;
                }
            _prevPos = _pos;
            _vel = Vector2.zero;
            _jump = 0;
            _fallStart = TerraCollision.Cell(_pos.y);
            _cling = _pulley = _sliding = false;
            RwLanding.Cancel(_p);
            return _pos - from;
        }

        private Vector2 SurfaceNormal()
        {
            var n = Vector2.zero;
            if (TerraCollision.SolidCollision(_t, _pos + new Vector2(-1f, 0f), W, H)) n.x += 1f;
            if (TerraCollision.SolidCollision(_t, _pos + new Vector2(1f, 0f), W, H)) n.x -= 1f;
            if (TerraCollision.SolidCollision(_t, _pos + new Vector2(0f, -1f), W, H)) n.y += 1f;
            if (TerraCollision.SolidCollision(_t, _pos + new Vector2(0f, 1f), W, H)) n.y -= 1f;
            return n == Vector2.zero ? n : n.normalized;
        }

        private bool HeldByGuard()
        {
            foreach (AbstractCreature ac in _p.room.abstractRoom.creatures)
                if (ac.realizedCreature is TempleGuard g && g.Consious && g.AI.telekinesis)
                    foreach (BodyChunk ch in _p.bodyChunks)
                        if (RWCustom.Custom.DistLess(g.telekineticPoint, ch.pos, g.AI.floorSlam ? 300f : 200f)) { _guard = g; return true; }
            return false;
        }

        private void YieldToVanilla(TerraPlayerState s, string by)
        {
            if (_heldBy != by)
            {
                Log.Info($"{by} grabbed player: vanilla physics | {Debug}");
                Interrupt();
            }
            _heldBy = by;
            _floating = false;
            s.DrivenByTerraMovement = false;
            foreach (BodyChunk ch in _p.bodyChunks) ch.collideWithTerrain = true;
            _needsSync = true;
        }

        private void TakeChunkVelocity(string by)
        {
            float m = TerraScale.Px * TerraScale.FramesPerTick;
            Vector2 v = _p.mainBodyChunk.vel;
            _vel = Vector2.ClampMagnitude(new Vector2(v.x / m, -v.y / m), 16f);
            Log.Info($"{by} released player: terra control | {Debug}");
        }

        internal Player.InputPackage GuardInput() => new Player.InputPackage(false, Options.ControlSetup.Preset.None,
            Mathf.RoundToInt(_guard.AI.telekinGetToDir.x), Mathf.Min(0, Mathf.RoundToInt(_guard.AI.telekinGetToDir.y)), false, false, false, false, false);
    }
}
