using System;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// Runs an <see cref="IChunkJob"/> over a flat chunk list on the .NET thread pool plus the calling thread.
    /// One pooled state object per job type; steady-state calls do not allocate on .NET Core 3+.
    /// </summary>
    internal static class ParallelRunnerInfo
    {
#if NETCOREAPP3_0_OR_GREATER
        /// <summary>True when scheduling does not allocate (IThreadPoolWorkItem). netstandard2.1 allocates one small thread-pool callback object per helper.</summary>
        public const bool AllocationFree = true;
#else
        public const bool AllocationFree = false;
#endif
    }

    internal sealed unsafe class ParallelRunner<TJob>
#if NETCOREAPP3_0_OR_GREATER
        : IThreadPoolWorkItem
#endif
        where TJob : struct, IChunkJob
    {
        private static ParallelRunner<TJob>? s_pooled;

        private TJob _job;
        private ChunkHeader** _chunks;
        private int _count;
        private int _batch;
        private int _next;
        private int _pendingHelpers;
        private Exception? _error;
        private readonly ManualResetEventSlim _done = new ManualResetEventSlim(false, spinCount: 200);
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

        public static void Run(ref TJob job, ChunkHeader** chunks, int count)
        {
            int workers = Math.Min(Environment.ProcessorCount, count);
            if (workers <= 1)
            {
                for (int i = 0; i < count; i++)
                {
                    var view = new ChunkView(chunks[i]);
                    job.Execute(in view, i);
                }
                return;
            }

            ParallelRunner<TJob> r = Interlocked.Exchange(ref s_pooled, null) ?? new ParallelRunner<TJob>();
            r._job = job;
            r._chunks = chunks;
            r._count = count;
            // ~8 batches per worker for balance, at least one chunk each
            r._batch = Math.Max(1, count / (workers * 8));
            r._next = 0;
            r._error = null;
            int helpers = workers - 1;
            r._pendingHelpers = helpers;
            r._done.Reset();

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
                Interlocked.CompareExchange(ref r._error, ex, null);
                Volatile.Write(ref r._next, int.MaxValue / 2); // stop handing out work
            }

            r._done.Wait();
            Exception? error = r._error;
            r._job = default;
            r._chunks = null;
            r._error = null;
            Volatile.Write(ref s_pooled, r);
            if (error != null)
                throw new AggregateException("A parallel chunk job threw.", error);
        }

        public void Execute()
        {
            try
            {
                Work();
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref _error, ex, null);
                Volatile.Write(ref _next, int.MaxValue / 2);
            }
            finally
            {
                if (Interlocked.Decrement(ref _pendingHelpers) == 0)
                    _done.Set();
            }
        }

        private void Work()
        {
            TJob job = _job; // per-worker copy
            ChunkHeader** chunks = _chunks;
            int count = _count;
            int batch = _batch;
            while (true)
            {
                int start = Interlocked.Add(ref _next, batch) - batch;
                if (start >= count) break;
                int end = Math.Min(count, start + batch);
                for (int i = start; i < end; i++)
                {
                    var view = new ChunkView(chunks[i]);
                    job.Execute(in view, i);
                }
            }
        }
    }
}
