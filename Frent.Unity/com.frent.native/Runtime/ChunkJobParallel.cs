using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// Runs an <see cref="IChunkJob"/> once per chunk of a query: <c>Execute(i)</c> handles chunk <c>i</c> of the query's
    /// flat chunk list. Schedule it through <see cref="NativeQueryJobExtensions.ScheduleBurst{TJob}(NativeQuery, TJob, in NativeWorld, JobHandle)"/>.
    /// The chunk's <see cref="ChunkView.ThreadIndex"/> is Unity's worker thread index, for
    /// <see cref="EntityCommandBuffer.ParallelWriter.ForThread"/>.
    /// </summary>
    [BurstCompile]
    public unsafe struct ChunkJobParallel<TJob> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IChunkJob
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQuery* Query;
        [NativeSetThreadIndex] public int WorkerThreadIndex;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif

        public void Execute(int chunkIndexInQuery)
        {
            TJob jobForThisChunk = *JobData;
            ChunkView chunk = Query->GetChunk(chunkIndexInQuery);
            chunk.ThreadIndex = WorkerThreadIndex;
            jobForThisChunk.Execute(in chunk, chunkIndexInQuery);
        }
    }
}
