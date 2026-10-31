using System.Collections.Generic;
using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 重力随房间重力连续缩放；低于 FloatBelowGravity 为漂浮：四向轻推、限速，贴着实心可蹬开，无摔落。
    // 蠕虫草拉住时交还雨世界物理与输入，松开后按 chunk 重新放置并继承其速度。
    internal sealed partial class TerraBody
    {
        private const float FloatBelowGravity = 0.1f;
        private const float FloatThrust = 0.06f, FloatMaxSpeed = 3f, FloatDrag = 0.985f, FloatHardMax = 8f, PushOffSpeed = 5f;

        private bool _floating, _wormHeld;
        private Vector2 _prevWant;
        private Room _grassRoom;
        private readonly List<WormGrass> _grass = new List<WormGrass>();

        internal bool WormHeld => _wormHeld;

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

        private Vector2 SurfaceNormal()
        {
            var n = Vector2.zero;
            if (TerraCollision.SolidCollision(_t, _pos + new Vector2(-1f, 0f), W, H)) n.x += 1f;
            if (TerraCollision.SolidCollision(_t, _pos + new Vector2(1f, 0f), W, H)) n.x -= 1f;
            if (TerraCollision.SolidCollision(_t, _pos + new Vector2(0f, -1f), W, H)) n.y += 1f;
            if (TerraCollision.SolidCollision(_t, _pos + new Vector2(0f, 1f), W, H)) n.y -= 1f;
            return n == Vector2.zero ? n : n.normalized;
        }

        private bool HeldByWormGrass()
        {
            Room room = _p.room;
            if (room != _grassRoom)
            {
                _grassRoom = room;
                _grass.Clear();
                foreach (UpdatableAndDeletable u in room.updateList)
                    if (u is WormGrass w) _grass.Add(w);
            }
            foreach (WormGrass w in _grass)
                foreach (WormGrass.WormGrassPatch patch in w.patches)
                    foreach (WormGrass.WormGrassPatch.CreatureAndPull cp in patch.trackedCreatures)
                        if (cp.creature == _p && (cp.pull > 0f || cp.bury > 0f)) return true;
            return false;
        }

        private void YieldToWormGrass(TerraPlayerState s)
        {
            if (!_wormHeld) Log.Info($"wormgrass grabbed player: vanilla physics | {Debug}");
            _wormHeld = true;
            _floating = false;
            _pulley = false;
            s.DrivenByTerraMovement = false;
            foreach (BodyChunk ch in _p.bodyChunks) ch.collideWithTerrain = true;
            _needsSync = true;
        }

        private void TakeChunkVelocity()
        {
            float m = TerraScale.Px * TerraScale.FramesPerTick;
            Vector2 v = _p.mainBodyChunk.vel;
            _vel = new Vector2(v.x / m, -v.y / m);
            Log.Info($"wormgrass released player: terra control | {Debug}");
        }

        internal static Player.InputPackage VanillaInput() => new Player.InputPackage(false, Options.ControlSetup.Preset.None,
            (TerraInput.IsHeld(TerraAction.Right) ? 1 : 0) - (TerraInput.IsHeld(TerraAction.Left) ? 1 : 0),
            (TerraInput.IsHeld(TerraAction.Up) ? 1 : 0) - (TerraInput.IsHeld(TerraAction.Down) ? 1 : 0),
            TerraInput.IsHeld(TerraAction.Jump), false, false, false, false);
    }
}
