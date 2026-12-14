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
        /// Minimum entities (items) per thread. Work below twice this runs on the calling thread only, so small queries do
        /// not pay for waking threads. 0 = <see cref="DefaultMinItemsPerThread"/>; 1 = always split.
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
            int threads = MaxThreads > 0 ? Math.Min(MaxThreads, 256) : Environment.ProcessorCount;
            long minPer = MinItemsPerThread > 0 ? MinItemsPerThread : DefaultMinItemsPerThread;
            long byWork = items / minPer;
            int workers = (int)Math.Max(1, Math.Min(threads, byWork));
            if (workers > units) workers = units;
            if (workers < 1) workers = 1;
            int perThread = BatchesPerThread > 0 ? BatchesPerThread : DefaultBatchesPerThread;
            long batches = (long)workers * perThread;
            batch = workers == 1 ? units : (int)Math.Max(1, (units + batches - 1) / batches);
            return workers;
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

    /// <summary>
    /// Runs a range body over [0, total) on the calling thread plus up to <c>helpers</c> .NET thread-pool threads. Units
    /// are handed out in batches through one atomic counter. The caller works too, and it only waits for helpers that
    /// actually joined: a helper that starts after the work is gone leaves without touching it. So a small job never waits
    /// for a thread to wake up, and nested or concurrent calls cannot deadlock on a busy pool.
    /// A few pooled runners per body type (8 slots); steady-state calls do not allocate on .NET Core 3+.
    /// </summary>
    internal sealed class ParallelRunner<TBody>
#if NETCOREAPP3_0_OR_GREATER
        : IThreadPoolWorkItem
#endif
        where TBody : struct, IRangeBody
    {
        private const int OpenBit = 1 << 30;

        // a few pooled runners per body type, so jobs of one type that run at the same time (async jobs) do not allocate
        private static readonly ParallelRunner<TBody>?[] s_pool = new ParallelRunner<TBody>?[8];

        private TBody _body;
        private int _total;
        private int _batch;
        private int _next;
        private int _state; // OpenBit while the run accepts helpers; low bits = helpers currently working
        private Exception? _error;
        private readonly ManualResetEventSlim _done = new ManualResetEventSlim(false, spinCount: 100);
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
        public static void Run(ref TBody body, int total, int batch, int helpers)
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
            r._body = body;
            r._total = total;
            r._batch = batch;
            r._next = 0;
            r._error = null;
            r._done.Reset();
            Volatile.Write(ref r._state, OpenBit); // publishes the fields above to joining helpers

            for (int i = 0; i < helpers; i++)
            {
#if NETCOREAPP3_0_OR_GREATER
                ThreadPool.UnsafeQueueUserWorkItem(r, preferLocal: false);
#else
                ThreadPool.UnsafeQueueUserWorkItem(r._callback, null);
#endif
            }

            try
            {
                r.Work();
            }
            catch (Exception ex)
            {
                r.Fail(ex);
            }

            // close: helpers that have not joined yet will not join; wait for the ones that did
            int active = Interlocked.Add(ref r._state, -OpenBit);
            if (active != 0) r._done.Wait();

            Exception? error = r._error;
            r._body = default;
            r._error = null;
            Return(r);
            if (error != null)
                throw new AggregateException("A parallel job threw.", error);
        }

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
        public void Execute()
        {
            int s;
            do
            {
                s = Volatile.Read(ref _state);
                if ((s & OpenBit) == 0) return; // stale or late: the run is over
            } while (Interlocked.CompareExchange(ref _state, s + 1, s) != s);

            try
            {
                Work();
            }
            catch (Exception ex)
            {
                Fail(ex);
            }
            finally
            {
                if (Interlocked.Decrement(ref _state) == 0)
                    _done.Set();
            }
        }

        private void Fail(Exception ex)
        {
            Interlocked.CompareExchange(ref _error, ex, null);
            Volatile.Write(ref _next, int.MaxValue / 2); // stop handing out work
        }

        private void Work()
        {
            TBody body = _body; // per-thread copy
            int total = _total;
            int batch = _batch;
            int thread = JobThreadIndex.Current;
            while (Volatile.Read(ref _next) < total)
            {
                int start = Interlocked.Add(ref _next, batch) - batch;
                if (start >= total) break;
                int end = total - start > batch ? start + batch : total;
                body.Execute(start, end, thread);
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
    /// Maps a range of a query's flattened entity space onto chunks: <c>Starts[c]</c> is the first entity index of flat
    /// chunk c, <c>Starts[count]</c> the total.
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
