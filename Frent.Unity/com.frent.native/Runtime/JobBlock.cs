using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// What a wrapper job carries besides its own fields: a copy of the <see cref="NativeQuery"/> handle and of your job
    /// struct, laid out as <c>[NativeQuery][padding to 16 bytes][TJob]</c>. Both hold raw pointers that Unity's job
    /// reflection refuses in a job struct, so they travel as bytes.
    /// <para>
    /// When the two fit in <see cref="InlineBytes"/> bytes they live in <see cref="Inline"/>, inside the wrapper struct
    /// that Unity copies at <c>Schedule</c>: no allocation and no job to free it. Larger payloads go to one
    /// <see cref="Allocator.TempJob"/> block (<see cref="External"/>) that a small <see cref="FreeJobBlockJob"/> frees
    /// after the work, as every schedule did before version 0.2.
    /// </para>
    /// </summary>
    public unsafe struct JobPayload
    {
        /// <summary>Bytes stored inside the wrapper struct: the query copy (32 bytes) plus a job struct of up to 224 bytes.</summary>
        public const int InlineBytes = 256;

        /// <summary>The inline payload; unused when <see cref="External"/> is set.</summary>
        public fixed ulong Inline[InlineBytes / 8];

        /// <summary>The payload block when it did not fit inline (or the caller asked for one), or null.</summary>
        [NativeDisableUnsafePtrRestriction] public byte* External;

        /// <summary>The allocator of <see cref="External"/>; <see cref="Allocator.None"/> when nothing is to be freed.</summary>
        public Allocator ExternalAllocator;

        /// <summary>Offset of the job struct from the start of the payload (the query copy rounded up to 16 bytes).</summary>
        public static int JobOffset => (sizeof(NativeQuery) + 15) & ~15;

        /// <summary>Bytes the payload of <typeparamref name="TJob"/> takes.</summary>
        public static int SizeFor<TJob>() where TJob : unmanaged => JobOffset + sizeof(TJob);

        /// <summary>True when the payload of <typeparamref name="TJob"/> lives inline (no TempJob block per schedule).</summary>
        public static bool FitsInline<TJob>() where TJob : unmanaged => SizeFor<TJob>() <= InlineBytes;

        /// <summary>
        /// Main thread: refreshes the query's chunk cache and stores the query and <paramref name="job"/>. False (and
        /// nothing stored or allocated) when the query has no chunk. With <paramref name="forceExternal"/> the payload
        /// always goes to a block of <paramref name="allocator"/>, so that the caller can read the job back after a
        /// <c>Run</c> (which works on a copy of the wrapper struct).
        /// </summary>
        public static bool TryCreate<TJob>(NativeQuery query, in TJob job, Allocator allocator, bool forceExternal, out JobPayload payload, out int chunkCount)
            where TJob : unmanaged
        {
            payload = default;
            chunkCount = query.UpdateChunkCache();
            if (chunkCount <= 0)
                return false;

            int bytes = SizeFor<TJob>();
            byte* data;
            if (!forceExternal && bytes <= InlineBytes)
            {
                fixed (ulong* inline = payload.Inline)
                {
                    data = (byte*)inline;
                    *(NativeQuery*)data = query;
                    *(TJob*)(data + JobOffset) = job;
                }
                return true;
            }

            data = (byte*)UnsafeUtility.Malloc(bytes, 64, allocator);
            *(NativeQuery*)data = query;
            *(TJob*)(data + JobOffset) = job;
            payload.External = data;
            payload.ExternalAllocator = allocator;
            return true;
        }

        /// <summary>True when a block was allocated for this payload (it must be freed).</summary>
        public readonly bool OwnsBlock => External != null && ExternalAllocator != Allocator.None;

        /// <summary>The job struct in the external block (only valid when <see cref="External"/> is set).</summary>
        public readonly TJob* ExternalJob<TJob>() where TJob : unmanaged => (TJob*)(External + JobOffset);

        /// <summary>Returns <paramref name="work"/>, or, when there is a block, a job after it that frees the block.</summary>
        public JobHandle FreeAfter(JobHandle work)
        {
            if (!OwnsBlock)
                return work;
            JobHandle free = new FreeJobBlockJob { Memory = External, Allocator = ExternalAllocator }.Schedule(work);
            External = null;
            ExternalAllocator = Allocator.None;
            return free;
        }

        /// <summary>Frees the block now (refused schedules, <c>Run</c>). No-op for an inline payload.</summary>
        public void FreeNow()
        {
            if (OwnsBlock)
                UnsafeUtility.Free(External, ExternalAllocator);
            External = null;
            ExternalAllocator = Allocator.None;
        }
    }

    /// <summary>
    /// How the parallel wrappers (<see cref="ChunkJobParallel{TJob}"/>, <see cref="ForEachJob{TJob, T1}"/> and the other
    /// ForEach jobs) split a query's chunks into work items. Each parallel-for index is one batch of consecutive chunks
    /// (in <c>chunkIndexInQuery</c> order) that one worker handles in one <c>Execute</c> call.
    /// <para>
    /// By default a query is cut into about <see cref="BatchesPerWorker"/> batches per thread that runs jobs (Unity's job
    /// workers plus the main thread), with at least one chunk per batch. At 1M entities of 24 bytes (about 1,700 chunks of
    /// 16 KiB) and 16 workers that is 68 batches of 26 chunks, where 0.1 scheduled 1,700 work items of one chunk; on one
    /// thread it is 4 batches. Set <see cref="ChunksPerBatch"/> to fix the batch size instead. Main thread only: both
    /// values are read when a job is scheduled, never inside a job, and start from their defaults in every play session.
    /// </para>
    /// </summary>
    public static class FrentJobBatching
    {
        const int DefaultBatchesPerWorker = 4;

        struct Settings
        {
            public int BatchesPerWorker; // 0 = the default
            public int ChunksPerBatch;
        }

        static class Shared
        {
            struct Key { }
            public static readonly SharedStatic<Settings> Settings = SharedStatic<Settings>.GetOrCreate<Key>();
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Shared.Settings.Data = default;

        /// <summary>Batches per job thread when <see cref="ChunksPerBatch"/> is 0. At least 1; default 4.</summary>
        public static int BatchesPerWorker
        {
            get => Shared.Settings.Data.BatchesPerWorker == 0 ? DefaultBatchesPerWorker : Shared.Settings.Data.BatchesPerWorker;
            set => Shared.Settings.Data.BatchesPerWorker = value < 1 ? 1 : value;
        }

        /// <summary>Chunks per batch for every query; 0 (the default) derives it from <see cref="BatchesPerWorker"/>; 1 gives 0.1's one chunk per work item.</summary>
        public static int ChunksPerBatch
        {
            get => Shared.Settings.Data.ChunksPerBatch;
            set => Shared.Settings.Data.ChunksPerBatch = value < 0 ? 0 : value;
        }

        /// <summary>The chunks per batch that a schedule of <paramref name="chunkCount"/> chunks uses now.</summary>
        public static int GetChunksPerBatch(int chunkCount)
        {
            if (chunkCount <= 1)
                return 1;
            if (ChunksPerBatch > 0)
                return ChunksPerBatch;
            long threads = (long)JobsUtility.JobWorkerCount + 1;
            if (threads < 1)
                threads = 1;
            long batches = threads * BatchesPerWorker;
            long perBatch = (chunkCount + batches - 1) / batches;
            return perBatch < 1 ? 1 : (int)perBatch;
        }

        /// <summary>Number of batches (the parallel-for length) for <paramref name="chunkCount"/> chunks in batches of <paramref name="chunksPerBatch"/>.</summary>
        public static int BatchCount(int chunkCount, int chunksPerBatch) => (chunkCount + chunksPerBatch - 1) / chunksPerBatch;
    }

    [BurstCompile]
    public unsafe struct FreeJobBlockJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public byte* Memory;
        public Allocator Allocator;

        public void Execute()
        {
            UnsafeUtility.Free(Memory, Allocator);
        }
    }
}
