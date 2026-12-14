using Frent.Systems;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Unmanaged.UnityBridge
{
    /// <summary>
    /// Calls <c>IAction<T1>.Run</c> for every row of one batch of a <see cref="NativeQueryView"/>, with view slots
    /// 0..0. The parallel-for index is the batch index (<see cref="NativeQueryView.GetBatch(int)"/>).
    /// </summary>
    [BurstCompile]
    public unsafe struct ViewForEachJob<TJob, T1> : IJobParallelFor
        where TJob : unmanaged, IAction<T1>
        where T1 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQueryView* View;

        public void Execute(int batchIndex)
        {
            TJob jobForThisBatch = *JobData;
            View->ForEachInBatch<TJob, T1>(batchIndex, ref jobForThisBatch);
        }
    }

    /// <summary>
    /// Calls <c>IAction<T1, T2>.Run</c> for every row of one batch of a <see cref="NativeQueryView"/>, with view slots
    /// 0..1. The parallel-for index is the batch index (<see cref="NativeQueryView.GetBatch(int)"/>).
    /// </summary>
    [BurstCompile]
    public unsafe struct ViewForEachJob<TJob, T1, T2> : IJobParallelFor
        where TJob : unmanaged, IAction<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQueryView* View;

        public void Execute(int batchIndex)
        {
            TJob jobForThisBatch = *JobData;
            View->ForEachInBatch<TJob, T1, T2>(batchIndex, ref jobForThisBatch);
        }
    }

    /// <summary>
    /// Calls <c>IAction<T1, T2, T3>.Run</c> for every row of one batch of a <see cref="NativeQueryView"/>, with view slots
    /// 0..2. The parallel-for index is the batch index (<see cref="NativeQueryView.GetBatch(int)"/>).
    /// </summary>
    [BurstCompile]
    public unsafe struct ViewForEachJob<TJob, T1, T2, T3> : IJobParallelFor
        where TJob : unmanaged, IAction<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQueryView* View;

        public void Execute(int batchIndex)
        {
            TJob jobForThisBatch = *JobData;
            View->ForEachInBatch<TJob, T1, T2, T3>(batchIndex, ref jobForThisBatch);
        }
    }

    /// <summary>
    /// Calls <c>IEntityAction<T1>.Run</c> for every row of one batch of a <see cref="NativeQueryView"/>, with view the row's entity and slots
    /// 0..0. The parallel-for index is the batch index (<see cref="NativeQueryView.GetBatch(int)"/>).
    /// </summary>
    [BurstCompile]
    public unsafe struct ViewForEachWithEntityJob<TJob, T1> : IJobParallelFor
        where TJob : unmanaged, IEntityAction<T1>
        where T1 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQueryView* View;

        public void Execute(int batchIndex)
        {
            TJob jobForThisBatch = *JobData;
            View->ForEachWithEntityInBatch<TJob, T1>(batchIndex, ref jobForThisBatch);
        }
    }

    /// <summary>
    /// Calls <c>IEntityAction<T1, T2>.Run</c> for every row of one batch of a <see cref="NativeQueryView"/>, with view the row's entity and slots
    /// 0..1. The parallel-for index is the batch index (<see cref="NativeQueryView.GetBatch(int)"/>).
    /// </summary>
    [BurstCompile]
    public unsafe struct ViewForEachWithEntityJob<TJob, T1, T2> : IJobParallelFor
        where TJob : unmanaged, IEntityAction<T1, T2>
        where T1 : unmanaged
        where T2 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQueryView* View;

        public void Execute(int batchIndex)
        {
            TJob jobForThisBatch = *JobData;
            View->ForEachWithEntityInBatch<TJob, T1, T2>(batchIndex, ref jobForThisBatch);
        }
    }

    /// <summary>
    /// Calls <c>IEntityAction<T1, T2, T3>.Run</c> for every row of one batch of a <see cref="NativeQueryView"/>, with view the row's entity and slots
    /// 0..2. The parallel-for index is the batch index (<see cref="NativeQueryView.GetBatch(int)"/>).
    /// </summary>
    [BurstCompile]
    public unsafe struct ViewForEachWithEntityJob<TJob, T1, T2, T3> : IJobParallelFor
        where TJob : unmanaged, IEntityAction<T1, T2, T3>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQueryView* View;

        public void Execute(int batchIndex)
        {
            TJob jobForThisBatch = *JobData;
            View->ForEachWithEntityInBatch<TJob, T1, T2, T3>(batchIndex, ref jobForThisBatch);
        }
    }

}
