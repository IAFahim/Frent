using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    [BurstCompile]
    public unsafe struct ChunkJobParallel<TJob> : IJobParallelFor where TJob : unmanaged, IChunkJob
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQuery* Query;

        public void Execute(int chunkIndexInQuery)
        {
            TJob jobForThisChunk = *JobData;
            ChunkView chunk = Query->GetChunk(chunkIndexInQuery);
            jobForThisChunk.Execute(in chunk, chunkIndexInQuery);
        }
    }
}
