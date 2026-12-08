using System.Collections.Generic;
using RWCustom;
using RwTerraria.Core;
using RwTerraria.WorldSys;
using UnityEngine;

namespace RwTerraria.PlayerSys
{
    // 与宿主同步：泰拉状态写回 BodyChunk，外力挪动或传送后重新对位。
    internal sealed partial class TerraBody
    {
        private bool Supported()
        {
            if (_gravDir < 0 && !_mirrored)
            {
                float top = _pos.y;
                int jt = TerraCollision.Cell(top - 0.01f);
                if (Mathf.Abs(top - (jt + 1) * TerraTiles.Tile) > 0.01f) return false;
                for (int i = TerraCollision.Cell(_pos.x); i <= TerraCollision.Cell(_pos.x + W - 0.01f); i++)
                    if (_t.Solid(i, jt)) return true;
                return false;
            }
            float bottom = _pos.y + H;
            for (int i = TerraCollision.Cell(_pos.x); i <= TerraCollision.Cell(_pos.x + W - 0.01f); i++)
                for (int j = TerraCollision.Cell(bottom - 0.01f); j <= TerraCollision.Cell(bottom + 0.01f); j++)
                    if ((_t.Solid(i, j) || _t.Platform(i, j)) && Mathf.Abs(bottom - SurfaceY(i, j)) <= 0.05f) return true;
            return false;
        }

        private float SurfaceY(int i, int j)
        {
            float tx = i * TerraTiles.Tile, ty = j * TerraTiles.Tile;
            switch (_t.Shape(i, j))
            {
                case 1: return ty + Mathf.Max(0f, _pos.x - tx);
                case 2: return ty + Mathf.Max(0f, tx + TerraTiles.Tile - (_pos.x + W));
                case WorldSys.FineGrid.Half: return ty + 8f;
                default: return ty;
            }
        }

        private void Publish(TerraPlayerState s)
        {
            // 帧数按 1,2,1,2 推进，取前半帧插值点，显示才每 tick 恰好前进 1.5 帧
            Vector2 shown = Vector2.Lerp(_prevPos, _pos, _frameAcc + 0.5f);
            s.LastFeet = s.Feet;
            s.Feet = _t.ToFeet(shown, W, H);
            float m = TerraScale.Px * TerraScale.FramesPerTick * (WetSlow ? WetMove : 1f);
            s.Vel = new Vector2(_vel.x * m, -_vel.y * m);
            s.Direction = _dir;
            // 松开绳顶那一帧速度也恰为 0，所以另要求脚底贴着实心或平台
            s.Grounded = _vel.y == 0f && !_pulley && (Supported() || _onWater);
            s.Pose = _sitting ? TerraPose.Sit
                : _pulley || _cling ? TerraPose.Climb
                : _levitating ? TerraPose.Idle
                : _floating ? TerraPose.Jump
                : _sliding && _vel.y != 0f ? TerraPose.WallSlide
                : s.Grounded ? (_vel.x != 0f ? TerraPose.Walk : TerraPose.Idle)
                : _vel.y * _gravDir < 0f ? TerraPose.Jump : TerraPose.Fall;
            s.GravDir = _gravDir;
            s.RopeSide = RopeSide || _cling;
            s.SwimTime = _swimTime;
            s.WalkDistance = _walk;
            s.StepOffsetY = -_gfxOffY * _gravDir * TerraScale.Px;
            s.DrivenByTerraMovement = true;
            SeatDraw(out s.SeatOffset, out s.SeatTorso);
            s.WingFrame = _wingFrame;
            s.MiscCounter = _miscCounter;
            s.Crawling = Crawling;
            s.SandStorm = _sandStorm;

            BodyChunk main = _p.bodyChunks[0], low = _p.bodyChunks[1];
            ScaleChunks();
            main.pos = s.Feet + new Vector2(0f, H * TerraScale.Px / 2f);
            low.pos = s.Feet + new Vector2(0f, low.rad);
            // 地形碰撞关掉后雨世界不写 contactPoint，按泰拉着地回填
            var contact = new IntVector2(0, s.Grounded ? -1 : 0);
            foreach (BodyChunk ch in _p.bodyChunks)
            {
                ch.vel = s.Vel;
                ch.collideWithTerrain = false;
                ch.contactPoint = contact;
            }
            _placedMain = main.pos;
        }

        private void Resync(TerraPlayerState s)
        {
            _room = _p.room;
            _t = new TerraTiles(FineGrid.For(_room));
            PlayerHold.For(_p).Take(out _, out _);
            BodyChunk low = _p.bodyChunks[1];
            Vector2 feet = new Vector2(_p.mainBodyChunk.pos.x, low.pos.y - low.rad);
            _vel = Vector2.zero;
            IntVector2 dir = default;
            bool crawl = false;
            Vector2? exit = _pipeExit.HasValue ? PipeExitSpot(_pipeExit.Value, out dir, out crawl) : null;
            if (crawl) ApplyCrawl(true);
            bool fromPipe = _pipeExit.HasValue;
            _cling = _sitting = false;
            if (_pipeExit.HasValue) _hops = 0;
            _pipeExit = null;
            _pos = _prevPos = OntoPlatform(exit ?? FreeSpot(_t.ToTerra(feet, W, H)));
            _jump = _ropeCount = _swimTime = _lungeWind = _lungeDash = _lungeFreeze = 0;
            _gasFrames = 0;
            _pulley = _sliding = false;
            _slideDir = 0;
            _gfxOffY = 0f;
            _wet = WetNow();
            _fallStart = TerraCollision.Cell(_pos.y);
            if (fromPipe) RwLanding.Begin(_p, _t.ToFeet(_pos, W, H).y);
            if (exit.HasValue)
            {
                _vel = new Vector2(dir.x * 2f, dir.y > 0 ? -3f : 0f);
                if (dir.x != 0) _dir = dir.x;
                _cling = !_wet && !Supported();
                if (_cling)
                {
                    _vel = Vector2.zero;
                    Log.Info($"pipe exit in mid-air in {_room.abstractRoom.name}: clinging until input");
                }
            }
            s.Feet = _t.ToFeet(_pos, W, H);
            _needsSync = false;
        }

        private void Release(TerraPlayerState s)
        {
            if (!s.DrivenByTerraMovement) return;
            s.DrivenByTerraMovement = false;
            foreach (BodyChunk ch in _p.bodyChunks) ch.collideWithTerrain = true;
            if (!Crawling) ScaleChunks(1f);
            _needsSync = true;
        }

        // 雨世界重力可能已把 chunk 拉进平台一点，不抬上去会直接穿下去
        private Vector2 OntoPlatform(Vector2 pos)
        {
            int j = TerraCollision.Cell(pos.y + H - 0.01f);
            for (int i = TerraCollision.Cell(pos.x); i <= TerraCollision.Cell(pos.x + W - 0.01f); i++)
            {
                if (!_t.Platform(i, j) || _t.Solid(i, j)) continue;
                Vector2 up = new Vector2(pos.x, j * TerraTiles.Tile - H);
                return TerraCollision.SolidCollision(_t, up, W, H) ? pos : up;
            }
            return pos;
        }

        private Vector2 FreeSpot(Vector2 pos, float reach = float.MaxValue)
        {
            foreach (Vector2 o in SearchOffsets)
            {
                if (o.sqrMagnitude > reach * reach) break;
                if (!TerraCollision.SolidCollision(_t, pos + o, W, H)) return pos + o;
            }
            return pos;
        }

        private static Vector2[] BuildSearchOffsets()
        {
            var list = new List<Vector2>();
            for (int x = -24; x <= 24; x++)
                for (int y = -24; y <= 24; y++) list.Add(new Vector2(x * 4f, y * 4f));
            list.Sort((a, b) => a.sqrMagnitude != b.sqrMagnitude ? a.sqrMagnitude.CompareTo(b.sqrMagnitude) : a.y.CompareTo(b.y));
            return list.ToArray();
        }
    }
}
