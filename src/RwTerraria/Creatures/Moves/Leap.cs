using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RwTerraria.Creatures.Moves
{
    internal sealed class Leap : Move
    {
        internal const string Approach = "Approach", Turn = "LeapTurn", Tell = "LeapTell", Air = "Leap", Land = "Land";

        internal string ShockKey = "shock";

        private Vector2 _target, _spot;
        // 预兆开始时定下的身体朝向，预兆中拉平、规划都按它，不随身体抖动翻转
        private float _side;
        // 换点时只有这个朝向规划通畅：到点须朝这边（0 = 朝目标即可）
        private float _wantSide;
        private bool _hit, _bumped, _turned, _pass;
        private readonly StepSearch _search = new StepSearch();
        private bool _reposition;
        private Arc _planned;

        internal Leap(MoveBehavior host, string key = "leap") : base(host, key) { }

        internal override bool AiDriven => State == Approach || State == Turn;

        internal override void SteerAI(LizardAI ai)
        {
            float side = _wantSide != 0f ? _wantSide : Host.Target != null && MoveBehavior.Center(Host.Target).x >= _spot.x ? 1f : -1f;
            LizardBody.RunTo(ai, State == Turn ? _spot + new Vector2(side * 20f, 0f) : _spot);
        }

        internal override void Begin(Creature p)
        {
            if (TryLeap(p, true) == false) Cancel("leap: no take-off spot");
        }

        internal override void Tick(Creature p)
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

        private void Ready(Creature p)
        {
            if (Oriented(p)) StartTell();
            else Enter(Turn, Ticks(Num("turnTime", 1.5f)));
        }

        private bool Oriented(Creature p) =>
            _wantSide != 0f ? Mathf.Sign(Liz.bodyChunks[0].pos.x - Liz.bodyChunks[1].pos.x) == _wantSide : LizardBody.Facing(Liz, MoveBehavior.Center(p));

        private void Turning(Creature p)
        {
            if (Oriented(p) && LizardBody.Grounded(Liz)) StartTell();
            else if (T >= Len) Cancel($"leap: could not turn toward the player at {Liz.room.GetTilePosition(Liz.mainBodyChunk.pos)}");
        }

        private void StartTell()
        {
            Lizard l = Liz;
            _side = l.bodyChunks[0].pos.x >= l.bodyChunks[1].pos.x ? 1f : -1f;
            _planned = null;
            Enter(Tell, Seconds("telegraph", 0.6f));
            l.room.PlaySound(SoundID.Cyan_Lizard_Prepare_Medium_Jump, l.mainBodyChunk, false, 1.2f, 1f);
            l.room.PlaySound(SoundID.Lizard_Voice_Pink_A, l.mainBodyChunk);
        }

        private void Telegraph(Creature p)
        {
            Lizard l = Liz;
            float dx = MoveBehavior.Center(p).x - l.bodyChunks[1].pos.x;
            if (!_turned && _wantSide == 0f && Mathf.Abs(dx) >= LizardBody.FacingDeadZone && Mathf.Sign(dx) != _side)
            {
                _turned = true;
                Note("leap: the player got behind, turning");
                Enter(Turn, Ticks(Num("turnTime", 1.5f)));
                return;
            }
            Replan(p);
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
            if (T < Len || _planned == null) return;
            Launch(_planned);
        }

        private void Launch(Arc a)
        {
            Lizard l = Liz;
            Vector2 from = l.mainBodyChunk.pos;
            if (!a.Ok)
            {
                Cancel($"leap cancelled, the player at {l.room.GetTilePosition(a.Target)} is out of reach from {l.room.GetTilePosition(from)}");
                return;
            }
            _target = a.Target;
            _pass = a.Pass;
            foreach (BodyChunk c in l.bodyChunks) c.vel = new Vector2(a.Vx, a.Vy);
            l.room.PlaySound(SoundID.Cyan_Lizard_Medium_Jump, l.mainBodyChunk);
            _hit = false;
            _bumped = false;
            Enter(Air, Ticks(Num("maxAirTime", 3f)));
            bool backward = (l.bodyChunks[0].pos.x - l.bodyChunks[1].pos.x) * (_target.x - from.x) < 0f && Mathf.Abs(_target.x - from.x) > LizardBody.FacingDeadZone;
            Note($"leap from {l.room.GetTilePosition(from)} at the player {l.room.GetTilePosition(_target)}, apex {a.Top:0}, v ({a.Vx:0.0}, {a.Vy:0.0}), {a.Time:0} ticks{(_pass ? ", passing" : "")}{(backward ? ", backward" : "")}");
        }

        private IEnumerable<bool> Plan(Creature p, Vector2 from, bool here, Arc a)
        {
            Lizard l = Liz;
            float dx = MoveBehavior.Center(p).x - from.x, current = Mathf.Sign(l.bodyChunks[0].pos.x - l.bodyChunks[1].pos.x);
            if (here) return PlanPose(p, from, State == Tell ? _side : LizardBody.Facing(l, MoveBehavior.Center(p)) ? current : Mathf.Sign(dx), true, a);
            if (Mathf.Abs(dx) >= LizardBody.FacingDeadZone * 2f) return PlanPose(p, from, Mathf.Sign(dx), false, a);
            return Both(p, from, a);
        }

        private IEnumerable<bool> Both(Creature p, Vector2 from, Arc a)
        {
            foreach (bool s in PlanPose(p, from, 1f, false, a)) yield return s;
            if (!a.Ok) yield break;
            foreach (bool s in PlanPose(p, from, -1f, false, a)) yield return s;
        }

        private IEnumerable<bool> PlanPose(Creature p, Vector2 from, float side, bool here, Arc a)
        {
            Lizard l = Liz;
            a.Set(0f, 0f, from.y, 0f, false);
            a.Pass = false;
            Vector2[] offs = LeapArc.Pose(l, from, side) ?? (here ? LeapArc.Current(l) : null);
            if (offs == null) yield break;
            float maxVx = Num("maxSpeedX", 16f) * Host.Speed, height = Num("height", 90f), rise = Num("maxRise", 200f);
            a.Target = Predict(p, 0f);
            for (int i = 0; i < 3; i++)
            {
                foreach (bool s in LeapArc.Solve(l, from, a.Target, offs, maxVx, height, rise, a)) yield return s;
                if (!a.Ok) break;
                if (i < 2) a.Target = Predict(p, a.Time);
            }
            if (!a.Ok)
            {
                float maxT = Ticks(Num("maxAirTime", 3f)), reach = l.mainBodyChunk.rad + 10f;
                a.Target = Predict(p, 0f);
                for (int i = 0; i < 3; i++)
                {
                    foreach (bool s in LeapArc.SolvePass(l, from, a.Target, offs, maxVx, rise, maxT, reach, a)) yield return s;
                    if (!a.Ok) break;
                    if (i < 2) a.Target = Predict(p, a.Time);
                }
                a.Pass = a.Ok;
            }
            a.Ok = a.Ok && Mathf.Abs(a.Target.x - from.x) <= Num("range", 16f) * 20f;
        }

        private Vector2 Predict(Creature p, float ticks)
        {
            Lizard l = Liz;
            Vector2 c = MoveBehavior.Center(p);
            float x = c.x + Mathf.Clamp(Host.TargetVelX, -10f, 10f) * Mathf.Min(ticks, 60f) * Num("lead", 1f);
            x = Mathf.Clamp(x, 30f, l.room.PixelWidth - 30f);
            var t = new Vector2(x, MoveBehavior.Grounded(p) ? Mathf.Max(c.y, MoveBehavior.Feet(p).y + l.mainBodyChunk.rad) : c.y);
            Room room = l.room;
            float r = l.mainBodyChunk.rad + 3f;
            if (room.GetTile(t + new Vector2(r, 0f)).Solid) t.x = Mathf.Floor((t.x + r) / 20f) * 20f - r - 1f;
            else if (room.GetTile(t - new Vector2(r, 0f)).Solid) t.x = Mathf.Floor((t.x - r) / 20f) * 20f + 20f + r + 1f;
            if (room.GetTile(t + new Vector2(0f, r)).Solid) t.y = Mathf.Floor((t.y + r) / 20f) * 20f - r - 1f;
            return t;
        }

        internal bool? TryLeap(Creature p, bool reposition)
        {
            if (p == null) return false;
            if (reposition != _reposition) _search.Stop();
            _reposition = reposition;
            return _search.Step(Liz.room.game.clock, () => Find(p, reposition));
        }

        private bool Replan(Creature p) => _search.Step(Liz.room.game.clock, () => PlanHere(p)) == true;

        private IEnumerable<bool> PlanHere(Creature p)
        {
            var a = new Arc();
            foreach (bool s in Plan(p, Liz.mainBodyChunk.pos, true, a)) yield return s;
            _planned = a;
            yield return true;
        }

        private IEnumerable<bool> Find(Creature p, bool reposition)
        {
            Lizard l = Liz;
            Room room = l.room;
            int t0 = room.game.clock;
            var a = new Arc();
            if (LizardBody.Grounded(l))
            {
                foreach (bool s in Plan(p, l.mainBodyChunk.pos, true, a)) yield return s;
                if (a.Ok && LizardBody.Grounded(l))
                {
                    _turned = false;
                    _wantSide = 0f;
                    _spot = l.mainBodyChunk.pos;
                    Ready(p);
                    yield return true;
                    yield break;
                }
            }
            if (!reposition) yield break;
            // 粗筛：离玩家超出跳程（含预判提前量）的点必然失败，不进弹道求解；头顶净空高过玩家且看得见玩家的点先试，同组按离蜥蜴远近。
            float x0 = l.mainBodyChunk.pos.x, rad = l.mainBodyChunk.rad;
            Vector2 c = MoveBehavior.Center(p);
            float range = Num("range", 16f) * 20f + Mathf.Abs(Mathf.Clamp(Host.TargetVelX, -10f, 10f)) * 60f * Num("lead", 1f);
            var spots = new List<Vector2>();
            for (int x = 2; x < room.TileWidth - 2; x++)
            {
                if (Mathf.Abs(x * 20f + 10f - c.x) > range || !LeapArc.Floor(room, x, out float gy)) continue;
                var from = new Vector2(x * 20f + 10f, gy + rad);
                if (l.AI.pathFinder.CoordinateReachable(room.GetWorldCoordinate(from))) spots.Add(from);
            }
            spots = spots.OrderBy(u => (LeapArc.Ceiling(room, u) > c.y && room.VisualContact(u, c) ? 0f : 1e5f) + Mathf.Abs(u.x - x0)).ToList();
            yield return false;
            foreach (Vector2 from in spots)
            {
                int x = room.GetTilePosition(from).x;
                float gy = from.y - rad;
                foreach (bool s in Plan(p, from, false, a)) yield return s;
                for (int d = 1; a.Ok && d >= -1; d -= 2)
                    if (LeapArc.Floor(room, x + d, out float ny) && Mathf.Abs(ny - gy) <= 1f)
                        foreach (bool s in Plan(p, new Vector2((x + d) * 20f + 10f, from.y), false, a)) yield return s;
                if (a.Ok) { yield return GoTo(from, 0f, spots.Count, room.game.clock - t0); yield break; }
            }
            foreach (Vector2 from in spots)
            {
                float toward = c.x >= from.x ? 1f : -1f;
                foreach (float side in new[] { toward, -toward })
                {
                    foreach (bool s in PlanPose(p, from, side, false, a)) yield return s;
                    if (a.Ok) { yield return GoTo(from, side, spots.Count, room.game.clock - t0); yield break; }
                }
            }
            Note($"leap: no take-off spot reaches the player at {room.GetTilePosition(c)} ({spots.Count} spots checked, {room.game.clock - t0} ticks)");
        }

        private bool GoTo(Vector2 from, float side, int checkedSpots, int ticks)
        {
            Lizard l = Liz;
            float x0 = l.mainBodyChunk.pos.x;
            _spot = from;
            _turned = false;
            _wantSide = side;
            Note($"leap: repositioning from {l.room.GetTilePosition(l.mainBodyChunk.pos)} to {l.room.GetTilePosition(from)} ({checkedSpots} spots, {ticks} ticks{(side != 0f ? $", relaxed, facing {side:+0;-0}" : "")})");
            Enter(Approach, Ticks(Num("approachTime", 3f)) + (int)(Mathf.Abs(from.x - x0) / 4f));
            return true;
        }

        private void Walk(Creature p)
        {
            Lizard l = Liz;
            bool there = Mathf.Abs(_spot.x - l.mainBodyChunk.pos.x) < 20f;
            bool clearHere = !there && Replan(p) && _planned.Ok;
            if (LizardBody.Grounded(l) && (there || clearHere))
            {
                if (clearHere) _wantSide = 0f;
                Ready(p);
                return;
            }
            if (T >= Len) Cancel($"leap: reposition to {l.room.GetTilePosition(_spot)} stopped at {l.room.GetTilePosition(l.mainBodyChunk.pos)}");
        }

        private void Steer(Creature p)
        {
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

        private void Flight(Creature p)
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
                if (!_bumped && (c.ContactPoint.x != 0 || c.ContactPoint.y > 0))
                {
                    _bumped = true;
                    Note($"leap bumped terrain at {l.room.GetTilePosition(c.pos)} (chunk {c.index}, tick {T}, contact {c.ContactPoint})");
                }
            }
            if (!landed && T < Len) return;
            Landing(p);
        }

        private void Landing(Creature p)
        {
            Lizard l = Liz;
            Vector2 at = l.mainBodyChunk.pos;
            float ground = LizardBody.Bottom(l);
            if (p != null)
            {
                float off = _hit ? 0f : Vector2.Distance(new Vector2(at.x, ground), MoveBehavior.Feet(p)) / 20f;
                Note($"leap landed at {l.room.GetTilePosition(at)}, {(_hit ? "hit the player in flight" : $"{off:0.0} tiles from the player")}");
            }
            Host.GroundShock(p, ShockKey, Num("shockRange", 70f), Num("shockHeight", 30f));
            Enter(Land, Seconds("recovery", 0.8f));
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
