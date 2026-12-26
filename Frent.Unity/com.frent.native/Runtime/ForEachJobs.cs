// Written by Frent.Unity/tools/gen_foreach.py: change that script, not this file.
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    // The per-entity wrappers. Each parallel-for index is one batch of ChunksPerBatch consecutive chunks of the query
    // (FrentJobBatching). Per chunk: a fresh copy of your job struct, one call per row, then the columns you got by ref are
    // marked changed with the world version read at schedule time. Chunks without rows are skipped (no copy, no version
    // bump), and so is what the query filters out: rows whose enableable components do not match, and chunks that its
    // change filter rejects.
    //
    // The row loops take the columns as [NoAlias] pointers: distinct columns of one chunk never overlap (the schedule
    // methods refuse a job whose type arguments repeat), so Burst can vectorize without runtime overlap checks. Your
    // Execute must therefore not reach the columns it gets by ref through another pointer as well, for example a
    // ComponentLookup of one of those types (Unity's safety checks cannot see that: the job holds the write right once).

    /// <summary>Runs an <c>IForEach</c> job with 1 component type over the entities of a query.</summary>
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
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows<TKernel>(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows<TKernel>(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1>
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows<TKernel>(ref job, rows1, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows<TKernel>(ref job, rows1, start, end);
                any = true;
            }
            return any;
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, int start, int end) where TKernel : unmanaged, IForEachKernel<TJob, T1>
        {
            for (int row = start + default(TKernel).Rows(ref job, rows1 + start, end - start); row < end; row++)
                job.Execute(ref rows1[row]);
        }
    }

    /// <summary>Runs an <c>IForEach</c> job with 2 component types over the entities of a query.</summary>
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
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows<TKernel>(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows<TKernel>(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2>
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows<TKernel>(ref job, rows1, rows2, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows<TKernel>(ref job, rows1, rows2, start, end);
                any = true;
            }
            return any;
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, int start, int end) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2>
        {
            for (int row = start + default(TKernel).Rows(ref job, rows1 + start, rows2 + start, end - start); row < end; row++)
                job.Execute(ref rows1[row], ref rows2[row]);
        }
    }

    /// <summary>Runs an <c>IForEach</c> job with 3 component types over the entities of a query.</summary>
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
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows<TKernel>(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows<TKernel>(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, T3* rows3, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3>
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows<TKernel>(ref job, rows1, rows2, rows3, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows<TKernel>(ref job, rows1, rows2, rows3, start, end);
                any = true;
            }
            return any;
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, int start, int end) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3>
        {
            for (int row = start + default(TKernel).Rows(ref job, rows1 + start, rows2 + start, rows3 + start, end - start); row < end; row++)
                job.Execute(ref rows1[row], ref rows2[row], ref rows3[row]);
        }
    }

    /// <summary>Runs an <c>IForEach</c> job with 4 component types over the entities of a query.</summary>
    [BurstCompile]
    public unsafe struct ForEachJob<TJob, T1, T2, T3, T4> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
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
        public ComponentType Column4;
        public uint ChangeVersion;
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

        public void Execute(int batchIndex) => Execute<NoForEachKernel<TJob, T1, T2, T3, T4>>(batchIndex);

        internal void Execute<TKernel>(int batchIndex) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4>
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            ComponentType column3 = Column3;
            ComponentType column4 = Column4;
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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows<TKernel>(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                    chunk.MarkChanged(column4, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows<TKernel>(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, T3* rows3, T4* rows4, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4>
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows<TKernel>(ref job, rows1, rows2, rows3, rows4, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows<TKernel>(ref job, rows1, rows2, rows3, rows4, start, end);
                any = true;
            }
            return any;
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, int start, int end) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4>
        {
            for (int row = start + default(TKernel).Rows(ref job, rows1 + start, rows2 + start, rows3 + start, rows4 + start, end - start); row < end; row++)
                job.Execute(ref rows1[row], ref rows2[row], ref rows3[row], ref rows4[row]);
        }
    }

    /// <summary>Runs an <c>IForEach</c> job with 5 component types over the entities of a query.</summary>
    [BurstCompile]
    public unsafe struct ForEachJob<TJob, T1, T2, T3, T4, T5> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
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
        public ComponentType Column4;
        public ComponentType Column5;
        public uint ChangeVersion;
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

        public void Execute(int batchIndex) => Execute<NoForEachKernel<TJob, T1, T2, T3, T4, T5>>(batchIndex);

        internal void Execute<TKernel>(int batchIndex) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5>
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            ComponentType column3 = Column3;
            ComponentType column4 = Column4;
            ComponentType column5 = Column5;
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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows<TKernel>(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), chunk.GetComponents<T5>(column5), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), chunk.GetComponents<T5>(column5), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                    chunk.MarkChanged(column4, version);
                    chunk.MarkChanged(column5, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows<TKernel>(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, T3* rows3, T4* rows4, T5* rows5, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5>
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows<TKernel>(ref job, rows1, rows2, rows3, rows4, rows5, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows<TKernel>(ref job, rows1, rows2, rows3, rows4, rows5, start, end);
                any = true;
            }
            return any;
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, [NoAlias] T5* rows5, int start, int end) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5>
        {
            for (int row = start + default(TKernel).Rows(ref job, rows1 + start, rows2 + start, rows3 + start, rows4 + start, rows5 + start, end - start); row < end; row++)
                job.Execute(ref rows1[row], ref rows2[row], ref rows3[row], ref rows4[row], ref rows5[row]);
        }
    }

    /// <summary>Runs an <c>IForEach</c> job with 6 component types over the entities of a query.</summary>
    [BurstCompile]
    public unsafe struct ForEachJob<TJob, T1, T2, T3, T4, T5, T6> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
        where T6 : unmanaged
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
        public ComponentType Column4;
        public ComponentType Column5;
        public ComponentType Column6;
        public uint ChangeVersion;
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

        public void Execute(int batchIndex) => Execute<NoForEachKernel<TJob, T1, T2, T3, T4, T5, T6>>(batchIndex);

        internal void Execute<TKernel>(int batchIndex) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5, T6>
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            ComponentType column3 = Column3;
            ComponentType column4 = Column4;
            ComponentType column5 = Column5;
            ComponentType column6 = Column6;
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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows<TKernel>(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), chunk.GetComponents<T5>(column5), chunk.GetComponents<T6>(column6), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows<TKernel>(ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), chunk.GetComponents<T5>(column5), chunk.GetComponents<T6>(column6), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                    chunk.MarkChanged(column4, version);
                    chunk.MarkChanged(column5, version);
                    chunk.MarkChanged(column6, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows<TKernel>(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, T3* rows3, T4* rows4, T5* rows5, T6* rows6, int rowCount) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5, T6>
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows<TKernel>(ref job, rows1, rows2, rows3, rows4, rows5, rows6, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows<TKernel>(ref job, rows1, rows2, rows3, rows4, rows5, rows6, start, end);
                any = true;
            }
            return any;
        }

        static void Rows<TKernel>([NoAlias] ref TJob job, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, [NoAlias] T5* rows5, [NoAlias] T6* rows6, int start, int end) where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5, T6>
        {
            for (int row = start + default(TKernel).Rows(ref job, rows1 + start, rows2 + start, rows3 + start, rows4 + start, rows5 + start, rows6 + start, end - start); row < end; row++)
                job.Execute(ref rows1[row], ref rows2[row], ref rows3[row], ref rows4[row], ref rows5[row], ref rows6[row]);
        }
    }

    /// <summary>Runs an <c>IForEachWithEntity</c> job with 1 component type over the entities of a query.</summary>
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
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows(ref jobForThisChunk, chunk.Entities, chunk.GetComponents<T1>(column1), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, int rowCount)
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ChunkEntities entities = chunk.Entities;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows(ref job, entities, rows1, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows(ref job, entities, rows1, start, end);
                any = true;
            }
            return any;
        }

        static void Rows([NoAlias] ref TJob job, ChunkEntities entities, [NoAlias] T1* rows1, int start, int end)
        {
            for (int row = start; row < end; row++)
                job.Execute(entities[row], ref rows1[row]);
        }
    }

    /// <summary>Runs an <c>IForEachWithEntity</c> job with 2 component types over the entities of a query.</summary>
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
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows(ref jobForThisChunk, chunk.Entities, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, int rowCount)
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ChunkEntities entities = chunk.Entities;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows(ref job, entities, rows1, rows2, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows(ref job, entities, rows1, rows2, start, end);
                any = true;
            }
            return any;
        }

        static void Rows([NoAlias] ref TJob job, ChunkEntities entities, [NoAlias] T1* rows1, [NoAlias] T2* rows2, int start, int end)
        {
            for (int row = start; row < end; row++)
                job.Execute(entities[row], ref rows1[row], ref rows2[row]);
        }
    }

    /// <summary>Runs an <c>IForEachWithEntity</c> job with 3 component types over the entities of a query.</summary>
    [BurstCompile]
    public unsafe struct ForEachWithEntityJob<TJob, T1, T2, T3> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEachWithEntity<T1, T2, T3>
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
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

        public void Execute(int batchIndex)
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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows(ref jobForThisChunk, chunk.Entities, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, T3* rows3, int rowCount)
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ChunkEntities entities = chunk.Entities;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows(ref job, entities, rows1, rows2, rows3, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows(ref job, entities, rows1, rows2, rows3, start, end);
                any = true;
            }
            return any;
        }

        static void Rows([NoAlias] ref TJob job, ChunkEntities entities, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, int start, int end)
        {
            for (int row = start; row < end; row++)
                job.Execute(entities[row], ref rows1[row], ref rows2[row], ref rows3[row]);
        }
    }

    /// <summary>Runs an <c>IForEachWithEntity</c> job with 4 component types over the entities of a query.</summary>
    [BurstCompile]
    public unsafe struct ForEachWithEntityJob<TJob, T1, T2, T3, T4> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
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
        public ComponentType Column4;
        public uint ChangeVersion;
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

        public void Execute(int batchIndex)
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            ComponentType column3 = Column3;
            ComponentType column4 = Column4;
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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows(ref jobForThisChunk, chunk.Entities, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                    chunk.MarkChanged(column4, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, T3* rows3, T4* rows4, int rowCount)
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ChunkEntities entities = chunk.Entities;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows(ref job, entities, rows1, rows2, rows3, rows4, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows(ref job, entities, rows1, rows2, rows3, rows4, start, end);
                any = true;
            }
            return any;
        }

        static void Rows([NoAlias] ref TJob job, ChunkEntities entities, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, int start, int end)
        {
            for (int row = start; row < end; row++)
                job.Execute(entities[row], ref rows1[row], ref rows2[row], ref rows3[row], ref rows4[row]);
        }
    }

    /// <summary>Runs an <c>IForEachWithEntity</c> job with 5 component types over the entities of a query.</summary>
    [BurstCompile]
    public unsafe struct ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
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
        public ComponentType Column4;
        public ComponentType Column5;
        public uint ChangeVersion;
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

        public void Execute(int batchIndex)
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            ComponentType column3 = Column3;
            ComponentType column4 = Column4;
            ComponentType column5 = Column5;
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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), chunk.GetComponents<T5>(column5), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows(ref jobForThisChunk, chunk.Entities, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), chunk.GetComponents<T5>(column5), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                    chunk.MarkChanged(column4, version);
                    chunk.MarkChanged(column5, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, T3* rows3, T4* rows4, T5* rows5, int rowCount)
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ChunkEntities entities = chunk.Entities;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows(ref job, entities, rows1, rows2, rows3, rows4, rows5, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows(ref job, entities, rows1, rows2, rows3, rows4, rows5, start, end);
                any = true;
            }
            return any;
        }

        static void Rows([NoAlias] ref TJob job, ChunkEntities entities, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, [NoAlias] T5* rows5, int start, int end)
        {
            for (int row = start; row < end; row++)
                job.Execute(entities[row], ref rows1[row], ref rows2[row], ref rows3[row], ref rows4[row], ref rows5[row]);
        }
    }

    /// <summary>Runs an <c>IForEachWithEntity</c> job with 6 component types over the entities of a query.</summary>
    [BurstCompile]
    public unsafe struct ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5, T6> : IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        , IFrentSafetyJob
#endif
        where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5, T6>
        where T1 : unmanaged
        where T2 : unmanaged
        where T3 : unmanaged
        where T4 : unmanaged
        where T5 : unmanaged
        where T6 : unmanaged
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
        public ComponentType Column4;
        public ComponentType Column5;
        public ComponentType Column6;
        public uint ChangeVersion;
        /// <summary>1 when the query filters rows by enabled state or chunks by change.</summary>
        public byte Filtered;

        public void Execute(int batchIndex)
        {
            int begin = batchIndex * ChunksPerBatch;
            int end = begin + ChunksPerBatch;
            if (end > ChunkCount)
                end = ChunkCount;
            ComponentType column1 = Column1;
            ComponentType column2 = Column2;
            ComponentType column3 = Column3;
            ComponentType column4 = Column4;
            ComponentType column5 = Column5;
            ComponentType column6 = Column6;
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
                    if (Filtered != 0)
                    {
                        if (!FilteredRows(query, in chunk, ref jobForThisChunk, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), chunk.GetComponents<T5>(column5), chunk.GetComponents<T6>(column6), rowCount))
                            continue;
                    }
                    else
                    {
                        Rows(ref jobForThisChunk, chunk.Entities, chunk.GetComponents<T1>(column1), chunk.GetComponents<T2>(column2), chunk.GetComponents<T3>(column3), chunk.GetComponents<T4>(column4), chunk.GetComponents<T5>(column5), chunk.GetComponents<T6>(column6), 0, rowCount);
                    }
                    chunk.MarkChanged(column1, version);
                    chunk.MarkChanged(column2, version);
                    chunk.MarkChanged(column3, version);
                    chunk.MarkChanged(column4, version);
                    chunk.MarkChanged(column5, version);
                    chunk.MarkChanged(column6, version);
                }
            }
        }

        /// <summary>The rows of one chunk that the query lets through; false when there is none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool FilteredRows(NativeQuery* query, in ChunkView chunk, ref TJob job, T1* rows1, T2* rows2, T3* rows3, T4* rows4, T5* rows5, T6* rows6, int rowCount)
        {
            if (!query->DidChunkChange(in chunk))
                return false;
            ChunkEntities entities = chunk.Entities;
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!chunk.GetEnabledMask(mask))
            {
                Rows(ref job, entities, rows1, rows2, rows3, rows4, rows5, rows6, 0, rowCount);
                return true;
            }
            bool any = false;
            ChunkEntityEnumerator runs = new ChunkEntityEnumerator(true, mask, rowCount);
            while (runs.NextRun(out int start, out int end))
            {
                Rows(ref job, entities, rows1, rows2, rows3, rows4, rows5, rows6, start, end);
                any = true;
            }
            return any;
        }

        static void Rows([NoAlias] ref TJob job, ChunkEntities entities, [NoAlias] T1* rows1, [NoAlias] T2* rows2, [NoAlias] T3* rows3, [NoAlias] T4* rows4, [NoAlias] T5* rows5, [NoAlias] T6* rows6, int start, int end)
        {
            for (int row = start; row < end; row++)
                job.Execute(entities[row], ref rows1[row], ref rows2[row], ref rows3[row], ref rows4[row], ref rows5[row], ref rows6[row]);
        }
    }
}
