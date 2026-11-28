using System;
using System.Collections.Generic;
using System.Linq;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 占位：本房各身体接下来在哪、有几成把握；步行者把和它们重叠的代价跟拍数、险放进同一个搜索。
    internal sealed partial class NavTraffic
    {
        internal const int React = 3, Window = 64;
        internal const float Gap = 2f * NavDrive.Drift, Crushed = 600f;
        private const float Thrown = 20f;
        private const int Lag = React + 10;

        // band：已到 -1，平常 0，紧迫 1
        internal readonly struct Rank
        {
            internal readonly int band, rank, id; internal readonly long since;
            internal Rank(int band, long since, int rank, int id) { this.band = band; this.since = since; this.rank = rank; this.id = id; }
            internal bool Above(Rank o) => band != o.band ? band > o.band : since != o.since ? since < o.since : rank != o.rank ? rank > o.rank : id < o.id;
            internal bool Same(Rank o) => band == o.band && since == o.since && rank == o.rank && id == o.id;
        }

        internal sealed class Body
        {
            internal object who; internal PhysicalObject obj; internal long t0; internal Rect box; internal bool harm;
            // sure 之前对谁都确定，之后只对先级比它低的确定
            internal bool walker, standing; internal Vector2[] head, foot; internal int[] ticks; internal int sure; internal float r0, r1;
            internal Rank rank; internal string key; internal float yield = float.MaxValue; internal Dictionary<object, (int band, string key, long at)> refused; internal HashSet<object> asks;
            internal Vector2[] pos; internal float[] rad; internal Vector2 vel; internal long still; internal float loss;
            internal bool Settled => !walker && still >= Window;

            internal float P(long t, Rank by)
            {
                long k = t - t0;
                if (!walker) return k < 0 ? 0f : k <= React ? 1f : (still + React) / (float)(still + k);
                if (standing || k < sure || k < head.Length && !by.Above(rank)) return 1f;
                long d = k - (head.Length - 1);
                return d <= React ? 1f : React / (float)d;
            }

            internal int Index(long t) => (int)Math.Max(0, Math.Min(t - t0, head.Length - 1));

            internal float Apart(long t, Vector2 h, Vector2 f, float q0, float q1)
            {
                if (walker)
                {
                    int i = Index(t); Vector2 bh = head[i], bf = foot[i];
                    return Mathf.Min(Mathf.Min(D(h, q0, bh, r0), D(h, q0, bf, r1)), Mathf.Min(D(f, q1, bh, r0), D(f, q1, bf, r1)));
                }
                float g = float.MaxValue; Vector2 off = vel * Math.Max(0, t - t0);
                for (int j = 0; j < pos.Length; j++) g = Mathf.Min(g, Mathf.Min(D(h, q0, pos[j] + off, rad[j]), D(f, q1, pos[j] + off, rad[j])));
                return g;
            }

            internal float Loss(long t, Rank by) => !walker ? loss : standing ? ticks[0] : rank.Above(by) ? ticks[Index(t)] : 0f;

            private static float D(Vector2 a, float ra, Vector2 b, float rb) => (a - b).magnitude - ra - rb;
        }

        private Dictionary<object, Body> walkers = new Dictionary<object, Body>();
        private Body[] others = new Body[0];
        private HashSet<PhysicalObject> driven = new HashSet<PhysicalObject>();
        private long scanAt = -1;
        internal int Version, StillVersion;

        internal sealed class View
        {
            private readonly Body[] bodies; private readonly object me; private readonly Rank rank; private readonly string key; private readonly float r0, r1; private readonly bool heavy; private readonly long now;
            internal View(Body[] bodies, object me, Rank rank, string key, float r0, float r1, bool heavy, long now) { this.bodies = bodies; this.me = me; this.rank = rank; this.key = key; this.r0 = r0; this.r1 = r1; this.heavy = heavy; this.now = now; }

            // 招式边一碰就失败：站着的猫能请就请，请不了这条边此刻走不通
            internal float Of(Vector2[] head, Vector2[] foot, int n, long t, float ticks, HashSet<object> asks = null, bool fragile = false) => Of(head, foot, 0, n, t, _ => ticks, asks, null, fragile);

            internal float Of(Body mine, List<Body> hits) { int k = mine.Index(now); return Of(mine.head, mine.foot, k, mine.standing ? Window : mine.head.Length - k, now, i => mine.ticks[Math.Min(k + i, mine.ticks.Length - 1)], null, hits); }

            private float Of(Vector2[] head, Vector2[] foot, int from, int n, long t, Func<int, float> ticks, HashSet<object> asks, List<Body> hits, bool fragile = false)
            {
                if (bodies.Length == 0 || n <= 0) return 0f;
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                for (int i = from; i < Math.Min(head.Length, from + n); i++)
                {
                    Vector2 a = head[i], b = foot[i];
                    x0 = Mathf.Min(x0, Mathf.Min(a.x, b.x)); x1 = Mathf.Max(x1, Mathf.Max(a.x, b.x)); y0 = Mathf.Min(y0, Mathf.Min(a.y, b.y)); y1 = Mathf.Max(y1, Mathf.Max(a.y, b.y));
                }
                float reach = Mathf.Max(r0, r1) + Gap;
                float total = 0f;
                foreach (Body b in bodies)
                {
                    if (b.box.xMin - x1 > reach || x0 - b.box.xMax > reach || b.box.yMin - y1 > reach || y0 - b.box.yMax > reach) continue;
                    float worst = 0f, gap0 = float.MaxValue; bool ask = false;
                    for (int i = 0; i < n; i++)
                    {
                        int k = Math.Min(from + i, head.Length - 1);
                        float p = b.P(t + i, rank);
                        if (p <= 0f) continue;
                        float g = b.Apart(t + i, head[k], foot[k], r0, r1);
                        if (i == 0) gap0 = g;
                        if (g >= Gap || !b.Settled && gap0 < Gap && g >= gap0 - 0.01f) continue;
                        float c = ticks(i) + b.Loss(t + i, rank) + (heavy && b.harm && k > 0 && Falls(head[k] - head[k - 1], foot[k] - foot[k - 1]) ? Crushed : 0f);
                        bool askable = b.walker && b.standing && rank.Above(b.rank) && !Refused(b) && t + i >= now + Lag + b.yield / 2f, cut = askable && (fragile || b.yield < c);
                        if (fragile && b.walker && b.standing && !cut) return float.PositiveInfinity;
                        if (cut) c = b.yield;
                        if (p * c > worst) { worst = p * c; ask = cut; }
                    }
                    if (worst <= 0f) continue;
                    total += worst;
                    if (ask) asks?.Add(b.who);
                    hits?.Add(b);
                }
                return total;
            }

            // 拒绝只对那次请求有效
            private bool Refused(Body b) => b.refused != null && b.refused.TryGetValue(me, out var r) && r.band == rank.band && r.key == key && now - r.at <= b.yield;

            internal bool Pressed(Vector2 head, Vector2 foot) => Array.Exists(bodies, b => !b.Settled && b.P(now, rank) > 0f && b.Apart(now, head, foot, r0, r1) < Gap);

            private static bool Falls(Vector2 vh, Vector2 vf) { Vector2 v = vf.sqrMagnitude < vh.sqrMagnitude ? vf : vh; return v.y < -10f || v.magnitude > 25f; }
        }

        internal Body[] For(object me, ICollection<PhysicalObject> contact)
        {
            var d = driven;
            return walkers.Values.Where(b => b.who != me && !contact.Contains(b.obj)).Concat(others.Where(b => !contact.Contains(b.obj) && !d.Contains(b.obj))).ToArray();
        }

        internal Body Walk(object who, PhysicalObject obj, long t0, NavEdge first, IEnumerable<NavEdge> plan, HashSet<object> asks, float r0, float r1, Rank rank, string key, bool standing, float bump, float yield, Dictionary<object, (int, string, long)> refused)
        {
            var h = new List<Vector2>(first.P.Head); var f = new List<Vector2>(first.P.Foot); var ticks = new List<int>(Enumerable.Repeat(standing ? (int)bump : first.Ticks, first.P.Head.Length));
            int n = h.Count;
            if (plan != null) foreach (NavEdge e in plan) { h.AddRange(e.P.Head); f.AddRange(e.P.Foot); ticks.AddRange(Enumerable.Repeat(e.Ticks, e.P.Head.Length)); }
            var b = new Body { who = who, obj = obj, t0 = t0 + 1, walker = true, harm = true, standing = standing, head = h.ToArray(), foot = f.ToArray(), ticks = ticks.ToArray(), sure = n, r0 = r0, r1 = r1, rank = rank, key = key, yield = yield, refused = refused, asks = asks };
            Put(who, b);
            return b;
        }

        internal Body Stand(object who, PhysicalObject obj, long now, Vector2 head, Vector2 foot, float r0, float r1, Rank rank, string key, float bump, float yield, Dictionary<object, (int, string, long)> refused)
        {
            bool had = walkers.TryGetValue(who, out Body old) && old.standing && old.head.Length == 1;
            bool near = had && (old.head[0] - head).sqrMagnitude <= NavDrive.Drift * NavDrive.Drift && (old.foot[0] - foot).sqrMagnitude <= NavDrive.Drift * NavDrive.Drift;
            if (near && old.yield == yield && old.refused == refused && old.key == key && old.rank.Same(rank)) return old;
            var b = new Body { who = who, obj = obj, t0 = now, walker = true, harm = true, standing = true, head = new[] { near ? old.head[0] : head }, foot = new[] { near ? old.foot[0] : foot }, ticks = new[] { (int)bump }, sure = 1, r0 = r0, r1 = r1, rank = rank, key = key, yield = yield, refused = refused };
            Put(who, b);
            return b;
        }

        private void Put(object who, Body b)
        {
            Rect r = Box(b.head, b.foot); float m = Mathf.Max(b.r0, b.r1);
            b.box = Rect.MinMaxRect(r.xMin - m, r.yMin - m, r.xMax + m, r.yMax + m);
            walkers.TryGetValue(who, out Body old);
            bool bump = Matters(old, b, b.t0);
            lock (this) { walkers = new Dictionary<object, Body>(walkers) { [who] = b }; driven = new HashSet<PhysicalObject>(walkers.Values.Select(x => x.obj)); if (bump) Version++; }
        }

        internal void Remove(object who)
        {
            if (!walkers.TryGetValue(who, out Body old)) return;
            bool bump = Matters(old, null, old.t0);
            lock (this)
            {
                var l = new Dictionary<object, Body>(walkers); l.Remove(who); walkers = l;
                driven = new HashSet<PhysicalObject>(walkers.Values.Select(x => x.obj));
                if (bump) Version++;
            }
        }

        private bool Matters(Body was, Body now, long t)
        {
            object who = was?.who ?? now?.who;
            foreach (Body w in walkers.Values)
                if (w.who != who && Mathf.Abs(Against(w, was, t) - Against(w, now, t)) > 0.5f) return true;
            return false;
        }

        private static float Against(Body w, Body x, long t) => x == null ? 0f : new View(new[] { x }, w.who, w.rank, w.key, w.r0, w.r1, false, Math.Max(t, w.t0)).Of(w, null);

        // 管道里正往本房出口走的威胁层看不到，敌对的也登记
        internal void Scan(Room room, int layer, long now, Func<Creature, bool> hostile)
        {
            if (scanAt == now) return;
            scanAt = now;
            var was = others.ToDictionary(b => b.obj);
            var l = new List<Body>(); bool moved = false, still = false;
            foreach (PhysicalObject o in room.physicalObjects[layer])
            {
                Creature c = o as Creature;
                if (!o.CollideWithObjects || driven.Contains(o) || c != null && (c.inShortcut || hostile(c))) continue;
                bool live = c != null && !c.dead;
                var b = Boxed(new Body { who = o, obj = o, t0 = now, pos = o.bodyChunks.Select(k => k.pos).ToArray(), rad = o.bodyChunks.Select(k => k.rad).ToArray(), vel = c?.mainBodyChunk.vel ?? o.firstChunk.vel, harm = live, loss = live && c.stun > 0 ? Thrown : 0f });
                if (b.vel.sqrMagnitude < 1f) b.vel = Vector2.zero;
                if (was.TryGetValue(o, out Body o0))
                {
                    Vector2 guess = o0.pos[0] + o0.vel * Math.Max(0, now - o0.t0);
                    if (!moved && (guess - b.pos[0]).sqrMagnitude > Gap * Gap) moved = Matters(o0, b, now);
                    b.still = b.vel == Vector2.zero && (o0.pos[0] - b.pos[0]).sqrMagnitude <= NavDrive.Drift * NavDrive.Drift ? o0.still + Math.Max(0, now - o0.t0) : 0;
                    still |= (o0.still >= Window) != (b.still >= Window);
                    was.Remove(o);
                }
                else moved = moved || Matters(null, b, now);
                l.Add(b);
            }
            foreach (var v in room.game.shortcuts.transportVessels)
            {
                if (!(v.creature is Creature c) || driven.Contains(c) || !(CatRoute.Pipe(v, room) is var (left, at))) continue;
                Vector2 mid = room.MiddleOfTile(at);
                long t0 = now + left;
                var b = Boxed(new Body { who = c, obj = c, t0 = t0, pos = c.bodyChunks.Select(_ => mid).ToArray(), rad = c.bodyChunks.Select(k => k.rad).ToArray(), harm = !c.dead, loss = c.dead ? 0f : Thrown });
                was.TryGetValue(c, out Body o0);
                if (!moved && !(o0 != null && o0.pos[0] == mid && Math.Abs(o0.t0 - t0) <= 3)) moved = Matters(o0, b, now);
                was.Remove(c);
                l.Add(b);
            }
            foreach (Body gone in was.Values) { moved = moved || Matters(gone, null, now); still |= gone.still >= Window; }
            lock (this) { others = l.ToArray(); if (moved) Version++; if (still) StillVersion++; }
        }

        private static Body Boxed(Body b)
        {
            Vector2 end = b.vel * (Window + React); float m = b.rad.Max();
            float x0 = b.pos.Min(p => Mathf.Min(p.x, p.x + end.x)), x1 = b.pos.Max(p => Mathf.Max(p.x, p.x + end.x)), y0 = b.pos.Min(p => Mathf.Min(p.y, p.y + end.y)), y1 = b.pos.Max(p => Mathf.Max(p.y, p.y + end.y));
            b.box = Rect.MinMaxRect(x0 - m, y0 - m, x1 + m, y1 + m);
            return b;
        }

        internal Func<NavEdge, float> Still(NavGraph g)
        {
            int v; Body[] bodies;
            lock (this) { v = StillVersion; bodies = others.Where(b => b.still >= Window).ToArray(); }
            var slot = stills.GetValue(g, _ => new StillOf());
            lock (slot)
            {
                if (slot.f != null && slot.v == v) return slot.f;
                var add = new Dictionary<NavEdge, float>();
                float r0 = g.Cat.Rad0, r1 = g.Cat.Rad1, reach = Mathf.Max(r0, r1) + Gap;
                foreach (Body b in bodies)
                    foreach (NavEdge e in g.Moves)
                    {
                        Rect r = Reach(e, g.Cat);
                        if (b.box.xMin - r.xMax > reach || r.xMin - b.box.xMax > reach || b.box.yMin - r.yMax > reach || r.yMin - b.box.yMax > reach) continue;
                        var t = NavWalker.Tail(e, g.Cat);
                        for (int i = 0; i < t.head.Length; i++)
                            if (b.Apart(b.t0, t.head[i], t.foot[i], r0, r1) < Gap) { add[e] = (add.TryGetValue(e, out float o) ? o : 0f) + e.Ticks; break; }
                    }
                slot.v = v; slot.f = add.Count == 0 ? (Func<NavEdge, float>)(_ => 0f) : e => add.TryGetValue(e, out float x) ? x : 0f;
                return slot.f;
            }
        }
        private sealed class StillOf { internal int v; internal Func<NavEdge, float> f; }
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, StillOf> stills = new System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, StillOf>();

        private static Rect Reach(NavEdge e, NavCat c) { if (e.Reach.width > 0f || e.Reach.height > 0f) return e.Reach; var t = NavWalker.Tail(e, c); return Box(t.head, t.foot); }

        // Y：挪开再挪回的拍数
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, Dictionary<string, float>> yields = new System.Runtime.CompilerServices.ConditionalWeakTable<NavGraph, Dictionary<string, float>>();

        internal static float Yield(NavGraph g, string n) => n != null && yields.TryGetValue(g, out var d) && d.TryGetValue(n, out float y) ? y : float.MaxValue;

        internal static void Prepare(NavGraph g)
        {
            var d = new Dictionary<string, float>(); float r0 = g.Cat.Rad0, r1 = g.Cat.Rad1;
            bool Hit(Vector2 h, Vector2 f, Vector2 qh, Vector2 qf) => Mathf.Min(Mathf.Min((h - qh).magnitude - 2f * r0, (h - qf).magnitude - r0 - r1), Mathf.Min((f - qh).magnitude - r0 - r1, (f - qf).magnitude - 2f * r1)) < Gap;
            foreach (var kv in g.Out)
            {
                var (h, f) = g.Rest(kv.Key); float y = float.MaxValue;
                foreach (NavEdge e in kv.Value)
                    if (e.To != kv.Key && 2f * e.Ticks < y) { var (th, tf) = g.Rest(e.To); if (!Hit(h, f, th, tf)) y = 2f * e.Ticks; }
                d[kv.Key] = y;
            }
            yields.Remove(g); yields.Add(g, d);
        }
    }
}
