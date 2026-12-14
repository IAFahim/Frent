using Unity.Collections;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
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
    }
}
