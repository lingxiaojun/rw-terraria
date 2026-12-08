using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RwTerraria.Tribes
{
    // 导航后台线程：普通计算先于建图内的并行段；整间建图另排一条队，一次只建一张。
    internal sealed class NavThreads : System.Threading.Tasks.TaskScheduler
    {
        private static readonly System.Threading.CancellationTokenSource stop = new System.Threading.CancellationTokenSource();
        internal static readonly NavThreads Pool = new NavThreads(int.TryParse(Environment.GetEnvironmentVariable("NAVTHREADS"), out int n) && n > 0 ? Math.Max(2, n + 1) : Math.Max(2, Environment.ProcessorCount - 1));
        internal static readonly System.Threading.Tasks.ParallelOptions Options = new System.Threading.Tasks.ParallelOptions { TaskScheduler = Pool, MaxDegreeOfParallelism = Math.Max(1, Pool.count - 1), CancellationToken = stop.Token };
        private readonly Queue<System.Threading.Tasks.Task>[] queues = Enumerable.Range(0, 2).Select(_ => new Queue<System.Threading.Tasks.Task>()).ToArray();
        private readonly int count;
        private readonly System.Threading.Tasks.Task[] running;
        [ThreadStatic] private static bool building;

        private NavThreads(int n)
        {
            count = n; running = new System.Threading.Tasks.Task[n];
            var threads = Enumerable.Range(0, n).Select(i => new System.Threading.Thread(() =>
            {
                while (Take(out var t, out int k))
                {
                    building = k == 1; running[i] = t; TryExecuteTask(t); running[i] = null;
                }
            }) { IsBackground = true, Name = "nav", Priority = System.Threading.ThreadPriority.BelowNormal }).ToList();
            stop.Token.Register(() => { lock (queues) System.Threading.Monitor.PulseAll(queues); });
            threads.ForEach(t => t.Start());
            Application.quitting += () => { stop.Cancel(); foreach (var t in threads) t.Join(2000); };
        }

        public override int MaximumConcurrencyLevel => count;
        protected override void QueueTask(System.Threading.Tasks.Task t)
        {
            lock (queues)
            {
                queues[building ? 1 : 0].Enqueue(t);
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

        internal static string Queue { get { int busyThreads = 0; foreach (var r in Pool.running) if (r != null) busyThreads++; lock (line) return $"排队常{Pool.queues[0].Count}低{Pool.queues[1].Count}建图{line.Count} 忙{busyThreads}/{Pool.count}"; } }
    }
}
