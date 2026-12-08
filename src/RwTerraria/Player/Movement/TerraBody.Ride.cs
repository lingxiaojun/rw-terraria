using RwTerraria.Core;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 骑生物：不跑泰拉移动，每 tick 把脚放到坐骑的座位上，不做物体碰撞（否则坐骑的接触反应会打到骑手）。
    internal sealed partial class TerraBody
    {
        private Creature _steed;
        private bool _rideLow;
        /// <summary>坐直所需的座位上方净空（房间 px）；不够就趴着。</summary>
        private const float SitRoom = (TerraScale.PlayerH - 8) * TerraScale.Px;

        private float FreeAbove(Vector2 feet, Vector2 up)
        {
            WorldSys.FineGrid g = WorldSys.FineGrid.For(_room);
            Vector2 side = new Vector2(up.y, -up.x) * (TerraScale.HitboxW * 0.4f);
            for (float d = 2f; d < SitRoom + 6f; d += 2f)
                for (int k = -1; k <= 1; k++)
                {
                    Vector2 at = feet + up * d + side * k;
                    if (g.Solid(Mathf.FloorToInt(at.x / 10f), Mathf.FloorToInt(at.y / 10f))) return d;
                }
            return float.MaxValue;
        }

        internal Creature Steed => _steed;

        internal void Mount(Creature steed)
        {
            Interrupt();
            _sitting = _cling = _sliding = false;
            _gravDir = 1;
            _steed = steed;
        }

        internal void Unmount(Vector2 kick)
        {
            if (_steed == null) return;
            _steed = null;
            _p.CollideWithObjects = true;
            TerraPlayerState s = TerraPlayerState.For(_p);
            s.Tilt = 0f;
            _needsSync = true;
            if (_p.room == null || _p.inShortcut) return;
            Resync(s);
            _vel = kick;
        }

        private void RideTick(TerraPlayerState s)
        {
            if (_steed.enteringShortCut.HasValue || _steed.room != _p.room)
            {
                s.DrivenByTerraMovement = false;
                _needsSync = true;
                return;
            }
            bool moved = _needsSync || _p.room != _room;
            _room = _p.room;
            if (moved) _t = new TerraTiles(WorldSys.FineGrid.For(_room));
            _needsSync = false;
            _p.CollideWithObjects = false;
            Riding.Seat(_steed, out Vector2 feet, out Vector2 up, out int facing);
            _pos = _t.ToTerra(feet, W, H);
            _prevPos = moved ? _pos : _prevPos;
            _vel = Vector2.zero;
            _fallStart = TerraCollision.Cell(_pos.y);
            if (!s.LockDirection) _dir = facing;
            Publish(s);
            _prevPos = _pos;
            s.Vel = _steed.mainBodyChunk.vel;
            foreach (BodyChunk ch in _p.bodyChunks) ch.vel = s.Vel;
            bool hang = Riding.Hangs(_steed);
            _rideLow = !hang && FreeAbove(feet, up) < (_rideLow ? SitRoom + 4f : SitRoom);
            s.Grounded = !hang;
            s.Pose = hang ? TerraPose.Climb : TerraPose.Sit;
            s.Crawling = _rideLow;
            s.RopeSide = hang;
            s.SeatOffset = Vector2.zero;
            s.SeatTorso = hang || _rideLow ? 0 : -4;
            s.Tilt = Mathf.LerpAngle(moved ? 0f : s.Tilt, Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg, 0.3f);
        }
    }
}
