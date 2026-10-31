using System.Collections.Generic;
using RwTerraria.PlayerSys;
using UnityEngine;

namespace RwTerraria.Creatures.Moves
{
    // 跳扑：抛物线经过玩家身体（按飞行时间预测），飞行中碰到玩家即伤害，任一节触地即落地冲击（ShockKey）→ 硬直收招。
    // 起跳前身体朝向玩家一侧（背身时由雨世界 AI 走到起跳点朝玩家那侧的邻格转过来）；原地规划不出弹道时换起跳点；起跳时规划不通即取消，由驱动方重新决定。
    internal sealed class Leap : Move
    {
        internal const string Approach = "Approach", Turn = "LeapTurn", Tell = "LeapTell", Air = "Leap", Land = "Land";

        internal string ShockKey = "shock";

        private Vector2[] _offs;
        private Vector2 _target, _spot;
        // 预兆开始时定下的身体朝向，预兆中拉平、规划都按它，不随身体抖动翻转
        private float _side;
        // 换点时只有这个朝向规划通畅：到点须朝这边（0 = 朝玩家即可）
        private float _wantSide;
        private bool _hit, _bumped, _turned, _pass;

        internal Leap(MoveBehavior host, string key = "leap") : base(host, key) { }

        internal override bool AiDriven => State == Approach || State == Turn;

        internal override void SteerAI(LizardAI ai)
        {
            float side = _wantSide != 0f ? _wantSide : Host.Target != null && MoveBehavior.Center(Host.Target).x >= _spot.x ? 1f : -1f;
            LizardBody.RunTo(ai, State == Turn ? _spot + new Vector2(side * 20f, 0f) : _spot);
        }

        /// <summary>站在地上且原地规划通畅：转身（需要时）后预兆；否则返回 false（不占宿主）。</summary>
        internal bool TryHere(Player p)
        {
            if (p == null || !LizardBody.Grounded(Liz) || !Plan(p, Liz.mainBodyChunk.pos, out _, out _, out _, out _)) return false;
            _turned = false;
            _wantSide = 0f;
            _spot = Liz.mainBodyChunk.pos;
            Ready(p);
            return true;
        }

        internal override void Begin(Player p)
        {
            if (!TryHere(p) && !TryReposition(p)) Cancel("leap: no take-off spot");
        }

        internal override void Tick(Player p)
        {
            switch (State)
            {
                case Approach: Walk(p); break;
                case Turn: Turning(p); break;
                case Tell: Telegraph(p); break;
                case Air: Flight(p); break;
                case Land: Recover(); break;
            }
        }


        private void Ready(Player p)
        {
            if (Oriented(p)) StartTell();
            else Enter(Turn, Stage.Telegraph, Ticks(Num("turnTime", 1.5f)));
        }

        private bool Oriented(Player p) =>
            _wantSide != 0f ? Mathf.Sign(Liz.bodyChunks[0].pos.x - Liz.bodyChunks[1].pos.x) == _wantSide : LizardBody.Facing(Liz, MoveBehavior.Center(p));

        private void Turning(Player p)
        {
            if (Oriented(p) && LizardBody.Grounded(Liz)) StartTell();
            else if (T >= Len) Cancel($"leap: could not turn toward the player at {Liz.room.GetTilePosition(Liz.mainBodyChunk.pos)}");
        }

        private void StartTell()
        {
            Lizard l = Liz;
            _side = l.bodyChunks[0].pos.x >= l.bodyChunks[1].pos.x ? 1f : -1f;
            Enter(Tell, Stage.Telegraph, Seconds("telegraph", 0.6f));
            l.room.PlaySound(SoundID.Cyan_Lizard_Prepare_Medium_Jump, l.mainBodyChunk, false, 1.2f, 1f);
            l.room.PlaySound(SoundID.Lizard_Voice_Pink_A, l.mainBodyChunk);
        }

        private void Telegraph(Player p)
        {
            Lizard l = Liz;
            float dx = MoveBehavior.Center(p).x - l.bodyChunks[1].pos.x;
            if (!_turned && _wantSide == 0f && Mathf.Abs(dx) >= LizardBody.FacingDeadZone && Mathf.Sign(dx) != _side)
            {
                _turned = true;
                Note("leap: the player got behind, turning");
                Enter(Turn, Stage.Telegraph, Ticks(Num("turnTime", 1.5f)));
                return;
            }
            float side = _side;
            Vector2 dir = (MoveBehavior.Center(p) + new Vector2(0f, 60f) - l.mainBodyChunk.pos).normalized;
            LizardBody.Hold(l, 0.5f);
            LizardBody.Bubble(l);
            LizardBody.Align(l, new Vector2(side, 0f), 0.6f);
            foreach (BodyChunk c in l.bodyChunks) c.vel.y -= 1.6f;
            l.JawOpen = Mathf.Min(1f, l.JawOpen + 0.08f);
            if (l.graphicsModule is LizardGraphics g)
            {
                BodyChunk tail = l.bodyChunks[2];
                g.head.vel += dir * 4f;
                for (int i = 0; i < g.limbs.Length; i++)
                {
                    g.limbs[i].mode = Limb.Mode.HuntAbsolutePosition;
                    g.limbs[i].absoluteHuntPos = new Vector2(tail.pos.x + side * (i < 2 ? 10f : 20f), tail.pos.y - 15f);
                }
                for (int i = 0; i < g.tail.Length; i++) g.tail[i].vel += new Vector2(0f, 1.5f + i * 0.5f);
                if (T % 10 == 1) g.WhiteFlicker(3);
            }
            if (T < Len) return;
            Launch(p);
        }

        private void Launch(Player p)
        {
            Lizard l = Liz;
            Vector2 from = l.mainBodyChunk.pos;
            if (!Plan(p, from, out float vx, out float vy, out float top, out float time))
            {
                Cancel($"leap cancelled, the player at {l.room.GetTilePosition(_target)} is out of reach from {l.room.GetTilePosition(from)}");
                return;
            }
            foreach (BodyChunk c in l.bodyChunks) c.vel = new Vector2(vx, vy);
            l.room.PlaySound(SoundID.Cyan_Lizard_Medium_Jump, l.mainBodyChunk);
            _hit = false;
            _bumped = false;
            Enter(Air, Stage.Active, Ticks(Num("maxAirTime", 3f)));
            bool backward = (l.bodyChunks[0].pos.x - l.bodyChunks[1].pos.x) * (_target.x - from.x) < 0f && Mathf.Abs(_target.x - from.x) > LizardBody.FacingDeadZone;
            Note($"leap from {l.room.GetTilePosition(from)} at the player {l.room.GetTilePosition(_target)}, apex {top:0}, v ({vx:0.0}, {vy:0.0}), {time:0} ticks{(_pass ? ", passing" : "")}{(backward ? ", backward" : "")}");
        }

        // 从 from 起跳的规划，返回航线是否通畅；here 为假（别处的起跳点）时水平姿势放不下直接算不通。
        // 姿势朝向同起跳时：原地预兆中按预兆开始时定下的朝向，原地未预兆按转身后的朝向（已朝向即当前）；
        // 别处的起跳点离玩家水平两倍死区外朝玩家，以内两个朝向都要通
        private bool Plan(Player p, Vector2 from, out float vx, out float vy, out float top, out float time, bool here = true)
        {
            Lizard l = Liz;
            float dx = MoveBehavior.Center(p).x - from.x, current = Mathf.Sign(l.bodyChunks[0].pos.x - l.bodyChunks[1].pos.x);
            if (here) return PlanPose(p, from, State == Tell ? _side : LizardBody.Facing(l, MoveBehavior.Center(p)) ? current : Mathf.Sign(dx), true, out vx, out vy, out top, out time);
            if (Mathf.Abs(dx) >= LizardBody.FacingDeadZone * 2f) return PlanPose(p, from, Mathf.Sign(dx), false, out vx, out vy, out top, out time);
            return PlanPose(p, from, 1f, false, out vx, out vy, out top, out time) && PlanPose(p, from, -1f, false, out vx, out vy, out top, out time);
        }

        private bool PlanPose(Player p, Vector2 from, float side, bool here, out float vx, out float vy, out float top, out float time)
        {
            Lizard l = Liz;
            vx = vy = time = 0f;
            top = from.y;
            bool clear = false;
            // 预兆把身体拉成水平，按水平姿势规划；原地放不下时按当前身姿
            _offs = LeapArc.Pose(l, from, side) ?? (here ? LeapArc.Current(l) : null);
            if (_offs == null) return false;
            float maxVx = Num("maxSpeedX", 16f) * Host.Speed, height = Num("height", 90f), rise = Num("maxRise", 200f);
            // 目标与飞行时间互相依赖：迭代几次
            _target = Predict(p, 0f);
            for (int i = 0; i < 3; i++)
            {
                clear = LeapArc.Solve(l, from, _target, _offs, maxVx, height, rise, out vx, out vy, out top, out time);
                if (i < 2) _target = Predict(p, time);
            }
            // 落下经过玩家的弹道都不通（头顶有遮挡等）：改求任意途中经过玩家的
            _pass = false;
            if (!clear)
            {
                float maxT = Ticks(Num("maxAirTime", 3f)), reach = l.mainBodyChunk.rad + 10f;
                _target = Predict(p, 0f);
                for (int i = 0; i < 3; i++)
                {
                    clear = LeapArc.SolvePass(l, from, _target, _offs, maxVx, rise, maxT, reach, out vx, out vy, out top, out time);
                    if (!clear) break;
                    if (i < 2) _target = Predict(p, time);
                }
                _pass = clear;
            }
            return clear && Mathf.Abs(_target.x - from.x) <= Num("range", 16f) * 20f;
        }

        private Vector2 Predict(Player p, float ticks)
        {
            Lizard l = Liz;
            Vector2 c = MoveBehavior.Center(p);
            TerraPlayerState st = TerraPlayerState.For(p);
            float x = c.x + Mathf.Clamp(Host.TargetVelX, -10f, 10f) * Mathf.Min(ticks, 60f) * Num("lead", 1f);
            x = Mathf.Clamp(x, 30f, l.room.PixelWidth - 30f);
            var t = new Vector2(x, st.Grounded ? Mathf.Max(c.y, st.Feet.y + l.mainBodyChunk.rad) : c.y);
            Room room = l.room;
            float r = l.mainBodyChunk.rad + 3f;
            if (room.GetTile(t + new Vector2(r, 0f)).Solid) t.x = Mathf.Floor((t.x + r) / 20f) * 20f - r - 1f;
            else if (room.GetTile(t - new Vector2(r, 0f)).Solid) t.x = Mathf.Floor((t.x - r) / 20f) * 20f + 20f + r + 1f;
            if (room.GetTile(t + new Vector2(0f, r)).Solid) t.y = Mathf.Floor((t.y + r) / 20f) * 20f - r - 1f;
            return t;
        }


        /// <summary>各列最低可站面里寻路能走到的点按离本体由近到远试同一套规划，取第一个通畅的走过去；没有返回 false（不占宿主）。
        /// 严格（到点朝向未知也通、左右邻格也通）的点一个都没有时，退而取任一朝向通畅的点：途中原地规划一通就起跳，不至于站在原地干等。</summary>
        internal bool TryReposition(Player p)
        {
            if (p == null) return false;
            Lizard l = Liz;
            Room room = l.room;
            float x0 = l.mainBodyChunk.pos.x, rad = l.mainBodyChunk.rad;
            var spots = new List<Vector2>();
            for (int x = 2; x < room.TileWidth - 2; x++)
            {
                if (!LeapArc.Floor(room, x, out float gy)) continue;
                var from = new Vector2(x * 20f + 10f, gy + rad);
                if (l.AI.pathFinder.CoordinateReachable(room.GetWorldCoordinate(from))) spots.Add(from);
            }
            spots.Sort((a, b) => Mathf.Abs(a.x - x0).CompareTo(Mathf.Abs(b.x - x0)));
            foreach (Vector2 from in spots)
            {
                int x = room.GetTilePosition(from).x;
                // 左右同高的可站邻格也要通：到点差一点也跳得出去（贴墙一侧站不过去，不要求）
                if (Plan(p, from, out _, out _, out _, out _, false) && Neighbor(p, x + 1, from.y - rad) && Neighbor(p, x - 1, from.y - rad)) return GoTo(from, 0f, spots.Count);
            }
            foreach (Vector2 from in spots)
            {
                float toward = MoveBehavior.Center(p).x >= from.x ? 1f : -1f;
                foreach (float side in new[] { toward, -toward })
                    if (PlanPose(p, from, side, false, out _, out _, out _, out _)) return GoTo(from, side, spots.Count);
            }
            Note($"leap: no take-off spot reaches the player at {room.GetTilePosition(MoveBehavior.Center(p))} ({spots.Count} spots checked)");
            return false;
        }

        private bool GoTo(Vector2 from, float side, int checkedSpots)
        {
            Lizard l = Liz;
            float x0 = l.mainBodyChunk.pos.x;
            _spot = from;
            _turned = false;
            _wantSide = side;
            Note($"leap: repositioning from {l.room.GetTilePosition(l.mainBodyChunk.pos)} to {l.room.GetTilePosition(from)} ({checkedSpots} spots{(side != 0f ? $", relaxed, facing {side:+0;-0}" : "")})");
            Enter(Approach, Stage.Telegraph, Ticks(Num("approachTime", 3f)) + (int)(Mathf.Abs(from.x - x0) / 4f));
            return true;
        }

        private bool Neighbor(Player p, int x, float gy) =>
            !LeapArc.Floor(Liz.room, x, out float ny) || Mathf.Abs(ny - gy) > 1f || Plan(p, new Vector2(x * 20f + 10f, gy + Liz.mainBodyChunk.rad), out _, out _, out _, out _, false);

        private void Walk(Player p)
        {
            Lizard l = Liz;
            bool there = Mathf.Abs(_spot.x - l.mainBodyChunk.pos.x) < 20f;
            bool clearHere = !there && Plan(p, l.mainBodyChunk.pos, out _, out _, out _, out _);
            if (LizardBody.Grounded(l) && (there || clearHere))
            {
                if (clearHere) _wantSide = 0f;
                Ready(p);
                return;
            }
            if (T >= Len) Cancel($"leap: reposition to {l.room.GetTilePosition(_spot)} stopped at {l.room.GetTilePosition(l.mainBodyChunk.pos)}");
        }


        private void Steer(Player p)
        {
            // 途中经过的弹道不按落下求时间，不修正
            if (p == null || _pass || T > Ticks(Num("steerTime", 0.6f))) return;
            Lizard l = Liz;
            BodyChunk m = l.mainBodyChunk;
            float g = Mathf.Max(0.1f, l.gravity);
            Vector2 aim = Predict(p, 0f);
            float apex = m.pos.y + Mathf.Max(0f, m.vel.y) * Mathf.Max(0f, m.vel.y) / (2f * g);
            if (apex < aim.y) return;
            float left = Mathf.Max(0f, m.vel.y) / g + Mathf.Sqrt(2f * (apex - aim.y) / g);
            aim = Predict(p, left);
            float maxVx = Num("maxSpeedX", 16f) * Host.Speed, step = Num("steer", 0.8f);
            float want = Mathf.Clamp((aim.x - m.pos.x) / Mathf.Max(1f, left), -maxVx, maxVx);
            float dv = Mathf.Clamp(want - m.vel.x, -step, step);
            foreach (BodyChunk c in l.bodyChunks) c.vel.x += dv;
            _target = aim;
        }

        private void Flight(Player p)
        {
            Lizard l = Liz;
            l.JawOpen = 1f;
            if (Host.ContactHit(p, Key, 0)) _hit = true;
            Steer(p);
            // 三节同速，身体不被连接拖慢，弹道与规划一致
            if (T > 1) foreach (BodyChunk c in l.bodyChunks) if (c != l.mainBodyChunk) c.vel = l.mainBodyChunk.vel;
            bool landed = false;
            foreach (BodyChunk c in l.bodyChunks)
            {
                if (T > 4 && c.ContactPoint.y < 0) landed = true;
                // 飞行中侧面或顶部撞到地形：记下，弹道检查漏判的线索
                if (!_bumped && (c.ContactPoint.x != 0 || c.ContactPoint.y > 0))
                {
                    _bumped = true;
                    Note($"leap bumped terrain at {l.room.GetTilePosition(c.pos)} (chunk {c.index}, tick {T}, contact {c.ContactPoint})");
                }
            }
            if (!landed && T < Len) return;
            Landing(p);
        }

        private void Landing(Player p)
        {
            Lizard l = Liz;
            Vector2 at = l.mainBodyChunk.pos;
            float ground = LizardBody.Bottom(l);
            if (p != null)
            {
                float off = _hit ? 0f : Vector2.Distance(new Vector2(at.x, ground), TerraPlayerState.For(p).Feet) / 20f;
                Note($"leap landed at {l.room.GetTilePosition(at)}, {(_hit ? "hit the player in flight" : $"{off:0.0} tiles from the player")}");
            }
            Host.GroundShock(p, ShockKey, Num("shockRange", 70f), Num("shockHeight", 30f));
            Enter(Land, Stage.Recovery, Seconds("recovery", 0.8f));
        }

        private void Recover()
        {
            Lizard l = Liz;
            LizardBody.Hold(l, 0.7f);
            l.JawOpen = 0.4f + 0.3f * Mathf.Sin(T * 0.5f);
            if (T >= Len) End(Result.Done);
        }
    }
}
