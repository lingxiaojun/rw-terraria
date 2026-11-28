using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using RWCustom;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 大栈后台线程，供深递归的逐拍展开使用，主线程要的决策优先。
    internal sealed class NavThreads : System.Threading.Tasks.TaskScheduler
    {
        private static readonly System.Threading.CancellationTokenSource stop = new System.Threading.CancellationTokenSource();
        internal static readonly NavThreads Pool = new NavThreads(int.TryParse(Environment.GetEnvironmentVariable("NAVTHREADS"), out int n) && n > 0 ? Math.Max(2, n + 1) : Math.Max(2, Environment.ProcessorCount - 1));
        internal static readonly System.Threading.Tasks.ParallelOptions Options = new System.Threading.Tasks.ParallelOptions { TaskScheduler = Pool, MaxDegreeOfParallelism = Math.Max(1, Pool.count - 1), CancellationToken = stop.Token };
        // 游戏里随地形改动的补丁：粗修两个线程，精确更新一个，配置差的电脑也不跟游戏抢；整张建图仍用 Options
        internal static readonly System.Threading.Tasks.ParallelOptions Quick = new System.Threading.Tasks.ParallelOptions { TaskScheduler = Pool, MaxDegreeOfParallelism = 2, CancellationToken = stop.Token };
        internal static readonly System.Threading.Tasks.ParallelOptions Patch = new System.Threading.Tasks.ParallelOptions { TaskScheduler = Pool, MaxDegreeOfParallelism = 1, CancellationToken = stop.Token };
        // 0 主线程在等的、1 普通、2 建图；按序先取。不用 BlockingCollection：它的 TakeFromAny 每次空闲等待都要新建一套等待句柄和取消登记
        private readonly Queue<System.Threading.Tasks.Task>[] queues = Enumerable.Range(0, 3).Select(_ => new Queue<System.Threading.Tasks.Task>()).ToArray();
        private readonly int count;
        private readonly (System.Threading.Thread thread, System.Threading.Tasks.Task task)[] running;
        [ThreadStatic] private static bool mine, waiting, building;

        private NavThreads(int n)
        {
            count = n; running = new (System.Threading.Thread, System.Threading.Tasks.Task)[n];
            var threads = Enumerable.Range(0, n).Select(i => new System.Threading.Thread(() =>
            {
                mine = true;
                while (Take(out var t, out int k))
                {
                    building = k == 2; running[i].task = t; TryExecuteTask(t); running[i].task = null;
                }
            }) { IsBackground = true, Name = "nav", Priority = System.Threading.ThreadPriority.BelowNormal }).ToList();
            for (int i = 0; i < n; i++) running[i].thread = threads[i];
            stop.Token.Register(() => { lock (queues) System.Threading.Monitor.PulseAll(queues); });
            threads.ForEach(t => t.Start());
            Application.quitting += () => { stop.Cancel(); foreach (var t in threads) t.Join(2000); };
        }

        internal static bool Stopping => stop.IsCancellationRequested;

        public override int MaximumConcurrencyLevel => count;
        protected override void QueueTask(System.Threading.Tasks.Task t)
        {
            lock (queues)
            {
                queues[waiting ? 0 : building ? 2 : 1].Enqueue(t);
                System.Threading.Monitor.Pulse(queues);
            }
        }

        private bool Take(out System.Threading.Tasks.Task t, out int k)
        {
            lock (queues)
                while (true)
                {
                    if (stop.IsCancellationRequested) { t = null; k = -1; return false; }
                    for (k = 0; k < queues.Length; k++)
                        if (queues[k].Count > 0) { t = queues[k].Dequeue(); return true; }
                    System.Threading.Monitor.Wait(queues);
                }
        }
        protected override bool TryExecuteTaskInline(System.Threading.Tasks.Task t, bool queued) => TryExecuteTask(t);

        internal static void Await(System.Threading.Tasks.Task t)
        {
            if (mine) { ((IAsyncResult)t).AsyncWaitHandle.WaitOne(); return; }
            try
            {
                while (!t.Wait(2))
                    foreach (var (thread, task) in Pool.running)
                        if (task == t && thread.Priority != System.Threading.ThreadPriority.Normal)
                        {
                            thread.Priority = System.Threading.ThreadPriority.Normal;
                            try { ((IAsyncResult)t).AsyncWaitHandle.WaitOne(); } finally { thread.Priority = System.Threading.ThreadPriority.BelowNormal; }
                        }
            }
            catch (AggregateException) { }
        }
        protected override IEnumerable<System.Threading.Tasks.Task> GetScheduledTasks() { lock (queues) return queues.SelectMany(q => q.ToArray()).ToArray(); }

        private static readonly List<Action> line = new List<Action>();
        private static int lead; private static bool busy;
        internal static System.Threading.Tasks.Task<T> Next<T>(Func<T> f, bool first = false)
        {
            var t = new System.Threading.Tasks.TaskCompletionSource<T>();
            void Build() { building = true; try { t.SetResult(f()); } catch (Exception e) { t.SetException(e); } finally { building = false; } }
            lock (line)
            {
                line.Insert(first ? lead++ : line.Count, Build);
                if (!busy) { busy = true; Run(Pump); }
            }
            return t.Task;
        }

        private static int Pump()
        {
            while (true)
            {
                Action a;
                lock (line) { if (line.Count == 0) { busy = false; return 0; } a = line[0]; line.RemoveAt(0); if (lead > 0) lead--; }
                a();
            }
        }

        internal static System.Threading.Tasks.Task<T> Run<T>(Func<T> f) => System.Threading.Tasks.Task.Factory.StartNew(f, System.Threading.CancellationToken.None, System.Threading.Tasks.TaskCreationOptions.None, Pool);

        internal static System.Threading.Tasks.Task<T> Low<T>(Func<T> f)
        {
            var t = new System.Threading.Tasks.Task<T>(f);
            bool was = building; building = true;
            try { t.Start(Pool); } finally { building = was; }
            return t;
        }

        internal static T Wait<T>(Func<T> f) { if (mine) return f(); var t = First(f); Await(t); return t.Result; }

        internal static System.Threading.Tasks.Task<T> First<T>(Func<T> f)
        {
            var t = new System.Threading.Tasks.Task<T>(f);
            waiting = true;
            try { t.Start(Pool); } finally { waiting = false; }
            return t;
        }

        internal static string Queue { get { int busyThreads = 0; foreach (var r in Pool.running) if (r.task != null) busyThreads++; lock (line) return $"排队先{Pool.queues[0].Count}常{Pool.queues[1].Count}低{Pool.queues[2].Count}建图{line.Count} 忙{busyThreads}/{Pool.count}"; } }
    }
}
