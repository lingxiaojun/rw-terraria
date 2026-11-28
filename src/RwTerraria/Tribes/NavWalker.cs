﻿using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 执行一条边：原样照按算好的键
    internal sealed partial class NavDrive
    {
        internal readonly NavEdge Edge;
        internal bool Done;
        internal bool Recheck;
        private int t;
        private readonly Player p;

        internal NavDrive(NavEdge e, Player p) { Edge = e; this.p = p; }

        internal int Ticks => t;

        internal bool Off(NavPhys s)
        {
            if (t == 0 || t - 1 >= Edge.P.Sure) return false;
            Vector2 head = Edge.P.Head[t - 1], foot = Edge.P.Foot[t - 1];
            if (head == s.c0.pos && foot == s.c1.pos) return false;
            if (!Near(head, foot, s)) return true;
            NavPhys q = s.Fork();
            for (int i = t; i < Edge.P.Keys.Length && !q.Lost; i++) { var k = Edge.P.Keys[i]; q.Tick(k.x, k.y, k.j); }
            return q.Lost || q.Key() != Edge.To;
        }

        internal static bool Near(Vector2 head, Vector2 foot, NavPhys s) => (head - s.c0.pos).sqrMagnitude <= Drift * Drift && (foot - s.c1.pos).sqrMagnitude <= Drift * Drift;

        internal bool Next(out Player.InputPackage i)
        {
            i = default;
            if (t > 0 && NavPose.Bad(p) || t >= Edge.P.Keys.Length) { Done = true; return false; }
            if (t == 0 && Edge.Move?.Npc is IntVector2 to)
            {
                p.NPCTransportationDestination = new WorldCoordinate(p.room.abstractRoom.index, to.x, to.y, -1);
                if (p.AI != null) p.AI.transportDelay = 80;
                p.enteringShortCut = NavPose.Tile(Edge.From);
            }
            var k = Edge.P.Keys[t++];
            i.x = k.x; i.y = k.y; i.jmp = k.j;
            return true;
        }

    }

    // 一只猫走到目标：每到一个节点做窗口内的时空搜索，后台给出几条首边，落地时从真实状态重放后照按。
    internal sealed partial class NavWalker
    {
        private NavGraph graph;
        private readonly NavCat cat;
        private readonly NavTraffic traffic;
        // 杆上、通道里的停留目标同格另几种也算到：窄井里头朝下是通道爬，硬要抱杆会在两种身体间来回切
        internal HashSet<string> Asked, Goal; private string key;
        internal string Key => key;
        internal bool Stay;
        internal readonly HashSet<PhysicalObject> Contact = new HashSet<PhysicalObject>();
        internal NavThreat Threat;
        internal int Status;
        private NavPlan.Est h; private string hKey;
        private System.Threading.Tasks.Task<NavPlan.Est> pend; private string pendKey; private HashSet<string> pendGoal; private bool reest; private long learnAt = long.MinValue / 2;
        private float planCost = float.MaxValue; private long since, driveAt, lastNow;
        // 走失败不算到不了
        internal bool Unreachable;
        internal bool Arrived, Recovering;
        private bool redo;
        private System.Threading.Tasks.Task<bool> rest; private string restAt; private NavGraph restIn;
        internal static long Decided; internal static double DecideMs, DecideMax;
        private static readonly object timing = new object();
        private static Choice Timed(Func<Choice> f)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return f(); }
            finally { double ms = sw.Elapsed.TotalMilliseconds; lock (timing) { Decided++; DecideMs += ms; if (ms > DecideMax) DecideMax = ms; } }
        }

        private readonly HashSet<string> faults = new HashSet<string>();
        private string unsteady; private long waitFrom = -1, handFrom = long.MinValue / 2;
        private const int HandFor = Window;
        internal bool Handed(long now) => now - handFrom < HandFor;
        internal string At;
        private NavDrive drive;
        private NavEdge landed;
        internal IntVector2? NpcTo => drive?.Edge.Move?.Npc;
        internal (string node, int left)? Landing => drive != null && !drive.Done ? (drive.Edge.To, System.Math.Max(0, drive.Edge.Ticks - drive.Ticks)) : ((string, int)?)null;
        private NavPhys s; private Player me;
        private bool synced, paused, urgent, stayed;
        private System.Threading.Tasks.Task<Choice> next, gasping; private System.Threading.CancellationTokenSource stop;
        private Choice ready, last;
        private bool hasOrigin, aheadThreat, caught; private NavPhys aheadFrom; private NavEdge aheadCame; private long aheadAt;
        private int seen = -1, stillSeen = -1;
        private NavTraffic.Body mine;
        private Dictionary<object, (int, string, long)> refused; private List<NavTraffic.Body> refusing;
        internal string Dbg
        {
            get
            {
                Cand k = last?.Cands.FirstOrDefault();
                // 实机录像的记录钩子可能排在 Sync 之前
                if (steered == nextAt && lastNow - nextAt <= 1) return "被抓" + steerDbg;
                string state = (caught ? (steerSeen == nextAt && lastNow - nextAt <= 1 ? $"被抓不走({steerDbg}) " : "被抓未驱动 ") : "") + (Recovering ? "重算中" : Arrived ? "已到" : Unreachable ? "到不了" : Handed(lastNow) ? "交原版" : "在走");
                return $"{state}{unsteady}{(drive == null ? "" : $" 正走{drive.Edge.From}>{drive.Edge.To}({drive.Ticks}/{drive.Edge.Ticks}拍 核到{drive.Edge.P.Sure})")} 本趟{lastNow - since}拍 等决策{(waitFrom < 0 ? 0 : lastNow - waitFrom)}拍 剩余{(left == float.MaxValue ? "无" : left.ToString("0"))}"
                    + (k == null ? " 未决策" : $" 选{k.e.From}>{k.e.To}({k.e.Ticks}拍) 后续{string.Join(">", (k.route ?? new List<NavEdge>()).Take(6).Select(x => x.To + (x.Move?.Name ?? "")))} 路线{last.Any:0}(已走{k.g:0} 险{k.part.risk:0} 挤{k.part.over:0} 虫草{k.part.worm:0})") + (last == null || last.Cands.Count < 2 ? "" : $" 其他候选[{string.Join(" ", last.Cands.Skip(1).Select(o => $"{o.e.From}>{o.e.To}:{o.f:0}(险{o.part.risk:0} 挤{o.part.over:0})"))}]") + (last?.Why ?? "") + gap
                    + (k?.asks?.Count > 0 ? $" 请让[{string.Join(" ", k.asks.OfType<NavWalker>().Select(w => w.cat.Id))}]" : "") + (refused?.Count > 0 ? $" 拒让[{string.Join(" ", refused.Keys.OfType<NavWalker>().Select(w => w.cat.Id))}]" : "") + $" 先级{(Arrived ? -1 : urgent ? 1 : 0)}/{since}{(stayed ? " 原地" : "")} 让价{NavTraffic.Yield(graph, At):0}";
            }
        }
        private float left = float.MaxValue; private string gap = "";

        internal const int Pause = 8;
        private const int Window = NavTraffic.Window, React = NavTraffic.React, Budget = 200, Cands = 1000, Lookahead = 6, Picks = 4;
        // 搜索只往前推这么多拍：再远的逐拍模拟贵而少改变首边
        private const int Horizon = 24;
        private const int LearnEvery = 20;

        private float Air => synced ? NavAir.Of(s, NavAir.Drown).Left(graph.Drain) : float.MaxValue;
        internal string Now => synced ? s.Key() : null;
        internal bool Unruly => synced && s.Lost && !caught;

        private static float Doubt(NavEdge e) => e != null && e.Unchecked ? e.Ticks : 0f;

        private bool Fits() => h != null && hKey == key;
        private NavTraffic.Rank Rank => new NavTraffic.Rank(Arrived ? -1 : urgent ? 1 : 0, since, Status, cat.Id);
        private NavTraffic.View View(long now)
        {
            long tick = me?.room?.game.clock ?? now;
            if (bodies == null || bodiesAt != tick) { bodies = traffic.For(this, Contact); bodiesAt = tick; }
            return new NavTraffic.View(bodies, this, Rank, key, s.c0.rad, s.c1.rad, cat.IsGourmand, now);
        }
        private NavTraffic.Body[] bodies; private long bodiesAt = -1;
        private static float Bump(NavGraph g, string n) => Mathf.Min(NavTraffic.Yield(g, n), Window);
        private static float Loss(NavGraph g, NavEdge x) => Idle(x) ? Bump(g, x.From) : x.Ticks;

        internal NavWalker(NavGraph graph, HashSet<string> goal, bool stay, string key, NavCat cat, NavTraffic traffic)
        {
            this.graph = graph; this.cat = cat; this.traffic = traffic; Stay = stay; Set(goal); this.key = key;
        }

        private void Relearn() => reest = true;

        internal void Refresh() => Relearn();

        private void Learn(long now)
        {
            if (pend != null && pend.IsCompleted)
            {
                NavThreads.Await(pend);
                if (!pend.IsFaulted && pendKey == key) { h = pend.Result; hKey = key; }
                reest |= pendKey != key || !pendGoal.SetEquals(Goal);
                pend = null;
            }
            if (!reest || pend != null || Goal.Count == 0 || hKey == key && now - learnAt < LearnEvery) return;
            reest = false; learnAt = now;
            var goal = Goal; var g = graph;
            pendKey = key; pendGoal = goal;
            pend = NavThreads.Run(() => { var still = traffic.Still(g); return NavPlan.ToGoal(g, goal, e => e.Broke > g.Version, null, e => Doubt(e) + still(e)); });
        }

        private sealed class Cand
        {
            internal NavEdge e, src; internal NavEdge cls; internal float f, g; internal (float risk, float over, float worm) part;
            internal Func<NavPhys, NavEdge> again;
            internal HashSet<object> asks; internal List<NavEdge> route;
        }

        private sealed class Choice
        {
            internal readonly List<Cand> Cands = new List<Cand>();
            internal float Any = float.MaxValue;
            internal bool Threat;
            internal NavGraph Graph;
            internal NavPhys From; internal string At; internal float Rest0;
            internal int MissDeep, MissRoot, Landed, ContOk, ContBad; internal bool Stand;
            // 单位像素
            internal float Off = -1f;
            private readonly List<string> lost = new List<string>();
            internal void Note(NavEdge e, int kind, NavPhys from, bool still, NavEdge came)
            {
                lock (lost) if (lost.Count >= 4) return;
                NavPhys q = from.Fork();
                foreach (var k in e.P.Keys) q.Tick(k.x, k.y, k.j);
                string why = $"({(still ? "静止起步版" : "接续版")}；来自{came?.From ?? "-"}>{came?.To ?? "-"}；起偏头{from.c0.pos.x - e.P.Start.c0.pos.x:0.0},{from.c0.pos.y - e.P.Start.c0.pos.y:0.0}脚{from.c1.pos.x - e.P.Start.c1.pos.x:0.0},{from.c1.pos.y - e.P.Start.c1.pos.y:0.0} 起姿{from.body}/{from.anim} 图姿{e.P.Start.body}/{e.P.Start.anim}；速{from.c1.vel.magnitude:0.0}；空推落{q.Key() ?? "空中"}；终偏{(q.c1.pos - e.P.End.c1.pos).magnitude:0.0})";
                lock (lost) if (lost.Count < 4) lost.Add($"{e.From}>{e.To}{(kind == 2 ? "先对位" : kind == 0 ? "现场" : "")}{e.Move?.Name}{why}");
            }
            private readonly List<string> skipped = new List<string>();
            internal void Skip(NavEdge e, string why) { lock (skipped) if (skipped.Count < 4) skipped.Add($"{e.From}>{e.To}{e.Move?.Name}({why})"); }
            internal string Why { get { lock (lost) lock (skipped) return $" 重放失败(首边{MissRoot} 深处{MissDeep})[{string.Join(" ", lost)}] 首边被滤[{string.Join(" ", skipped)}] 落地不符{Landed}{(Off < 0f ? "" : $" 落地时偏{Off:0.0}")}{(Stand ? " 按站定估" : "")}"; } }
        }

        internal void Sync(Player p, long now)
        {
            // 规划用的状态不带虫草，和建图同一套物理
            s = NavPhys.From(p, cat); caught = Caught(p); me = p; lastNow = now;
            if (!synced) { synced = true; since = now; Relearn(); }
        }

        internal void Hold() { Halt(); Leave(); }

        internal void Doze() { Halt(); Arrived = false; Leave(); }

        internal void Cancel() { Drop(); pend = null; }

        private void Leave() { traffic.Remove(this); mine = null; }

        private void Halt() { paused = true; drive = null; Drop(); }

        private void Drop() { stop?.Cancel(); next = null; gasping = null; ready = null; hasOrigin = false; }

        private void Invalidate() { stop?.Cancel(); next = null; ready = null; if (hasOrigin) Submit(); }

        internal void Rebind(NavGraph g)
        {
            graph = g; landed = null; pend = null; h = null; hKey = null; lifts.Clear();
            Relearn(); Invalidate();
        }

        internal Player.InputPackage Next(Player p, long now)
        {
            nextAt = now;
            bool resumed = paused; paused = false; Recovering = false;
            if (resumed) { drive = null; landed = null; Drop(); }
            Land();
            if (traffic.StillVersion != stillSeen) { stillSeen = traffic.StillVersion; Relearn(); }
            Learn(now);
            if (caught && Steer(now) is Player.InputPackage go) { drive = null; landed = null; Drop(); Leave(); Arrived = false; return go; }
            if (drive != null && drive.Off(s)) { drive = null; landed = null; Drop(); }
            if (s.submerged && s.breath < NavAir.Drown) { drive = null; Drop(); Leave(); return Surface(); }
            if (drive != null && drive.Recheck && ready != null) { drive = null; landed = null; }
            else if (drive != null && !drive.Recheck && drive.Ticks >= drive.Edge.P.Sure && drive.Edge.P.Sure < drive.Edge.P.Keys.Length) { drive.Recheck = true; Plan(Real(), drive.Edge, now); }
            if (drive != null && drive.Next(out Player.InputPackage i)) { if (Check(now, Loss(graph, drive.Edge))) Invalidate(); return i; }
            if (drive != null) gap = $" 上一步{drive.Edge.From}>{drive.Edge.To}走完偏{(s.c0.pos - drive.Edge.P.End.c0.pos).magnitude:0.0}/{(s.c1.pos - drive.Edge.P.End.c1.pos).magnitude:0.0}";
            drive = null;
            if (!synced) return default;
            lastNow = now;
            urgent = Threat != null && Threat.Near(NavThreat.TileOf(s.c0.pos), now) || s.submerged && s.breath < 0.5f;
            if (ready != null && ready.Threat != (Threat != null) || next != null && aheadThreat != (Threat != null)) Invalidate();
            if (Arrived && s.submerged && (s.breath < 0.5f || s.Key() is string wet && !graph.Wet(wet)))
            {
                if (gasping == null && h != null) { string at = At ?? s.Key(); NavPhys st = s; var v = View(now); var hh = h; var th = Threat; var goal = Goal; var gg = graph; gasping = NavThreads.First(() => DecideOn(gg, null, at, st, now, v, hh, th, goal, false, null, true)); }
                if (gasping == null || !gasping.IsCompleted) return Surface();
                Choice gasp = gasping.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && gasping.Result?.Graph == graph ? gasping.Result : null; gasping = null;
                if (gasp != null && Take(gasp, now, p, out Player.InputPackage up)) return up;
            }
            At = s.Key();
            bool inside = At != null && Goal.Contains(At) && Real(At, s);
            if (Arrived && !inside) Arrived = false;
            if (!Arrived && !redo && inside)
            {
                bool? steady = Stay ? Steady(At) : true;
                if (steady == true) { Arrived = true; Unreachable = false; since = now; waitFrom = -1; unsteady = null; Drop(); }
                else if (steady == false) unsteady = Unsteady(At);
            }
            if (Arrived)
            {
                Stand(now);
                if (!Check(now, Bump(graph, At)) && (Threat != null) == aheadThreat) return default;
                Arrived = false; redo = true;
            }
            NavEdge arrive = landed != null && landed.To == At ? landed : graph.Match(s, At);
            float est = h?.Of(arrive, At, Air) ?? float.MaxValue; left = est;
            if (Unreachable && (Goal.Count == 0 || !Fits() || est == float.MaxValue)) return default;
            Unreachable = false;
            if (Goal.Count == 0) { Unreachable = true; Lose(); return default; }
            if (ready == null)
            {
                if (next == null) Coast(arrive, now);
                if (waitFrom < 0) waitFrom = now;
                Stand(now);
                return default;
            }
            Choice c = ready; ready = null; last = c;
            Lift(c, now);
            if (c.Cands.Count > 0 && c.Cands.All(k => Idle(k.e)) && c.MissRoot > 0) { handFrom = now; Lose(); return default; }
            if (c.Cands.Count == 0 && At != null && Fits() && est == float.MaxValue) { Unreachable = true; Lose(); return default; }
            if (Take(c, now, p, out Player.InputPackage first)) return first;
            Recovering = true; Leave(); Coast(arrive, now);
            return default;
        }

        // 估计偏低会诱导来回走，实搜更贵就抬高这点的估计
        private readonly Dictionary<string, (float lift, long at)> lifts = new Dictionary<string, (float, long)>();
        private const int LiftFor = Window * 4;

        private void Lift(Choice c, long now)
        {
            if (c.Cands.Count == 0 || c.At == null || c.Rest0 >= float.MaxValue) return;
            float lift = c.Cands[0].f - c.Rest0;
            if (lift > 0.5f && (!lifts.TryGetValue(c.At, out var old) || now - old.at >= LiftFor || lift > old.lift)) lifts[c.At] = (lift, now);
        }

        private Dictionary<string, float> Lifts(long now)
        {
            foreach (string n in lifts.Where(kv => now - kv.Value.at >= LiftFor).Select(kv => kv.Key).ToList()) lifts.Remove(n);
            return lifts.Count == 0 ? null : lifts.ToDictionary(kv => kv.Key, kv => kv.Value.lift);
        }

        // 被虫草拽着走失败的照记，免得反复选同一条
        private bool? Steady(string at)
        {
            if (rest != null && rest.IsCompleted && restAt == at && restIn == graph)
            {
                bool ok = rest.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && rest.Result;
                rest = null;
                return ok;
            }
            if (rest == null || rest.IsCompleted)
            {
                NavPhys st = s; var est = h; var goal = Goal; var g = graph;
                (restAt, restIn) = (at, g);
                rest = NavThreads.Run(() => Rests(g, at, st, est, goal));
            }
            return null;
        }

        private void Set(HashSet<string> asked)
        {
            Asked = asked;
            bool Climb(string n) => "PKC".IndexOf(n[0]) >= 0;
            var same = Stay ? asked.Where(Climb).SelectMany(n => "PKC".Select(m => NavPose.Name(m, NavPose.Tile(n)))).Where(m => !asked.Contains(m)).Distinct().ToList() : null;
            Goal = same == null || same.Count == 0 ? asked : new HashSet<string>(asked.Concat(same));
        }

        private string Unsteady(string at)
        {
            Vector2 ph, pf;
            if (landed != null && landed.To == at) { ph = landed.P.End.c0.pos; pf = landed.P.End.c1.pos; } else (ph, pf) = graph.Rest(at);
            return $" 停不住@{at}(头偏{(s.c0.pos - ph).magnitude:0.0} 脚偏{(s.c1.pos - pf).magnitude:0.0} 速{s.c0.vel.magnitude:0.0}/{s.c1.vel.magnitude:0.0}"
                + $" 拿{me?.grasps[0]?.grabbed?.GetType().Name ?? "-"} 背{(me?.slugOnBack?.HasASlug == true ? "崽" : "-")} 身体{me?.bodyMode}/{me?.animation} 实际节点{s.Key()})";
        }

        private bool Check(long now, float slack)
        {
            if (mine == null || traffic.Version == seen) return false;
            seen = traffic.Version;
            var hits = new List<NavTraffic.Body>();
            float c = View(now).Of(mine, hits);
            if (c <= planCost + slack) { planCost = Mathf.Min(planCost, c); return false; }
            planCost = c;
            refusing = hits.Where(b => b.asks != null && b.asks.Contains(this)).ToList();
            return true;
        }

        private bool Take(Choice c, long now, Player p, out Player.InputPackage first)
        {
            first = default;
            c.Off = Mathf.Sqrt(Mathf.Max((s.c0.pos - c.From.c0.pos).sqrMagnitude, (s.c1.pos - c.From.c1.pos).sqrMagnitude));
            NavPhys real = Real();
            foreach (Cand k in c.Cands)
            {
                NavEdge x = k.again(real);
                if (x == null || x.To != k.e.To) { c.Landed++; continue; }
                NavWorms.Bind(x, cat);
                first = Commit(k, x, now, p);
                return true;
            }
            return false;
        }

        private NavPhys Real() { NavPhys q = s; q.bodies = NavBodies.Of(me) is NavBodies b ? b.Push : (NavPhys.BodyPush)null; q.bodyT = 0; return q; }

        private void Lose() { Arrived = false; redo = false; Drop(); Leave(); }

        // 换目标不作废在算的：旧首边多半仍合理，落地时照样核验
        internal void Aim(HashSet<string> goal, bool stay, string key, long now)
        {
            if (key != this.key) { this.key = key; Unreachable = false; since = now; unsteady = null; }
            Stay = stay; Set(goal); Arrived &= At != null && Goal.Contains(At); lifts.Clear();
            Relearn();
        }

        private void Stand(long now)
        {
            var b = traffic.Stand(this, me, now, s.c0.pos, s.c1.pos, s.c0.rad, s.c1.rad, Rank, key, Bump(graph, At), NavTraffic.Yield(graph, At), refused);
            if (b != mine) { mine = b; planCost = float.MaxValue; seen = -1; }
        }

        private void Register(long t0, NavEdge first, Cand k, bool standing)
        {
            mine = traffic.Walk(this, me, t0, first, k?.route, k?.asks, s.c0.rad, s.c1.rad, Rank, key, standing, Bump(graph, At), NavTraffic.Yield(graph, At), refused);
            planCost = float.MaxValue; seen = -1;
        }

        internal static bool Caught(Player p) => Peril.Grass(p) > 0f || p.grabbedBy.Exists(g => g.grabber is PoleMimic || g.grabber is TentaclePlant);

        // 被抓着时不走图：按各格走到 0 份落脚格的代价，每几拍推演各组按键，挑最好的按住
        private Player.InputPackage? Steer(long now)
        {
            Room room = cat.Room; IntVector2 h = NavPhys.T(me.bodyChunks[1].pos);
            steerSeen = now;
            if (noGain && now - steerAt < SteerEvery) { steered = -1; return null; }
            noGain = false;
            if (steerKey == null || now - steerAt >= SteerEvery)
            {
                steerAt = now; steerKey = null;
                float[] cost = Out(room, h, out steerDbg);
                if (cost == null) { steered = -1; return null; }
                int hgt = room.TileHeight;
                float At(Vector2 v)
                {
                    IntVector2 t = NavPhys.T(v);
                    if (t.x < 0 || t.x >= room.TileWidth) return float.MaxValue;
                    for (int y = Math.Min(t.y, hgt - 1); y >= 0 && !room.GetTile(t.x, y).Solid; y--) if (Foothold(room, t.x, y)) return cost[t.x * hgt + y];
                    return float.MaxValue;
                }
                float best = float.MaxValue; string how = "推演"; var all = new System.Text.StringBuilder();
                if (!s.Lost)
                    for (int j = 0; j < 2; j++) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        NavPhys q = Real().Fork(); string to = "";
                        for (int k = 0; k < Look && !q.Lost; k++) { q.Tick(dx, dy, j == 1 && k < 2); if (k % 5 == 4) to += $"{NavPhys.T(q.c1.pos).x};{NavPhys.T(q.c1.pos).y} "; }
                        float c = q.Lost ? float.MaxValue : At(q.c1.pos);
                        all.Append($" {dx};{dy}{(j == 1 ? "跳" : "")}>{NavPhys.T(q.c1.pos).x};{NavPhys.T(q.c1.pos).y}:{(c == float.MaxValue ? "失" : c.ToString("0"))}");
                        if (c < best) { best = c; steerKey = (dx, dy, j == 1); steerTo = to; }
                    }
                if (steerKey == null)
                {
                    how = "按格";
                    foreach (IntVector2 o in Custom.eightDirections)
                    {
                        float c = At(me.bodyChunks[1].pos + o.ToVector2() * 20f);
                        if (c < best) { best = c; steerKey = (o.x, o.y, o.y > 0); }
                    }
                }
                if (steerKey == null) { steerDbg = "无路可试 " + steerDbg; steered = -1; return null; }
                float here = At(me.bodyChunks[1].pos);
                if (how == "推演" && best >= here) { steerDbg = $" 推演无改善(末格{best:0}/现{here:0}) 照图走 {steerDbg}"; steerKey = null; noGain = true; steered = -1; return null; }
                steerDbg = $" 往外走 {how} 按{steerKey.Value.x},{steerKey.Value.y}{(steerKey.Value.j ? "跳" : "")} 末格代价{best:0}/现{At(me.bodyChunks[1].pos):0} 推演脚每5拍[{steerTo}] 各键[{all}] {steerDbg}";
            }
            var (x, y, jmp) = steerKey.Value;
            steered = now;
            return new Player.InputPackage { x = x, y = y, jmp = jmp && now - steerAt < 2 };
        }
        private (int x, int y, bool j)? steerKey; private long steerAt, steered = -1, steerSeen = -1, nextAt = -1; private string steerDbg; private bool noGain; private string steerTo;
        private const int SteerEvery = 5, Look = 20;

        // 咬着的虫按松口距离（4 倍虫长）另算，出了才算脱身
        private float[] field; private Room fieldRoom; private int fieldV = -1;
        private float[] Out(Room room, IntVector2 from, out string why)
        {
            int w = room.TileWidth, hgt = room.TileHeight; why = "出界";
            if (from.x < 0 || from.y < 0 || from.x >= w || from.y >= hgt) return null;
            var plants = NavWorms.PlantsOf(room); float tick = CatHunt.W("clutchTick");
            if (field == null || fieldRoom != room || fieldV != plants.Version) { field = new float[w * hgt]; for (int i = 0; i < field.Length; i++) field[i] = float.NaN; fieldRoom = room; fieldV = plants.Version; }
            var holds = room.updateList.OfType<WormGrass>().SelectMany(g => g.worms).Where(x => x.attachedChunk?.owner == me).Select(x => (x.basePos, 4f * x.length + Mathf.Max(cat.Rad0, cat.Rad1))).ToList();
            var share = new float[w * hgt];
            for (int x = 0; x < w; x++) for (int y = 0; y < hgt; y++)
            {
                int k = x * hgt + y;
                if (room.GetTile(x, y).Solid) { share[k] = float.NaN; continue; }
                Vector2 m = room.MiddleOfTile(x, y);
                if (float.IsNaN(field[k])) field[k] = NavWorms.Shares(cat, m + new Vector2(0f, 20f), m) + NavWorms.PlantShares(plants, cat, m + new Vector2(0f, 20f), m);
                share[k] = field[k];
                foreach (var (root, r) in holds) if (Custom.DistLess(root, m, r)) share[k]++;
            }
            int s0 = from.x * hgt + from.y;
            why = $"份{share[s0]:0} 咬{holds.Count}";
            if (share[s0] == 0f) { why = "已出范围 " + why; return null; }
            var dist = new float[w * hgt]; var open = new NavPlan.Heap(); var est = Fits() ? h : null; var by = graph.ByTile;
            float Left(int x, int y)
            {
                if (est == null) return 0f;
                float b = float.MaxValue;
                for (int dy = 0; dy <= 1; dy++) if (by.TryGetValue(new IntVector2(x, y + dy), out var ns)) foreach (string n in ns) b = Math.Min(b, est.Of(n));
                return b;
            }
            for (int i = 0; i < dist.Length; i++)
            {
                dist[i] = share[i] == 0f && Foothold(room, i / hgt, i % hgt) ? Left(i / hgt, i % hgt) : float.MaxValue;
                if (dist[i] < float.MaxValue) open.Push((dist[i], 0f, i));
            }
            if (open.Count == 0 && est != null) { est = null; for (int i = 0; i < dist.Length; i++) if (share[i] == 0f && Foothold(room, i / hgt, i % hgt)) { dist[i] = 0f; open.Push((0f, 0f, i)); } }
            while (open.Count > 0)
            {
                var (d, _, v) = open.Pop();
                if (d > dist[v]) continue;
                int x = v / hgt, y = v % hgt;
                foreach (IntVector2 o in Custom.eightDirections)
                {
                    int nx = x + o.x, ny = y + o.y, u = nx * hgt + ny;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= hgt || float.IsNaN(share[u]) || d + Walk * (1f + share[u] * tick) >= dist[u]) continue;
                    dist[u] = d + Walk * (1f + share[u] * tick); open.Push((dist[u], 0f, u));
                }
            }
            if (dist[s0] == float.MaxValue) { why = "无出路 " + why; return null; }
            return dist;
        }

        private const float Walk = 4f;

        private static bool Foothold(Room room, int x, int y)
        {
            var a = room.aimap.getAItile(x, y).acc;
            return a == AItile.Accessibility.Floor || a == AItile.Accessibility.Corridor || a == AItile.Accessibility.Climb;
        }

        private Player.InputPackage Surface()
        {
            string at = graph.Near(s.Key() ?? At);
            if (at == null || !graph.Out.TryGetValue(at, out var outs) || outs.Count == 0) return new Player.InputPackage { y = 1 };
            float drain = graph.Drain;
            var k = outs.OrderBy(o => NavAir.Spend(o, drain, graph.Cat) + graph.Need(o, o.To)).First().P.Keys[0];
            return new Player.InputPackage { x = k.x, y = k.y };
        }

        private void Coast(NavEdge arrive, long now)
        {
            NavPhys q = Real().Fork(); int k = 0;
            for (; k < React; k++)
            {
                NavPhys n = q.Fork(); n.Tick(0, 0, false);
                if (n.Lost || (n.c0.pos - q.c0.pos).sqrMagnitude < 0.0025f && (n.c1.pos - q.c1.pos).sqrMagnitude < 0.0025f) break;
                q = n;
            }
            Plan(q, arrive, now + k);
        }

        private void Plan(NavPhys from, NavEdge came, long then)
        {
            (aheadFrom, aheadCame, aheadAt, hasOrigin) = (from, came, then, true);
            Invalidate();
        }

        private void Submit()
        {
            stop = new System.Threading.CancellationTokenSource(); var tok = stop.Token;
            NavPhys from = aheadFrom; NavEdge came = aheadCame; long then = aheadAt; string at = from.Key();
            var view = View(then); var est = h; var th = Threat; var goal = Goal; bool stay = Stay; var g = graph; var lift = Lifts(then);
            if (!Fits()) { Relearn(); Learn(then); }
            var pd = Fits() ? null : pend;
            aheadThreat = th != null;
            Choice Run(NavPlan.Est e) => tok.IsCancellationRequested || e == null ? null : NavThreads.Wait(() => Timed(() => DecideOn(g, lift, at, from, then, view, e, th, goal, stay, came, stop: tok)));
            next = pd != null ? pd.ContinueWith(t => Run(t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? t.Result : est), NavThreads.Pool)
                : urgent ? NavThreads.First(() => Run(est)) : NavThreads.Run(() => Run(est));
        }

        private void Land()
        {
            if (next == null || !next.IsCompleted) return;
            if (next.IsFaulted && lastNow % 50 == 0) RwTerraria.Core.Log.Error($"PROBE fault at={At} from={aheadFrom.Key()} {next.Exception?.Flatten().InnerExceptions.LastOrDefault()?.ToString().Replace(System.Environment.NewLine, " | ")}");
            if (next.IsFaulted && faults.Add(next.Exception?.Flatten().InnerExceptions.LastOrDefault()?.GetType().Name ?? ""))
                RwTerraria.Core.Log.Warn($"NavWalker: decision failed for {me?.abstractCreature.ID} at {At ?? "不在节点"}: {next.Exception?.Flatten().InnerExceptions.LastOrDefault()}");
            Choice c = next.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? next.Result : null; next = null;
            if (c == null || c.Graph != graph) return;
            ready = c;
            if (drive != null && c.Cands.Count > 0)
            {
                Cand k = c.Cands[0];
                mine = traffic.Walk(this, me, driveAt, drive.Edge, new[] { k.e }.Concat(k.route ?? new List<NavEdge>()), k.asks, s.c0.rad, s.c1.rad, Rank, key, stayed, Bump(graph, At), NavTraffic.Yield(graph, At), refused);
                planCost = float.MaxValue; seen = -1;
            }
        }

        private Player.InputPackage Commit(Cand k, NavEdge x, long now, Player p)
        {
            waitFrom = -1;
            landed = k.cls != null && k.cls.To == x.To ? k.cls : graph.Match(x);
            stayed = Idle(x) && x.To == At;
            refused = stayed ? refusing != null ? refusing.ToDictionary(b => b.who, b => (b.rank.band, b.key, now)) : refused : null;
            refusing = null; redo = false;
            drive = new NavDrive(x, p); driveAt = now;
            Register(now, x, k, stayed);
            Plan(x.P.End, landed, now + x.Ticks);
            drive.Next(out Player.InputPackage first);
            return first;
        }

        private static NavEdge Press(string at, NavPhys st, (int x, int y, bool j)[] keys)
        {
            NavPhys q = st.Fork(); var head = new List<Vector2>(); var foot = new List<Vector2>();
            foreach (var k in keys)
            {
                q.Tick(k.x, k.y, k.j); head.Add(q.c0.pos); foot.Add(q.c1.pos);
                if (q.Lost) return null;
            }
            string to = q.Key();
            return to == null ? null : NavEdge.Of(at ?? to, to, null, null, keys, st, q, keys.Length, head.ToArray(), foot.ToArray());
        }

        private static NavEdge Keys(NavEdge e, NavPhys q) => Press(e.From, q, e.P.Keys);

        private static NavEdge Again(int kind, NavEdge e, NavPhys q, Dictionary<int, NavGen.Pose> poses, string at) =>
            kind == 0 ? (e.Move == null ? Keys(e, q) : NavGen.Replay(e, q))
            : kind == 1 ? NavGen.Replay(e, q) ?? Settled(e, q) ?? (e.Move != null && !e.Move.Swim ? NavGen.Aligned(e, q, poses) : null)
            : kind == 2 ? NavGen.Aligned(e, q, poses)
            : NavGen.Wait(at, q, Pause);

        // 起步那拍还按着上一条边的键，要新按下的键按不出来：先松一拍再照图按
        private static NavEdge Settled(NavEdge e, NavPhys from)
        {
            if (from.in0 == e.P.Start.in0) return null;
            NavPhys q = from.Fork(); q.Tick(0, 0, false);
            if (q.Lost || !(NavGen.Replay(e, q) is NavEdge y)) return null;
            return NavEdge.Of(e.From, y.To, e.Move, y.Kick, NavGen.Join(new[] { (0, 0, false) }, y.P.Keys), from, y.P.End, y.Ticks + 1,
                NavGen.Join(new[] { q.c0.pos }, y.P.Head), NavGen.Join(new[] { q.c1.pos }, y.P.Foot));
        }

        // 水面、深水节点按水位起名只比横坐标；藤上按静止的藤起名，身体可能摆开几格
        private static bool Real(string at, in NavPhys st)
        {
            IntVector2 t = NavPose.Tile(at), c = NavPhys.T(NavPose.HeadNamed(at[0]) ? st.c0.pos : st.c1.pos);
            return c.x == t.x && (at[0] == 'W' || at[0] == 'D' || c.y == t.y);
        }

        private static bool Rests(NavGraph graph, string at, NavPhys st, NavPlan.Est est, HashSet<string> goal) => at != null && goal.Contains(at) && Real(at, st) && NavGen.Wait(at, st, Still) is NavEdge w && (goal.Contains(w.To) || graph.Wet(at) && est != null && est.Of(w.To) <= Still)
            && Leaves(graph, w);
        private static bool Leaves(NavGraph g, NavEdge w)
        {
            var tries = g.Tries(w.To);
            return tries.Length > 0 ? tries.Any(e => NavGen.Replay(e, w.P.End) is NavEdge r && g.Out.ContainsKey(r.To)) : NavGen.Moves(w.To, _ => w.P.End, false, true).Any(r => g.Out.ContainsKey(r.To));
        }
        private const int Still = 40;

        private static bool Idle(NavEdge e) => e.Move == null && e.P.Keys[0] == (0, 0, false) && e.To == e.From;

        private sealed class Node
        {
            internal string at; internal long t; internal float g, f; internal int parent, root, kind;
            internal (float risk, float over, float worm) part;
            internal int waited;
            internal NavEdge e, cls, src; internal NavAir a; internal (float worst, float now) w;
            internal Lazy<NavEdge> real; internal bool queued;
            internal Dictionary<int, NavGen.Pose> poses;
            internal bool unknown;
            internal HashSet<object> asks;
            internal float[] caught;
        }

        private Choice DecideOn(NavGraph graph, Dictionary<string, float> lift, string at, NavPhys st, long t0, NavTraffic.View view, NavPlan.Est est, NavThreat threat, HashSet<string> goal, bool stay, NavEdge came = null, bool gasp = false, bool blind = false, bool stand = false, System.Threading.CancellationToken stop = default)
        {
            float drain = graph.Drain;
            float H(NavEdge e, string n, NavAir a) { if (gasp) return graph.Need(e, n); float r = est.Of(e, n, a.Left(drain)); return r < float.MaxValue && lift != null && n != null && lift.TryGetValue(n, out float l) ? r + l : r; }
            bool Dives(NavAir before, string from, string to) => !gasp && graph.Wet(to) && (from == null || !graph.Wet(from)) && before.air < NavAir.Full;
            bool Breathes(NavAir a, NavEdge cls, string n) => gasp || graph.Need(cls, n) * NavAir.Slack + NavAir.Surface <= a.Left(drain);
            float Cost(NavAir from, NavAir to, float ticks) { float spent = Mathf.Max(0f, from.air - to.air) / drain; return gasp ? spent : Mathf.Max(ticks, spent); }
            NavEdge Stood(NavEdge cls, string n) => n != null && graph.Out.ContainsKey(n) ? null : cls;
            NavEdge cls0 = stand ? null : came != null && came.To == at ? came : graph.Match(st, at);
            var c = new Choice { Threat = threat != null, Graph = graph, From = st, At = at, Stand = stand, Rest0 = gasp ? 0f : est.Of(cls0, at, NavAir.Of(st, NavAir.Drown).Left(drain)) };
            var nodes = new List<Node> { new Node { at = at, t = t0, parent = -1, cls = cls0, a = NavAir.Of(st, gasp ? 0f : NavAir.Drown) } };
            var open = new SortedSet<(float f, float back, int id)>();
            var closed = new HashSet<(object, long, int)>();
            var bestOf = new Dictionary<int, (float f, int id)>();
            var scratch = new HashSet<object>();
            // 再往后按此刻速度平移的位置已经不准
            NavPhys End(Node u) { if (u.e == null) return st; NavPhys q = u.e.P.End; q.bodies = null; return q; }
            void Offer(int from, NavEdge e, int kind)
            {
                Node u = nodes[from];
                float rest = kind == 3 ? H(Stood(u.cls, u.at), u.at, u.a) : H(kind == 0 ? graph.Match(e) : e, e.To, u.a);
                if (rest == float.MaxValue && !blind) { if (from == 0 && e != null) c.Skip(e, "估计到不了"); return; }
                int ticks = kind == 3 ? (stay && goal.Contains(u.at) ? 0 : Pause) : e.Ticks;
                var v = new Node { at = u.at, t = u.t, g = u.g + ticks, f = Mathf.Max(u.f, u.g + ticks + (rest == float.MaxValue ? 0f : rest)), parent = from, kind = kind, src = kind == 1 || kind == 2 ? e : null };
                v.real = new Lazy<NavEdge>(() =>
                {
                    if (stop.IsCancellationRequested) return null;
                    NavPhys from0 = End(u);
                    bool root = from == 0;
                    NavEdge x = kind == 0 ? e : Again(kind, e, from0, u.poses ?? (u.poses = new Dictionary<int, NavGen.Pose>()), u.at);
                    if (x == null) { if (kind != 3) { System.Threading.Interlocked.Increment(ref root ? ref c.MissRoot : ref c.MissDeep); if (root) c.Note(e, kind, from0, graph.Out.TryGetValue(e.From, out var outs0) && outs0.Contains(e), u.cls); } return null; }
                    NavWorms.Bind(x, cat);
                    return x;
                });
                nodes.Add(v);
                open.Add((v.f, -v.g, nodes.Count - 1));
            }
            void Expand(int id)
            {
                Node u = nodes[id];
                var tries = u.at == null ? new NavEdge[0] : graph.Tries(u.at);
                if (tries.Length == 0) foreach (NavEdge e in NavGen.Moves(u.at, _ => End(u), false, true)) Offer(id, e, 0);
                // 接续版的键按带速起跳算，停下对位后再按就对不上
                var still = u.at != null && graph.Out.TryGetValue(u.at, out var outs) ? outs : null;
                foreach (NavEdge e in tries) { if (e.Broke > graph.Version) continue; Offer(id, e, 1); if (e.Move != null && !e.Move.Swim && e.Move.Npc == null && still != null && still.Contains(e)) Offer(id, e, 2); }
                if (u.at != null) Offer(id, null, 3);
            }
            int Realize(int id)
            {
                int k = 0;
                foreach (var (_, _, j) in open) { if (k++ >= Lookahead) break; Node w = nodes[j]; var l = w.real; if (l != null && !w.queued) { w.queued = true; NavThreads.Run(() => l.Value); } }
                Node v = nodes[id], u = nodes[v.parent];
                NavEdge x = v.real.Value; v.real = null;
                if (v.parent == 0 && v.kind == 1 && !(graph.Out.TryGetValue(at, out var so) && so.Contains(v.src))) { if (x == null) c.ContBad++; else c.ContOk++; }
                if (x == null) return -1;
                var a = NavAir.Of(x.P.End, u.a.floor);
                NavEdge cls = Idle(x) ? Stood(u.cls, x.To) : v.src != null && v.src.To == x.To ? v.src : graph.Match(x);
                if (!Breathes(a, cls, x.To) || Dives(u.a, u.at, x.To)) { if (v.parent == 0) c.Skip(x, "气不够或下潜"); return -1; }
                var asks = scratch; asks.Clear();
                float edge = view.Of(x.P.Head, x.P.Foot, x.P.Head.Length, u.t + 1, Loss(graph, x), asks, x.Move != null && !x.Move.Swim), over = edge;
                if (float.IsPositiveInfinity(edge)) { if (v.parent == 0) c.Skip(x, "撞站着的猫"); return -1; }
                long land = u.t + x.Ticks;
                if (stay && goal.Contains(x.To)) over += view.Of(new[] { x.P.End.c0.pos }, new[] { x.P.End.c1.pos }, (int)Math.Max(0, t0 + Window - land), land, Bump(graph, x.To), asks);
                (float worst, float now) dose = NavWorms.Dose(u.w, x, cat);
                var (risk, caught) = NavThreat.Cost(threat, x, u.t, u.caught);
                float worm = NavWorms.Price(dose.worst) - NavWorms.Price(u.w.worst);
                v.part = (u.part.risk + risk, u.part.over + over, u.part.worm + worm);
                float g = u.g + (Idle(x) && stay && goal.Contains(x.From) ? 0f : Cost(u.a, a, x.Ticks)) + worm + risk + over, rest = H(cls, x.To, a);
                if (rest < float.MaxValue) rest += NavThreat.After(threat, graph, x.To, land, caught);
                if (rest == float.MaxValue && !blind) { if (v.parent == 0) c.Skip(x, "终点估计到不了"); return -1; }
                v.unknown = rest == float.MaxValue;
                if (v.unknown) rest = 0f;
                if (v.parent == 0 && !Idle(x) && !v.unknown && g + rest < c.Any) c.Any = g + rest;
                (v.at, v.t, v.g, v.f, v.e, v.cls, v.a, v.w, v.waited, v.caught) = (x.To, land, g, Mathf.Max(u.f, g + rest), x, cls, a, dose, u.waited + (Idle(x) ? x.Ticks : 0), caught);
                v.root = v.parent == 0 ? id : u.root;
                if (asks.Count == 0) v.asks = u.asks; else { v.asks = new HashSet<object>(asks); if (u.asks != null) v.asks.UnionWith(u.asks); }
                if (!v.unknown && (!bestOf.TryGetValue(v.root, out var b) || v.f < b.f)) bestOf[v.root] = (v.f, id);
                open.Add((v.f, -v.g, id));
                return id;
            }
            float h0 = H(cls0, at, nodes[0].a);
            open.Add((blind && h0 == float.MaxValue ? 0f : h0, 0f, 0));
            int done = -1, bestId = -1; float bestF = float.MaxValue;
            for (int n = 0; open.Count > 0 && n < Budget && nodes.Count < Cands;)
            {
                if (stop.IsCancellationRequested) return null;
                var (f, _, id) = open.Min; open.Remove(open.Min);
                Node u = nodes[id];
                if (u.real != null) { Realize(id); n++; continue; }
                if (u.unknown) { if (u.t - t0 < Horizon && closed.Add(((object)u.cls ?? u.at, u.t, u.a.Bucket))) Expand(id); continue; }
                if (id > 0)
                {
                    if (f < bestF) { bestF = f; bestId = id; }
                    if (gasp ? !u.a.under && !graph.Wet(u.at) : Rests(graph, u.at, End(u), est, goal)) { done = id; break; }
                    if (gasp ? u.t - t0 >= Horizon : u.t - t0 - u.waited >= Horizon) { done = id; break; }
                    if (u.t - t0 >= Horizon && u.t - t0 == u.waited) continue;
                    if (!closed.Add(((object)u.cls ?? u.at, u.t, u.a.Bucket))) continue;
                }
                Expand(id);
            }
            foreach (var (f, _, id) in open.ToList()) if (nodes[id].parent == 0 && nodes[id].real != null && f < c.Any) Realize(id);
            if (!stand && !gasp && cls0 != null && graph.Out.ContainsKey(at) && c.ContBad > 0 && c.ContOk == 0) return DecideOn(graph, lift, at, st, t0, view, est, threat, goal, stay, came, gasp, blind, true, stop);
            int k0 = done >= 0 ? done : bestId, r0 = k0 > 0 ? nodes[k0].root : -1;
            if (r0 > 0) bestOf[r0] = (float.MinValue, k0);
            foreach (var kv in bestOf.OrderBy(kv => kv.Value.f))
            {
                if (c.Cands.Count >= Picks || stop.IsCancellationRequested) break;
                Node n = nodes[kv.Key]; NavEdge e = n.e, src = n.src; string from = at; int kind = n.kind, end = kv.Value.id;
                var pick = new Cand { e = e, src = src, cls = n.cls, f = nodes[end].f, g = nodes[end].g, part = nodes[end].part, asks = nodes[end].asks, route = new List<NavEdge>(),
                    again = q => Again(kind, kind == 0 ? e : src, q, new Dictionary<int, NavGen.Pose>(), from) };
                for (int j = end; j > kv.Key; j = nodes[j].parent) pick.route.Insert(0, nodes[j].e);
                if (Idle(e)) { if (kv.Key == r0) c.Cands.Add(pick); }
                else c.Cands.Add(pick);
            }
            if (!gasp && !blind && !st.submerged && c.Any == float.MaxValue) return DecideOn(graph, lift, at, st, t0, view, est, threat, goal, stay, came, false, true, stand, stop);
            return c.Cands.Count == 0 && !gasp && st.submerged ? DecideOn(graph, lift, at, st, t0, view, est, threat, goal, stay, came, true, false, stand, stop) : c;
        }
    }
}
