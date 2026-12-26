using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// Schedules Frent.Native queries on Unity's job system. Every method is main-thread only and takes the world the query
    /// belongs to: the ForEach wrappers read its change version, and with <c>ENABLE_UNITY_COLLECTIONS_CHECKS</c> every
    /// schedule registers the job's access with Unity's job debugger through <see cref="FrentJobSafety"/>.
    /// <para>
    /// Access sets: a ForEach job writes every type it passes by ref (it marks them changed) and reads the query's other
    /// All/Any types. A chunk job writes every All/Any type of its query, unless you pass a <see cref="SystemDesc"/> that
    /// declares exactly what it touches (types reached through a <see cref="ComponentLookup{T}"/> included). Pass the extra
    /// types a ForEach job reaches through lookups as <c>additionalAccess</c>.
    /// </para>
    /// </summary>
    public static unsafe class NativeQueryJobExtensions
    {
        // ---- chunk jobs ----

        /// <summary>
        /// Schedules <paramref name="job"/> once per chunk of <paramref name="query"/>. For the safety checks the job writes
        /// every All/Any type of the query; use the overload with a <see cref="SystemDesc"/> to declare less.
        /// </summary>
        public static JobHandle ScheduleBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            BeginQueryAccess(in query, queryTypesAreWrites: true);
            return ScheduleChunkWrapper(Parallel<TJob>(in payload, chunkCount), ref payload, in world, chunkCount, dependsOn);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> once per chunk of <paramref name="query"/>, with the access the job declares
        /// (reads, writes, exclusive). The query's own types are not added: declare every type the job touches, for example
        /// with <c>SystemDesc.FromQuery(query.Desc).Write&lt;T&gt;()</c>.
        /// </summary>
        public static JobHandle ScheduleBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            BeginDeclaredAccess(in access);
            return ScheduleChunkWrapper(Parallel<TJob>(in payload, chunkCount), ref payload, in world, chunkCount, dependsOn);
        }

        /// <summary>Runs <paramref name="job"/> once per chunk at once on the calling thread, as Burst code.</summary>
        public static void RunBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return;
            BeginQueryAccess(in query, queryTypesAreWrites: true);
            RunWrapper(Parallel<TJob>(in payload, chunkCount), ref payload, in world, chunkCount);
        }

        /// <summary>Runs <paramref name="job"/> once per chunk at once on the calling thread, with declared access.</summary>
        public static void RunBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return;
            BeginDeclaredAccess(in access);
            RunWrapper(Parallel<TJob>(in payload, chunkCount), ref payload, in world, chunkCount);
        }

        // ---- single-threaded chunk jobs (IJob) ----

        /// <summary>
        /// Schedules <paramref name="job"/> as one <see cref="ChunkJob{TJob}"/>: one worker thread, every chunk in
        /// <c>chunkIndexInQuery</c> order, one copy of the job struct for all chunks. Same access set as
        /// <see cref="ScheduleBurst{TJob}(NativeQuery, TJob, in NativeWorld, JobHandle)"/>: the job writes every All/Any type
        /// of the query; use the overload with a <see cref="SystemDesc"/> to declare less.
        /// </summary>
        public static JobHandle ScheduleBurstSingleThreaded<TJob>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            BeginQueryAccess(in query, queryTypesAreWrites: true);
            return ScheduleSingleThreadedWrapper(SingleThreaded<TJob>(in payload, chunkCount), ref payload, in world, dependsOn);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> as one <see cref="ChunkJob{TJob}"/> with the access the job declares (reads,
        /// writes, exclusive), as <see cref="ScheduleBurst{TJob}(NativeQuery, TJob, in NativeWorld, in SystemDesc, JobHandle)"/>.
        /// </summary>
        public static JobHandle ScheduleBurstSingleThreaded<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            BeginDeclaredAccess(in access);
            return ScheduleSingleThreadedWrapper(SingleThreaded<TJob>(in payload, chunkCount), ref payload, in world, dependsOn);
        }

        /// <summary>
        /// Runs <paramref name="job"/> as one <see cref="ChunkJob{TJob}"/> at once on the calling thread, as Burst code, then
        /// copies the job struct's final state back into <paramref name="job"/>. An empty query leaves it unchanged.
        /// </summary>
        public static void RunBurstSingleThreaded<TJob>(this NativeQuery query, ref TJob job, in NativeWorld world)
            where TJob : unmanaged, IChunkJob
        {
            // forceExternal: Run works on a copy of the wrapper, so the job struct lives in a block it can be read back from.
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, true, out JobPayload payload, out int chunkCount))
                return;
            BeginQueryAccess(in query, queryTypesAreWrites: true);
            RunSingleThreadedWrapper(SingleThreaded<TJob>(in payload, chunkCount), ref payload, in world, ref job);
        }

        /// <summary>Runs <paramref name="job"/> as one <see cref="ChunkJob{TJob}"/> at once, with declared access, and copies it back.</summary>
        public static void RunBurstSingleThreaded<TJob>(this NativeQuery query, ref TJob job, in NativeWorld world, in SystemDesc access)
            where TJob : unmanaged, IChunkJob
        {
            // forceExternal: Run works on a copy of the wrapper, so the job struct lives in a block it can be read back from.
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, true, out JobPayload payload, out int chunkCount))
                return;
            BeginDeclaredAccess(in access);
            RunSingleThreadedWrapper(SingleThreaded<TJob>(in payload, chunkCount), ref payload, in world, ref job);
        }

        // ---- ForEach ----

        public static JobHandle ScheduleForEach<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1>
            where T1 : unmanaged
            => ScheduleForEach<TJob, T1>(query, job, in world, default(SystemDesc), dependsOn);

        public static JobHandle ScheduleForEach<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1>
            where T1 : unmanaged
        {
            ComponentType column1 = ComponentType<T1>.Value;
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            int chunksPerBatch = FrentJobBatching.GetChunksPerBatch(chunkCount);
            ForEachJob<TJob, T1> wrapper = new ForEachJob<TJob, T1>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, default, default);
            int batchCount = FrentJobBatching.BatchCount(chunkCount, chunksPerBatch);
            if (ForEachKernelOf<TJob, T1>.Schedule != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1>.Schedule(in wrapper, ref payload, in world, batchCount, dependsOn);
            return ScheduleWrapper(wrapper, ref payload, in world, batchCount, dependsOn);
        }

        public static JobHandle ScheduleForEach<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
            => ScheduleForEach<TJob, T1, T2>(query, job, in world, default(SystemDesc), dependsOn);

        public static JobHandle ScheduleForEach<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            ComponentType column1 = ComponentType<T1>.Value;
            ComponentType column2 = ComponentType<T2>.Value;
            CheckDistinct(column1, column2, default);
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            int chunksPerBatch = FrentJobBatching.GetChunksPerBatch(chunkCount);
            ForEachJob<TJob, T1, T2> wrapper = new ForEachJob<TJob, T1, T2>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, wrapper.Column2, default);
            int batchCount = FrentJobBatching.BatchCount(chunkCount, chunksPerBatch);
            if (ForEachKernelOf<TJob, T1, T2>.Schedule != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1, T2>.Schedule(in wrapper, ref payload, in world, batchCount, dependsOn);
            return ScheduleWrapper(wrapper, ref payload, in world, batchCount, dependsOn);
        }

        public static JobHandle ScheduleForEach<TJob, T1, T2, T3>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            => ScheduleForEach<TJob, T1, T2, T3>(query, job, in world, default(SystemDesc), dependsOn);

        public static JobHandle ScheduleForEach<TJob, T1, T2, T3>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            ComponentType column1 = ComponentType<T1>.Value;
            ComponentType column2 = ComponentType<T2>.Value;
            ComponentType column3 = ComponentType<T3>.Value;
            CheckDistinct(column1, column2, column3);
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            int chunksPerBatch = FrentJobBatching.GetChunksPerBatch(chunkCount);
            ForEachJob<TJob, T1, T2, T3> wrapper = new ForEachJob<TJob, T1, T2, T3>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, wrapper.Column2, wrapper.Column3);
            int batchCount = FrentJobBatching.BatchCount(chunkCount, chunksPerBatch);
            if (ForEachKernelOf<TJob, T1, T2, T3>.Schedule != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1, T2, T3>.Schedule(in wrapper, ref payload, in world, batchCount, dependsOn);
            return ScheduleWrapper(wrapper, ref payload, in world, batchCount, dependsOn);
        }

        public static JobHandle ScheduleForEachWithEntity<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1>(query, job, in world, default(SystemDesc), dependsOn);

        public static JobHandle ScheduleForEachWithEntity<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
        {
            ComponentType column1 = ComponentType<T1>.Value;
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            int chunksPerBatch = FrentJobBatching.GetChunksPerBatch(chunkCount);
            ForEachWithEntityJob<TJob, T1> wrapper = new ForEachWithEntityJob<TJob, T1>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, default, default);
            return ScheduleWrapper(wrapper, ref payload, in world, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), dependsOn);
        }

        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1, T2>(query, job, in world, default(SystemDesc), dependsOn);

        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            ComponentType column1 = ComponentType<T1>.Value;
            ComponentType column2 = ComponentType<T2>.Value;
            CheckDistinct(column1, column2, default);
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            int chunksPerBatch = FrentJobBatching.GetChunksPerBatch(chunkCount);
            ForEachWithEntityJob<TJob, T1, T2> wrapper = new ForEachWithEntityJob<TJob, T1, T2>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, wrapper.Column2, default);
            return ScheduleWrapper(wrapper, ref payload, in world, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), dependsOn);
        }

        // ---- shared ----

        static void BeginQueryAccess(in NativeQuery query, bool queryTypesAreWrites)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.BeginAccess();
            FrentJobSafety.AddQuery(query.Desc, queryTypesAreWrites);
#endif
        }

        static void BeginDeclaredAccess(in SystemDesc access)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.BeginAccess();
            FrentJobSafety.AddDeclared(in access);
#endif
        }

        static void BeginForEachAccess(in NativeQuery query, in SystemDesc additionalAccess, ComponentType write1, ComponentType write2, ComponentType write3)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.BeginAccess();
            FrentJobSafety.AddWrite(write1.TypeIndex);
            FrentJobSafety.AddWrite(write2.TypeIndex);
            FrentJobSafety.AddWrite(write3.TypeIndex);
            FrentJobSafety.AddQuery(query.Desc, asWrites: false);
            FrentJobSafety.AddDeclared(in additionalAccess);
#endif
        }

        static void CheckDistinct(ComponentType column1, ComponentType column2, ComponentType column3)
        {
            // The wrappers hand the columns to the row loop as [NoAlias] pointers, so a repeated type would be a lie to Burst.
            if (column1.TypeIndex == column2.TypeIndex || (column3.TypeIndex != 0 && (column3.TypeIndex == column1.TypeIndex || column3.TypeIndex == column2.TypeIndex)))
                throw new System.InvalidOperationException("ScheduleForEach type parameters must be distinct.");
        }

        static ChunkJobParallel<TJob> Parallel<TJob>(in JobPayload payload, int chunkCount)
            where TJob : unmanaged, IChunkJob
        {
            return new ChunkJobParallel<TJob>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = FrentJobBatching.GetChunksPerBatch(chunkCount),
            };
        }

        internal static JobHandle ScheduleWrapper<TWrapper>(TWrapper wrapper, ref JobPayload payload, in NativeWorld world, int batchCount, JobHandle dependsOn)
            where TWrapper : struct, IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = EndAccessIntoWrapper(ref wrapper, ref payload, in world);
#endif
            JobHandle work;
            try
            {
                // One parallel-for index per batch of chunks (FrentJobBatching), so innerloopBatchCount stays 1.
                work = wrapper.Schedule(batchCount, 1, dependsOn);
            }
            catch
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.Abandon(ref pending);
#endif
                payload.FreeNow();
                throw;
            }
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.Scheduled(ref pending, in world, work);
#endif
            return payload.FreeAfter(work);
        }

        static JobHandle ScheduleChunkWrapper<TJob>(ChunkJobParallel<TJob> wrapper, ref JobPayload payload, in NativeWorld world, int chunkCount, JobHandle dependsOn)
            where TJob : unmanaged, IChunkJob
            => ScheduleWrapper(wrapper, ref payload, in world, FrentJobBatching.BatchCount(chunkCount, wrapper.ChunksPerBatch), dependsOn);

        static void RunWrapper<TJob>(ChunkJobParallel<TJob> wrapper, ref JobPayload payload, in NativeWorld world, int chunkCount)
            where TJob : unmanaged, IChunkJob
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = EndAccessIntoWrapper(ref wrapper, ref payload, in world);
#endif
            try
            {
                wrapper.Run(FrentJobBatching.BatchCount(chunkCount, wrapper.ChunksPerBatch));
            }
            finally
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.Abandon(ref pending);
#endif
                payload.FreeNow();
            }
        }

        static ChunkJob<TJob> SingleThreaded<TJob>(in JobPayload payload, int chunkCount)
            where TJob : unmanaged, IChunkJob
        {
            return new ChunkJob<TJob> { Payload = payload, ChunkCount = chunkCount };
        }

        // The IJob twin of ScheduleWrapper: the same safety steps (EndAccessIntoWrapper, then Scheduled or Abandon), only
        // the Unity schedule call differs.
        static JobHandle ScheduleSingleThreadedWrapper<TWrapper>(TWrapper wrapper, ref JobPayload payload, in NativeWorld world, JobHandle dependsOn)
            where TWrapper : struct, IJob
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = EndAccessIntoWrapper(ref wrapper, ref payload, in world);
#endif
            JobHandle work;
            try
            {
                work = wrapper.Schedule(dependsOn);
            }
            catch
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.Abandon(ref pending);
#endif
                payload.FreeNow();
                throw;
            }
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.Scheduled(ref pending, in world, work);
#endif
            return payload.FreeAfter(work);
        }

        // The IJob twin of RunWrapper; also copies the job struct's final state back to the caller from the payload block
        // (the Run callers force one: Run executes a copy of the wrapper, so an inline job could not be read back).
        static void RunSingleThreadedWrapper<TWrapper, TJob>(TWrapper wrapper, ref JobPayload payload, in NativeWorld world, ref TJob job)
            where TWrapper : struct, IJob
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
            where TJob : unmanaged
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = EndAccessIntoWrapper(ref wrapper, ref payload, in world);
#endif
            try
            {
                wrapper.Run();
                job = *payload.ExternalJob<TJob>();
            }
            finally
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.Abandon(ref pending);
#endif
                payload.FreeNow();
            }
        }

#if ENABLE_UNITY_COLLECTIONS_CHECKS
        // Ends the access set begun by a Begin*Access helper and hands the wrapper its tokens. If the world refuses the
        // access (a structure change while jobs ran), a payload block is freed before the exception leaves.
        static FrentJobSafety.PendingJob EndAccessIntoWrapper<TWrapper>(ref TWrapper wrapper, ref JobPayload payload, in NativeWorld world)
            where TWrapper : struct, IFrentSafetyJob
        {
            FrentJobSafety.PendingJob pending;
            try
            {
                pending = FrentJobSafety.EndAccess(in world);
            }
            catch
            {
                payload.FreeNow();
                throw;
            }
            wrapper.SetSafety(in pending.Slots);
            return pending;
        }
#endif
    }
}
