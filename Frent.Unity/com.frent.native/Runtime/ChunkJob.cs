using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// An <see cref="IJob"/> that runs your <see cref="IChunkJob"/> over every chunk of a query, in
    /// <c>chunkIndexInQuery</c> order, on one worker thread. Unlike <see cref="ChunkJobParallel{TJob}"/> it calls one copy
    /// of your job struct for all chunks, so fields you change in <c>Execute</c> carry over to the next chunk (and come
    /// back to you from <see cref="NativeQueryJobExtensions.RunBurstSingleThreaded{TJob}(NativeQuery, ref TJob, in NativeWorld)"/>).
    /// Schedule it through
    /// <see cref="NativeQueryJobExtensions.ScheduleBurstSingleThreaded{TJob}(NativeQuery, TJob, in NativeWorld, JobHandle)"/>,
    /// which registers the same access with <see cref="FrentJobSafety"/> as the parallel path does.
    /// </summary>
    [BurstCompile]
    public unsafe struct ChunkJob<TJob> : IJob
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IChunkJob
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQuery* Query;
        public int ChunkCount;
        [NativeSetThreadIndex] public int WorkerThreadIndex;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif

        public void Execute()
        {
            for (int chunkIndexInQuery = 0; chunkIndexInQuery < ChunkCount; chunkIndexInQuery++)
            {
                ChunkView chunk = Query->GetChunk(chunkIndexInQuery);
                chunk.ThreadIndex = WorkerThreadIndex;
                JobData->Execute(in chunk, chunkIndexInQuery);
            }
        }
    }
}
