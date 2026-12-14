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
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            BeginQueryAccess(in query, queryTypesAreWrites: true);
            return ScheduleWrapper(new ChunkJobParallel<TJob> { JobData = block.JobData, Query = block.Query }, ref block, in world, dependsOn);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> once per chunk of <paramref name="query"/>, with the access the job declares
        /// (reads, writes, exclusive). The query's own types are not added: declare every type the job touches, for example
        /// with <c>SystemDesc.FromQuery(query.Desc).Write&lt;T&gt;()</c>.
        /// </summary>
        public static JobHandle ScheduleBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            BeginDeclaredAccess(in access);
            return ScheduleWrapper(new ChunkJobParallel<TJob> { JobData = block.JobData, Query = block.Query }, ref block, in world, dependsOn);
        }

        /// <summary>Runs <paramref name="job"/> once per chunk at once on the calling thread, as Burst code.</summary>
        public static void RunBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return;
            BeginQueryAccess(in query, queryTypesAreWrites: true);
            RunWrapper(new ChunkJobParallel<TJob> { JobData = block.JobData, Query = block.Query }, ref block, in world);
        }

        /// <summary>Runs <paramref name="job"/> once per chunk at once on the calling thread, with declared access.</summary>
        public static void RunBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return;
            BeginDeclaredAccess(in access);
            RunWrapper(new ChunkJobParallel<TJob> { JobData = block.JobData, Query = block.Query }, ref block, in world);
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
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            BeginQueryAccess(in query, queryTypesAreWrites: true);
            return ScheduleSingleThreadedWrapper(SingleThreaded(ref block), ref block, in world, dependsOn);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> as one <see cref="ChunkJob{TJob}"/> with the access the job declares (reads,
        /// writes, exclusive), as <see cref="ScheduleBurst{TJob}(NativeQuery, TJob, in NativeWorld, in SystemDesc, JobHandle)"/>.
        /// </summary>
        public static JobHandle ScheduleBurstSingleThreaded<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            BeginDeclaredAccess(in access);
            return ScheduleSingleThreadedWrapper(SingleThreaded(ref block), ref block, in world, dependsOn);
        }

        /// <summary>
        /// Runs <paramref name="job"/> as one <see cref="ChunkJob{TJob}"/> at once on the calling thread, as Burst code, then
        /// copies the job struct's final state back into <paramref name="job"/>. An empty query leaves it unchanged.
        /// </summary>
        public static void RunBurstSingleThreaded<TJob>(this NativeQuery query, ref TJob job, in NativeWorld world)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return;
            BeginQueryAccess(in query, queryTypesAreWrites: true);
            RunSingleThreadedWrapper(SingleThreaded(ref block), ref block, in world, ref job);
        }

        /// <summary>Runs <paramref name="job"/> as one <see cref="ChunkJob{TJob}"/> at once, with declared access, and copies it back.</summary>
        public static void RunBurstSingleThreaded<TJob>(this NativeQuery query, ref TJob job, in NativeWorld world, in SystemDesc access)
            where TJob : unmanaged, IChunkJob
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return;
            BeginDeclaredAccess(in access);
            RunSingleThreadedWrapper(SingleThreaded(ref block), ref block, in world, ref job);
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
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            ForEachJob<TJob, T1> wrapper = new ForEachJob<TJob, T1>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, default, default);
            return ScheduleWrapper(wrapper, ref block, in world, dependsOn);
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
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            ForEachJob<TJob, T1, T2> wrapper = new ForEachJob<TJob, T1, T2>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                Column2 = ComponentType<T2>.Value,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, wrapper.Column2, default);
            return ScheduleWrapper(wrapper, ref block, in world, dependsOn);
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
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            ForEachJob<TJob, T1, T2, T3> wrapper = new ForEachJob<TJob, T1, T2, T3>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                Column2 = ComponentType<T2>.Value,
                Column3 = ComponentType<T3>.Value,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, wrapper.Column2, wrapper.Column3);
            return ScheduleWrapper(wrapper, ref block, in world, dependsOn);
        }

        public static JobHandle ScheduleForEachWithEntity<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1>(query, job, in world, default(SystemDesc), dependsOn);

        public static JobHandle ScheduleForEachWithEntity<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
        {
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            ForEachWithEntityJob<TJob, T1> wrapper = new ForEachWithEntityJob<TJob, T1>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, default, default);
            return ScheduleWrapper(wrapper, ref block, in world, dependsOn);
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
            if (!JobBlock<TJob>.TryCreate(query, in job, Allocator.TempJob, out JobBlock<TJob> block))
                return dependsOn;
            ForEachWithEntityJob<TJob, T1, T2> wrapper = new ForEachWithEntityJob<TJob, T1, T2>
            {
                JobData = block.JobData,
                Query = block.Query,
                Column1 = ComponentType<T1>.Value,
                Column2 = ComponentType<T2>.Value,
                ChangeVersion = world.GlobalVersion,
            };
            BeginForEachAccess(in query, in additionalAccess, wrapper.Column1, wrapper.Column2, default);
            return ScheduleWrapper(wrapper, ref block, in world, dependsOn);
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

        static JobHandle ScheduleWrapper<TWrapper, TJob>(TWrapper wrapper, ref JobBlock<TJob> block, in NativeWorld world, JobHandle dependsOn)
            where TWrapper : struct, IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
            where TJob : unmanaged
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = EndAccessIntoWrapper(ref wrapper, ref block, in world);
#endif
            JobHandle work;
            try
            {
                work = wrapper.Schedule(block.ChunkCount, 1, dependsOn);
            }
            catch
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.Abandon(ref pending);
#endif
                block.FreeNow();
                throw;
            }
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.Scheduled(ref pending, in world, work);
#endif
            return block.FreeAfter(work);
        }

        static void RunWrapper<TWrapper, TJob>(TWrapper wrapper, ref JobBlock<TJob> block, in NativeWorld world)
            where TWrapper : struct, IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
            where TJob : unmanaged
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = EndAccessIntoWrapper(ref wrapper, ref block, in world);
#endif
            try
            {
                wrapper.Run(block.ChunkCount);
            }
            finally
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.Abandon(ref pending);
#endif
                block.FreeNow();
            }
        }

        static ChunkJob<TJob> SingleThreaded<TJob>(ref JobBlock<TJob> block)
            where TJob : unmanaged, IChunkJob
        {
            return new ChunkJob<TJob> { JobData = block.JobData, Query = block.Query, ChunkCount = block.ChunkCount };
        }

        // The IJob twin of ScheduleWrapper: the same safety steps (EndAccessIntoWrapper, then Scheduled or Abandon), only
        // the Unity schedule call differs.
        static JobHandle ScheduleSingleThreadedWrapper<TWrapper, TJob>(TWrapper wrapper, ref JobBlock<TJob> block, in NativeWorld world, JobHandle dependsOn)
            where TWrapper : struct, IJob
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
            where TJob : unmanaged
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = EndAccessIntoWrapper(ref wrapper, ref block, in world);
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
                block.FreeNow();
                throw;
            }
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.Scheduled(ref pending, in world, work);
#endif
            return block.FreeAfter(work);
        }

        // The IJob twin of RunWrapper; also copies the job struct's final state back to the caller.
        static void RunSingleThreadedWrapper<TWrapper, TJob>(TWrapper wrapper, ref JobBlock<TJob> block, in NativeWorld world, ref TJob job)
            where TWrapper : struct, IJob
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
            where TJob : unmanaged
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = EndAccessIntoWrapper(ref wrapper, ref block, in world);
#endif
            try
            {
                wrapper.Run();
                job = *block.JobData;
            }
            finally
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.Abandon(ref pending);
#endif
                block.FreeNow();
            }
        }

#if ENABLE_UNITY_COLLECTIONS_CHECKS
        // Ends the access set begun by a Begin*Access helper and hands the wrapper its tokens. If the world refuses the
        // access (a structure change while jobs ran), the job block is freed before the exception leaves.
        static FrentJobSafety.PendingJob EndAccessIntoWrapper<TWrapper, TJob>(ref TWrapper wrapper, ref JobBlock<TJob> block, in NativeWorld world)
            where TWrapper : struct, IFrentSafetyJob
            where TJob : unmanaged
        {
            FrentJobSafety.PendingJob pending;
            try
            {
                pending = FrentJobSafety.EndAccess(in world);
            }
            catch
            {
                block.FreeNow();
                throw;
            }
            wrapper.SetSafety(in pending.Slots);
            return pending;
        }
#endif
    }
}
