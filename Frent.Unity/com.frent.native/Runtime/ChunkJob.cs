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
    /// back to you from <see cref="NativeQueryJobExtensions.RunByRef{TJob}(ref TJob, NativeQuery)"/>). You get it from
    /// <see cref="NativeQueryJobExtensions.Schedule{TJob}(TJob, NativeQuery, JobHandle)"/>.
    /// </summary>
    [BurstCompile]
    public unsafe struct ChunkJob<TJob> : IJob
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IChunkJob
    {
        /// <summary>The query and your job struct (see <see cref="JobPayload"/>); the job is updated in place.</summary>
        public JobPayload Payload;
        public int ChunkCount;
        /// <summary>1 when the query has a change filter: chunks it rejects are skipped (their index still counts).</summary>
        public byte Filtered;
        [NativeSetThreadIndex] public int WorkerThreadIndex;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif

        public void Execute()
        {
            fixed (ulong* inline = Payload.Inline)
            {
                byte* data = Payload.External != null ? Payload.External : (byte*)inline;
                NativeQuery* query = (NativeQuery*)data;
                TJob* job = (TJob*)(data + JobPayload.JobOffset);
                int threadIndex = WorkerThreadIndex;
                for (int chunkIndexInQuery = 0; chunkIndexInQuery < ChunkCount; chunkIndexInQuery++)
                {
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    if (Filtered != 0 && !query->DidChunkChange(in chunk))
                        continue;
                    chunk.ThreadIndex = threadIndex;
                    job->Execute(in chunk, chunkIndexInQuery);
                }
            }
        }
    }
}
