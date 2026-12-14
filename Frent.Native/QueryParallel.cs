using System;

namespace Frent.Native
{
    /// <summary>
    /// A job over an index range, run by <see cref="NativeJobs.ParallelFor{TJob}(ref TJob, int, in ScheduleOptions)"/>.
    /// Implement on a struct. <c>threadIndex</c> in <see cref="Execute"/> is the running thread's index (see
    /// <see cref="ChunkView.ThreadIndex"/>), usable with <see cref="EntityCommandBuffer.ParallelWriter.ForThread"/>.
    /// </summary>
    public interface IParallelForJob
    {
        /// <summary>Processes indices [<paramref name="start"/>, <paramref name="end"/>).</summary>
        void Execute(int start, int end, int threadIndex);
    }

    /// <summary>.NET thread-pool parallel loops over plain index ranges (main thread entry points).</summary>
    public static partial class NativeJobs
    {
        /// <summary>
        /// Runs <paramref name="job"/> over [0, <paramref name="count"/>) on the calling thread plus thread-pool threads and
        /// blocks until done. Each thread works on its own copy of the job. Exceptions are rethrown in an
        /// <see cref="AggregateException"/>.
        /// </summary>
        public static void ParallelFor<TJob>(ref TJob job, int count, in ScheduleOptions options) where TJob : struct, IParallelForJob
        {
            if (count <= 0) return;
            int workers = options.Plan(count, count, out int batch);
            var body = new ParallelForBody<TJob> { Job = job };
            ParallelRunner<ParallelForBody<TJob>>.Run(ref body, count, batch, workers - 1);
        }

        /// <summary><see cref="ParallelFor{TJob}(ref TJob, int, in ScheduleOptions)"/> with default options.</summary>
        public static void ParallelFor<TJob>(ref TJob job, int count) where TJob : struct, IParallelForJob
            => ParallelFor(ref job, count, default);

        /// <summary>The calling thread's index (see <see cref="ChunkView.ThreadIndex"/>); -1 when none is free. .NET only.</summary>
        public static int CurrentThreadIndex => JobThreadIndex.Current;
    }

    public unsafe partial struct NativeQuery
    {
        /// <summary>
        /// Runs <paramref name="job"/> over all matching chunks on the calling thread plus .NET thread-pool threads and blocks
        /// until every chunk was processed, with default <see cref="ScheduleOptions"/>.
        /// </summary>
        public readonly void ScheduleParallel<TJob>(TJob job) where TJob : struct, IChunkJob
            => ScheduleParallel(job, default);

        /// <summary>
        /// Runs <paramref name="job"/> over all matching chunks on the calling thread plus .NET thread-pool threads and blocks
        /// until every chunk was processed. Threads are only woken when the query holds at least twice
        /// <see cref="ScheduleOptions.MinItemsPerThread"/> entities; chunks are handed out in batches (about
        /// <see cref="ScheduleOptions.BatchesPerThread"/> per thread) through one atomic counter. Each thread works on its own
        /// copy of the job; <see cref="ChunkView.ThreadIndex"/> tells which thread runs a chunk. Chunks the change filter
        /// rejects are skipped (indices stay those of the flat list). Exceptions are rethrown in an
        /// <see cref="AggregateException"/>. No structural changes may happen while it runs (use an
        /// <see cref="EntityCommandBuffer.ParallelWriter"/>).
        /// </summary>
        public readonly void ScheduleParallel<TJob>(TJob job, in ScheduleOptions options) where TJob : struct, IChunkJob
        {
            int count = WorldOps.UpdateChunkCache(_world, _query);
            if (count == 0) return;
            long entities = 0;
            for (int i = 0; i < _query->MatchCount; i++) entities += _query->Matches[i]->EntityCount;
            int workers = options.Plan(entities, count, out int batch);
            var body = new ChunkJobBody<TJob> { Job = job, Chunks = _query->FlatChunks, Query = _query, Since = _changeVersion };
            ParallelRunner<ChunkJobBody<TJob>>.Run(ref body, count, batch, workers - 1);
        }

        /// <summary>Flattens the query's chunks into one entity range and runs <paramref name="body"/> over it.</summary>
        private readonly void RunEntityRange<TBody>(ref TBody body, ref EntitySpace space, in ScheduleOptions options) where TBody : struct, IRangeBody
        {
            int count = WorldOps.UpdateChunkCache(_world, _query);
            if (count == 0) return;
            ChunkHeader** chunks = _query->FlatChunks;
            const int StackChunks = 512;
            long bytes = (long)(count + 1) * sizeof(int);
            int* onStack = stackalloc int[count < StackChunks ? count + 1 : 1];
            int* starts = count < StackChunks ? onStack : (int*)Mem.Alloc(_world->Allocator, bytes);
            try
            {
                long total = 0;
                for (int i = 0; i < count; i++)
                {
                    starts[i] = (int)total;
                    total += chunks[i]->Count;
                }
                if (total > int.MaxValue) throw new InvalidOperationException("Too many entities for one parallel range.");
                starts[count] = (int)total;
                if (total == 0) return;
                space = new EntitySpace { Chunks = chunks, Starts = starts, ChunkCount = count };
                int workers = options.Plan(total, (int)total, out int batch);
                if (workers > 1 && batch < 64) batch = 64;
                ParallelRunner<TBody>.Run(ref body, (int)total, batch, workers - 1);
            }
            finally
            {
                if (count >= StackChunks) Mem.Free(_world->Allocator, starts, bytes);
            }
        }
    }
}
