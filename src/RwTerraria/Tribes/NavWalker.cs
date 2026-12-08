using System;
using System.Collections.Generic;
using System.Linq;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    internal static partial class CatNav
    {
        // 导航执行：每拍从实际位置取到目标最便宜的出边并出键，跳跃按键与模板录制时一致；一条边耗时过久就临时加价换路
        internal sealed partial class NavWalker
        {
            private NavGraph g; private Room room; private HashSet<IntVector2> goal;
            private double[] left; private float[] need, extra;
            internal Edge Cur;
            internal int Fails; internal string Failed, why;
            private IntVector2? last; private int arrived;
            private Edge jump, charging, runup, lean; private bool placed, flown; private int jumpT = -1, jumpDir, jumpX, bestT, enterT, charge, still, settle, leanT; private double bestLeft; private HashSet<IntVector2> fieldGoal; private IntVector2? enter; private Vector2 anchor;

            internal void To(NavGraph graph, Room r, HashSet<IntVector2> target)
            {
                g = graph; room = r; goal = target; extra = new float[g.EFrom.Length]; Cur = null; jump = null; charging = null; runup = null; lean = null; jumpT = -1; enter = null; Fails = 0; Failed = why = null; still = 0; settle = 0; Field();
            }

            private void Fail(Edge e)
            {
                if (e == null || Jammed(e)) return;
                if (runup == e) runup = null;
                Fails++; why = $"{e.Kind}@{T(e.From).x},{T(e.From).y}->{T(e.To).x},{T(e.To).y}";
                IntVector2 a = T(e.From), b = T(e.To);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (g.Out.TryGetValue(N(a.x + dx, a.y + dy, S(e.From)), out var l))
                            foreach (Edge x in l)
                                if (x.Kind == e.Kind && S(x.To) == S(e.To) && Near(T(x.To), b)) extra[x.Id] = extra[x.Id] > 0f ? float.PositiveInfinity : 300f;
                if (Cur == e) Cur = null;
                Field(); bestLeft = double.PositiveInfinity;
            }

            private static IntVector2 Next(Edge e) => e.Kind == "ShortCut" || e.Kind == "NPC管" ? e.Door : T(e.To);

            private Edge Nearby(Player p)
            {
                IntVector2 f = room.GetTilePosition(p.bodyChunks[1].pos); IntVector2? best = null;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int s = 0; s < States; s++)
                        {
                            IntVector2 c = N(f.x + dx, f.y + dy, s);
                            if (g.Out.ContainsKey(c) && (best == null || Left(c) < Left(best.Value))) best = c;
                        }
                return best is IntVector2 b ? Best(b) : null;
            }

            internal double Left(IntVector2 n) => left != null && g.Id.TryGetValue(n, out int i) ? left[i] : double.PositiveInfinity;
            internal double FreeLeft(IntVector2 n) => fleft != null && g.Id.TryGetValue(n, out int i) ? fleft[i] : double.PositiveInfinity;
            private float Need(IntVector2 n) => g.Id.TryGetValue(n, out int i) ? need[Budgets * i] : 0f;

            private float FreeCost(Edge e) => Free(g, extra, view, Haz, e);
            private static float Free(NavGraph g, float[] extra, OccView view, float[] haz, Edge e) => e.Ticks + WormWeight * e.Danger + e.Pen + extra[e.Id] + (view == null ? 0f : view.Of(g, e)) + (haz == null ? 0f : NavWorms.Lethal * haz[e.Id]);
            private float Cost(Edge e) => FreeCost(e) + Lane(e);

            // fleft/fneed 是不受约束的场；left/need 是走路用的，受排在前面的猫约束
            private double[] fleft; private float[] fneed;
            // 受约束的场在后台算，这里只算不受约束的
            private void Field()
            {
                (fleft, fneed) = Solve(g, goal, FreeCost);
                if (up.Count == 0 && waitAt == null || waitAt == null && fieldGoal != goal) Walking(fleft, fneed, goal);
                if (up.Count > 0 || waitAt != null) relane = true;
            }

            private void Walking(double[] l, float[] nd, HashSet<IntVector2> tgt)
            {
                (left, need) = (l, nd);
                bestLeft = tgt == fieldGoal && !double.IsPositiveInfinity(bestLeft) && (Now ?? At) is IntVector2 c ? Left(c) : double.PositiveInfinity; fieldGoal = tgt;
            }

            private static (double[], float[]) Solve(NavGraph g, HashSet<IntVector2> to, Func<Edge, float> cost)
            {
                int n = g.Pos.Length; var l = new double[n]; var nd0 = new float[Budgets * n]; var held = new float[Budgets];
                for (int v = 0; v < n; v++) l[v] = double.PositiveInfinity;
                var open = new Heap();
                foreach (IntVector2 t in to) if (g.Id.TryGetValue(t, out int s0)) { l[s0] = 0; for (int i = 0; i < Budgets; i++) nd0[Budgets * s0 + i] = g.Exit(t, i); open.Push(0, s0); }
                while (open.Pop(out double d, out int u))
                {
                    if (l[u] < d) continue;
                    for (int k = g.InAt[u]; k < g.InAt[u + 1]; k++)
                    {
                        Edge e = g.InE[k]; int v = g.EFrom[e.Id];
                        double nd = d + cost(e);
                        if (l[v] <= nd) continue;
                        bool fits = true;
                        for (int i = 0; i < Budgets && fits; i++) { held[i] = Hold(g, e, i, nd0[Budgets * u + i]); fits = held[i] <= Cap(g, i); }
                        if (!fits) continue;
                        l[v] = nd; for (int i = 0; i < Budgets; i++) nd0[Budgets * v + i] = held[i];
                        open.Push(nd, v);
                    }
                }
                return (l, nd0);
            }

            private Edge FreeBest(IntVector2 n)
            {
                Edge best = null; double b = double.PositiveInfinity;
                if (g.Out.TryGetValue(n, out var l)) foreach (Edge e in l) { double c = FreeCost(e) + FreeLeft(e.To); if (c < b) { b = c; best = e; } }
                return best;
            }

            internal Edge Best(IntVector2 n, float air = float.PositiveInfinity)
            {
                Edge best = null; double b = double.PositiveInfinity;
                if (g.Out.TryGetValue(n, out var l))
                    foreach (Edge e in l)
                    {
                        if (Over(e)) continue;
                        double c = Cost(e) + Left(e.To);
                        if (Under(g, n) && Hold(g, e, 0, Need(e.To)) > air) c = 1e12 + e.Ticks + g.ToAir(e.To);
                        if (c < b) { b = c; best = e; }
                    }
                return best;
            }

            // 上一拍实际生效的按键：调用时 input[0] 已是 AI 这一拍的键
            private Player.InputPackage pressed;
            internal void Tick(Player p, IntVector2? here, Ctl ctl, int t)
            {
                pressed = p.input[1];
                var bm = p.bodyMode; var an = p.animation;
                bool air = bm == Player.BodyModeIndex.Default && an != Player.AnimationIndex.VineGrab;
                if (bm == Player.BodyModeIndex.Stunned || bm == Player.BodyModeIndex.Dead) return;
                if (settle > 0) { settle--; return; }
                if ((p.mainBodyChunk.pos - anchor).sqrMagnitude > 900f || an == Player.AnimationIndex.CorridorTurn) { anchor = p.mainBodyChunk.pos; still = 0; }
                else if (++still > 40) { Fail(jump ?? Cur); jump = charging = runup = Cur = null; jumpT = -1; enter = null; still = 0; settle = 5; return; }
                if (lean != null && an != Player.AnimationIndex.BeamTip)
                {
                    if (bm == Player.BodyModeIndex.Default)
                    {
                        ctl.In.x = lean.Dir; still = 0;
                        if (++leanT < 3) return;
                        jump = lean; jumpT = 0; jumpDir = lean.Dir; jumpX = T(lean.From).x; ctl.In.jmp = true; lean = charging = null;
                        return;
                    }
                    lean = null;
                }
                if (jumpT >= 0)
                {
                    jumpT++;
                    bool slide = bm == Player.BodyModeIndex.WallClimb && p.bodyChunks[1].contactPoint.y >= 0 && p.bodyChunks[0].vel.y > 0f;
                    bool climb = jump?.T != null && jump.Kind.EndsWith("扒沿") && here != jump.To && (slide || an == Player.AnimationIndex.LedgeGrab || an == Player.AnimationIndex.LedgeCrawl || bm == Player.BodyModeIndex.Crawl);
                    bool fly = air || climb || slide && jump == null || jump?.T != null && ( jump.T.Kind == "冲" && bm == Player.BodyModeIndex.CorridorClimb && jumpT < 60 || jump.T.Kind == "水" && bm == Player.BodyModeIndex.Swimming && jumpT < 12);
                    ctl.In.x = jumpDir;
                    // 扒沿边过了切换拍就一直朝目标墙按；地面起跳的要等离地，否则会取消翻跳滑步
                    bool grab = jump?.T != null && jump.Kind.EndsWith("扒沿") && jumpT > jump.T.Sw && (air || climb || !(jump.T.Kind == "站" || jump.T.Run || jump.T.Charge || jump.T.Flip || jump.T.WalkOff));
                    if (grab) ctl.In.x = Math.Sign(room.MiddleOfTile(T(jump.To)).x - p.bodyChunks[1].pos.x);
                    else if (jump?.T != null && jumpT > Math.Max(1, jump.T.Sw) && air)
                    {
                        float d = jump.Aim - (p.bodyChunks[1].pos.x + p.bodyChunks[1].vel.x * 6f);
                        int hx = room.GetTilePosition(p.bodyChunks[0].pos).x, tx = T(jump.To).x;
                        bool wallTo = S(jump.To) == Q, ledge = jump.Kind.EndsWith("扒沿") || wallTo, ahead = Math.Sign(tx - jumpX) == jumpDir;
                        int ws = wallTo ? (Wall(room, tx - 1, T(jump.To).y) ? -1 : 1) : Math.Sign(room.MiddleOfTile(T(jump.To)).x - p.bodyChunks[1].pos.x);
                        ctl.In.x = ledge && ahead ? (wallTo ? ws : jumpDir) : jump.Kind.EndsWith("抓杆") && S(jump.To) == P ? Math.Sign(tx - hx) : Mathf.Abs(d) > 6f ? Math.Sign(d) : ledge ? ws : 0;
                    }
                    if (jump?.T != null && jump.Kind.EndsWith("钻") && T(jump.To).x == jumpX) ctl.In.x = 0;
                    if (jump?.T == null) ctl.In.y = !grab && Clear(p, jump ?? Cur) ? 1 : 0;
                    else
                    {
                        // 离地后按上会压低空中速度上限、碰到杆藤就抓，所以只在下一拍会抓到目标时按
                        if (jumpT == 1) flown = false;
                        flown |= air && (jump.T.Kind != "水" || jumpT > 2);
                        ctl.In.y = jump.T.Charge ? (jumpT == 1 ? 1 : 0) : !flown && !(jump.T.Kind == "倾" || jump.T.OnPole || jump.T.Kind == "墙") && Clear(p, jump) ? 1 : 0;   // 杆顶按上会取消起跳
                        if (flown && jump.Kind.EndsWith("抓杆") && Clear(p, jump) && Catches(p, jump)) ctl.In.y = 1;
                    }
                    if (an == Player.AnimationIndex.BeamTip || jump != null && an == Player.AnimationIndex.StandOnBeam) ctl.In.y = 0;
                    if (jump?.T?.Kind == "冲" && bm == Player.BodyModeIndex.CorridorClimb) ctl.In.x = 0;
                    ctl.In.jmp = jump?.T != null ? (jump.T.Kind == "水" ? jumpT == 2 : !jump.T.Charge && jumpT < jump.T.Hold) : jumpT < 10;
                    if (fly || jumpT <= 3) return;
                    if (jump != null && here != jump.To && (here == jump.From || here is IntVector2 hl && Left(hl) >= Left(jump.From))) Fail(jump);
                    jump = null; jumpT = -1; ctl.In = default;
                }
                if (enter != null) { ctl.Enter = enter; still = 0; if (p.inShortcut || enterT > 2 && p.shortcutDelay > 0 || ++enterT > 80) { enter = null; ctl.Enter = null; } return; }
                ctl.Enter = null;
                if (!(here is IntVector2 n))
                {
                    bool held = p.bodyChunks[0].contactPoint.y < 0 || p.bodyChunks[1].contactPoint.y < 0 || p.bodyMode == Player.BodyModeIndex.CorridorClimb;
                    if (Cur == null) Cur = held ? Nearby(p) : At is IntVector2 at ? Best(at) : null;
                    if (Cur == null) return;
                    IntVector2 fb = room.GetTilePosition(p.bodyChunks[1].pos) - T(Cur.From);
                    if (Cur.T == null && held) { Move(p, Cur, ctl); return; }
                    if (Cur.T != null && Cur.T.WalkOff && held && fb.y == 0) { Launch(p, Cur, ctl, t); return; }
                    if (Cur.T != null && Cur.T.WalkOff && air) { jump = Cur; jumpT = 0; jumpDir = Cur.Dir; jumpX = T(Cur.From).x; return; }
                    if (Cur.T != null && fb.x == 0 && (fb.y == 0 || fb.y == 1)) return;
                    IntVector2 to = T(Cur.To);
                    float dxp = room.MiddleOfTile(to).x - p.bodyChunks[1].pos.x;
                    ctl.In.x = Mathf.Abs(dxp) > 6f ? Math.Sign(dxp) : 0;
                    ctl.In.y = (Cur.Kind != "掉" || Cur.Catch) && Clear(p, Cur) ? 1 : 0;
                    if (Cur.Kind == "掉" && to.x == T(Cur.From).x && room.GetTilePosition(p.bodyChunks[1].pos).y >= T(Cur.From).y - 1) ctl.In.y = -1;
                    return;
                }
                if (n != last) { if (Cur != null && runup == null && n != Cur.To && !Near(T(n), T(Cur.From)) && !Near(T(n), T(Cur.To)) && Left(n) >= Left(Cur.From)) Fail(Cur); last = n; arrived = t; }
                if (runup != null && (Math.Abs(T(n).y - T(runup.From).y) > RunUp || Math.Abs(T(n).x - T(runup.From).x) > RunUp + 1)) runup = null;
                float breath = (p.airInLungs - 1f / 3f) * g.Kit.AirFull * (p.lungsExhausted ? 0.5f : 1f);
                Edge e = runup ?? (Cur != null && n != Cur.To && S(n) == S(Cur.From) && Near(T(n), T(Cur.From)) ? Cur : Best(n, breath));
                if (e == null) { if (!goal.Contains(n)) Failed = why ?? "无路"; return; }
                Cur = e;
                if (Gate(n, e, t)) return;
                if (!Under(g, n) && Hold(g, e, 0, Need(e.To)) > breath) { still = 0; bestT = t; return; }
                if (g.Kit.Tire > 0 && e.T != null && S(n) != Q && S(n) != W && (p.aerobicLevel > 0.85f || p.gourmandExhausted && (e.T.Run || e.T.Flip || e.T.Kind == "冲"))) { still = 0; bestT = t; return; }
                double lf = Left(n);
                if (lf < bestLeft - 0.5f) { bestLeft = lf; bestT = t; }
                else if (t - bestT > e.Ticks * 3 + 60) { bestT = t; Fail(e); return; }
                if (e.Kind == "NPC管") { p.NPCTransportationDestination = new WorldCoordinate(room.abstractRoom.index, e.Hole.x, e.Hole.y, -1); if (p.AI != null) p.AI.transportDelay = 80; }
                if (e.Kind == "ShortCut" || e.Kind == "NPC管") { enter = e.Door; enterT = 0; ctl.Enter = enter; return; }
                // 吊在杆底下：上一拍没按上下时按下才松手
                if (p.animation == Player.AnimationIndex.HangUnderVerticalBeam)
                {
                    if (T(e.To).y < T(n).y) ctl.In.y = pressed.y == 0 ? -1 : 0;
                    else { ctl.In.y = 1; ctl.In.jmp = pressed.y != 1 && !pressed.jmp; }
                    return;
                }
                if ((S(n) == H || S(n) == P || S(n) == V) && (e.T != null || e.Kind == "翻梁") && p.bodyChunks[1].vel.magnitude > 4f && t - arrived < 30) { still = 0; return; }
                if (e.T != null && e.Kind.EndsWith("抓杆") && p.noGrabCounter > 0) { still = 0; return; }
                if (e.T != null) { Launch(p, e, ctl, t); return; }
                Move(p, e, ctl);
            }

            private const int PoleWait = 60; private const float PoleTol = 2f, StandTol = 5f;
            private void Launch(Player p, Edge e, Ctl ctl, int t)
            {
                int dir = e.Dir;
                Vector2 feet = p.bodyChunks[1].pos, last = p.bodyChunks[1].lastPos, from = room.MiddleOfTile(T(e.From)), start = Start(room, g, e);
                float vx = p.bodyChunks[1].vel.x * dir;
                int Toward(float a, float b, float at) => (at - a) * (at - b) <= 0f ? 0 : Math.Sign(at - b);
                bool grounded = S(e.From) != G || p.bodyChunks[1].contactPoint.y < 0;
                bool calm = (feet - last).sqrMagnitude <= 0.09f && (p.bodyChunks[0].pos - p.bodyChunks[0].lastPos).sqrMagnitude <= 0.09f;
                if (charging != e) { if (!(charging?.T?.Charge == true && e.T.Charge && charging.From == e.From)) { charge = 0; placed = false; } charging = e; }
                // 头贴着前方墙时起跳那拍不按方向，否则变成蹬墙跳
                IntVector2 ht = room.GetTilePosition(p.bodyChunks[0].pos);
                bool hug = S(e.From) == G && Wall(room, ht.x + dir, ht.y);
                void Go(bool jmp)
                {
                    ctl.In.x = hug ? 0 : dir;
                    if (jmp && pressed.jmp) return;
                    ctl.In.jmp = jmp; jump = e; jumpT = 0; jumpDir = dir; jumpX = T(e.From).x; charging = null; runup = null;
                }
                if (e.T.WalkOff) { ctl.In.x = p.forceFeetToHorizontalBeamTile > 0 && p.animation == Player.AnimationIndex.StandOnBeam ? 0 : dir; return; }
                if (e.T.Kind == "水")
                {
                    if (p.animation != Player.AnimationIndex.SurfaceSwim) { ctl.In.y = 1; return; }
                    Go(true); ctl.In.y = 1; return;
                }
                if (e.T.Kind == "冲")
                {
                    if (p.bodyMode != Player.BodyModeIndex.CorridorClimb) return;
                    if (p.bodyChunks[0].pos.y < p.bodyChunks[1].pos.y) { ctl.In.y = 1; ctl.In.jmp = !pressed.jmp; return; }
                    if (!room.GetTile(room.GetTilePosition(feet) + new IntVector2(0, -1)).Solid) { ctl.In.y = -1; return; }
                    Go(true); ctl.In.x = 0; ctl.In.y = 1; return;
                }
                if (e.T.Kind == "藤")
                {
                    if (p.animation != Player.AnimationIndex.VineGrab) { ctl.In.y = 1; return; }
                    Go(true); ctl.In.y = 1; return;
                }
                if (e.T.Kind == "倾") { if (p.animation != Player.AnimationIndex.BeamTip) return; lean = e; leanT = 0; ctl.In.x = dir; still = 0; return; }
                if (S(e.From) == Q) { if (p.bodyMode != Player.BodyModeIndex.WallClimb && p.animation != Player.AnimationIndex.LedgeGrab) return; Go(true); ctl.In.x = -dir; return; }
                if (e.T.OnPole)
                {
                    if (p.bodyMode != Player.BodyModeIndex.ClimbingOnBeam) { ctl.In.y = 1; return; }
                    still = 0;
                    if (++charge > PoleWait) { Go(true); return; }
                    int side = e.T.Kind == "杆" ? dir : -dir; float sx = from.x + 5f * side, dy = feet.y - start.y;
                    if (p.flipDirection != side || pressed.x == side) ctl.In.x = side;
                    if (dy + 3f * (feet.y - last.y) < -PoleTol) { ctl.In.y = 1; return; }   // 松开上键后还会上蹿约 3 拍
                    if (!calm) return;
                    if (dy > PoleTol) { ctl.In.y = pressed.y != 0 ? 0 : -1; return; }
                    if (p.flipDirection != side || Mathf.Abs(feet.x - sx) > 0.5f || Mathf.Abs(p.bodyChunks[0].pos.x - sx) > 0.5f) return;
                    Go(true); return;
                }
                if (p.animation == Player.AnimationIndex.ClimbOnBeam) { ctl.In.y = pressed.y == -1 ? 0 : -1; return; }
                if (e.T.Charge)
                {
                    runup = e;   // 摆位时身体会离开起跳格，先锁住这条边
                    if (!placed && p.bodyMode != Player.BodyModeIndex.Crawl)
                    {
                        // 身后是一格高的台阶：顶上去会爬上台阶，只退到离它 3px 处
                        IntVector2 bk = T(e.From) - new IntVector2(dir, 0);
                        if (Wall(room, bk.x, bk.y) && !Wall(room, bk.x, bk.y + 1))
                        {
                            float stop = bk.x * 20f + (dir > 0 ? 20f : 0f) + dir * (g.Kit.Rad0 + 3f), over = (feet.x - Mathf.Max(start.x * dir, stop * dir) * dir) * dir;
                            if (over > 10f) { ctl.In.x = -dir; return; }
                            if (over > 1.5f) { if (Mathf.Abs(p.bodyChunks[1].vel.x) < 0.3f && pressed.x != -dir) ctl.In.x = -dir; return; }
                        }
                        else if ((feet.x - start.x) * dir >= 0f && p.bodyChunks[0].contactPoint.x != -dir && p.bodyChunks[1].contactPoint.x != -dir) { ctl.In.x = -dir; return; }
                        if (p.bodyChunks[1].contactPoint.y >= 0 || Mathf.Abs(p.bodyChunks[1].vel.x) > 0.5f) return;
                        placed = true;
                    }
                    // 趴着朝反了先站起来再转身，趴着掉头会甩出台边
                    if (charge == 0 && p.bodyMode == Player.BodyModeIndex.Crawl && (p.bodyChunks[0].pos.x - p.bodyChunks[1].pos.x) * dir < 0f) { StandUp(p, ctl); return; }
                    if (charge == 0 && p.bodyMode != Player.BodyModeIndex.Crawl && p.flipDirection != dir) { ctl.In.x = dir; return; }
                    if (charge == 0 && p.bodyMode != Player.BodyModeIndex.Crawl && Mathf.Abs(p.bodyChunks[1].vel.x) > 0.5f) return;
                    bool down = p.bodyChunks[0].contactPoint.y < 0 && p.bodyChunks[1].contactPoint.y < 0;
                    if (p.bodyMode != Player.BodyModeIndex.Crawl || !down && p.superLaunchJump == 0) { ctl.In.y = p.standing && pressed.y != -1 ? -1 : 0; return; }
                    if (charge == 0 && Toward(last.x, feet.x, start.x) == dir) { ctl.In.x = dir; return; }
                    if (p.superLaunchJump < 20 && ++charge < 60) { ctl.In.jmp = true; still = 0; return; }
                    Go(false); return;
                }
                if (p.bodyMode == Player.BodyModeIndex.Crawl) { StandUp(p, ctl); return; }
                if (e.T.Flip)
                {
                    runup = e;
                    if (!placed)
                    {
                        float off = from.x + dir * RunUp * 20f - feet.x;
                        if (Mathf.Abs(off) > StandTol) { ctl.In.x = Math.Sign(off); return; }
                        still = 0;
                        if (++charge <= PoleWait && (!grounded || !calm)) return;
                        placed = true; charge = 0;
                    }
                    if (charge == 0 && (feet.x - from.x) * dir > 0f) { ctl.In.x = -dir; return; }
                    if (p.slideCounter > 0 && p.slideDirection == -dir) { Go(true); return; }
                    if (++charge > 20) { charging = null; Fail(e); return; }
                    ctl.In.x = dir; return;
                }
                if (e.Kind.EndsWith("钻") && T(e.To).x == T(e.From).x)
                {
                    float off = from.x - p.bodyChunks[0].pos.x;
                    if (Mathf.Abs(off) > 1.5f || Mathf.Abs(p.bodyChunks[1].vel.x) > 0.3f) { ctl.In.x = Mathf.Abs(off) > 1.5f && pressed.x == 0 ? Math.Sign(off) : 0; return; }
                    Go(true); ctl.In.x = 0; return;
                }
                if (e.T.Run)
                {
                    runup = e;
                    float startX = from.x - dir * RunUp * 20f;
                    if (vx < 1f && (feet.x - startX) * dir > 10f) { ctl.In.x = -dir; return; }
                    if (vx < -1f) { ctl.In.x = 0; return; }
                    ctl.In.x = dir;
                    if (grounded && room.GetTilePosition(feet).x == T(e.From).x && (feet.x - start.x) * dir >= 0f && vx > Mathf.Abs(e.T.Vx0) * 0.7f) Go(true);
                    return;
                }
                float gap = start.x - feet.x;
                int mx = Mathf.Abs(gap) > StandTol ? Math.Sign(gap) : 0;
                if (hug && mx == dir) mx = 0;
                if (mx != 0) { ctl.In.x = mx; return; }
                still = 0;
                if (++charge <= PoleWait && (!grounded || !calm)) return;
                Go(true);
            }

            private (int st, IntVector2 node, IClimbableVine vine) Grabbed(Player p, Vector2 last, Vector2 now, float slack)
            {
                if (room.climbableVines != null)
                {
                    int n = Custom.IntClamp((int)(Vector2.Distance(last, now) / 5f), 1, 10);
                    for (int m = 0; m < n; m++)
                        if (room.climbableVines.VineOverlap(Vector2.Lerp(last, now, n > 1 ? m / (float)(n - 1) : 0f), p.mainBodyChunk.rad + slack) is ClimbableVinesSystem.VinePosition vp)
                            return (V, default, vp.vine);
                }
                return PoleGrab(g, room.GetTilePosition(last), room.GetTilePosition(now), null) is var pg && pg != null ? (S(pg.Value.node), pg.Value.node, null) : (-1, default, null);
            }

            // 下一拍或再下一拍会抓到这条边目标所在的同一根杆或藤，抓高抓低一两格都算
            private const float VineSlack = 4f;
            private bool Catches(Player p, Edge e)
            {
                Vector2 v = p.mainBodyChunk.vel - new Vector2(0f, p.gravity), h0 = p.mainBodyChunk.pos, h1 = h0 + v, h2 = h1 + v - new Vector2(0f, p.gravity);
                IntVector2 to = T(e.To);
                bool Same(IntVector2 a, bool up) => (up ? a.x == to.x : a.y == to.y) && Enumerable.Range(up ? Math.Min(a.y, to.y) : Math.Min(a.x, to.x), Math.Abs(up ? a.y - to.y : a.x - to.x) + 1)
                    .All(i => up ? room.GetTile(to.x, i).verticalBeam : room.GetTile(i, to.y).horizontalBeam);
                bool Hit((int st, IntVector2 node, IClimbableVine vine) r) => r.st == V ? S(e.To) == V && g.Vines.TryGetValue(to, out var tv) && tv.vine == r.vine
                    : r.st >= 0 && r.st == S(e.To) && Same(T(r.node), r.st == P);
                var now = Grabbed(p, h0, h1, 0f);
                return now.st >= 0 ? Hit(now) : Grabbed(p, h1, h2, VineSlack) is var soon && soon.st >= 0 && Hit(soon);
            }

            private bool Clear(Player p, Edge e)
            {
                IntVector2 a = T(e.From), h = room.GetTilePosition(p.bodyChunks[0].pos), f = room.GetTilePosition(p.bodyChunks[1].pos);
                if (pressed.y < 1 && !room.GetTile(f).verticalBeam && room.GetTile(f.x, f.y - 1).verticalBeam) return false;
                if (h.x != a.x || !room.GetTile(a).verticalBeam) return true;
                int lo = a.y, hi = a.y;
                while (lo > 0 && room.GetTile(a.x, lo - 1).verticalBeam) lo--;
                while (hi < room.TileHeight - 1 && room.GetTile(a.x, hi + 1).verticalBeam) hi++;
                return h.y > hi || h.y + 1 < lo;
            }

            private void StandUp(Player p, Ctl ctl, int dx = 0)
            {
                if (room.GetTile(room.GetTilePosition(p.bodyChunks[0].pos) + new IntVector2(0, 1)).Solid) { ctl.In.x = dx != 0 ? dx : Math.Sign(p.bodyChunks[1].pos.x - p.bodyChunks[0].pos.x); ctl.In.y = 0; return; }
                ctl.In.y = pressed.y == 1 ? 0 : 1;
                if (ctl.In.y == 1 && p.bodyChunks[1].onSlope != 0) ctl.In.x = 0;
            }

            private void Move(Player p, Edge e, Ctl ctl)
            {
                IntVector2 a = T(e.From), b = T(e.To);
                int dx = Math.Sign(b.x - a.x), dy = Math.Sign(b.y - a.y);
                var bm = p.bodyMode;
                int Tap(int was, int want) => was == want ? 0 : want;
                bool onPole = p.animation == Player.AnimationIndex.ClimbOnBeam;
                switch (bm == Player.BodyModeIndex.CorridorClimb && (e.Kind == "走" || e.Kind == "掉" || e.Kind == "上") ? "钻" : e.Kind)
                {
                    case "走":
                        ctl.In.x = dx;
                        if (Low(room, b) && bm == Player.BodyModeIndex.Stand) ctl.In.y = Tap(pressed.y, -1);
                        else if (!Low(room, a) && !Low(room, b) && bm == Player.BodyModeIndex.Crawl) StandUp(p, ctl, dx);
                        break;
                    case "抓杆": ctl.In.y = 1; if (p.animation == Player.AnimationIndex.VineGrab) ctl.In.jmp = !pressed.jmp; break;
                    case "换梁": ctl.In.x = Tap(pressed.x, p.flipDirection); break;
                    case "翻梁": ctl.In.jmp = !pressed.jmp; break;
                    case "上":
                        ctl.In.x = dx;
                        if (dx != 0 && b.y - a.y == 1 && S(e.From) == G) break;
                        ctl.In.y = Clear(p, e) ? 1 : 0;
                        if (!pressed.jmp) { ctl.In.jmp = true; jump = null; jumpT = 0; jumpDir = dx; jumpX = a.x; }
                        break;
                    case "爬": if (dx != 0) ctl.In.x = Tap(pressed.x, dx); else ctl.In.y = dy; break;
                    case "爬藤":
                        Vector2 d = p.vinePos != null && g.Vines.TryGetValue(b, out var vb) && vb.vine == p.vinePos.vine
                            ? room.climbableVines.VineDir(p.vinePos) * Mathf.Sign(vb.floatPos - p.vinePos.floatPos) * 20f : room.MiddleOfTile(b) - p.bodyChunks[0].pos;
                        ctl.In.x = Mathf.Abs(d.x) > 7.6f ? Math.Sign(d.x) : 0; ctl.In.y = Mathf.Abs(d.y) > 7.6f ? Math.Sign(d.y) : 0; break;
                    case "下杆":
                        if (dx == 0) { if (onPole) { ctl.In.jmp = !pressed.jmp; ctl.In.y = ctl.In.jmp ? -1 : 0; } else ctl.In.y = Tap(pressed.y, -1); break; }
                        if (onPole && p.flipDirection != dx) { ctl.In.x = Tap(pressed.x, dx); break; }
                        ctl.In.jmp = onPole && !pressed.jmp; break;
                    case "钻":
                        BodyChunk lead = dx != 0 && (p.bodyChunks[1].pos.x - p.bodyChunks[0].pos.x) * dx > 0f ? p.bodyChunks[1] : p.bodyChunks[0];
                        IntVector2 lt = room.GetTilePosition(lead.pos);
                        if (dy != 0 && Math.Abs(lead.pos.y - room.MiddleOfTile(b).y) > 6f && (dx == 0 || !Wall(room, lt.x, lt.y + dy))) ctl.In.y = dy;
                        else if (dx != 0) { Edge nx = Best(e.To); int ty = nx == null ? 0 : Math.Sign(Next(nx).y - b.y); if (ty != 0 && Wall(room, b.x + dx, b.y) && lt == b) ctl.In.y = ty; else ctl.In.x = dx; }
                        else { Edge nx = Best(e.To); int tx = nx == null ? 0 : Math.Sign(Next(nx).x - b.x); if (tx != 0 && Wall(room, b.x, b.y + dy)) ctl.In.x = tx; else ctl.In.y = dy; }
                        break;
                    case "游":
                        ctl.In.x = dx; ctl.In.y = dy;
                        if (dy > 0 && p.animation == Player.AnimationIndex.SurfaceSwim) ctl.In.jmp = !pressed.jmp;
                        if (bm == Player.BodyModeIndex.WallClimb) { ctl.In.x = 0; ctl.In.y = -1; }
                        break;
                    case "掉":
                        ctl.In.x = dx;
                        if (dx == 0 && bm == Player.BodyModeIndex.Stand && Mathf.Abs(p.bodyChunks[1].vel.x) > 0.5f) break;
                        if (dx == 0) { ctl.In.y = !onPole && (bm == Player.BodyModeIndex.ClimbingOnBeam || bm == Player.BodyModeIndex.Stand && p.standing) ? Tap(pressed.y, -1) : -1; if (onPole) ctl.In.jmp = !pressed.jmp; }
                        if (p.animation == Player.AnimationIndex.VineGrab) { ctl.In = default; ctl.In.jmp = !pressed.jmp; }
                        break;
                }
            }

        }

        internal static bool Grounded(Player p) =>
            p.bodyMode == Player.BodyModeIndex.Stand || p.bodyMode == Player.BodyModeIndex.Crawl || p.bodyMode == Player.BodyModeIndex.CorridorClimb
            || p.bodyMode == Player.BodyModeIndex.ClimbingOnBeam || p.bodyMode == Player.BodyModeIndex.WallClimb || p.bodyMode == Player.BodyModeIndex.Swimming || p.bodyChunks[1].contactPoint.y < 0;

        internal sealed partial class NavWalker
        {
            internal const int Pause = 8;
            internal static bool Caught(Player p) => Peril.Grass(p) > 0f || p.grabbedBy.Exists(x => x.grabber is PoleMimic || x.grabber is TentaclePlant);

            internal string Key; internal HashSet<IntVector2> Asked; private bool stay; private long aimedAt;
            internal float[] Haz; private float[] hazSeen; private long hazAt = -1000;
            internal bool Arrived; private bool reached;
            internal IntVector2? At, Now;
            internal bool Recovering => settle > 0;
            internal bool Wiggling;
            internal bool Unreachable => (Now ?? At) is IntVector2 a && double.IsPositiveInfinity(FreeLeft(a));
            internal (IntVector2 node, int left)? Landing => jumpT >= 0 && (jump ?? Cur) is Edge j ? (j.To, Math.Max(0, j.Ticks - jumpT)) : ((IntVector2, int)?)null;
            internal IntVector2? NpcTo => Cur?.Kind == "NPC管" ? Cur.Hole : (IntVector2?)null;
            internal string Dbg => $"{(Arrived ? "已到" : Waiting ? "等" : "走")} 剩余{((Now ?? At) is IntVector2 n ? Left(n) : double.PositiveInfinity):0} 边{(Cur == null ? "-" : Cur.Kind + Nm(Cur.To))}{(charging == null ? "" : $" 蓄{charge}")} 失败{Fails}{(Failed == null ? "" : $"({Failed})")} {LaneDbg}";

            internal static NavWalker For(NavGraph g, Room room, HashSet<IntVector2> goal, bool stay, string key, long now)
            {
                var w = new NavWalker { Key = key, Asked = goal, stay = stay, aimedAt = now };
                w.To(g, room, new HashSet<IntVector2>(goal, Cmp));
                return w;
            }

            internal void Aim(HashSet<IntVector2> want, bool stay, string key, long now)
            {
                this.stay = stay;
                if (key != Key) { Key = key; Asked = want; aimedAt = now; Unlane(); To(g, room, new HashSet<IntVector2>(want, Cmp)); reached &= At is IntVector2 at && want.Contains(at); Arrived &= reached; return; }
                if (Asked.SetEquals(want) || now - aimedAt < 20) return;
                Asked = want; aimedAt = now; goal = new HashSet<IntVector2>(want, Cmp); Failed = why = null; Field(); reached &= At is IntVector2 a0 && want.Contains(a0); Arrived &= reached;
            }

            internal void Rebind(NavGraph ng)
            {
                var mapped = new HashSet<IntVector2>(goal.Select(x => ng.Near(x)).Where(x => x != null).Select(x => x.Value), Cmp);
                Unlane(); view = null; viewVer = -1; viewAt = -1000; Haz = hazSeen = null;
                Asked = mapped; At = ng.Near(At); Now = null;
                To(ng, room, mapped);
            }

            internal void Reset()
            {
                Cur = jump = charging = runup = lean = null; enter = null; last = null; still = settle = 0; anchor = default; bestT = 0; jumpT = -1;
            }

            private bool Over(Edge e) { int v = g.ETo[e.Id]; for (int i = 1; i < Budgets; i++) if (Hold(g, e, i, need[Budgets * v + i]) > Cap(g, i)) return true; return false; }

            internal Player.InputPackage Next(Player p, long now)
            {
                int t = (int)now;
                Wiggling = p.grabbedBy.Exists(x => x.grabber is TentaclePlant || x.grabber is PoleMimic);
                if (Wiggling)
                {
                    still = 0; bestT = t; p.enteringShortCut = null;
                    int k = t & 3;
                    return new Player.InputPackage { x = k == 0 ? 1 : k == 2 ? -1 : 0, y = k == 1 ? 1 : k == 3 ? -1 : 0, jmp = k == 0 };
                }
                if (Haz != hazSeen && now - hazAt >= 10) { hazSeen = Haz; hazAt = now; Field(); }
                Now = Here(p, room, g);
                if (Now != null && Now != At) BlockedBy = null;
                if (Now != null) At = Now;
                // 不在图上又一直不动：乱按脱困，回到图上再走
                if (Now == null && p.Consious && p.grabbedBy.Count == 0 && OffGraph(room.GetTilePosition(p.mainBodyChunk.pos)))
                {
                    if (offAt < 0 || (p.mainBodyChunk.pos - offPos).sqrMagnitude > OffMove * OffMove) { offAt = t; offPos = p.mainBodyChunk.pos; }
                    else if (t - offAt >= OffStuck)
                    {
                        still = 0; bestT = t; Arrived = false; p.enteringShortCut = null;
                        if (t % 10 == 0) offX = UnityEngine.Random.value < 0.5f ? -1 : 1;
                        return new Player.InputPackage { x = offX, jmp = (t & 4) == 0 };
                    }
                }
                else offAt = -1;
                Lane(p, now);
                Progress(t);
                var tgt = waitAt ?? goal;
                reached = Grounded(p) && Now is IntVector2 h && tgt.Contains(h) || (stay || waitAt != null) && reached && (Now ?? At) is IntVector2 b && (tgt.Contains(b) || Beside(b, tgt) && !(waitAt != null && Yields(b)));
                Arrived = reached && waitAt == null;
                if (reached) { still = 0; bestT = t; p.enteringShortCut = null; return default; }
                var ctl = new Ctl();
                Tick(p, Now, ctl, t);
                p.enteringShortCut = ctl.Enter;
                return ctl.In;
            }

            private const int OffStuck = 80; private const float OffMove = 20f;
            private int offAt = -1, offX = 1; private Vector2 offPos;
            private bool OffGraph(IntVector2 t) { for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (g.ByTile.ContainsKey(new IntVector2(t.x + dx, t.y + dy))) return false; return true; }

            internal Creature BlockedBy;
            internal bool Blocked => BlockedBy != null;
            private bool Jammed(Edge e)
            {
                BlockedBy = null;
                if (Me == null || e.Cells == null) return false;
                Lanes lanes = Lanes.Of(room);
                Vector2 to = room.MiddleOfTile(T(e.To)); float mine = (Me.mainBodyChunk.pos - to).sqrMagnitude;
                foreach (AbstractCreature ac in room.abstractRoom.creatures)
                {
                    if (!(ac.realizedCreature is Creature c) || c == Me || c.room != room || c.inShortcut || !Lanes.Solid(c) || c.grabbedBy.Count > 0 || c is Player ob && ob.onBack != null) continue;
                    BodyChunk b = Array.Find(c.bodyChunks, x => Array.IndexOf(e.Cells, room.GetTilePosition(x.pos).x * g.H + room.GetTilePosition(x.pos).y) >= 0 && (x.pos - to).sqrMagnitude < mine);
                    if (b == null) continue;
                    bool wait = c is Player q && lanes.Walker(q) is NavWalker o && o.Takes || !lanes.Taken(room.GetTilePosition(b.pos), Me);
                    if (wait) { BlockedBy = c; return true; }
                }
                return false;
            }

            private bool Beside(IntVector2 h, HashSet<IntVector2> tgt)
            {
                if (!g.Stops(h)) return false;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) if (tgt.Contains(N(T(h).x + dx, T(h).y + dy, S(h)))) return true;
                return false;
            }

            // 进展：到目标的不受约束剩余代价创新低；让路等待时前面的猫有进展也算
            internal long ProgressAt; private double bestFree = double.PositiveInfinity; private HashSet<IntVector2> progressGoal; private long heldSince = -1; private int stall;
            private const int ExcuseMax = 1200, StallMax = 600;
            private void Progress(int t)
            {
                if (progressGoal != goal) { progressGoal = goal; bestFree = double.PositiveInfinity; stall = 0; }
                double f = (Now ?? At) is IntVector2 n ? FreeLeft(n) : double.PositiveInfinity;
                if (f < bestFree - 0.5 || reached && waitAt == null) { bestFree = Math.Min(bestFree, f); ProgressAt = t; stall = 0; heldSince = -1; return; }
                if (Excused(t)) return;
                stall++;
            }
            internal bool Excused(long t)
            {
                if (!(Waiting || Blocked || waitAt != null)) { heldSince = -1; return false; }
                if (heldSince < 0) heldSince = t;
                return t - heldSince < ExcuseMax && up.Exists(h => t - h.W.ProgressAt <= 40);
            }
            internal bool Stalled => stall > StallMax;
        }
    }
}
