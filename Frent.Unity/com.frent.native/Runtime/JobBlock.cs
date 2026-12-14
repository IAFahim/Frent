using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public unsafe struct JobBlock<TJob> where TJob : unmanaged
    {
        public byte* Memory;
        public TJob* JobData;
        public NativeQuery* Query;
        public int ChunkCount;
        public Allocator Allocator;

        public static bool TryCreate(NativeQuery query, in TJob job, Allocator allocator, out JobBlock<TJob> block)
        {
            block = default;
            int chunkCount = query.UpdateChunkCache();
            if (chunkCount <= 0)
                return false;

            long jobBytes = (sizeof(TJob) + 63L) & ~63L;
            byte* memory = (byte*)UnsafeUtility.Malloc(jobBytes + sizeof(NativeQuery), 64, allocator);
            TJob* jobData = (TJob*)memory;
            *jobData = job;
            NativeQuery* queryCopy = (NativeQuery*)(memory + jobBytes);
            *queryCopy = query;

            block = new JobBlock<TJob>
            {
                Memory = memory,
                JobData = jobData,
                Query = queryCopy,
                ChunkCount = chunkCount,
                Allocator = allocator,
            };
            return true;
        }

        public JobHandle FreeAfter(JobHandle work)
        {
            return new FreeJobBlockJob { Memory = Memory, Allocator = Allocator }.Schedule(work);
        }

        public void FreeNow()
        {
            UnsafeUtility.Free(Memory, Allocator);
            this = default;
        }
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
