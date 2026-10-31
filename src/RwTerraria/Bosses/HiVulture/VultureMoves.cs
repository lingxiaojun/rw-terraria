using RwTerraria.Combat;
using RwTerraria.Core;
using RwTerraria.Creatures.Moves;
using UnityEngine;

namespace RwTerraria.Bosses.HiVulture
{
    // 秃鹫的招式基类：参数在怪数据 Root[Key]（px 为雨世界像素，时长为秒）；Rage 为 0（满血）~1（空血），带 [满血, 空血] 的参数按它插值。
    // 招式键 peck/ram/takeoff/land/hover/dive/tusk/feathers；空中招式另有 range（[最近, 最远]）、weight（随机挑招的权重）、cooldown。伤害键 peck/ram/bite/dive/tusk/feathers。
    internal abstract class VultureMove : Move
    {
        internal float Rage;

        protected VultureMove(VultureHost host, string key) : base(host, key) { }

        protected VultureHost H => (VultureHost)Host;
        protected Vulture V => H.V;

        protected int Sec(string key, float def) => Ticks(Num(key, def));

        protected float Ranged(string key, float full, float empty)
        {
            float[] r = ContentDb.Floats(Parameters, key);
            if (r.Length == 1) return r[0];
            if (r.Length >= 2) { full = r[0]; empty = r[1]; }
            return Mathf.Lerp(full, empty, Rage);
        }

        protected static Vector2 Target(Player p) => MoveBehavior.Center(p);
    }

    internal sealed class PeckFlurry : VultureMove
    {
        private int _left;
        private bool _hit;
        private float _far;

        internal PeckFlurry(VultureHost host) : base(host, "peck") { }

        internal float Reach => H.NeckLength * Num("reachFactor", 0.8f);

        internal bool InRange(Player p, float extra)
        {
            Rect box = MoveBehavior.PlayerBox(p);
            Vector2 b = H.NeckBase;
            float dx = Mathf.Max(box.xMin - b.x, 0f, b.x - box.xMax), dy = Mathf.Max(box.yMin - b.y, 0f, b.y - box.yMax);
            return dx * dx + dy * dy <= (Reach + extra) * (Reach + extra);
        }

        internal override void Begin(Player p)
        {
            _left = Mathf.RoundToInt(Ranged("count", 3f, 5f));
            V.snapAt = p.mainBodyChunk;
            Enter("peckCoil", Stage.Telegraph, Sec("telegraph", 0.4f));
        }

        internal override void Tick(Player p)
        {
            if (p == null) { Finish(); return; }
            H.Dest = H.Beside(Target(p), Reach * Num("standoff", 0.75f));
            switch (State)
            {
                case "peckCoil":
                    // 雨世界缩颈：snapFrames > 21 为蓄力段，跟着本招剩余时长走
                    V.snapAt = p.mainBodyChunk;
                    V.snapFrames = 22 + Mathf.Max(0, Len - T);
                    if (T < Len) return;
                    V.snapFrames = 0;
                    H.SetReach(Reach);
                    Strike();
                    return;
                case "peck":
                    int extend = Ticks(Ranged("extend", 0.15f, 0.12f));
                    Vector2 b = H.NeckBase, to = Target(p) - b;
                    _far = Mathf.Max(_far, Vector2.Distance(H.Head.pos, b));
                    if (T <= extend)
                    {
                        // 雨世界脖子在行动中会缩起（retractFac 0.6），伸出时放开
                        V.neck.retractFac = 0f;
                        H.DriveHead(b + Vector2.ClampMagnitude(to, Reach), Num("gain", 0.55f));
                        if (!_hit && H.HeadHit(p, Key)) _hit = true;
                    }
                    else H.DriveHead(b + to.normalized * Reach * Num("retractTo", 0.65f), Num("gain", 0.55f) * 0.7f);
                    if (T < Len) return;
                    Note($"peck {(_hit ? "hit" : "miss")}, {_left - 1} left, player {to.magnitude:0} px from neck base, head reached {_far:0} (reach {Reach:0})");
                    if (--_left <= 0 || !InRange(p, Num("margin", 12f))) { Finish(); return; }
                    Strike();
                    return;
                case "peckRecover":
                    if (T >= Len) End(Result.Done);
                    return;
            }
        }

        private void Strike()
        {
            _hit = false;
            _far = 0f;
            Enter("peck", Stage.Active, Ticks(Ranged("interval", 0.38f, 0.3f)));
        }

        private void Finish()
        {
            H.ResetReach();
            V.snapFrames = 0;
            Enter("peckRecover", Stage.Recovery, Sec("recovery", 0.5f));
        }
    }

    internal sealed class JetRam : VultureMove
    {
        private int _dir;
        private bool _hit;
        private float _startX;

        internal JetRam(VultureHost host) : base(host, "ram") { }

        internal override void Begin(Player p)
        {
            _dir = Target(p).x >= V.mainBodyChunk.pos.x ? 1 : -1;
            _startX = V.mainBodyChunk.pos.x;
            Enter("ramGrip", Stage.Telegraph, Sec("grip", 0.3f));
        }

        internal override void Tick(Player p)
        {
            switch (State)
            {
                case "ramGrip":
                    H.Dest = V.mainBodyChunk.pos;
                    if (T < Len) return;
                    Enter("ramPuff", Stage.Telegraph, Sec("puff", 0.25f));
                    return;
                case "ramPuff":
                    H.Dest = V.mainBodyChunk.pos;
                    H.AimJets(new Vector2(_dir, 0f));
                    H.Jets(2);
                    if (T < Len) return;
                    _hit = false;
                    Enter("ramDash", Stage.Active, Sec("maxTime", 0.9f));
                    return;
                case "ramDash":
                    H.Dest = null;
                    H.AimJets(new Vector2(-_dir, 0.15f));
                    H.Jets(2);
                    float speed = Num("speed", 14f);
                    for (int i = 0; i < 4; i++)
                    {
                        BodyChunk c = V.bodyChunks[i];
                        c.vel.x = Mathf.Lerp(c.vel.x, _dir * speed, 0.35f);
                    }
                    H.SmashBody(4f);
                    if (!_hit && p != null && H.ContactHit(p, Key, _dir)) _hit = true;
                    float dx = p == null ? 0f : Target(p).x - H.Head.pos.x;
                    bool passed = p == null || Mathf.Sign(dx) != _dir || Mathf.Abs(dx) < Num("biteRange", 60f);
                    if (!passed && T < Len) return;
                    H.ResetJets();
                    H.SetReach(H.NeckLength * Num("reachFactor", 0.8f));
                    Enter("ramBite", Stage.Active, Sec("bite", 0.18f));
                    return;
                case "ramBite":
                    V.neck.retractFac = 0f;
                    if (p != null)
                    {
                        Vector2 b = H.NeckBase;
                        H.DriveHead(b + Vector2.ClampMagnitude(Target(p) - b, H.NeckLength * Num("reachFactor", 0.8f)), 0.55f);
                        if (!_hit && H.HeadHit(p, "bite")) _hit = true;
                    }
                    if (T < Len) return;
                    H.ResetReach();
                    V.AirBrake(Mathf.RoundToInt(Num("brake", 0.2f) * 40f));
                    Note($"ram {(_hit ? "hit" : "miss")}, travelled {Mathf.Abs(V.mainBodyChunk.pos.x - _startX):0} px");
                    Enter("ramRecover", Stage.Recovery, Sec("recovery", 0.6f));
                    return;
                case "ramRecover":
                    H.Dest = V.mainBodyChunk.pos;
                    if (T >= Len) End(Result.Done);
                    return;
            }
        }
    }

    internal sealed class TakeOffMove : VultureMove
    {
        internal TakeOffMove(VultureHost host) : base(host, "takeoff") { }

        internal override void Begin(Player p)
        {
            H.TakeOff();
            Enter("takeoff", Stage.Active, Sec("climb", 0.8f));
        }

        internal override void Tick(Player p)
        {
            H.Dest = V.mainBodyChunk.pos + new Vector2(0f, Num("rise", 160f));
            if (T >= Len) End(Result.Done);
        }
    }

    internal sealed class LandMove : VultureMove
    {
        private Vector2 _spot;

        internal LandMove(VultureHost host) : base(host, "land") { }

        internal Vector2? Spot(Player p)
        {
            Vector2 c = Target(p);
            int side0 = V.mainBodyChunk.pos.x >= c.x ? 1 : -1;
            float dist = Num("dist", 200f), slack = Num("slack", 100f), maxDy = Num("maxDy", 120f);
            for (float off = 0f; off <= slack; off += 20f)
                foreach (float o in off == 0f ? new[] { 0f } : new[] { -off, off })
                    for (int k = 0, side = side0; k < 2; k++, side = -side)
                    {
                        Vector2? s = H.FloorBelow(new Vector2(c.x + side * (dist + o), c.y + maxDy), Mathf.CeilToInt(maxDy * 2f / 20f));
                        if (s.HasValue && Mathf.Abs(s.Value.y - c.y) <= maxDy) return s;
                    }
            return null;
        }

        internal override void Begin(Player p)
        {
            Vector2? s = Spot(p);
            if (!s.HasValue) { Cancel("land: no spot"); return; }
            _spot = s.Value;
            Note($"land spot {V.room.GetTilePosition(_spot)}, body at {V.room.GetTilePosition(V.mainBodyChunk.pos)}");
            Enter("landApproach", Stage.Telegraph, Sec("timeout", 4f));
        }

        internal override void Tick(Player p)
        {
            if (State == "landApproach")
            {
                Vector2 above = _spot + new Vector2(0f, Num("hover", 50f));
                H.Dest = above;
                if (T > Sec("assistAfter", 1f))
                {
                    Vector2 want = (above - V.mainBodyChunk.pos).normalized * Num("assistSpeed", 8f);
                    H.Push(Vector2.ClampMagnitude(want - V.mainBodyChunk.vel, Num("assist", 0.6f)));
                }
                if (Vector2.Distance(V.mainBodyChunk.pos, above) < Num("near", 70f))
                {
                    H.Land(Mathf.RoundToInt(Num("brake", 0.75f) * 40f));
                    H.SmashBody(Num("smashPad", 12f));
                    Note($"landing at {V.room.GetTilePosition(_spot)}");
                    Enter("landing", Stage.Active, Sec("brake", 0.75f));
                    return;
                }
                if (T >= Len) Cancel("land: did not reach spot");
                return;
            }
            H.Dest = _spot;
            if (T >= Len) End(Result.Done);
        }
    }

    internal sealed class JetDive : VultureMove
    {
        private int _left;
        private bool _hit;
        private Vector2 _dir;
        private float _go;

        internal JetDive(VultureHost host) : base(host, "dive") { }

        internal override void Begin(Player p)
        {
            _left = Mathf.Max(1, Mathf.RoundToInt(Ranged("count", 1f, 3f)));
            Aim(p, Sec("telegraph", 0.6f));
        }

        private void Aim(Player p, int len)
        {
            if (p != null) _dir = (Target(p) - V.mainBodyChunk.pos).normalized;
            V.room.PlaySound(SoundID.Vulture_Jet_Start, V.mainBodyChunk, false, 1f, 0.9f);
            Enter("diveAim", Stage.Telegraph, Mathf.Max(1, len));
        }

        internal override void Tick(Player p)
        {
            switch (State)
            {
                case "diveAim":
                    H.Dest = V.mainBodyChunk.pos;
                    if (p != null && Len - T > Sec("lock", 0.15f)) _dir = (Target(p) - V.mainBodyChunk.pos).normalized;
                    H.AimJets(_dir);
                    H.Jets(2);
                    H.Push(-_dir * Num("recoil", 0.25f));
                    if (T < Len) return;
                    _hit = false;
                    _go = (p != null ? Vector2.Distance(Target(p), V.mainBodyChunk.pos) : 0f) + Num("overshoot", 160f);
                    Enter("dive", Stage.Active, Sec("maxTime", 1f));
                    return;
                case "dive":
                    H.Dest = null;
                    H.AimJets(-_dir);
                    H.Jets(2);
                    float speed = Num("speed", 18f);
                    for (int i = 0; i < 4; i++) V.bodyChunks[i].vel = Vector2.Lerp(V.bodyChunks[i].vel, _dir * speed, 0.5f);
                    H.SmashBody(4f);
                    if (!_hit && p != null && H.ContactHit(p, Key, _dir.x >= 0f ? 1 : -1)) _hit = true;
                    bool wall = false;
                    for (int i = 0; i < 4 && T > 4; i++)
                        if (V.bodyChunks[i].ContactPoint.x != 0 || V.bodyChunks[i].ContactPoint.y != 0) wall = true;
                    if (!wall && T * speed < _go && T < Len) return;
                    H.ResetJets();
                    V.AirBrake(Mathf.RoundToInt(Num("brake", 0.3f) * 40f));
                    Note($"dive {(_hit ? "hit" : "miss")}{(wall ? ", hit terrain" : "")} after {T} ticks, {_left - 1} left");
                    if (--_left > 0) { Aim(p, Sec("again", 0.4f)); return; }
                    Enter("diveRecover", Stage.Recovery, Sec("recovery", 0.6f));
                    return;
                case "diveRecover":
                    H.Dest = V.mainBodyChunk.pos;
                    if (T >= Len) End(Result.Done);
                    return;
            }
        }
    }

    internal sealed class TuskShot : VultureMove
    {
        private Vector2 _aim, _hoverAt;
        private int _fired, _latched = -1, _hold, _blind, _immune, _lastSide, _lifeAtLatch, _struggles;
        private float _len;
        private bool _bit;
        private readonly int[] _since = new int[2];
        private readonly bool[] _hit = new bool[2], _out = new bool[2];
        private readonly Vector2[] _tip = new Vector2[2];

        internal bool NoReel;

        internal TuskShot(VultureHost host) : base(host, "tusk") { }

        internal bool Ready => V.kingTusks != null && Usable(V.kingTusks.tusks[0]) && Usable(V.kingTusks.tusks[1]);

        // 雨世界 AI 自己进入的瞄准（Charging）也算在位，发射前收回
        private static bool Usable(KingTusks.Tusk t) => t.mode == KingTusks.Tusk.Mode.Attached || t.mode == KingTusks.Tusk.Mode.Charging;

        internal override void Begin(Player p)
        {
            if (!Ready) { Cancel("tusk: not attached"); return; }
            H.Tusks = this;
            _fired = 0;
            _latched = -1;
            Enter("tuskTrack", Stage.Telegraph, Ticks(Ranged("track", 0.8f, 0.6f)));
        }

        internal override void Tick(Player p)
        {
            H.Dest = V.mainBodyChunk.pos;
            if (_latched >= 0 && (State == "tuskTrack" || State == "tuskLock" || State == "tuskReel")) { Enter("tuskLatch", Stage.Active, Sec("latchPause", 0.4f)); return; }
            switch (State)
            {
                case "tuskTrack":
                    if (p != null) _aim = Target(p);
                    if (T >= Len) Enter("tuskLock", Stage.Telegraph, Sec("lock", 0.25f));
                    return;
                case "tuskLock":
                    if (T < Len) return;
                    Fire(_fired);
                    if (_fired < 2) Enter("tuskTrack", Stage.Telegraph, Mathf.Max(1, Sec("second", 0.8f) - Sec("lock", 0.25f)));
                    else Enter("tuskReel", Stage.Recovery, Sec("reelTimeout", 2.5f));
                    return;
                case "tuskReel":
                    if (Ready || T >= Len) Finish();
                    return;
                case "tuskLatch":
                case "tuskDrag":
                case "tuskBite":
                    Hold(p);
                    return;
                case "tuskStagger":
                case "tuskRetract":
                    if (T >= Len || (State == "tuskRetract" && Ready)) Finish();
                    return;
            }
        }

        private void Hold(Player p)
        {
            if (p?.room == null || p.room != V.room) { Release("lost player"); return; }
            Vector2 head = H.Head.pos, c = Target(p);
            PlayerSys.PlayerHold.For(p).Tether(head, _len);
            // 悬停在拴住时的位置（雨世界飞行 AI 只给目的地会来回晃）
            H.Dest = _hoverAt;
            H.Push(((_hoverAt - V.mainBodyChunk.pos) * 0.1f - V.mainBodyChunk.vel) * 0.2f);
            if (Struggled()) _struggles++;
            _hold--;
            _blind = V.room.VisualContact(head, c) ? 0 : _blind + 1;
            if (_struggles >= Mathf.RoundToInt(Num("struggle", 6f))) { Release("struggle"); return; }
            if (_hold <= 0) { Release("timeout"); return; }
            if (_blind > Sec("losBreak", 0.6f)) { Release("terrain"); return; }
            if (CreatureHealth.TryGet(V, out CreatureHealth h) && _lifeAtLatch - h.Life >= h.LifeMax * Num("breakDamage", 0.04f))
            {
                Release("hurt");
                Enter("tuskStagger", Stage.Recovery, Sec("stagger", 0.6f));
                return;
            }
            float reelTo = Num("reelTo", 70f);
            switch (State)
            {
                case "tuskLatch":
                    H.DriveHead(H.NeckBase + (c - H.NeckBase).normalized * H.NeckLength * 0.5f, 0.2f);
                    if (T >= Len) Enter("tuskDrag", Stage.Active, Sec("maxHold", 3f));
                    return;
                case "tuskDrag":
                    H.DriveHead(H.NeckBase + (c - H.NeckBase).normalized * H.NeckLength * 0.5f, 0.2f);
                    if (!NoReel) _len = Mathf.Max(reelTo, _len - Num("reelSpeed", 320f) / 40f);
                    if (_len > reelTo + 0.01f || Vector2.Distance(head, c) > reelTo + 30f) return;
                    _bit = false;
                    H.SetReach(H.NeckLength);
                    Enter("tuskBite", Stage.Active, Sec("bite", 0.4f));
                    return;
                case "tuskBite":
                    _len = Mathf.Max(8f, _len - Num("reelSpeed", 320f) / 40f);
                    V.neck.retractFac = 0f;
                    Vector2 b = H.NeckBase;
                    H.DriveHead(b + Vector2.ClampMagnitude(c - b, H.NeckLength), 0.55f);
                    if (!_bit && H.HeadHit(p, "peck")) _bit = true;
                    if (T >= Len) Release(_bit ? "bite" : "bite missed");
                    return;
            }
        }

        private bool Struggled()
        {
            int side = Core.TerraInput.Pressed(Core.TerraAction.Left) ? -1 : Core.TerraInput.Pressed(Core.TerraAction.Right) ? 1 : 0;
            if (side == 0 || side == _lastSide) return false;
            bool alternate = _lastSide != 0;
            _lastSide = side;
            return alternate;
        }

        private void Latch(int side, Player p)
        {
            KingTusks.Tusk t = V.kingTusks.tusks[side];
            _latched = side;
            _len = Vector2.Distance(H.Head.pos, Target(p));
            _hoverAt = V.mainBodyChunk.pos;
            _hold = Sec("maxHold", 3f);
            _blind = _lastSide = _struggles = 0;
            _lifeAtLatch = CreatureHealth.TryGet(V, out CreatureHealth h) ? h.Life : 0;
            // 雨世界獠牙只作表现：插在玩家主节上、线长放到很长（绳子不拉），约束全在泰拉移动层
            t.SwitchMode(KingTusks.Tusk.Mode.StuckInCreature);
            t.impaleChunk = p.mainBodyChunk;
            t.currWireLength = H.WireLength * 4f;
            PlayerSys.PlayerHold.For(p).Push(Vector2.zero, Vector2.ClampMagnitude(t.shootDir * Num("impact", 12f) / p.mainBodyChunk.mass, 50f));
            Projectiles.Grapples.ReleaseAll(p);
            PlayerSys.PlayerHold.For(p).Tether(H.Head.pos, _len);
            V.room.PlaySound(SoundID.King_Vulture_Tusk_Impale_Creature, Target(p), 1f, 1f, V.abstractCreature);
            Note($"tusk {side} latched at {_len:0} px");
        }

        private void Release(string why)
        {
            Unlatch();
            _immune = Sec("immune", 1f);
            H.ResetReach();
            Note($"tusk released: {why}");
            Enter("tuskRetract", Stage.Recovery, Sec("reelTimeout", 2.5f));
        }

        private void Unlatch()
        {
            if (_latched < 0) return;
            if (V.kingTusks != null)
            {
                KingTusks.Tusk t = V.kingTusks.tusks[_latched];
                t.impaleChunk = null;
                t.SwitchMode(KingTusks.Tusk.Mode.Retracting);
            }
            if (H.Target != null) PlayerSys.PlayerHold.For(H.Target).Untether();
            _latched = -1;
        }

        private void Fire(int side)
        {
            KingTusks.Tusk t = V.kingTusks.tusks[side];
            _fired++;
            if (t.mode == KingTusks.Tusk.Mode.Charging) t.SwitchMode(KingTusks.Tusk.Mode.Attached);
            if (t.mode != KingTusks.Tusk.Mode.Attached) { Note($"tusk {side} not attached ({t.mode})"); return; }
            // 雨世界 Shoot 先按旧绳子量一次线长（超射程即判放到头）才建新绳；我们收得快，上一发绕过地形的旧绳可能还在
            if (t.rope != null)
            {
                t.rope.visualizer?.ClearSprites();
                t.rope = null;
            }
            _hit[side] = false;
            Vector2 head = H.Head.pos;
            H.TuskAimAt = _aim;
            try { using (H.WideTusks()) t.Shoot(head); }
            finally { H.TuskAimAt = null; }
            _since[side] = 0;
            _out[side] = true;
            _tip[side] = t.chunkPoints[0, 0];
            Note($"tusk {side} fired at {Vector2.Distance(head, _aim):0} px");
        }

        private void Finish()
        {
            H.LaserWidth = 0f;
            End(Result.Done);
        }

        internal void AfterTusks(KingTusks kt)
        {
            if (State == "tuskTrack" || State == "tuskLock")
            {
                kt.eyesHomeIn = 1f;
                kt.preyPos = _aim;
                kt.lastPreyPos = _aim;
                H.LaserWidth = Num("laserWidth", 3f);
                H.LaserFlash = State == "tuskLock";
                if (H.LaserFlash && T % 6 == 0) V.room.PlaySound(SoundID.King_Vulture_Tusk_Aim_Beep, H.Head.pos, V.abstractCreature);
                foreach (KingTusks.Tusk t in kt.tusks)
                    if (t.mode == KingTusks.Tusk.Mode.Attached) t.laserAlpha = 1f;
            }
            else H.LaserWidth = 0f;
            if (_immune > 0) _immune--;
            if (_latched >= 0 && Host.Current != this) Unlatch();
            int wall = Sec("wallHold", 0.5f), retract = Mathf.Max(1, Sec("retract", 0.4f));
            for (int i = 0; i < 2; i++)
            {
                KingTusks.Tusk t = kt.tusks[i];
                _since[i]++;
                if (i == _latched)
                {
                    // 插着时压住雨世界的随机脱落与收短线长
                    t.modeCounter = 0;
                    continue;
                }
                // 上一 tick 还在飞（或刚射出）：这一 tick 可能已穿过玩家扎进身后的地形
                bool flying = t.mode == KingTusks.Tusk.Mode.ShootingOut || _out[i];
                Vector2 from = _tip[i];
                _out[i] = t.mode == KingTusks.Tusk.Mode.ShootingOut;
                _tip[i] = t.chunkPoints[0, 0];
                if (flying && !_hit[i] && _latched < 0 && _immune == 0 && Host.Current == this && H.Target != null
                    && Crosses(H.Target, from, t.chunkPoints[0, 0] + t.shootDir * Num("tipLead", 30f), Num("hitPad", 6f)))
                {
                    _out[i] = false;
                    _hit[i] = true;
                    H.HitPlayer(H.Target, Key, t.shootDir.x >= 0f ? 1 : -1);
                    Latch(i, H.Target);
                    continue;
                }
                if (t.mode == KingTusks.Tusk.Mode.StuckInCreature) { t.impaleChunk = null; t.SwitchMode(KingTusks.Tusk.Mode.Retracting); }
                else if (t.mode == KingTusks.Tusk.Mode.StuckInWall && t.modeCounter >= wall) t.SwitchMode(KingTusks.Tusk.Mode.Retracting);
                else if (t.mode == KingTusks.Tusk.Mode.Dangling) t.SwitchMode(KingTusks.Tusk.Mode.Retracting);
                if (t.mode == KingTusks.Tusk.Mode.Retracting && t.currWireLength > 0f)
                    t.currWireLength = Mathf.Max(0f, t.currWireLength - H.WireLength / retract);
            }
        }

        /// <summary>测试用：不经发射直接用第一根獠牙拴住玩家。</summary>
        internal void ForceLatch(Player p)
        {
            Begin(p);
            if (Host.Current != this || p == null) return;
            _fired = 1;
            H.HitPlayer(p, Key, Target(p).x >= H.Head.pos.x ? 1 : -1);
            Latch(0, p);
        }

        // 獠牙这一帧的飞行线段（雨世界獠牙判定点在 chunkPoints[0,0] 前方约 20 px，扎墙时停在墙前，故线段末端前推 tipLead）穿过玩家泰拉碰撞箱（外扩 pad）
        private static bool Crosses(Player p, Vector2 a, Vector2 b, float pad)
        {
            Rect box = MoveBehavior.PlayerBox(p);
            box = new Rect(box.x - pad, box.y - pad, box.width + pad * 2f, box.height + pad * 2f);
            for (int k = 0; k <= 10; k++)
                if (box.Contains(Vector2.Lerp(a, b, k / 10f))) return true;
            return false;
        }
    }

    // 撒羽毛（空中）：悬停拍翅，下拍到最低处朝玩家扇形射出泰拉敌对弹幕羽毛，拍 2~3 下；本怪 sprites/feather.png 存在时代替泰拉贴图。
    internal sealed class FeatherFan : VultureMove
    {
        private int _left;
        private bool _fired;
        private Vector2 _hover;

        internal FeatherFan(VultureHost host) : base(host, "feathers") { }

        internal override void Begin(Player p)
        {
            _left = Mathf.RoundToInt(Ranged("flaps", 2f, 3f));
            _hover = V.mainBodyChunk.pos;
            Enter("featherUp", Stage.Telegraph, Sec("upstroke", 0.45f));
        }

        internal override void Tick(Player p)
        {
            H.Dest = _hover;
            switch (State)
            {
                case "featherUp":
                    // 雨世界拍翅相位 0.5→1 为上扬、0→0.5 为下拍（0.25 时最用力）
                    V.wingFlap = Mathf.Min(0.999f, 0.5f + 0.5f * T / Len);
                    Flap(1f);
                    if (T < Len) return;
                    _fired = false;
                    Enter("featherDown", Stage.Active, Sec("downstroke", 0.15f));
                    return;
                case "featherDown":
                    V.wingFlap = 0.5f * T / Len;
                    Flap(-1f);
                    if (!_fired && V.wingFlap >= 0.25f && p != null) { Fire(p); _fired = true; }
                    if (T < Len) return;
                    if (--_left > 0) Enter("featherUp", Stage.Telegraph, Sec("upstroke", 0.45f));
                    else Enter("featherRecover", Stage.Recovery, Sec("recovery", 0.5f));
                    return;
                case "featherRecover":
                    if (T >= Len) End(Result.Done);
                    return;
            }
        }

        // 翅尖额外往上 / 往下带，拍幅比平时大
        private void Flap(float up)
        {
            float boost = Num("flapBoost", 2.5f);
            foreach (VultureTentacle t in V.tentacles)
            {
                if (t.mode != VultureTentacle.Mode.Fly) continue;
                for (int i = t.tChunks.Length / 2; i < t.tChunks.Length; i++) t.tChunks[i].vel.y += up * boost * i / t.tChunks.Length;
            }
        }

        private void Fire(Player p)
        {
            int type = Mathf.RoundToInt(Num("proj", 38f)), n = Mathf.Max(1, Mathf.RoundToInt(Num("count", 5f)));
            float spread = Num("spread", 50f), speed = Num("speed", 7f), roomH = WorldSys.FineGrid.For(V.room).Height * 10f;
            Vector2 from = V.mainBodyChunk.pos, dir = (Target(p) - from).normalized;
            float baseDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            VanillaDataSys.ProjDef def = VanillaDataSys.ProjDef.Get(type);
            float[] box = ContentDb.Floats(Parameters, "hitbox"), draw = ContentDb.Floats(Parameters, "drawSize");
            string skin = Skin(type, out Vector2 skinSize);
            for (int i = 0; i < n; i++)
            {
                float a = (baseDeg + (n == 1 ? 0f : spread * ((float)i / (n - 1) - 0.5f))) * Mathf.Deg2Rad;
                var v = new Vector2(Mathf.Cos(a), -Mathf.Sin(a)) * speed;
                Projectiles.Proj pr = Projectiles.HostileShots.Fire(p, V, Key, type, TerraScale.ToTerra(from, roomH), v, Mathf.RoundToInt(Num("damage", 12f)));
                if (pr == null) continue;
                Vector2 c = pr.Center;
                pr.Width = box.Length >= 2 ? Mathf.RoundToInt(box[0]) : def?.Width ?? pr.Width;
                pr.Height = box.Length >= 2 ? Mathf.RoundToInt(box[1]) : def?.Height ?? pr.Height;
                pr.Center = c;
                if (skin != null)
                {
                    pr.Skin = skin;
                    pr.SkinSize = draw.Length >= 2 ? new Vector2(draw[0], draw[1]) : skinSize;
                }
            }
            Note($"feathers: {n} fired, spread {spread:0}, {Vector2.Distance(from, Target(p)):0} px from player, sprite {(skin != null ? "override" : "vanilla")} {skinSize}");
        }

        // 本怪 sprites/feather.png 存在时用它，否则泰拉弹幕贴图
        private string Skin(int type, out Vector2 size)
        {
            string el = Creatures.MonsterSprites.Element(Creatures.Monsters.Of(V), "feather");
            if (el != null)
            {
                FAtlasElement e = Futile.atlasManager.GetElementWithName(el);
                size = e.sourcePixelSize;
                return el;
            }
            string asset = "Images/Projectile_" + type;
            size = Core.Textures.Size(asset);
            return null;
        }
    }
}
