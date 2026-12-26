using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    // The ForEach wrappers. Each parallel-for index is one batch of ChunksPerBatch consecutive chunks of the query
    // (FrentJobBatching). Per chunk: a fresh copy of your job struct, one call per row, then the written columns are marked
    // changed with the world version read at schedule time. Chunks without rows are skipped (no copy, no version bump).
    //
    // The row loops take the columns as [NoAlias] pointers: distinct columns of one chunk never overlap (the schedule
    // extensions refuse a ForEach whose type arguments repeat), so Burst can vectorize without runtime overlap checks.
    // Your Execute must therefore not reach the columns it gets by ref through another pointer as well, for example a
    // ComponentLookup of one of those types (Unity's safety checks cannot see that: the job holds the write right once).

    [BurstCompile]
    public unsafe struct ForEachJob<TJob, T1> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1>
        where T1 : unmanaged
    {
        /// <summary>The query and your job struct (see <see cref="JobPayload"/>).</summary>
        public JobPayload Payload;
        public int ChunkCount;
        public int ChunksPerBatch;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public uint ChangeVersion;

        public void Execute(int batchIndex) => Execute<NoForEachKernel<TJob, T1>>(batchIndex);

        internal void Execute<TKernel>(int batchIndex) where TKernel : unmanaged, IForEachKernel<TJob, T1>
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            uint version = ChangeVersion;
            fixed (ulong* inline = Payload.Inline)
            {
                byte* data = Payload.External != null ? Payload.External : (byte*)inline;
                NativeQuery* query = (NativeQuery*)data;
                TJob* job = (TJob*)(data + JobPayload.JobOffset);
                for (int chunkIndexInQuery = begin; chunkIndexInQuery < end; chunkIndexInQuery++)
                {
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    int rowCount = chunk.Count;
                    if (rowCount <= 0)
                        continue;
                    TJob jobForThisChunk = *job;
                    Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), rowCount);
                    chunk.MarkChanged(column1, version);
                }
            }
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1>
        {
            for (int row = default(TKernel).Rows(ref job, rows1, rowCount); row < rowCount; row++)
                job.Execute(ref rows1[row]);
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
        /// <summary>The query and your job struct (see <see cref="JobPayload"/>).</summary>
        public JobPayload Payload;
        public int ChunkCount;
        public int ChunksPerBatch;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public ComponentType Column2;
        public uint ChangeVersion;

        public void Execute(int batchIndex) => Execute<NoForEachKernel<TJob, T1, T2>>(batchIndex);

        internal void Execute<TKernel>(int batchIndex) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2>
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            uint version = ChangeVersion;
            fixed (ulong* inline = Payload.Inline)
            {
                byte* data = Payload.External != null ? Payload.External : (byte*)inline;
                NativeQuery* query = (NativeQuery*)data;
                TJob* job = (TJob*)(data + JobPayload.JobOffset);
                for (int chunkIndexInQuery = begin; chunkIndexInQuery < end; chunkIndexInQuery++)
                {
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    int rowCount = chunk.Count;
                    if (rowCount <= 0)
                        continue;
                    TJob jobForThisChunk = *job;
                    Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), rowCount);
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                }
            }
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2>
        {
            for (int row = default(TKernel).Rows(ref job, rows1, rows2, rowCount); row < rowCount; row++)
                job.Execute(ref rows1[row], ref rows2[row]);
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
        /// <summary>The query and your job struct (see <see cref="JobPayload"/>).</summary>
        public JobPayload Payload;
        public int ChunkCount;
        public int ChunksPerBatch;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public ComponentType Column2;
        public ComponentType Column3;
        public uint ChangeVersion;

        public void Execute(int batchIndex) => Execute<NoForEachKernel<TJob, T1, T2, T3>>(batchIndex);

        internal void Execute<TKernel>(int batchIndex) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3>
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            ComponentType column3 = Column3;
            uint version = ChangeVersion;
            fixed (ulong* inline = Payload.Inline)
            {
                byte* data = Payload.External != null ? Payload.External : (byte*)inline;
                NativeQuery* query = (NativeQuery*)data;
                TJob* job = (TJob*)(data + JobPayload.JobOffset);
                for (int chunkIndexInQuery = begin; chunkIndexInQuery < end; chunkIndexInQuery++)
                {
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    int rowCount = chunk.Count;
                    if (rowCount <= 0)
                        continue;
                    TJob jobForThisChunk = *job;
                    Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), rowCount);
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                }
            }
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3>
        {
            for (int row = default(TKernel).Rows(ref job, rows1, rows2, rows3, rowCount); row < rowCount; row++)
                job.Execute(ref rows1[row], ref rows2[row], ref rows3[row]);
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
        /// <summary>The query and your job struct (see <see cref="JobPayload"/>).</summary>
        public JobPayload Payload;
        public int ChunkCount;
        public int ChunksPerBatch;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public uint ChangeVersion;

        public void Execute(int batchIndex)
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            uint version = ChangeVersion;
            fixed (ulong* inline = Payload.Inline)
            {
                byte* data = Payload.External != null ? Payload.External : (byte*)inline;
                NativeQuery* query = (NativeQuery*)data;
                TJob* job = (TJob*)(data + JobPayload.JobOffset);
                for (int chunkIndexInQuery = begin; chunkIndexInQuery < end; chunkIndexInQuery++)
                {
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    int rowCount = chunk.Count;
                    if (rowCount <= 0)
                        continue;
                    TJob jobForThisChunk = *job;
                    Rows(ref jobForThisChunk, chunk.Entities, chunk.GetComponents<T1>(column1), rowCount);
                    chunk.MarkChanged(column1, version);
                }
            }
        }

        static void Rows([NoAlias] ref TJob job, ChunkEntities entities, [NoAlias] T1* rows1, int rowCount)
        {
            for (int row = 0; row < rowCount; row++)
                job.Execute(entities[row], ref rows1[row]);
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
        /// <summary>The query and your job struct (see <see cref="JobPayload"/>).</summary>
        public JobPayload Payload;
        public int ChunkCount;
        public int ChunksPerBatch;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        public FrentJobSafetySlots Safety;

        void IFrentSafetyJob.SetSafety(in FrentJobSafetySlots slots) => Safety = slots;
#endif
        public ComponentType Column1;
        public ComponentType Column2;
        public uint ChangeVersion;

        public void Execute(int batchIndex)
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            uint version = ChangeVersion;
            fixed (ulong* inline = Payload.Inline)
            {
                byte* data = Payload.External != null ? Payload.External : (byte*)inline;
                NativeQuery* query = (NativeQuery*)data;
                TJob* job = (TJob*)(data + JobPayload.JobOffset);
                for (int chunkIndexInQuery = begin; chunkIndexInQuery < end; chunkIndexInQuery++)
                {
                    ChunkView chunk = query->GetChunk(chunkIndexInQuery);
                    int rowCount = chunk.Count;
                    if (rowCount <= 0)
                        continue;
                    TJob jobForThisChunk = *job;
                    Rows(ref jobForThisChunk, chunk.Entities, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), rowCount);
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                }
            }
        }

        static void Rows([NoAlias] ref TJob job, ChunkEntities entities, [NoAlias] T1* rows1, [NoAlias] T2* rows2, int rowCount)
        {
            for (int row = 0; row < rowCount; row++)
                job.Execute(entities[row], ref rows1[row], ref rows2[row]);
        }
    }
}
