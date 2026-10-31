using RWCustom;
using RwTerraria.Bosses.HiVulture;
using RwTerraria.Core;
using RwTerraria.Creatures.Moves;
using UnityEngine;

namespace RwTerraria.Bosses.VsVulture
{
    // 钢鹫的招式：参数先查当前阶段 Phase[Key]，没有再查本体怪数据 Root[Key]（px 为雨世界像素，时长为秒）。
    internal abstract class MirosMove : VultureMove
    {
        protected MirosMove(VultureHost host, string key) : base(host, key) { }

        protected int Count(string key)
        {
            float[] r = ContentDb.Floats(Parameters, key);
            if (r.Length == 0) return 0;
            return r.Length == 1 ? Mathf.RoundToInt(r[0]) : Random.Range(Mathf.RoundToInt(r[0]), Mathf.RoundToInt(r[1]) + 1);
        }
    }

    internal sealed class MirosLaser : MirosMove
    {
        private Vector2 _aim, _point;
        private int _left, _fired;

        internal MirosLaser(VultureHost host) : base(host, "laser") { }

        internal override void Begin(Player p)
        {
            _left = Mathf.Max(1, Mathf.RoundToInt(Num("shots", 1f)));
            _fired = 0;
            _point = p != null ? Target(p) : H.Head.pos + HeadDir() * 300f;
            _aim = (_point - H.Head.pos).normalized;
            Enter("laserTrack", Stage.Telegraph, Seconds("track", 1.6f));
        }

        internal override void Tick(Player p)
        {
            switch (State)
            {
                case "laserTrack":
                    if (p != null) _point += Vector2.ClampMagnitude(AimPoint(p) - _point, Num("trackSpeed", 12f));
                    Hold(true, false);
                    if (T < Len) return;
                    V.AirBrake(6);
                    Enter("laserLock", Stage.Telegraph, Seconds("lock", 0.5f));
                    return;
                case "laserLock":
                    H.Dest = V.mainBodyChunk.pos;
                    Hold(true, true);
                    if (T < Len) return;
                    Fire(p);
                    if (--_left > 0)
                    {
                        Enter("laserTrack", Stage.Active, Seconds("interval", 0.6f));
                        return;
                    }
                    Hold(false, false);
                    Enter("laserRecover", Stage.Recovery, Seconds("recovery", 0.5f));
                    return;
                case "laserRecover":
                    if (T >= Len) End(Result.Done);
                    return;
            }
        }

        // 激光线亮着（雨世界倒计时压在 100，不会走到 10 的自爆）、头指向瞄准方向
        private void Hold(bool on, bool flash)
        {
            V.laserCounter = on ? 100 : 0;
            H.LaserWidth = on ? Num("drawWidth", 4f) : 0f;
            H.LaserFlash = flash;
            if (!on) { H.AfterBody = null; return; }
            _aim = (_point - H.NeckBase).normalized;
            H.DriveHead(H.NeckBase + _aim * H.NeckLength * Num("neckReach", 0.7f), 0.5f);
            H.AfterBody = Orient;
        }

        // 雨世界骨架跑完后：头绕脖子末端转到正对瞄准点（保持当前颈长），速度跟随末端；瞄准点在身体背后时给身体前后两节一点反向的横向速度让它转身
        private void Orient()
        {
            if (V?.room == null || V.laserCounter <= 0) return;
            Vector2 tip = V.neck.Tip.pos;
            BodyChunk head = H.Head;
            float len = Mathf.Max(10f, Vector2.Distance(head.pos, tip));
            Vector2 dir = (_point - tip).normalized;
            head.pos = tip + dir * len;
            head.vel = V.neck.Tip.vel;
            Vector2 axis = V.bodyChunks[0].pos - V.bodyChunks[1].pos;
            if (axis.x * dir.x < 0f && Mathf.Abs(dir.x) > 0.3f)
            {
                float k = Mathf.Sign(dir.x) * Num("turnPush", 0.8f);
                V.bodyChunks[0].vel.x += k;
                V.bodyChunks[1].vel.x -= k;
            }
        }

        private Vector2 AimPoint(Player p)
        {
            Vector2 c = Target(p);
            float lead = _left == 1 ? Num("lead", 0f) : 0f;
            // TerraPlayerState.Vel 为雨世界 px/tick
            if (lead > 0f) c += PlayerSys.TerraPlayerState.For(p).Vel * (lead * 40f);
            return c;
        }

        private Vector2 HeadDir() => (H.Head.pos - V.neck.Tip.pos).normalized;

        private void Fire(Player p)
        {
            Room room = V.room;
            Vector2 from = H.Head.pos, dir = HeadDir();
            bool wall = Ray(room, from, dir, out Vector2 end);
            _fired++;
            bool hit = p != null && Beam(p, from, end, Num("beamWidth", 14f) * 0.5f);
            if (hit) H.HitPlayer(p, Key, MoveBehavior.Center(p).x >= from.x ? 1 : -1);
            int n = wall ? Count("shards") : 0;
            Note($"laser shot {_fired}: {(hit ? "hit" : "miss")}, from {from} aim {Custom.VecToDeg(dir):0} end {end}{(wall ? "" : " (open)")}, player {(p != null ? Target(p).ToString() : "-")} (to player {(p != null ? Custom.VecToDeg((Target(p) - from).normalized).ToString("0") : "-")}), shards {n}");
            if (!wall) return;
            MirosBlast.Explode(V, end, Num("radius", 160f));
            for (int i = 0; i < n; i++) MirosShard.Spawn(H, end);
        }

        private static bool Ray(Room room, Vector2 from, Vector2 dir, out Vector2 end)
        {
            Vector2 q = from;
            for (int i = 0; i < 1200; i++)
            {
                Vector2 next = q + dir * 5f;
                if (next.x < -200f || next.y < -200f || next.x > room.PixelWidth + 200f || next.y > room.PixelHeight + 200f) { end = q; return false; }
                if (room.GetTile(next).Solid) { end = q; return true; }
                q = next;
            }
            end = q;
            return false;
        }

        private static bool Beam(Player p, Vector2 a, Vector2 b, float r)
        {
            Rect box = MoveBehavior.PlayerBox(p);
            Vector2 ab = b - a;
            float best = float.MaxValue;
            for (int i = 0; i <= 24; i++)
            {
                Vector2 q = a + ab * (i / 24f);
                float dx = Mathf.Max(box.xMin - q.x, 0f, q.x - box.xMax), dy = Mathf.Max(box.yMin - q.y, 0f, q.y - box.yMax);
                best = Mathf.Min(best, dx * dx + dy * dy);
            }
            return best <= r * r;
        }
    }

    internal sealed class MirosPounce : MirosMove
    {
        internal MirosPounce(VultureHost host) : base(host, "pounce") { }

        internal override void Begin(Player p)
        {
            V.AirBrake(8);
            Enter("pounceWind", Stage.Telegraph, Seconds("windup", 0.35f));
        }

        internal override void Tick(Player p)
        {
            switch (State)
            {
                case "pounceWind":
                    H.Dest = V.mainBodyChunk.pos;
                    if (T < Len) return;
                    Enter("pounce", Stage.Active, Seconds("chase", 1.6f));
                    return;
                case "pounce":
                    if (p == null) { End(Result.Cancelled); return; }
                    Vector2 c = Target(p), to = c + new Vector2(0f, Num("low", 30f));
                    H.Dest = to;
                    Vector2 v = V.mainBodyChunk.vel, want = (to - V.mainBodyChunk.pos).normalized * Num("maxSpeed", 16f);
                    H.Push(Vector2.ClampMagnitude(want - v, Num("accel", 1.1f)));
                    H.DriveHead(H.NeckBase + Vector2.ClampMagnitude(c - H.NeckBase, H.NeckLength * 0.9f), 0.5f);
                    if (T < Len) return;
                    Note($"pounce end: head {H.Head.pos}, player {c}, gap {Vector2.Distance(H.Head.pos, c):0}, jaw {V.jawOpen:0.00}");
                    V.AirBrake(10);
                    Enter("pounceRecover", Stage.Recovery, Sec("recovery", 0.6f));
                    return;
                case "pounceRecover":
                    H.Dest = V.mainBodyChunk.pos + new Vector2(0f, 120f);
                    if (T >= Len) End(Result.Done);
                    return;
            }
        }
    }

    internal static class MirosBlast
    {
        internal static void Explode(Vulture v, Vector2 at, float radius)
        {
            Room room = v.room;
            var color = new Color(1f, 0.4f, 0.3f);
            room.AddObject(new Explosion(room, v, at, 7, radius, 6.2f, 2f, 280f, 0.25f, v, 0f, 160f, 1f));
            room.AddObject(new Explosion.ExplosionLight(at, radius * 1.1f, 1f, 7, color));
            room.AddObject(new Explosion.ExplosionLight(at, radius * 0.9f, 1f, 3, Color.white));
            room.AddObject(new ShockWave(at, radius * 1.3f, 0.045f, 5));
            for (int i = 0; i < 14; i++)
                room.AddObject(new Spark(at + Custom.RNV() * 20f, Custom.RNV() * Mathf.Lerp(7f, 30f, Random.value), Color.Lerp(color, Color.white, Random.value), null, 11, 28));
            room.ScreenMovement(at, default, 0.6f);
            room.PlaySound(SoundID.Bomb_Explode, at, v.abstractCreature);
        }
    }
}
