using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    [BurstCompile]
    public unsafe struct ForEachJob<TJob, T1> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1>
        where T1 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQuery* Query;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public uint ChangeVersion;

        public void Execute(int chunkIndexInQuery)
        {
            ChunkView chunk = Query->GetChunk(chunkIndexInQuery);
            T1* rows1 = chunk.GetComponents<T1>(Column1);
            TJob jobForThisChunk = *JobData;
            int rowCount = chunk.Count;
            for (int row = 0; row < rowCount; row++)
                jobForThisChunk.Execute(ref rows1[row]);
            chunk.MarkChanged(Column1, ChangeVersion);
        }
    }

    [BurstCompile]
    public unsafe struct ForEachJob<TJob, T1, T2> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQuery* Query;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public ComponentType Column2;
        public uint ChangeVersion;

        public void Execute(int chunkIndexInQuery)
        {
            ChunkView chunk = Query->GetChunk(chunkIndexInQuery);
            T1* rows1 = chunk.GetComponents<T1>(Column1);
            T2* rows2 = chunk.GetComponents<T2>(Column2);
            TJob jobForThisChunk = *JobData;
            int rowCount = chunk.Count;
            for (int row = 0; row < rowCount; row++)
                jobForThisChunk.Execute(ref rows1[row], ref rows2[row]);
            chunk.MarkChanged(Column1, ChangeVersion);
            chunk.MarkChanged(Column2, ChangeVersion);
        }
    }

    [BurstCompile]
    public unsafe struct ForEachJob<TJob, T1, T2, T3> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQuery* Query;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public ComponentType Column2;
        public ComponentType Column3;
        public uint ChangeVersion;

        public void Execute(int chunkIndexInQuery)
        {
            ChunkView chunk = Query->GetChunk(chunkIndexInQuery);
            T1* rows1 = chunk.GetComponents<T1>(Column1);
            T2* rows2 = chunk.GetComponents<T2>(Column2);
            T3* rows3 = chunk.GetComponents<T3>(Column3);
            TJob jobForThisChunk = *JobData;
            int rowCount = chunk.Count;
            for (int row = 0; row < rowCount; row++)
                jobForThisChunk.Execute(ref rows1[row], ref rows2[row], ref rows3[row]);
            chunk.MarkChanged(Column1, ChangeVersion);
            chunk.MarkChanged(Column2, ChangeVersion);
            chunk.MarkChanged(Column3, ChangeVersion);
        }
    }

    [BurstCompile]
    public unsafe struct ForEachWithEntityJob<TJob, T1> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEachWithEntity<T1>
        where T1 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQuery* Query;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public uint ChangeVersion;

        public void Execute(int chunkIndexInQuery)
        {
            ChunkView chunk = Query->GetChunk(chunkIndexInQuery);
            var entities = chunk.Entities;
            T1* rows1 = chunk.GetComponents<T1>(Column1);
            TJob jobForThisChunk = *JobData;
            int rowCount = chunk.Count;
            for (int row = 0; row < rowCount; row++)
                jobForThisChunk.Execute(entities[row], ref rows1[row]);
            chunk.MarkChanged(Column1, ChangeVersion);
        }
    }

    [BurstCompile]
    public unsafe struct ForEachWithEntityJob<TJob, T1, T2> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEachWithEntity<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQuery* Query;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public ComponentType Column2;
        public uint ChangeVersion;

        public void Execute(int chunkIndexInQuery)
        {
            ChunkView chunk = Query->GetChunk(chunkIndexInQuery);
            var entities = chunk.Entities;
            T1* rows1 = chunk.GetComponents<T1>(Column1);
            T2* rows2 = chunk.GetComponents<T2>(Column2);
            TJob jobForThisChunk = *JobData;
            int rowCount = chunk.Count;
            for (int row = 0; row < rowCount; row++)
                jobForThisChunk.Execute(entities[row], ref rows1[row], ref rows2[row]);
            chunk.MarkChanged(Column1, ChangeVersion);
            chunk.MarkChanged(Column2, ChangeVersion);
        }
    }
}
