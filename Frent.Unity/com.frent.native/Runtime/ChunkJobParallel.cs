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
    /// job struct and its own <c>chunkIndexInQuery</c>. Schedule it through
    /// <see cref="NativeQueryJobExtensions.ScheduleBurst{TJob}(NativeQuery, TJob, in NativeWorld, JobHandle)"/>.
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
                    TJob jobForThisChunk = *job;
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    chunk.ThreadIndex = threadIndex;
                    jobForThisChunk.Execute(in chunk, chunkIndexInQuery);
                }
            }
        }
    }
}
