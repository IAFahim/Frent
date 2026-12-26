using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// Runs an <see cref="IChunkJob"/> once per chunk of a query. Each parallel-for index is one batch of
    /// <see cref="ChunksPerBatch"/> consecutive chunks (see <see cref="FrentJobBatching"/>); <c>Execute(batch)</c> calls
    /// your job for chunks <c>batch * ChunksPerBatch</c> up to <see cref="ChunkCount"/>, each with a fresh copy of your
    /// job struct and its own <c>chunkIndexInQuery</c>. You get it from
    /// <see cref="NativeQueryJobExtensions.ScheduleParallel{TJob}(TJob, NativeQuery, JobHandle)"/>.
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
        /// <summary>The query and your job struct (see <see cref="JobPayload"/>).</summary>
        public JobPayload Payload;
        /// <summary>Chunks in the query's chunk cache when the job was scheduled.</summary>
        public int ChunkCount;
        /// <summary>Chunks per parallel-for index.</summary>
        public int ChunksPerBatch;
        /// <summary>1 when the query has a change filter: chunks it rejects are skipped (their index still counts).</summary>
        public byte Filtered;
        [NativeSetThreadIndex] public int WorkerThreadIndex;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif

        public void Execute(int batchIndex)
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            fixed (ulong* inline = Payload.Inline)
            {
                byte* data = Payload.External != null ? Payload.External : (byte*)inline;
                NativeQuery* query = (NativeQuery*)data;
                TJob* job = (TJob*)(data + JobPayload.JobOffset);
                int threadIndex = WorkerThreadIndex;
                for (int chunkIndexInQuery = begin; chunkIndexInQuery < end; chunkIndexInQuery++)
                {
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    if (Filtered != 0 && !query->DidChunkChange(in chunk))
                        continue;
                    TJob jobForThisChunk = *job;
                    chunk.ThreadIndex = threadIndex;
                    jobForThisChunk.Execute(in chunk, chunkIndexInQuery);
                }
            }
        }
    }
}
