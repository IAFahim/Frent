using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// How a parallel call splits its work. <c>default</c> means: up to <see cref="Environment.ProcessorCount"/> threads,
    /// at least <see cref="DefaultMinItemsPerThread"/> entities (or items) per thread, about
    /// <see cref="DefaultBatchesPerThread"/> batches per thread. Blittable; a plain value.
    /// </summary>
    public struct ScheduleOptions
    {
        /// <summary>Default minimum number of entities (items) a thread must get before another thread joins.</summary>
        public const int DefaultMinItemsPerThread = 16 * 1024;

        /// <summary>Default number of batches per thread (more batches balance better, fewer cost less).</summary>
        public const int DefaultBatchesPerThread = 8;

        /// <summary>Upper bound on threads, the calling thread included. 0 = <see cref="Environment.ProcessorCount"/>.</summary>
        public int MaxThreads;

        /// <summary>
        /// Minimum entities (items) per thread before a sleeping helper thread is woken. Work below twice this runs on the
        /// calling thread only, so small queries do not pay for waking threads, unless helpers are still awake from a
        /// parallel call just before (or a stream of small calls keeps them awake): those join from
        /// 1/<see cref="AwakeDivisor"/> of this. 0 = <see cref="DefaultMinItemsPerThread"/>; 1 = always split.
        /// </summary>
        public int MinItemsPerThread;

        /// <summary>Batches handed out per thread. 0 = <see cref="DefaultBatchesPerThread"/>.</summary>
        public int BatchesPerThread;

        /// <summary>Options with a thread limit and default thresholds.</summary>
        public static ScheduleOptions Threads(int maxThreads) => new ScheduleOptions { MaxThreads = maxThreads };

        /// <summary>Options with a thread limit and a minimum amount of work per thread.</summary>
        public static ScheduleOptions Threads(int maxThreads, int minItemsPerThread)
            => new ScheduleOptions { MaxThreads = maxThreads, MinItemsPerThread = minItemsPerThread };

        /// <summary>
        /// Splits <paramref name="units"/> work units that hold <paramref name="items"/> items (entities) in total:
        /// returns the thread count (1 = run inline) and the batch size in units.
        /// </summary>
        internal readonly int Plan(long items, int units, out int batch)
        {
            int threads = !ThreadSupport.Available ? 1 : MaxThreads > 0 ? Math.Min(MaxThreads, 256) : Environment.ProcessorCount;
            long minPer = MinItemsPerThread > 0 ? MinItemsPerThread : DefaultMinItemsPerThread;
            int workers = Workers(items, units, threads, minPer);
            batch = Batch(workers, units);
            return workers;
        }

        /// <summary>
        /// Helper threads that are awake already (a parallel call ended less than <see cref="WorkerPool.SpinMicroseconds"/>
        /// ago) join from <see cref="MinItemsPerThread"/> / <see cref="AwakeDivisor"/> items per thread: they cost no wake-up.
        /// </summary>
        internal const int AwakeDivisor = 8;

        /// <summary>
        /// <see cref="Plan"/> for a run: the thread count, the batch size in units, and in <paramref name="wake"/> how many
        /// helpers may be woken from sleep (the <see cref="Plan"/> count minus the caller). Below twice
        /// <see cref="MinItemsPerThread"/> no thread is woken, but helpers that are awake anyway join work of at least
        /// twice <see cref="MinItemsPerThread"/> / <see cref="AwakeDivisor"/>.
        /// </summary>
        internal readonly int PlanRun(long items, int units, out int batch, out int wake)
        {
            int threads = !ThreadSupport.Available ? 1 : MaxThreads > 0 ? Math.Min(MaxThreads, 256) : Environment.ProcessorCount;
            long minPer = MinItemsPerThread > 0 ? MinItemsPerThread : DefaultMinItemsPerThread;
            int cold = Workers(items, units, threads, minPer);
            int workers = cold;
            long awakeMin = Math.Max(1, minPer / AwakeDivisor);
            wake = cold - 1;
            if (cold < threads && cold < units && items / awakeMin > cold)
            {
                int hot = Workers(items, units, threads, awakeMin);
                int awake = WorkerPool.AwakeCount;
                if (awake >= cold)
                {
                    workers = Math.Min(hot, 1 + awake);
                }
                else if (cold == 1 && WorkerPool.SmallRunsInARow())
                {
                    // a stream of small runs (each less than the workers' spin time after the previous one): wake the
                    // helpers once (one syscall for the caller, the rest cascade); they stay awake for the next runs
                    workers = hot;
                    wake = hot - 1;
                }
            }
            batch = Batch(workers, units);
            return workers;
        }

        private static int Workers(long items, int units, int threads, long minPer)
        {
            long byWork = items / minPer;
            int workers = (int)Math.Max(1, Math.Min(threads, byWork));
            if (workers > units) workers = units;
            return workers < 1 ? 1 : workers;
        }

        private readonly int Batch(int workers, int units)
        {
            int perThread = BatchesPerThread > 0 ? BatchesPerThread : DefaultBatchesPerThread;
            long batches = (long)workers * perThread;
            return workers == 1 ? units : (int)Math.Max(1, (units + batches - 1) / batches);
        }
    }

    /// <summary>A range body run by <see cref="ParallelRunner{TBody}"/>: processes units [start, end).</summary>
    internal interface IRangeBody
    {
        void Execute(int start, int end, int threadIndex);
    }

    /// <summary>
    /// A small, stable, process-wide index per thread that runs Frent.Native parallel work, in [0, <see cref="Capacity"/>),
    /// or -1 once all indices are taken. Indices of threads that ended are reused (released by a finalizer).
    /// Main-thread / .NET runner code only; jobs receive the value through <see cref="ChunkView.ThreadIndex"/>.
    /// </summary>
    internal static class JobThreadIndex
    {
        public const int Capacity = 128;

        [ThreadStatic] private static Holder? t_holder;
        private static readonly object s_lock = new object();
        private static readonly Stack<int> s_free = new Stack<int>();
        private static int s_next;

        private sealed class Holder
        {
            public readonly int Index;
            public Holder(int index) => Index = index;
            ~Holder()
            {
                if (Index < 0) return;
                lock (s_lock) s_free.Push(Index);
            }
        }

        public static int Current
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                Holder? h = t_holder;
                return h != null ? h.Index : Assign();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int Assign()
        {
            int index;
            lock (s_lock)
            {
                if (s_free.Count > 0) index = s_free.Pop();
                else if (s_next < Capacity) index = s_next++;
                else index = -1;
            }
            t_holder = new Holder(index);
            return index;
        }
    }

    internal static class ParallelRunnerInfo
    {
#if NETCOREAPP3_0_OR_GREATER
        /// <summary>True when scheduling does not allocate (IThreadPoolWorkItem). netstandard2.1 allocates one small thread-pool callback object per helper.</summary>
        public const bool AllocationFree = true;
#else
        public const bool AllocationFree = false;
#endif
    }

    /// <summary>Work that <see cref="WorkerPool"/> threads join: one parallel run's helper entry point.</summary>
    internal interface IPoolWork
    {
        /// <summary>Joins the run as pool worker <paramref name="worker"/>.</summary>
        void Execute(int worker);
    }

    /// <summary>
    /// Process-wide dedicated helper threads for <see cref="ParallelRunner{TBody}"/> (.NET main-thread runner code, never
    /// called from Burst). <see cref="Environment.ProcessorCount"/> - 1 background threads are created on first use.
    /// <para>
    /// After a run a worker keeps polling for the next one for <see cref="SpinMicroseconds"/> before it blocks, so
    /// back-to-back parallel calls (systems in a frame, benchmark loops) find their helpers awake: joining costs a cache
    /// miss, not a thread-pool queue and a wake-up syscall. Waking a blocked worker is expensive (a futex syscall and an
    /// inter-processor interrupt, several microseconds on a VM), so the dispatcher wakes at most one sleeper itself and
    /// every woken worker wakes the next one before it starts working (a wake cascade): the calling thread pays for one
    /// syscall at most and starts on its own share right away. A run may ask awake workers to help without waking any
    /// sleeper (small work, see <see cref="ScheduleOptions"/>).
    /// </para>
    /// One run uses the pool at a time; a run that finds it taken (a nested call from a job, or another thread scheduling
    /// at the same time) uses the .NET thread pool. A worker that is late for a run joins whatever the runner it reads is
    /// doing, which <see cref="ParallelRunner{TBody}"/> makes harmless (a closed run turns it away).
    /// </summary>
    internal static class WorkerPool
    {
        /// <summary>How long an idle worker polls for the next run before it blocks.</summary>
        public const int SpinMicroseconds = 50;

        private sealed class Worker
        {
            public int Sleeping; // 1 while blocked (or about to block) on Wake; whoever swaps it to 0 must set Wake
            public readonly ManualResetEventSlim Wake = new ManualResetEventSlim(false, spinCount: 1);
            // keep the Sleeping fields of different workers on different cache lines
#pragma warning disable CS0169
            private long _p0, _p1, _p2, _p3, _p4, _p5, _p6;
#pragma warning restore CS0169
        }

        private static readonly object s_initLock = new object();
        private static Worker[]? s_workers;
        private static int s_busy;            // 1 while a run owns the pool
        private static IPoolWork? s_item;      // the current run (read by workers after they see a new generation)
        private static int s_wanted;           // workers [0, s_wanted) may join the current run
        private static int s_wakeLimit;        // of those, sleepers [0, s_wakeLimit) are woken (cascade)
        private static long s_generation;      // bumped once per run
        private static int s_sleeping;         // number of blocked workers (approximate between updates)
        private static readonly long s_spinTicks = Math.Max(1, System.Diagnostics.Stopwatch.Frequency * SpinMicroseconds / 1_000_000);

        /// <summary>Number of pool threads (0 on a single-core machine).</summary>
        public static int Count
        {
            get
            {
                Worker[]? w = Volatile.Read(ref s_workers);
                return w != null ? w.Length : Init();
            }
        }

        /// <summary>
        /// Workers that are polling for work right now and so join a run without a wake-up (a racy estimate; 0 while
        /// another run owns the pool).
        /// </summary>
        public static int AwakeCount
        {
            get
            {
                Worker[]? w = Volatile.Read(ref s_workers);
                if (w == null || Volatile.Read(ref s_busy) != 0) return 0;
                int awake = w.Length - Volatile.Read(ref s_sleeping);
                return awake < 0 ? 0 : awake;
            }
        }

        private static long s_lastSmallRun; // timestamp of the last small run that found the helpers asleep
        private static readonly long s_streamTicks = s_spinTicks;

        /// <summary>
        /// Called by a small run (below the wake-up threshold) that found no awake helper: true when the previous such
        /// run started less than <see cref="SpinMicroseconds"/> ago. Waking the helpers then pays off, because the next
        /// run will find them still polling.
        /// </summary>
        public static bool SmallRunsInARow()
        {
            if (Count == 0) return false;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            long last = Interlocked.Exchange(ref s_lastSmallRun, now);
            return now - last < s_streamTicks;
        }

        private static int Init()
        {
            lock (s_initLock)
            {
                if (s_workers != null) return s_workers.Length;
                int n = ThreadSupport.Available ? Math.Max(0, Math.Min(Environment.ProcessorCount - 1, JobThreadIndex.Capacity / 2)) : 0;
                var workers = new Worker[n];
                for (int i = 0; i < n; i++)
                {
                    workers[i] = new Worker();
                    workers[i].Wake.Wait(0); // allocate the event's internals now, not on a later Set/Wait
                }
                for (int i = 0; i < n; i++)
                {
                    int index = i;
                    var t = new Thread(() => Loop(workers, index)) { IsBackground = true, Name = "Frent.Native worker " + i };
                    t.Start();
                }
                Volatile.Write(ref s_workers, workers);
                return n;
            }
        }

        /// <summary>
        /// Claims the pool and offers <paramref name="item"/> to every worker (the runner admits at most
        /// <paramref name="helpers"/> at a time); blocked workers with an index below <paramref name="wakeLimit"/> are
        /// woken. Returns min(helpers, pool size) (0 = the pool is taken or empty; then nothing was claimed). Pair a non-zero result with
        /// <see cref="Release"/> once the run is closed.
        /// </summary>
        public static int TryDispatch(IPoolWork item, int helpers, int wakeLimit)
        {
            int count = Count;
            if (count == 0 || helpers <= 0) return 0;
            if (Interlocked.CompareExchange(ref s_busy, 1, 0) != 0) return 0;
            int wanted = helpers < count ? helpers : count;
            s_item = item;
            s_wanted = count; // every awake worker may try; the runner admits at most `helpers` at a time
            s_wakeLimit = wakeLimit < count ? wakeLimit : count;
            Interlocked.Increment(ref s_generation); // full fence: publishes the fields above, then WakeNext reads Sleeping
            WakeNext(s_workers!, 0);
            return wanted;
        }

        /// <summary>Wakes the first blocked worker in [from, s_wakeLimit), if any (one syscall at most).</summary>
        private static void WakeNext(Worker[] workers, int from)
        {
            int limit = Volatile.Read(ref s_wakeLimit);
            for (int i = from; i < limit; i++)
            {
                Worker w = workers[i];
                if (Volatile.Read(ref w.Sleeping) != 0 && Interlocked.Exchange(ref w.Sleeping, 0) != 0)
                {
                    w.Wake.Set();
                    return;
                }
            }
        }

        /// <summary>Gives the pool back after a run that <see cref="TryDispatch"/> handed out was closed.</summary>
        public static void Release()
        {
            s_item = null;
            s_wanted = 0;
            Volatile.Write(ref s_busy, 0);
        }

        private static void Loop(Worker[] workers, int index)
        {
            Worker me = workers[index];
            long seen = Volatile.Read(ref s_generation);
            while (true)
            {
                long g = Volatile.Read(ref s_generation);
                bool woken = false;
                if (g == seen)
                {
                    // poll for the next run, then block
                    long start = System.Diagnostics.Stopwatch.GetTimestamp();
                    int spins = 0;
                    while ((g = Volatile.Read(ref s_generation)) == seen)
                    {
                        Thread.SpinWait(1);
                        if ((++spins & 31) == 0 && System.Diagnostics.Stopwatch.GetTimestamp() - start > s_spinTicks) break;
                    }
                    if (g == seen)
                    {
                        me.Wake.Reset();
                        Interlocked.Increment(ref s_sleeping);
                        Interlocked.Exchange(ref me.Sleeping, 1); // full fence, then re-check (pairs with TryDispatch)
                        if (Volatile.Read(ref s_generation) == seen)
                        {
                            me.Wake.Wait();
                            woken = true;
                        }
                        Interlocked.Exchange(ref me.Sleeping, 0);
                        Interlocked.Decrement(ref s_sleeping);
                        g = Volatile.Read(ref s_generation);
                        if (g == seen) continue; // stale wake
                    }
                }
                seen = g;
                if (index >= Volatile.Read(ref s_wanted)) continue;
                IPoolWork? item = Volatile.Read(ref s_item);
                if (item == null) continue;
                if (woken) WakeNext(workers, index + 1); // pass the wake-up on before working
                try { item.Execute(index); }
                catch (Exception) { } // ParallelRunner.Execute records job exceptions itself
            }
        }
    }

    /// <summary>
    /// Runs a range body over [0, total) on the calling thread plus up to <c>helpers</c> helper threads: the dedicated
    /// <see cref="WorkerPool"/> threads when the pool is free, otherwise .NET thread-pool threads.
    /// <para>
    /// The units are split into one contiguous partition per thread, and each partition hands out batches through its own
    /// atomic cursor. The caller starts on partition 0 and pool worker i on partition i + 1, so consecutive runs over the
    /// same query give every thread the same chunks again and the data stays in that core's cache (a 100k-entity pass
    /// fits in four L2 caches but not in one). A thread that finishes its partition steals batches from the next ones, so
    /// a late or slow helper only shifts work, never holds it.
    /// </para>
    /// The caller works too, and it only waits for helpers that actually joined: a helper that starts after the work is
    /// gone leaves without touching it. So a small job never waits for a thread to wake up, and nested or concurrent calls
    /// cannot deadlock on a busy pool. A few pooled runners per body type (8 slots); steady-state calls do not allocate on .NET Core 3+.
    /// </summary>
    internal sealed class ParallelRunner<TBody> : IPoolWork
#if NETCOREAPP3_0_OR_GREATER
        , IThreadPoolWorkItem
#endif
        where TBody : struct, IRangeBody
    {
        private const int OpenBit = 1 << 30;
        /// <summary>How long the caller spins for its helpers' last batches before it blocks.</summary>
        private const int FinishSpinMicroseconds = 200;
        private static readonly long s_finishSpinTicks = Math.Max(1, System.Diagnostics.Stopwatch.Frequency * FinishSpinMicroseconds / 1_000_000);
        /// <summary>Ints per counter slot: every counter that threads write sits on its own 64-byte line.</summary>
        private const int Stride = 16;
        private const int StateSlot = 0;   // OpenBit while the run accepts helpers; low bits = helpers currently working
        private const int JoinSlot = 1;    // thread-pool helpers take partition numbers from here
        private const int FirstCursor = 2; // cursor of partition p at slot FirstCursor + p: next unit to hand out

        // a few pooled runners per body type, so jobs of one type that run at the same time (async jobs) do not allocate
        private static readonly ParallelRunner<TBody>?[] s_pool = new ParallelRunner<TBody>?[8];

        private TBody _body;
        private int _total;
        private int _batch;
        private int _parts;
        private int _maxHelpers;
        private Exception? _error;
        private int[] _counters = new int[(FirstCursor + 4) * Stride];
        private readonly ManualResetEventSlim _done = new ManualResetEventSlim(false, spinCount: 1);
#if !NETCOREAPP3_0_OR_GREATER
        private readonly WaitCallback _callback;
#endif

        private ParallelRunner()
        {
#if !NETCOREAPP3_0_OR_GREATER
            _callback = _ => Execute();
#endif
            // The event allocates its lock object the first time a Wait has to block; do that once here (a 1 ms timed-out
            // wait) so a later Run never allocates, whether or not its helpers finish before the caller waits.
            _done.Wait(1);
        }

        /// <summary>Runs the body; exceptions (from any thread) are rethrown wrapped in an <see cref="AggregateException"/>.</summary>
        public static void Run(ref TBody body, int total, int batch, int helpers) => Run(ref body, total, batch, helpers, helpers);

        /// <summary>
        /// <see cref="Run(ref TBody, int, int, int)"/> where only <paramref name="wakeLimit"/> of the
        /// <paramref name="helpers"/> may be woken from sleep; the others help only if they are awake already.
        /// </summary>
        public static void Run(ref TBody body, int total, int batch, int helpers, int wakeLimit)
        {
            if (total <= 0) return;
            if (helpers <= 0 || batch >= total)
            {
                try
                {
                    body.Execute(0, total, JobThreadIndex.Current);
                }
                catch (Exception ex)
                {
                    throw new AggregateException("A parallel job threw.", ex);
                }
                return;
            }

            ParallelRunner<TBody> r = Rent();
            int parts = helpers + 1;
            if (parts > total) parts = total;
            int[] counters = r._counters;
            if (counters.Length < (FirstCursor + parts) * Stride)
                r._counters = counters = new int[(FirstCursor + parts) * Stride]; // grows once per runner, to the thread count
            for (int p = 0; p < parts; p++)
                counters[(FirstCursor + p) * Stride] = PartStart(p, parts, total);
            r._body = body;
            r._total = total;
            r._batch = batch;
            r._parts = parts;
            r._maxHelpers = helpers;
            r._error = null;
            r._done.Reset();
            counters[JoinSlot * Stride] = 0;
            Volatile.Write(ref counters[StateSlot * Stride], OpenBit); // publishes the fields above to joining helpers

            int pooled = WorkerPool.TryDispatch(r, helpers, wakeLimit);
            if (pooled > 0) counters[JoinSlot * Stride] = pooled; // thread-pool helpers (MaxThreads above the pool) come after the workers
            int queued = pooled > 0 ? helpers - pooled : (wakeLimit < helpers ? wakeLimit : helpers);
            for (int i = 0; i < queued; i++)
            {
#if NETCOREAPP3_0_OR_GREATER
                ThreadPool.UnsafeQueueUserWorkItem(r, preferLocal: false);
#else
                ThreadPool.UnsafeQueueUserWorkItem(r._callback, null);
#endif
            }

            try
            {
                r.Work(0);
            }
            catch (Exception ex)
            {
                r.Fail(ex);
            }

            // close: helpers that have not joined yet will not join; wait for the ones that did. Their last batches are
            // short, so spin first: blocking would add a wake-up to the end of every run.
            int active = Interlocked.Add(ref counters[StateSlot * Stride], -OpenBit);
            if (active != 0)
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                while (!r._done.IsSet)
                {
                    Thread.SpinWait(1);
                    if (System.Diagnostics.Stopwatch.GetTimestamp() - start > s_finishSpinTicks)
                    {
                        r._done.Wait();
                        break;
                    }
                }
            }
            if (pooled > 0) WorkerPool.Release();

            Exception? error = r._error;
            r._body = default;
            r._error = null;
            Return(r);
            if (error != null)
                throw new AggregateException("A parallel job threw.", error);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int PartStart(int p, int parts, int total) => (int)((long)p * total / parts);

        private static ParallelRunner<TBody> Rent()
        {
            ParallelRunner<TBody>?[] pool = s_pool;
            for (int i = 0; i < pool.Length; i++)
            {
                ParallelRunner<TBody>? r = Interlocked.Exchange(ref pool[i], null);
                if (r != null) return r;
            }
            return new ParallelRunner<TBody>();
        }

        private static void Return(ParallelRunner<TBody> r)
        {
            ParallelRunner<TBody>?[] pool = s_pool;
            for (int i = 0; i < pool.Length; i++)
                if (Interlocked.CompareExchange(ref pool[i], r, null) == null) return;
        }

        /// <summary>Thread-pool entry point.</summary>
        public void Execute() => Join(-1);

        /// <summary>Worker-pool entry point: worker i starts on partition i + 1.</summary>
        public void Execute(int worker) => Join(worker + 1);

        private void Join(int part)
        {
            int[] counters = Volatile.Read(ref _counters);
            ref int state = ref counters[StateSlot * Stride];
            int s;
            do
            {
                s = Volatile.Read(ref state);
                if ((s & OpenBit) == 0) return; // stale or late: the run is over
                if ((s & ~OpenBit) >= Volatile.Read(ref _maxHelpers)) return; // enough helpers (a late pool worker of another run)
            } while (Interlocked.CompareExchange(ref state, s + 1, s) != s);

            try
            {
                if (part < 0) part = Interlocked.Increment(ref counters[JoinSlot * Stride]);
                Work(part);
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
            finally
            {
                if (Interlocked.Decrement(ref state) == 0)
                    _done.Set();
            }
        }

        private void Fail(Exception ex)
        {
            Interlocked.CompareExchange(ref _error, ex, null);
            int[] counters = _counters;
            for (int p = 0; p < _parts; p++)
                Volatile.Write(ref counters[(FirstCursor + p) * Stride], int.MaxValue / 2); // stop handing out work
        }

        /// <summary>Takes batches from partition <paramref name="first"/> (mod the partition count), then from the others.</summary>
        private void Work(int first)
        {
            TBody body = _body; // per-thread copy
            int total = _total;
            int batch = _batch;
            int parts = _parts;
            int[] counters = _counters;
            int thread = JobThreadIndex.Current;
            int p = first % parts;
            for (int k = 0; k < parts; k++)
            {
                int end = PartStart(p + 1, parts, total);
                ref int cursor = ref counters[(FirstCursor + p) * Stride];
                while (Volatile.Read(ref cursor) < end)
                {
                    int start = Interlocked.Add(ref cursor, batch) - batch;
                    if (start >= end) break;
                    int stop = end - start > batch ? start + batch : end;
                    body.Execute(start, stop, thread);
                }
                if (++p == parts) p = 0;
            }
        }
    }

    /// <summary>Runs an <see cref="IChunkJob"/> over a range of a query's flat chunk list.</summary>
    internal unsafe struct ChunkJobBody<TJob> : IRangeBody where TJob : struct, IChunkJob
    {
        public TJob Job;
        public ChunkHeader** Chunks;
        public QueryData* Query;
        public uint Since; // the handle's change version (chunks the change filter rejects are skipped)
#if FRENT_SAFETY
        public ComponentAccess* SafetyAccess; // a scheduled job's declared access (null: not checked)
#endif

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Execute(int start, int end, int threadIndex)
        {
            bool change = Query->ChangeCount != 0;
            for (int i = start; i < end; i++)
            {
                ChunkHeader* c = Chunks[i];
                if (change && !WorldOps.ChunkPassesChange(Query, c->Archetype, c, Since)) continue;
                var view = new ChunkView(c, Query);
                view.ThreadIndex = threadIndex;
#if FRENT_SAFETY
                view._safetyAccess = SafetyAccess;
#endif
                Job.Execute(in view, i);
            }
        }
    }

    /// <summary>Runs an <see cref="IParallelForJob"/> over an index range.</summary>
    internal struct ParallelForBody<TJob> : IRangeBody where TJob : struct, IParallelForJob
    {
        public TJob Job;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Execute(int start, int end, int threadIndex) => Job.Execute(start, end, threadIndex);
    }

    /// <summary>
    /// The units of a parallel ForEach over a query's flat chunk list. With <see cref="Starts"/> null the units are whole
    /// chunks; otherwise they are flattened entity indices: <c>Starts[c]</c> is the first entity index of flat chunk c,
    /// <c>Starts[count]</c> the total.
    /// </summary>
    internal unsafe struct EntitySpace
    {
        public ChunkHeader** Chunks;
        public int* Starts;
        public int ChunkCount;

        /// <summary>The chunk that holds flat entity index <paramref name="entity"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly int FindChunk(int entity)
        {
            int lo = 0, hi = ChunkCount - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (Starts[mid] <= entity) lo = mid;
                else hi = mid - 1;
            }
            return lo;
        }
    }
}
