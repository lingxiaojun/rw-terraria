using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using MonoMod.RuntimeDetour;
using UnityEngine;

namespace RwTerraria.AutoTest
{
    // 卡顿探针（仅测试场景的 lagProbe 步骤启用）：按对象类型、AI、模组各钩子（独占时间）、绘制、生物初始化、资源首载分账耗时与分配量，每 10 秒汇总分布、对象数量、GC 与分配速率。
    internal static class LagProbe
    {
        private const int Window = 400;

        private sealed class Stat { internal double Ms, First; internal int N; }

        private sealed class Frame { internal int Id; internal long T0, Excl, Seg; internal bool Running, InOrig; }

        // 按类型缓存 "前缀:类型名"，免得探针每次调用都拼字符串
        private sealed class Keys
        {
            private readonly string _prefix;
            private readonly Dictionary<Type, string> _names = new Dictionary<Type, string>();
            internal Keys(string prefix) { _prefix = prefix; }
            internal string Of(object o)
            {
                if (o == null) return _prefix + "null";
                Type t = o.GetType();
                if (!_names.TryGetValue(t, out string k)) _names[t] = k = _prefix + t.Name;
                return k;
            }
        }

        private static readonly Keys UKeys = new Keys("u:"), GKeys = new Keys("g:"), DKeys = new Keys("d:");

        private static readonly Dictionary<string, double> Parts = new Dictionary<string, double>(), Total = new Dictionary<string, double>(), Spike = new Dictionary<string, double>(), Peak = new Dictionary<string, double>();
        private static readonly Dictionary<string, Stat> Stats = new Dictionary<string, Stat>();
        private static readonly Dictionary<string, Stat> LaterFirst = new Dictionary<string, Stat>();
        private static readonly ConditionalWeakTable<object, HashSet<string>> SeenInst = new ConditionalWeakTable<object, HashSet<string>>();
        private static readonly List<double> WinTicks = new List<double>(), WinDraws = new List<double>(), WinFrames = new List<double>(), AllTicks = new List<double>(), AllFrames = new List<double>(), GcFrames = new List<double>();
        private static readonly List<Hook> Hooks = new List<Hook>();
        private static readonly List<ILHook> ILHooks = new List<ILHook>();
        private static readonly List<string> HookNames = new List<string>();
        private static readonly Stack<Frame> Frames = new Stack<Frame>(), FreeFrames = new Stack<Frame>();
        private static bool _on, _rain, _inTick, _inDraw;
        private static int _ticks, _draws, _depth, _inRoom, _inLeaser, _inBoss, _loads, _gc0;
        private static double _loadMs, _loadMax, _allTickMs, _allDrawMs;
        private static long _frameAt;
        private static string _hookFilter = "";

        internal static void Register()
        {
            Steps.Register("lagProbe", a =>
            {
                _hookFilter = a.Str("hooks", "none");
                Enable();
                _rain |= a.Bool("rain");
                return () => true;
            });
        }

        private static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        private static void Add(string k, double ms)
        {
            Parts.TryGetValue(k, out double v);
            Parts[k] = v + ms;
        }

        private static void Record(string key, double ms, object inst)
        {
            Add(key, ms);
            if (!Stats.TryGetValue(key, out Stat s)) Stats[key] = s = new Stat { First = ms };
            s.N++;
            s.Ms += ms;
            if (inst == null || s.N == 1) { if (inst != null) Mark(inst, key); return; }
            if (!Mark(inst, key)) return;
            if (!LaterFirst.TryGetValue(key, out Stat l)) LaterFirst[key] = l = new Stat();
            l.N++;
            l.Ms += ms;
            l.First = Math.Max(l.First, ms);
        }

        private static bool Mark(object inst, string key)
        {
            HashSet<string> seen = SeenInst.GetOrCreateValue(inst);
            return seen.Add(key);
        }

        // 计时段算作调用它的钩子之外：压一个不记账的帧，暂停外层钩子的独占计时。
        // 热路径上探针自身不分配：帧对象复用，键按类型缓存，不建闭包。
        private static Frame Begin()
        {
            if (OffMain) return null;
            Push(-1);
            Frame f = Top;
            f.T0 = Stopwatch.GetTimestamp();
            return f;
        }

        private static void End(Frame f, string key, object inst)
        {
            if (f == null) return;
            double ms = Ms(Stopwatch.GetTimestamp() - f.T0);
            if (Pop(-1) == f) FreeFrames.Push(f);
            Record(key, ms, inst);
        }

        private static void Timed(string key, Action run, object inst = null)
        {
            Frame f = Begin();
            try { run(); }
            finally { End(f, key, inst); }
        }

        private static void UpdateTimed(UpdatableAndDeletable o, bool eu)
        {
            Frame f = Begin();
            try { o.Update(eu); }
            finally { End(f, UKeys.Of(o), o); }
        }

        private static void GraphicsTimed(GraphicsModule g)
        {
            Frame f = Begin();
            try { g.Update(); }
            finally { End(f, GKeys.Of(g), g); }
        }

        private static Frame Top => Frames.Count > 0 ? Frames.Peek() : null;

        private static void Start(Frame f)
        {
            if (f == null || f.Running) return;
            f.Seg = Stopwatch.GetTimestamp();
            f.Running = true;
        }

        private static void Stop(Frame f)
        {
            if (f == null || !f.Running) return;
            f.Excl += Stopwatch.GetTimestamp() - f.Seg;
            f.Running = false;
        }

        private static void Push(int id)
        {
            Stop(Top);
            Frame f = FreeFrames.Count > 0 ? FreeFrames.Pop() : new Frame();
            f.Id = id;
            f.Excl = 0;
            f.Running = f.InOrig = false;
            Frames.Push(f);
            Start(f);
        }

        private static Frame Pop(int id)
        {
            while (Frames.Count > 0)
            {
                Frame f = Frames.Pop();
                Stop(f);
                if (f.Id != id) continue;
                if (Top != null && !Top.InOrig) Start(Top);
                return f;
            }
            return null;
        }

        public static void HookEnter(int id)
        {
            if (!OffMain) Push(id);
        }

        public static void HookPause()
        {
            if (OffMain || Top == null) return;
            Top.InOrig = true;
            Stop(Top);
        }

        public static void HookResume()
        {
            if (OffMain || Top == null) return;
            Top.InOrig = false;
            Start(Top);
        }

        public static void HookExit(int id)
        {
            if (OffMain) return;
            Frame f = Pop(id);
            if (f == null) return;
            double ms = Ms(f.Excl);
            Record("hook:" + HookNames[id], ms, null);
            if (_inRoom == 0 && _inLeaser == 0 && _inBoss == 0) Add(_inTick ? "outhook:tick" : _inDraw ? "outhook:draw" : "outhook:frame", ms);
        }

        private static void Enable()
        {
            if (_on) return;
            _on = true;
            _main = System.Threading.Thread.CurrentThread.ManagedThreadId;
            _gc0 = GC.CollectionCount(0);
            HookModHooks();
            IL.Room.Update += il =>
            {
                var c = new ILCursor(il);
                while (c.TryGotoNext(MoveType.Before, i => i.MatchCallvirt<UpdatableAndDeletable>("Update")))
                {
                    c.Remove();
                    c.EmitDelegate<Action<UpdatableAndDeletable, bool>>(UpdateTimed);
                }
                c.Index = 0;
                while (c.TryGotoNext(MoveType.Before, i => i.MatchCallvirt<GraphicsModule>("Update")))
                {
                    c.Remove();
                    c.EmitDelegate<Action<GraphicsModule>>(GraphicsTimed);
                }
            };
            On.Room.Update += (orig, self) =>
            {
                _inRoom++;
                Frame f = Begin();
                try { orig(self); }
                finally { End(f, "room", null); _inRoom--; }
            };
            HookAll(typeof(ArtificialIntelligence), "Update", "ai:");
            HookAll(typeof(PhysicalObject), "InitiateGraphicsModule", "igm:");
            HookAll(typeof(HUD.HudPart), "Update", "hu:");
            HookAll(typeof(HUD.HudPart), "Draw", "hd:", true);
            On.RainWorld.Update += (orig, self) =>
            {
                Frame f = Begin();
                try { orig(self); }
                finally { End(f, "rw.update", null); }
            };
            On.MainLoopProcess.RawUpdate += (orig, self, dt) =>
            {
                Frame f = Begin();
                try { orig(self, dt); }
                finally { End(f, "raw.update", null); }
            };
            On.Futile.Update += (orig, self) =>
            {
                Frame f = Begin();
                try { orig(self); }
                finally { End(f, "futile.update", null); }
            };
            On.Futile.LateUpdate += (orig, self) =>
            {
                Frame f = Begin();
                try { orig(self); }
                finally { End(f, "futile.late", null); }
            };
            On.HUD.HUD.Update += (orig, self) =>
            {
                Frame f = Begin();
                try { orig(self); }
                finally { End(f, "hud.update", null); }
            };
            On.HUD.HUD.Draw += (orig, self, ts) =>
            {
                Frame f = Begin();
                try { orig(self, ts); }
                finally { End(f, "hud.draw", null); }
            };
            HookStatic(typeof(Bosses.BossDirector), "Tick", "boss");
            HookLoad(typeof(Core.Textures).GetMethod("Load", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(string) }, null), true);
            HookLoad(typeof(Audio.SoundBank).GetMethod("Load", BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(string) }, null), false);
            On.AbstractCreature.Realize += (orig, self) => Timed("realize:" + self.creatureTemplate.type, () => orig(self), self);
            On.RoomCamera.SpriteLeaser.ctor += (orig, self, obj, cam) => Timed("leaser:" + obj?.GetType().Name, () => orig(self, obj, cam), obj);
            On.RoomCamera.SpriteLeaser.Update += (orig, self, ts, cam, camPos) =>
            {
                _inLeaser++;
                Frame f = Begin();
                try { orig(self, ts, cam, camPos); }
                finally { End(f, DKeys.Of(self.drawableObject), self.drawableObject); _inLeaser--; }
            };
            On.RainWorldGame.Update += (orig, self) =>
            {
                if (_rain && self.world?.rainCycle is RainCycle rc)
                {
                    rc.timer = rc.cycleLength + 10;
                    rc.preTimer = 0;
                    rc.deathRainHasHit = true;
                }
                if (Frames.Count > 0) Frames.Clear();
                Parts.Clear();
                int gc = GC.CollectionCount(0);
                _inTick = true;
                long t0 = Stopwatch.GetTimestamp();
                try { orig(self); }
                finally { _inTick = false; }
                double ms = Ms(Stopwatch.GetTimestamp() - t0);
                int dgc = GC.CollectionCount(0) - gc;
                Book("tick", ms, dgc, WinTicks);
                _allTickMs += ms;
                AllTicks.Add(ms);
                if (++_ticks % Window == 0) Summary(self);
            };
            On.RoomCamera.DrawUpdate += (orig, self, ts, speed) =>
            {
                Parts.Clear();
                int gc = GC.CollectionCount(0);
                _inDraw = true;
                long t0 = Stopwatch.GetTimestamp();
                try { orig(self, ts, speed); }
                finally { _inDraw = false; }
                double ms = Ms(Stopwatch.GetTimestamp() - t0);
                int dgc = GC.CollectionCount(0) - gc;
                Book("draw", ms, dgc, WinDraws);
                _allDrawMs += ms;
                _draws++;
                long now = Stopwatch.GetTimestamp();
                int gcNow = GC.CollectionCount(0);
                if (_frameAt != 0) { double f = Ms(now - _frameAt); WinFrames.Add(f); AllFrames.Add(f); if (gcNow != _gcAtFrame) GcFrames.Add(f); }
                _gcAtFrame = gcNow;
                _frameAt = now;
            };
        }

        private static int _main, _seq, _gcAtFrame;

        private static bool InRange(int i)
        {
            string[] r = _hookFilter.Substring(6).Split('-');
            return i >= int.Parse(r[0]) && i <= int.Parse(r[1]);
        }

        private static bool OffMain => System.Threading.Thread.CurrentThread.ManagedThreadId != _main;

        // 模组的 On 钩子方法（参数里有 On.*.orig_* 委托）：进出与调用 orig 处插桩，记独占时间与分配。lagProbe 的 hooks 参数选范围，默认不插；目前插桩后游戏会原生崩溃，未查明。
        private static void HookModHooks()
        {
            MethodInfo enter = typeof(LagProbe).GetMethod(nameof(HookEnter)), exit = typeof(LagProbe).GetMethod(nameof(HookExit));
            MethodInfo pause = typeof(LagProbe).GetMethod(nameof(HookPause)), resume = typeof(LagProbe).GetMethod(nameof(HookResume));
            int ok = 0, bad = 0;
            foreach (Type t in Core.ModTypes.All)
            {
                if (Outer(t) == typeof(LagProbe)) continue;
                foreach (MethodInfo m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (m.IsAbstract || m.ContainsGenericParameters || m.GetMethodBody() == null) continue;
                    ParameterInfo orig = m.GetParameters().FirstOrDefault(p => typeof(Delegate).IsAssignableFrom(p.ParameterType) && p.ParameterType.Name.StartsWith("orig_") && (p.ParameterType.FullName ?? "").StartsWith("On."));
                    if (orig == null) continue;
                    Type ot = orig.ParameterType;
                    string target = (ot.DeclaringType?.FullName ?? "?").Substring(3).Replace('+', '.') + "." + ot.Name.Substring(5);
                    string hookName = $"{target}@{Outer(t).Name}.{m.Name}";
                    int seq = _seq++;
                    if (_hookFilter == "none" || _hookFilter.StartsWith("range:") && !InRange(seq) || _hookFilter != "all" && !_hookFilter.StartsWith("range:") && !hookName.StartsWith(_hookFilter)) continue;
                    int id = HookNames.Count;
                    HookNames.Add(hookName);
                    try
                    {
                        ILHooks.Add(new ILHook(m, il =>
                        {
                            var c = new ILCursor(il);
                            c.Emit(OpCodes.Ldc_I4, id);
                            c.Emit(OpCodes.Call, enter);
                            while (c.TryGotoNext(MoveType.AfterLabel, i => i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference r && r.Name == "Invoke" && r.DeclaringType.Name.StartsWith("orig_")))
                            {
                                c.Emit(OpCodes.Call, pause);
                                c.Index++;
                                c.Emit(OpCodes.Call, resume);
                            }
                            c.Index = 0;
                            while (c.TryGotoNext(MoveType.AfterLabel, i => i.OpCode == OpCodes.Ret))
                            {
                                c.Emit(OpCodes.Ldc_I4, id);
                                c.Emit(OpCodes.Call, exit);
                                c.Index++;
                            }
                        }));
                        ok++;
                    }
                    catch (Exception e) { bad++; if (bad <= 5) Runner.Write($"LAG ilhook {HookNames[id]} failed: {e.Message}"); }
                }
            }
            Runner.Write($"LAG instrumented {ok} mod hook methods ({bad} failed)");
        }

        private static Type Outer(Type t)
        {
            while (t.DeclaringType != null && (t.Name.StartsWith("<") || t.IsDefined(typeof(CompilerGeneratedAttribute), false))) t = t.DeclaringType;
            return t;
        }

        private static IEnumerable<MethodInfo> Overrides(Type root, string name, Type[] args)
        {
            foreach (Type t in root.Assembly.GetTypes().Concat(Core.ModTypes.All).Distinct())
            {
                if (!root.IsAssignableFrom(t) || t.ContainsGenericParameters) continue;
                MethodInfo m = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, args, null);
                if (m != null && !m.IsAbstract) yield return m;
            }
        }

        // 子类 override 会调 base，只在最外层计时，免得重复入账。HUD 部件的 Draw(float) 另配委托类型。
        private static void HookAll(Type root, string name, string prefix, bool drawArg = false)
        {
            int n = 0;
            foreach (MethodInfo m in Overrides(root, name, drawArg ? new[] { typeof(float) } : Type.EmptyTypes))
            {
                try
                {
                    var keys = new Keys(prefix);
                    if (drawArg)
                        Hooks.Add(new Hook(m, (Action<Action<object, float>, object, float>)((orig, self, ts) =>
                        {
                            Frame f = Begin();
                            try { orig(self, ts); }
                            finally { End(f, keys.Of(self), self); }
                        })));
                    else
                        Hooks.Add(new Hook(m, (Action<Action<object>, object>)((orig, self) =>
                        {
                            if (_depth > 0) { orig(self); return; }
                            _depth++;
                            Frame f = Begin();
                            try { orig(self); }
                            finally { End(f, keys.Of(self), self); _depth--; }
                        })));
                    n++;
                }
                catch (Exception e) { Runner.Write($"LAG hook {m.DeclaringType.Name}.{name} failed: {e.Message}"); }
            }
            Runner.Write($"LAG hooked {n} {root.Name}.{name}");
        }

        private static void HookStatic(Type t, string name, string key)
        {
            MethodInfo m = t.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            Hooks.Add(new Hook(m, (Action<Action<RainWorldGame>, RainWorldGame>)((orig, g) =>
            {
                _inBoss++;
                Frame f = Begin();
                try { orig(g); }
                finally { End(f, key, null); _inBoss--; }
            })));
        }

        private static void HookLoad(MethodInfo m, bool texture)
        {
            if (m == null) { Runner.Write("LAG load hook missing"); return; }
            Hooks.Add(texture
                ? new Hook(m, (Func<Func<string, Texture2D>, string, Texture2D>)((orig, s) => Load(() => orig(s), s)))
                : new Hook(m, (Func<Func<string, AudioClip>, string, AudioClip>)((orig, s) => Load(() => orig(s), s))));
        }

        private static T Load<T>(Func<T> run, string what)
        {
            if (OffMain) return run();
            var sw = Stopwatch.StartNew();
            T r = run();
            double ms = sw.Elapsed.TotalMilliseconds;
            if (ms < 0.1) return r;
            _loads++;
            _loadMs += ms;
            _loadMax = Math.Max(_loadMax, ms);
            Add("load", ms);
            if (ms > 5) Runner.Write($"LAG load {what} {ms:0.0} ms");
            return r;
        }

        private static void Book(string kind, double ms, int gc, List<double> win)
        {
            win.Add(ms);
            bool tick = kind == "tick";
            double known = 0;
            if (tick) known = Get("room") + Get("boss");
            else foreach (var k in Parts) if (k.Key.StartsWith("d:", StringComparison.Ordinal)) known += k.Value;
            Parts[tick ? "rest:tick" : "rest:draw"] = Math.Max(0, ms - known);
            if (gc > 0) Parts[tick ? "gc:tick" : "gc:draw"] = gc;
            foreach (var k in Parts)
            {
                if (k.Key == "room" || k.Key.StartsWith("gc:")) continue;
                Acc(Total, k.Key, k.Value);
                if (_ticks > Window && (!Peak.TryGetValue(k.Key, out double p) || k.Value > p)) Peak[k.Key] = k.Value;
            }
            if (ms <= 25) return;
            foreach (var k in Parts) if (k.Key != "room") Acc(Spike, k.Key, k.Value);
            var top = Parts.Where(k => k.Key != "room").OrderByDescending(k => k.Value).Take(7);
            Runner.Write($"LAG {kind} {ms:0.0} ms gc+{gc} | {string.Join(", ", top.Select(k => $"{k.Key} {k.Value:0.0}"))}");
        }

        private static double Get(string k) => Parts.TryGetValue(k, out double v) ? v : 0;

        private static void Acc(Dictionary<string, double> d, string k, double v)
        {
            d.TryGetValue(k, out double o);
            d[k] = o + v;
        }

        private static string Dist(List<double> v)
        {
            if (v.Count == 0) return "-";
            var s = v.OrderBy(x => x).ToList();
            double P(double q) => s[Math.Min(s.Count - 1, (int)(q * s.Count))];
            return $"n {s.Count} avg {s.Average():0.00} p95 {P(0.95):0.0} p99 {P(0.99):0.0} max {s[s.Count - 1]:0.0} >25 {s.Count(x => x > 25)}";
        }

        private static void Summary(RainWorldGame game)
        {
            Room room = game.cameras[0].room;
            Runner.Write($"LAG window @{_ticks}: tick {Dist(WinTicks)}; draw {Dist(WinDraws)}; frame interval {Dist(WinFrames)}; gc +{GC.CollectionCount(0) - _gc0}, heap {GC.GetTotalMemory(false) / 1048576.0:0} MB; loads {_loads} total {_loadMs:0} ms max {_loadMax:0.0}");
            WinTicks.Clear(); WinDraws.Clear(); WinFrames.Clear();
            if (room != null)
            {
                var objs = room.updateList.GroupBy(o => o.GetType().Name).OrderByDescending(g => g.Count()).Take(14).Select(g => $"{g.Key} {g.Count()}");
                Runner.Write($"LAG objects: updateList {room.updateList.Count}, drawables {room.drawableObjects.Count}, creatures {room.abstractRoom.creatures.Count}: {string.Join(", ", objs)}");
            }
            double all = _allTickMs + _allDrawMs;
            Runner.Write($"LAG run so far: tick {Dist(AllTicks)}; frame interval {Dist(AllFrames)}; tick total {_allTickMs:0} ms, draw total {_allDrawMs:0} ms; frame interval when gc ran {Dist(GcFrames)}");
            Runner.Write($"LAG share of tick+draw: {string.Join(", ", Total.Where(k => !k.Key.StartsWith("hook:")).OrderByDescending(k => k.Value).Take(24).Select(k => $"{k.Key} {k.Value / all * 100:0.0}%"))}");
            Runner.Write($"LAG mod hooks (exclusive, share of tick+draw): {string.Join(", ", Total.Where(k => k.Key.StartsWith("hook:")).OrderByDescending(k => k.Value).Take(30).Select(k => $"{k.Key.Substring(5)} {k.Value / all * 100:0.00}%"))}");
            Runner.Write($"LAG outside-room mod hooks: tick {Total.GetOrZero("outhook:tick") / all * 100:0.0}% of rest:tick {Total.GetOrZero("rest:tick") / all * 100:0.0}%; draw {Total.GetOrZero("outhook:draw") / all * 100:0.0}% of rest:draw {Total.GetOrZero("rest:draw") / all * 100:0.0}%; frame-level {Total.GetOrZero("outhook:frame"):0} ms");
            Runner.Write($"LAG per-frame peak after warm-up: {string.Join(", ", Peak.OrderByDescending(k => k.Value).Take(16).Select(k => $"{k.Key} {k.Value:0.0}"))}");
            Runner.Write($"LAG first call (first-ever ms / steady avg ms / later instances' first call avg,max ms): {string.Join(", ", Stats.Where(k => k.Value.First > 3).OrderByDescending(k => k.Value.First).Take(30).Select(k => $"{k.Key} {k.Value.First:0.0}/{(k.Value.N > 1 ? (k.Value.Ms - k.Value.First) / (k.Value.N - 1) : 0):0.00}/{(LaterFirst.TryGetValue(k.Key, out Stat l) ? $"{l.Ms / l.N:0.0},{l.First:0.0} x{l.N}" : "-")}"))}");
            Runner.Write($"LAG spawn: {string.Join(", ", Stats.Where(k => k.Key.StartsWith("realize:") || k.Key.StartsWith("igm:") || k.Key.StartsWith("leaser:")).OrderByDescending(k => k.Value.First).Take(30).Select(k => $"{k.Key} first {k.Value.First:0.0} later avg {(k.Value.N > 1 ? (k.Value.Ms - k.Value.First) / (k.Value.N - 1) : 0):0.0} n{k.Value.N}"))}");
            double spike = Spike.Values.Sum();
            if (spike > 0) Runner.Write($"LAG share of >25ms spikes: {string.Join(", ", Spike.Where(k => !k.Key.StartsWith("gc:")).OrderByDescending(k => k.Value).Take(20).Select(k => $"{k.Key} {k.Value:0}ms"))}; gc in spikes: tick {Spike.GetOrZero("gc:tick")}, draw {Spike.GetOrZero("gc:draw")}");
        }

        private static double GetOrZero(this Dictionary<string, double> d, string k) => d.TryGetValue(k, out double v) ? v : 0;
    }
}
