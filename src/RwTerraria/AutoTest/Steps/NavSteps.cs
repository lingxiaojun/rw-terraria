using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RWCustom;
using UnityEngine;
using RwTerraria.Core;
using RwTerraria.Tribes;
using static RwTerraria.Tribes.CatNav;

namespace RwTerraria.AutoTest
{
    // 导航测试：录模板、量停稳姿势、按多组起终点跑导航
    internal static class NavSteps
    {
        private static Kit Cur;
        internal static void Register()
        {
            RegisterCheck();
            Steps.Register("navBody", a =>
            {
                string cls = a.Str("cls", "White");
                if (Subj != null && Subj.room != null) { Subj.abstractCreature.Destroy(); Subj.Destroy(); }
                Subj = null;
                var sw = Stopwatch.StartNew(); Cur = KitOf(cls); bool ok = Cur.Tmpls.Count > 0;
                Runner.Write($"NAV body {Cur.Cls}: {(ok ? $"loaded {Cur.Tmpls.Count} templates in {sw.Elapsed.TotalMilliseconds:0.0} ms" : "no templates")}");
                return () => true;
            });
            Steps.Register("navCover", a =>
            {
                Room room = Runner.Player.room; Body(Cur, Subject(room)); Cover(room, Build(room, Cur));
                return () => true;
            });

            Steps.Register("navNav", a =>
            {
                if (a.Has("subjects")) return Group(a);
                Room room = Runner.Player.room; Player p = Subject(room); Body(Cur, p); var rng = new System.Random(a.Int("seed", 1));
                int pairs = a.Int("pairs", 20); bool trip = a.Bool("trip"), edit = a.Bool("edit");
                var edits = new List<(int sx, int sy, bool was)>(); bool edited = false; string editKind = ""; double rebuildMs = 0; int editsDone = 0;
                int gc0 = GC.CollectionCount(0); var sw = Stopwatch.StartNew(); NavGraph g = Build(room, Cur); double ms = sw.Elapsed.TotalMilliseconds; gc0 = GC.CollectionCount(0) - gc0;
                Room home = room; NavGraph homeG = g; int phase = 0, enterT = 0; IntVector2 exitTile = default; var graphs = new Dictionary<Room, NavGraph> { [room] = g }; bool calmBuilt = VinesSettled(room);
                var stands = g.Out.Keys.Where(n => S(n) == G && !Low(room, T(n)) && Free(g, n, 1) && Free(g, n, 2)).ToList();
                Runner.Write($"NAV {room.abstractRoom.name}: graph {g.Out.Count} nodes {g.Out.Values.Sum(l => l.Count)} edges ({g.Out.Values.Sum(l => l.Count(e => e.T != null))} jumps, {g.Out.Values.Sum(l => l.Count(e => e.Kind.StartsWith("翻")))} flips) built in {ms:0.0} ms, gc {gc0}");
                var ctl = new Ctl(); var nav = new NavWalker(); int seenFails = 0;
                int done = 0, ok = 0, t = 0, limit = 0, settle = 0, deaths = 0, penalties = 0; long walkTicks = 0; double planTicks = 0, cpu = 0; int cpuTicks = 0;
                float planned = 0f, worm = 0f; string planKinds = ""; bool planOnly = Environment.GetEnvironmentVariable("NAVPLAN") == "1"; bool inSolid = false;
                var ring = new Queue<string>(); var fails = new Dictionary<string, int>(); var events = new List<string>(); var eventCount = new Dictionary<string, int>();
                IntVector2 start = default, goal = default;
                var fixedPair = a.Str("pair", "") is string fp && fp != "" ? fp.Split(';').Select(q => q.Split(',').Select(int.Parse).ToArray()).ToList() : null; bool one = fixedPair?.Count == 1;
                bool Pick()
                {
                    if (fixedPair != null) { var fq = fixedPair[done % fixedPair.Count]; start = Nearest(room, g, new IntVector2(fq[0], fq[1])) ?? default; goal = Nearest(room, g, new IntVector2(fq[2], fq[3])) ?? default; return true; }
                    if (trip)
                    {
                        var exits = room.shortcuts.Where(c => c.shortCutType == ShortcutData.Type.RoomExit && c.destNode >= 0 && c.destNode < room.abstractRoom.connections.Length && room.abstractRoom.connections[c.destNode] > -1
                            && room.world.GetAbstractRoom(room.abstractRoom.connections[c.destNode])?.realizedRoom?.ReadyForPlayer == true).ToList();
                        for (int n = 0; n < 200 && exits.Count > 0; n++)
                        {
                            var x = exits[rng.Next(exits.Count)];
                            exitTile = x.StartTile;
                            if (!(Nearest(room, g, x.StartTile + room.ShorcutEntranceHoleDirection(x.StartTile)) is IntVector2 door)) continue;
                            start = stands[rng.Next(stands.Count)];
                            if (!Dijkstra(g, start, null).ContainsKey(door)) continue;
                            goal = door; phase = 0; enterT = 0; return true;
                        }
                        return false;
                    }
                    for (int n = 0; n < 200; n++)
                    {
                        start = stands[rng.Next(stands.Count)];
                        var far = Dijkstra(g, start, null).Where(kv => kv.Value.cost > 60 && S(kv.Key) == G && !Low(room, T(kv.Key)) && Free(g, kv.Key, 1) && Free(g, kv.Key, 2)).Select(kv => kv.Key).ToList();
                        if (far.Count == 0) continue;
                        goal = far[rng.Next(far.Count)]; return true;
                    }
                    return false;
                }
                void Aim(IntVector2 from)
                {
                    nav = NavWalker.For(g, room, new HashSet<IntVector2>(Cmp) { goal }, false, "测", room.game.clock); Many[p] = nav; seenFails = 0;
                    var route = Ahead(nav, from, goal, 500); planKinds = string.Join(",", route.Select(x => x.Kind).Distinct()); planned = double.IsInfinity(nav.Left(from)) ? float.PositiveInfinity : route.Sum(x => x.Ticks); worm = route.Sum(x => x.Danger);
                    limit = t + (float.IsInfinity(planned) ? 0 : (int)planned) * 2 + 200;
                }
                void Finish(bool win, string why)
                {
                    Edge f = nav.Cur; IntVector2 fe = room.GetTilePosition(p.bodyChunks[1].pos), hd = room.GetTilePosition(p.bodyChunks[0].pos);
                    string end = why.TrimEnd('@') + (why != "无路" && nav.Failed == "无路" && events.Count == 0 ? "(无路)" : "");
                    string diag = win || f == null ? "" : $" | at edge {Nm(f.From)}->{Nm(f.To)} {f.Kind} feet {fe.x},{fe.y} head {hd.x},{hd.y} mode {p.bodyMode} anim {p.animation} grass {g.PullAt(p.bodyChunks[1].pos):0.00}{(g.Held(p.bodyChunks[1].pos) ? " held" : "")}";
                    Runner.Write($"NAV pair {done + 1}: {Nm(start)} -> {Nm(goal)} planned {planned:0} worm {worm:0.00} {(win ? "OK" : "FAIL " + end)} in {t} ticks, penalties {nav.Fails}{(ring.Any(r => r.Contains(">翻跳")) ? " 用了翻跳" : "")}{(events.Count > 0 ? " | 失败 " + string.Join("; ", events) : "")}{diag}");
                    if (!win || one) Runner.Write("NAV trace: " + string.Join(" ", ring));
                    ring.Clear(); events.Clear(); penalties += nav.Fails;
                    done++; if (win) { ok++; walkTicks += t; } else fails[end] = fails.TryGetValue(end, out int c) ? c + 1 : 1;
                    if (edited) Runner.Write($"NAV edit {editKind}: {(win ? "OK" : "FAIL")} after rebuild {rebuildMs:0.0} ms");
                    if (edits.Count > 0) { var fg = WorldSys.FineGrid.For(room); for (int q = edits.Count - 1; q >= 0; q--) fg.Force(edits[q].sx, edits[q].sy, edits[q].was); edits.Clear(); WorldSys.AimapSync.Flush(room); g = homeG = Build(room, Cur); }
                    edited = false; settle = 0; ctl.Enter = null; Many.Remove(p);
                }
                int warm = 0;
                if (trip) foreach (int c in room.abstractRoom.connections) { var ar = c > -1 ? room.world.GetAbstractRoom(c) : null; if (ar != null && ar.realizedRoom == null) room.world.ActivateRoom(ar); }
                return Keyed(ctl, () =>
                {
                    if (trip && warm >= 0 && warm < 900 && room.abstractRoom.connections.Any(c => c > -1 && room.world.GetAbstractRoom(c)?.realizedRoom?.ReadyForPlayer != true)) { warm++; return false; }
                    if (trip && warm >= 0) { Runner.Write($"NAV trip {room.abstractRoom.name}: neighbours ready after {warm} ticks"); warm = -1; }
                    if (done >= pairs || stands.Count == 0)
                    {
                        Release();
                        Runner.Write($"NAV {home.abstractRoom.name}{(trip ? " trip" : "")} result: {ok}/{done} reached; avg {(ok == 0 ? 0 : walkTicks / (double)ok):0} ticks vs planned {(done == 0 ? 0 : planTicks / done):0}; penalties {penalties}; deaths {deaths}; controller+plan cpu {(cpuTicks == 0 ? 0 : cpu / cpuTicks * 1e6):0.0} us/tick avg");
                        Runner.Write($"NAV {home.abstractRoom.name} failures: {string.Join(", ", fails.Select(kv => $"{kv.Key} x{kv.Value}"))}");
                        Runner.Write($"NAV {home.abstractRoom.name} fail events: {string.Join(", ", eventCount.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} x{kv.Value}"))}");
                        return true;
                    }
                    ctl.In = default; ctl.Enter = null;
                    // NAVPLAN=1：只规划不走，列每对是否无路、路线用到的边类型
                    if (planOnly && settle == 0 && !calmBuilt && !VinesSettled(home)) return false;
                    if (settle == 0)
                    {
                        room = home; g = homeG;
                        if (p.inShortcut || p.room != room && p.room != null) { p.abstractCreature.Destroy(); p.Destroy(); Subj = null; }
                        bool wormed = !p.CollideWithTerrain || room.updateList.OfType<WormGrass>().Any(w => w.patches.Any(pt => pt.trackedCreatures.Any(c => c.creature == p)));
                        if (wormed && p.room != null) { p.abstractCreature.Destroy(); p.Destroy(); Subj = null; }
                        if (p.dead || p.room != room || wormed) { if (p.dead) deaths++; p = Subject(room); }
                        Alone(room, p);
                        if (!calmBuilt && VinesSettled(home)) { calmBuilt = true; g = homeG = graphs[home] = Build(home, Cur); Runner.Write($"NAV {home.abstractRoom.name}: vines settled at pair {done + 1}, graph rebuilt"); }
                        if (!Pick()) { Runner.Write($"NAV pick failed: {stands.Count} stands, farthest {stands.Take(20).Select(s0 => Dijkstra(g, s0, null).Values.Select(v => v.cost).DefaultIfEmpty(0f).Max()).Max():0} from first 20"); done = pairs; return false; }
                        Vector2 c0 = room.MiddleOfTile(T(start)); p.SuperHardSetPosition(c0); p.bodyChunks[0].pos = c0 + new Vector2(0f, 17f); foreach (BodyChunk c in p.bodyChunks) { c.lastPos = c.pos; c.vel = Vector2.zero; } p.stun = 0; p.sleepCounter = 0;
                        settle = 1; return false;
                    }
                    if (settle < 25) { settle++; if (settle == 25) { t = 0; p.airInLungs = 1f; p.lungsExhausted = false; p.drown = 0f; Aim(Here(p, room, g) ?? start); if (planOnly) { Runner.Write($"NAV plan {done + 1}: {Nm(start)} -> {Nm(goal)} {(float.IsInfinity(planned) ? "无路" : planKinds)}"); done++; Many.Remove(p); settle = 0; return false; } planTicks += float.IsInfinity(planned) ? 0 : planned; } return false; }
                    t++;
                    if (!calmBuilt) VinesSettled(home);
                    if (t % 40 == 0) Alone(p.room ?? room, p);
                    var w0 = Stopwatch.GetTimestamp();
                    if (p.inShortcut && !(trip && phase >= 1)) { if (t > limit) Finish(false, "管道里超时@"); return false; }
                    if (trip && phase >= 1)
                    {
                        if (t > limit + 600) { Finish(false, phase == 1 ? "进管道@" : "邻房超时@"); return false; }
                        if (phase == 1)
                        {
                            if (p.inShortcut) return false;
                            if (p.room != null && p.room != room)
                            {
                                room = p.room; phase = 2;
                                Alone(room, p);
                                if (!graphs.TryGetValue(room, out g)) graphs[room] = g = Build(room, Cur);
                                IntVector2 at = Here(p, room, g) ?? Nearest(room, g, room.GetTilePosition(p.bodyChunks[1].pos)) ?? N(room.GetTilePosition(p.bodyChunks[1].pos), G);
                                var far = Dijkstra(g, at, null).Where(kv => kv.Value.cost > 30 && S(kv.Key) == G && !Low(room, T(kv.Key)) && Free(g, kv.Key, 1) && Free(g, kv.Key, 2)).Select(kv => kv.Key).ToList();
                                if (far.Count == 0) { Finish(false, "邻房无目标@"); return false; }
                                goal = far[rng.Next(far.Count)]; Aim(at);
                                return false;
                            }
                            if (++enterT > 200) { Finish(false, "进不去管道@"); return false; }
                            ctl.Enter = exitTile; return false;
                        }
                    }
                    IntVector2? here = Here(p, room, g);
                    if ((here is IntVector2 h0 && Near(T(h0), T(goal)) || room.GetTilePosition(p.bodyChunks[0].pos) == T(goal)) && Grounded(p))
                    {
                        if (trip && phase == 0) { phase = 1; enterT = 0; Many.Remove(p); return false; }
                        Finish(true, ""); return false;
                    }
                    if (t > limit) { Finish(false, p.dead ? "死亡@" : p.Stunned ? "晕@" : "超时@"); return false; }
                    if (p.dead && t % 40 == 0) { Finish(false, "死亡@"); return false; }
                    if (float.IsInfinity(planned)) { Finish(false, "无路"); return false; }
                    if (edit && !edited && t > planned / 3 && Grounded(p) && here is IntVector2 hx)
                    {
                        Edge tgt = Ahead(nav, hx, goal, 12).Skip(2).FirstOrDefault(x => x.Kind == "走" && x.From.y == x.To.y && Math.Abs(T(x.To).x - T(hx).x) > 1);
                        if (tgt != null)
                        {
                            edited = true;
                            var fg = WorldSys.FineGrid.For(room);
                            string[] kinds = { "一格台阶", "1/4格", "两格墙", "两格深坑" };
                            editKind = kinds[editsDone++ % kinds.Length];
                            IntVector2 c = T(tgt.To);
                            bool Put(int tx, int ty, int sub, bool solid) { int sx = tx * 2 + (sub & 1), sy = ty * 2 + (sub >> 1); bool was = fg.Solid(sx, sy); var r = fg.Force(sx, sy, solid); if (r == WorldSys.EditResult.Changed) { edits.Add((sx, sy, was)); return true; } return r == WorldSys.EditResult.Unchanged; }
                            bool ok2 = true;
                            if (editKind == "一格台阶") for (int q = 0; q < 4; q++) ok2 &= Put(c.x, c.y, q, true);
                            else if (editKind == "1/4格") ok2 &= Put(c.x, c.y, 0, true);
                            else if (editKind == "两格墙") for (int q = 0; q < 8; q++) ok2 &= Put(c.x, c.y + q / 4, q % 4, true);
                            else for (int q = 0; q < 8; q++) ok2 &= Put(c.x, c.y - 1 - q / 4, q % 4, false);
                            var sw2 = Stopwatch.StartNew(); WorldSys.AimapSync.Flush(room); g = Build(room, Cur); rebuildMs = sw2.Elapsed.TotalMilliseconds;
                            Aim(hx);
                            Runner.Write($"NAV edit {editKind} at {c.x},{c.y} applied {ok2} edits {edits.Count}; terrain {room.GetTile(c).Terrain}; rebuild {rebuildMs:0.0} ms; left {planned:0}");
                            if (float.IsInfinity(planned)) { Finish(false, "改后无路@"); return false; }
                        }
                    }
                    if (nav.Fails != seenFails) { for (; seenFails < nav.Fails; seenFails++) { events.Add($"{nav.why} t{t}"); eventCount[nav.why] = eventCount.TryGetValue(nav.why, out int ec) ? ec + 1 : 1; } if (one) Runner.Write($"NAV fail t{t}: {nav.why} still-watch {(nav.Cur == null ? "cleared" : "kept")}"); }
                    if (nav.Failed != null) { Finish(false, "放弃@"); return false; }
                    if (!inSolid && room.GetTile(p.bodyChunks[1].pos).Solid && room.GetTile(p.bodyChunks[0].pos).Solid) { inSolid = true; IntVector2 sp = room.GetTilePosition(p.bodyChunks[1].pos); Runner.Write($"NAV in solid {sp.x},{sp.y} worm {room.updateList.OfType<WormGrass>().Any(w => w.patches.Any(pt => pt.worms.Any(wm => wm.attachedChunk?.owner == p)))}: {string.Join(" ", ring.Skip(Math.Max(0, ring.Count - 20)))}"); }
                    if (t % (one ? 1 : 3) == 0) { Edge e = nav.Cur; IntVector2 ft = room.GetTilePosition(p.bodyChunks[1].pos); ring.Enqueue($"{t}:{ft.x},{ft.y}/{p.bodyMode.ToString().Substring(0, 3)}/{(p.animation.ToString().Length > 4 ? p.animation.ToString().Substring(0, 5) : p.animation.ToString())}/{(ctl.In.x < 0 ? "L" : ctl.In.x > 0 ? "R" : "")}{(ctl.In.y > 0 ? "U" : ctl.In.y < 0 ? "D" : "")}{(ctl.In.jmp ? "J" : "")}({p.input[0].x}{p.input[0].y}{(p.input[0].jmp ? "j" : "")} {p.bodyChunks[1].pos.x:0},{p.bodyChunks[1].pos.y:0},{p.bodyChunks[0].pos.y:0} {p.bodyChunks[1].vel.x:0.0} h{room.game.clock - HookClock} s{p.stun} a{p.aerobicLevel:0.00} n{room.updateList.OfType<WormGrass>().Sum(wg => wg.worms.Count(w => w.attachedChunk?.owner == p))}d{room.updateList.OfType<WormGrass>().SelectMany(wg => wg.worms).Where(w => w.attachedChunk?.owner == p).Select(w => w.dragForce).DefaultIfEmpty(0f).Max():0.00})>{(e == null ? "-" : e.Kind.Substring(0, Math.Min(3, e.Kind.Length)) + Nm(e.To))}"); if (ring.Count > (one ? 4000 : 250)) ring.Dequeue(); }
                    double dt = Sec(w0); cpu += dt; cpuTicks++;
                    if (dt > 0.05) Runner.Write($"NAV slow t{t}: {dt * 1000:0} ms cur {nav.Cur?.Kind}{(nav.Cur == null ? "" : T(nav.Cur.To).ToString())} here {(here is IntVector2 hs ? T(hs).ToString() + S(hs) : "-")} fails {nav.Fails}");
                    return false;
                });
            });
        }

        // 受试的是不属于部族的成年 NPC 猫
        internal static Player Subj; private static Player.InputPackage SubjIn; private static bool hooked; private static IntVector2? EnterAt;
        private static Func<bool> Keyed(Ctl c, Func<bool> body) => () =>
        {
            bool r = body();
            SubjIn = r ? default : c.In; EnterAt = r ? null : c.Enter;
            return r;
        };
        private static void Release() { SubjIn = default; EnterAt = null; if (Subj != null) Many.Remove(Subj); }

        private static void Alone(Room room, Player p)
        {
            Runner.Player.CollideWithObjects = false;
            foreach (var ac in room.abstractRoom.creatures.ToList())
                if (ac.realizedCreature != p && ac.realizedCreature != Runner.Player) { ac.realizedCreature?.Destroy(); ac.Destroy(); }
        }

        private static void Hook()
        {
            if (hooked) return;
            hooked = true;
            CatRoute.Tested = Driven;
            On.MoreSlugcats.SlugNPCAI.PassingGrab += (orig, self) => { if (!Driven(self.cat)) orig(self); };
            On.MoreSlugcats.SlugNPCAI.Move += (orig, self) =>
            {
                orig(self);
                Player c = self.cat;
                if (c == Subj) { c.input[0] = SubjIn; c.enteringShortCut = EnterAt; HookClock = c.room?.game.clock ?? 0; }
                if (!Many.TryGetValue(c, out NavWalker w)) return;
                if (w == null || w.Door is IntVector2 d0 && c.enteringShortCut == d0) { c.input[0] = default; return; }
                c.input[0] = w.Next(c, c.room.game.clock);
                if (w.Door is IntVector2 d && w.Arrived && c.shortcutDelay < 1) c.enteringShortCut = d;
            };
        }

        private static Player Subject(Room room)
        {
            Hook();
            if (Subj != null && Subj.room == room && !Subj.dead && !Subj.slatedForDeletetion) return Subj;
            if (Subj != null && Subj.room != null) { Subj.abstractCreature.Destroy(); Subj.Destroy(); }
            WorldCoordinate at = room.GetWorldCoordinate(Runner.Player.bodyChunks[1].pos);
            AbstractCreature ac = Tribes.Slugcats.Create(room.world, at, room.game.GetNewID(), new SlugcatStats.Name(Cur.Cls), Cur.Cls != "Slugpup");
            room.abstractRoom.AddEntity(ac); ac.RealizeInRoom();
            Subj = ac.realizedCreature as Player;
            return Subj;
        }

        private static int HookClock;

        internal static bool Driven(Player p) => p == Subj || Many.ContainsKey(p);

        private static readonly Dictionary<Player, NavWalker> Many = new Dictionary<Player, NavWalker>();
        private sealed class Tally { internal int Subjects, Done, Ticks, Opposed, Front, Contact, PropIn, Stuck, ExitHit; internal readonly List<int> Reroute = new List<int>(); }
        private static readonly List<Tally> tallies = new List<Tally>();

        private sealed class Sub { internal Player P; internal NavWalker W; internal IntVector2 From; internal IntVector2? To, Door; internal int Delay, DoneAt = -1, Reroute = -1; internal bool Recovering, InPipe, Touched; internal string Lane; }

        private static Func<bool> Group(StepArgs a)
        {
            Room room = Runner.Player.room; long Clock() => room.game.clock;
            Hook(); Alone(room, null); Subj = null; Many.Clear();
            var props = new List<Creature>();
            foreach (object o in a.List("props"))
            {
                var pa = new StepArgs(o as Dictionary<string, object>);
                var type = (CreatureTemplate.Type)ExtEnumBase.Parse(typeof(CreatureTemplate.Type), pa.Str("kind", "GreenLizard"), true);
                var ac = new AbstractCreature(room.world, StaticWorld.GetCreatureTemplate(type), null, room.GetWorldCoordinate(pa.Tile("tile")), room.game.GetNewID());
                room.abstractRoom.AddEntity(ac); ac.RealizeInRoom(); ac.realizedCreature.Die(); props.Add(ac.realizedCreature);
            }
            var subs = new List<Sub>(); var graphs = new Dictionary<string, NavGraph>();
            foreach (object o in a.List("subjects"))
            {
                var sa = new StepArgs(o as Dictionary<string, object>); string cls = sa.Str("cls", "White");
                IntVector2 from = sa.Tile("from");
                AbstractCreature ac = Tribes.Slugcats.Create(room.world, room.GetWorldCoordinate(from), room.game.GetNewID(), new SlugcatStats.Name(cls), cls != "Slugpup");
                room.abstractRoom.AddEntity(ac); ac.RealizeInRoom();
                var s = new Sub { P = ac.realizedCreature as Player, From = from, To = sa.Has("to") ? sa.Tile("to") : (IntVector2?)null, Door = sa.Has("door") ? sa.Tile("door") : (IntVector2?)null, Delay = sa.Int("delay", 0) };
                Kit k = KitOf(s.P);
                if (!graphs.ContainsKey(k.Cls)) graphs[k.Cls] = Build(room, k);
                Many[s.P] = null; subs.Add(s);
            }
            var tally = new Tally { Subjects = subs.Count }; tallies.Add(tally);
            int limit = a.Int("ticks", 600), t = -25; string lastLanes = "";
            HashSet<int> propSegs = null;
            Runner.Write($"NAV group {room.abstractRoom.name}: {string.Join(" ", subs.Select(s => $"{s.P.abstractCreature.ID.number}:{KitName(s.P)} {s.From.x},{s.From.y}->{(s.Door is IntVector2 d ? $"管{d.x},{d.y}" : $"{s.To.Value.x},{s.To.Value.y}")}"))} props {props.Count}");
            return () =>
            {
                t++;
                if (t <= 0)
                {
                    foreach (Sub s in subs)
                    {
                        Vector2 c0 = room.MiddleOfTile(s.From); s.P.SuperHardSetPosition(c0); s.P.bodyChunks[0].pos = c0 + new Vector2(0f, 17f);
                        foreach (BodyChunk c in s.P.bodyChunks) { c.lastPos = c.pos; c.vel = Vector2.zero; }
                    }
                    return false;
                }
                foreach (Sub s in subs)
                    if (s.W == null && t > s.Delay)
                    {
                        NavGraph g = graphs[KitName(s.P)];
                        var goal = s.Door is IntVector2 d ? g.Mouth(d) : new HashSet<IntVector2>(Cmp) { Nearest(room, g, s.To.Value) ?? default };
                        if (s.Door == null && !goal.Any(g.Stops)) Runner.Fail($"navNav: 终点 {s.To.Value.x},{s.To.Value.y} 不是可停节点");
                        s.W = NavWalker.For(g, room, goal, false, "测" + s.P.abstractCreature.ID.number, Clock());
                        s.W.Door = s.Door; Many[s.P] = s.W;
                    }
                Lanes lanes = Lanes.Of(room);
                if (t == 12 && a.Has("probe") && subs[0].W != null)
                {
                    var pr = a.List("probe").Select(Convert.ToInt32).ToArray(); NavGraph g = subs[0].W.Graph; var ov = lanes.View(g, subs[0].P, null);
                    foreach (var kv in g.Out.Where(kv => T(kv.Key).y == pr[2] && T(kv.Key).x >= pr[0] && T(kv.Key).x <= pr[1]).OrderBy(kv => kv.Key.x))
                        Runner.Write($"NAV 边 {Nm(kv.Key)}: " + string.Join(" ", kv.Value.Select(e => $"{e.Kind}{Nm(e.To)}:{e.Ticks:0}+{ov.Of(g, e):0}")));
                }
                if (propSegs == null) { NavGraph g0 = graphs.Values.First(); propSegs = new HashSet<int>(props.SelectMany(c => c.bodyChunks).Select(b => g0.Seg(room.GetTilePosition(b.pos))).Where(x => x >= 0)); }
                if (lanes.Opposed() > 0) tally.Opposed++;
                var fronts = graphs.Values.First().Fronts;
                foreach (IntVector2 f in fronts) tally.Front = Math.Max(tally.Front, subs.Count(s => s.DoneAt < 0 && s.P.room == room && !s.P.inShortcut && s.P.bodyChunks.Any(b => room.GetTilePosition(b.pos) == f)));
                bool touch = subs.Any(s => s.DoneAt < 0 && s.P.room == room && props.Any(c => s.P.bodyChunks.Any(b => c.bodyChunks.Any(k => (b.pos - k.pos).magnitude < b.rad + k.rad + 1f))));
                if (touch) tally.Contact++;
                if (props.SelectMany(c => c.bodyChunks).Select(b => graphs.Values.First().Seg(room.GetTilePosition(b.pos))).Any(x => x >= 0 && !propSegs.Contains(x))) tally.PropIn++;
                foreach (Sub s in subs)
                {
                    Player p = s.P; NavWalker w = s.W;
                    if (w == null || s.DoneAt >= 0) continue;
                    if (w.Recovering && !s.Recovering) tally.Stuck++;
                    s.Recovering = w.Recovering;
                    if (s.InPipe && !p.inShortcut && p.room == room)
                    {
                        IntVector2 at = room.GetTilePosition(p.mainBodyChunk.pos);
                        var hit = subs.Where(o => o != s && o.DoneAt < 0 && o.P.room == room && !o.P.inShortcut && o.P.bodyChunks.Any(b => Near(room.GetTilePosition(b.pos), at))).ToList();
                        if (hit.Count > 0) tally.ExitHit++;
                        Runner.Write($"NAV t{t} {p.abstractCreature.ID.number} out of pipe at {at.x},{at.y}, others near: {string.Join(",", hit.Select(o => o.P.abstractCreature.ID.number))}");
                    }
                    s.InPipe = p.inShortcut;
                    if (s.Door != null ? p.inShortcut : w.Arrived) { s.DoneAt = t; tally.Done++; if (s.Door != null) Many.Remove(p); Runner.Write($"NAV t{t} {p.abstractCreature.ID.number} done"); continue; }
                    if (propSegs.Count > 0 && s.Reroute < 0 && w.Now is IntVector2 n && !Touches(w, n, propSegs)) { s.Reroute = t; Runner.Write($"NAV t{t} {p.abstractCreature.ID.number} route avoids prop segment"); }
                    string held = (p.onBack != null ? $" 在{p.onBack.abstractCreature.ID.number}背上" : "") + (p.grabbedBy.Count > 0 ? $" 被{p.grabbedBy[0].grabber.abstractCreature.ID.number}抓" : "");
                    string lane = (w.Waiting ? "等 " : "") + w.LaneDbg + held;
                    if ((t % 5 == 0 || lane != s.Lane) && !p.inShortcut)
                    {
                        s.Lane = lane;
                        IntVector2 ft = room.GetTilePosition(p.bodyChunks[1].pos), hd = room.GetTilePosition(p.bodyChunks[0].pos);
                        Runner.Write($"NAV t{t} {p.abstractCreature.ID.number} 脚{ft.x},{ft.y} 头{hd.x},{hd.y} {p.bodyMode}/{p.animation} {w.Dbg}{held}");
                    }
                }
                string ld = lanes.Dbg();
                if (ld != lastLanes) { Runner.Write($"NAV t{t} lanes v{lanes.Version}:{ld}"); lastLanes = ld; }
                if (subs.All(s => s.DoneAt >= 0) || t >= limit)
                {
                    tally.Ticks = t; tally.Reroute.AddRange(subs.Select(s => s.Reroute));
                    foreach (Sub s in subs) Many.Remove(s.P);
                    Runner.Write($"NAV group result: done {tally.Done}/{tally.Subjects} in {t} ticks [{string.Join(",", subs.Select(s => s.DoneAt))}] opposed {tally.Opposed} front {tally.Front} contact {tally.Contact} propIn {tally.PropIn} stuck {tally.Stuck} exitHit {tally.ExitHit} reroute [{string.Join(",", tally.Reroute)}]");
                    return true;
                }
                return false;
            };
        }

        private static bool Touches(NavWalker w, IntVector2 n, HashSet<int> segs)
        {
            for (int k = 0; k < 300; k++)
            {
                Edge e = w.Best(n); if (e == null) return false;
                if (w.Graph.Touches[e.Id]?.Any(x => segs.Contains(x.Seg)) == true) return true;
                n = e.To;
            }
            return false;
        }

        private static void RegisterCheck()
        {
            Steps.Register("navCheck", a =>
            {
                Tally r = tallies.LastOrDefault();
                if (r == null) { Runner.Fail("navCheck: no group run"); return () => true; }
                var bad = new List<string>();
                if (r.Done < r.Subjects) bad.Add($"done {r.Done}/{r.Subjects}");
                void Max(string key, int v) { if (a.Has(key) && v > a.Int(key, 0)) bad.Add($"{key} {v} > {a.Int(key, 0)}"); }
                Max("opposed", r.Opposed); Max("front", r.Front); Max("contact", r.Contact); Max("propIn", r.PropIn); Max("stuck", r.Stuck); Max("exitHit", r.ExitHit);
                if (a.Has("reroute") && r.Reroute.Any(x => x < 0 || x > a.Int("reroute", 0))) bad.Add($"reroute [{string.Join(",", r.Reroute)}] > {a.Int("reroute", 0)}");
                if (a.Has("k") && tallies.Count >= 2) { Tally s = tallies[tallies.Count - 2]; float lim = s.Ticks * a.Float("k", 4f) + a.Float("c", 120f); if (r.Ticks > lim) bad.Add($"ticks {r.Ticks} > {lim:0}"); }
                string what = $"navCheck {a.Str("name", "")}: done {r.Done}/{r.Subjects} ticks {r.Ticks} opposed {r.Opposed} front {r.Front} contact {r.Contact} propIn {r.PropIn} stuck {r.Stuck} exitHit {r.ExitHit} reroute [{string.Join(",", r.Reroute)}]";
                if (bad.Count == 0) Runner.Write("PASS " + what); else Runner.Fail(what + " | " + string.Join("; ", bad));
                return () => true;
            });
        }

        private static Dictionary<IntVector2, (float cost, Edge via)> Dijkstra(NavGraph g, IntVector2 s, IntVector2? goal)
        {
            var dist = new Dictionary<IntVector2, (float, Edge)>(Cmp) { [s] = (0f, null) };
            var acc = new Dictionary<IntVector2, float[]>(Cmp) { [s] = new float[3] };
            var open = new SortedSet<(float, int, int, int)> { (0f, 0, s.x, s.y) }; int seq = 0;
            while (open.Count > 0)
            {
                var (d, _, x, y) = open.Min; open.Remove(open.Min);
                var u = new IntVector2(x, y);
                if (dist[u].Item1 < d) continue;
                if (goal is IntVector2 G && u == G) break;
                if (!g.Out.TryGetValue(u, out var l)) continue;
                foreach (Edge e in l)
                {
                    float nd = d + e.Ticks + WormWeight * e.Danger + e.Pen;
                    if (dist.TryGetValue(e.To, out var o) && o.Item1 <= nd) continue;
                    float[] w = new float[3]; bool ok = true;
                    for (int i = 0; i < 3 && ok; i++)
                    {
                        float a = Free(g, u, i) ? 0f : acc[u][i];
                        ok = a + Hold(g, e, i, 0f) <= Cap(g, i); w[i] = Free(g, e.To, i) ? 0f : a + Use(g, e, i);
                    }
                    if (!ok) continue;
                    dist[e.To] = (nd, e); acc[e.To] = w; open.Add((nd, ++seq, e.To.x, e.To.y));
                }
            }
            return dist;
        }

        private static void Cover(Room room, NavGraph g)
        {
            var doors = room.shortcuts.Where(c => c.shortCutType == ShortcutData.Type.RoomExit || c.shortCutType == ShortcutData.Type.Normal || c.shortCutType == ShortcutData.Type.NPCTransportation).Select(c => c.StartTile).ToList();
            bool Block(int x, int y) => room.IsPositionInsideBoundries(new IntVector2(x, y)) && Wall(room, x, y);
            int Kind(IntVector2 t)
            {
                var below = Ter(room, t.x, t.y - 1); Room.Tile tile = room.GetTile(t);
                if (Block(t.x, t.y - 1) || below == Room.Tile.TerrainType.Slope || below == Room.Tile.TerrainType.Floor || tile.Terrain == Room.Tile.TerrainType.Slope) return 0;
                if (tile.verticalBeam || tile.horizontalBeam) return 1;
                return Block(t.x - 1, t.y) || Block(t.x + 1, t.y) ? 2 : -1;
            }
            var space = new HashSet<IntVector2>(doors.Select(d => d + room.ShorcutEntranceHoleDirection(d)).Where(t => !Wall(room, t.x, t.y)), Cmp);
            var q = new Queue<IntVector2>(space);
            while (q.Count > 0)
            {
                IntVector2 u = q.Dequeue();
                foreach (var d in new[] { new IntVector2(1, 0), new IntVector2(-1, 0), new IntVector2(0, 1), new IntVector2(0, -1) })
                    if (!Wall(room, u.x + d.x, u.y + d.y) && space.Add(u + d)) q.Enqueue(u + d);
            }
            var want = space.Where(t => Kind(t) >= 0).ToList();
            var body = new HashSet<IntVector2>(Cmp);
            foreach (IntVector2 s in new HashSet<IntVector2>(doors.SelectMany(g.Mouth), Cmp))
                foreach (IntVector2 n in Dijkstra(g, s, null).Keys)
                {
                    IntVector2 t = T(n);
                    for (int dy = -1; dy <= 1; dy++) body.Add(t + new IntVector2(0, dy));
                    if (Low(room, t)) { body.Add(t + new IntVector2(1, 0)); body.Add(t + new IntVector2(-1, 0)); }
                }
            var miss = want.Where(t => !body.Contains(t)).OrderBy(Kind).ThenBy(t => t.x).ThenBy(t => t.y).ToList();
            string By(int k) => $"{"地杆墙"[k]} {want.Count(t => Kind(t) == k) - miss.Count(t => Kind(t) == k)}/{want.Count(t => Kind(t) == k)}";
            Runner.Write($"NAV cover {room.abstractRoom.name} {Cur.Cls}: {want.Count - miss.Count}/{want.Count} ({(want.Count == 0 ? 0 : (want.Count - miss.Count) * 100.0 / want.Count):0.0}%; {By(0)}, {By(1)}, {By(2)}), {doors.Count} doors; missed {string.Join(" ", miss.Take(60).Select(t => $"{t.x},{t.y}"))}{(miss.Count > 60 ? " …" : "")}");
            foreach (IntVector2 door in doors)
            {
                IntVector2 dir = room.ShorcutEntranceHoleDirection(door);
                var mouth = new HashSet<IntVector2>(g.Mouth(door), Cmp);
                Runner.Write($"NAVDUMP door start {door.x},{door.y} holeDir {dir.x},{dir.y} mouth[{string.Join(" ", mouth.Select(Nm))}]");
                var rev = new Dictionary<IntVector2, List<IntVector2>>(Cmp);
                foreach (var kv in g.Out) foreach (Edge e in kv.Value) { if (!rev.TryGetValue(e.To, out var l)) rev[e.To] = l = new List<IntVector2>(); l.Add(e.From); }
                var seen = new HashSet<IntVector2>(mouth, Cmp); var qq = new Queue<IntVector2>(mouth);
                while (qq.Count > 0) { IntVector2 u = qq.Dequeue(); if (rev.TryGetValue(u, out var ps)) foreach (IntVector2 pn in ps) if (seen.Add(pn)) qq.Enqueue(pn); }
                Runner.Write($"NAVDUMP canExit {seen.Count} nodes; G among them: {string.Join(" ", seen.Where(n => S(n) == G).Select(Nm).OrderBy(x => x).Take(60))}");
                foreach (IntVector2 m in mouth) foreach (var kv in g.Out) foreach (Edge e in kv.Value) if (mouth.Comparer.Equals(e.To, m)) Runner.Write($"NAVDUMP into {Nm(m)} <- {Nm(e.From)} {e.Kind} t{e.Ticks}");
            }
            var has = new HashSet<IntVector2>(Cmp); foreach (IntVector2 n in g.Out.Keys) has.Add(T(n));
            for (int yy = room.TileHeight - 1; yy >= 0; yy--)
            {
                string line = "NAVMAP y" + yy.ToString("00") + " ";
                for (int xx = 0; xx < room.TileWidth; xx++)
                {
                    Room.Tile tile = room.GetTile(new IntVector2(xx, yy));
                    char c = Wall(room, xx, yy) ? '#' : tile.verticalBeam ? '|' : tile.horizontalBeam ? '-' : tile.Terrain == Room.Tile.TerrainType.ShortcutEntrance ? 'X' : '.';
                    if (has.Contains(new IntVector2(xx, yy)) && c == '.') c = 'o';
                    line += c;
                }
                Runner.Write(line);
            }
        }

        private static IntVector2? Nearest(Room room, NavGraph g, IntVector2 c)
        {
            for (int r = 0; r <= 3; r++)
                for (int dx = -r; dx <= r; dx++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int st = 0; st < States; st++) { IntVector2 n = N(c.x + dx, c.y + dy, st); if (g.Out.ContainsKey(n)) return n; }
            return null;
        }

        private static List<Edge> Ahead(NavWalker nav, IntVector2 n, IntVector2 goal, int k)
        {
            var l = new List<Edge>();
            for (int q = 0; q < k && n != goal; q++) { Edge e = nav.Best(n); if (e == null) break; l.Add(e); n = e.To; }
            return l;
        }

        private static double Sec(long t0) => (Stopwatch.GetTimestamp() - t0) / (double)Stopwatch.Frequency;
    }
}
