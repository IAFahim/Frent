// Written by Frent.Unity/tools/gen_foreach.py: change that script, not this file.
using System.ComponentModel;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public static unsafe partial class NativeQueryJobExtensions
    {
        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEach<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1>
            where T1 : unmanaged
            => ScheduleForEach<TJob, T1>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEach<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1>
            where T1 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEach<TJob, T1>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEach<TJob, T1>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1>
            where T1 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachJob<TJob, T1> wrapper = new ForEachJob<TJob, T1>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            if (ForEachKernelOf<TJob, T1>.Start != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1>.Start(in wrapper, ref payload, in start);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
            => ScheduleForEach<TJob, T1, T2>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEach<TJob, T1, T2>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEach<TJob, T1, T2>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachJob<TJob, T1, T2> wrapper = new ForEachJob<TJob, T1, T2>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            if (ForEachKernelOf<TJob, T1, T2>.Start != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1, T2>.Start(in wrapper, ref payload, in start);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            => ScheduleForEach<TJob, T1, T2, T3>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEach<TJob, T1, T2, T3>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEach<TJob, T1, T2, T3>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            ComponentType column3 = CheckColumn<T3>(ComponentType<T3>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex, column3.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachJob<TJob, T1, T2, T3> wrapper = new ForEachJob<TJob, T1, T2, T3>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2, column3 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            if (ForEachKernelOf<TJob, T1, T2, T3>.Start != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1, T2, T3>.Start(in wrapper, ref payload, in start);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3, T4>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            => ScheduleForEach<TJob, T1, T2, T3, T4>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3, T4>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEach<TJob, T1, T2, T3, T4>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEach<TJob, T1, T2, T3, T4>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            ComponentType column3 = CheckColumn<T3>(ComponentType<T3>.Value);
            ComponentType column4 = CheckColumn<T4>(ComponentType<T4>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex, column3.TypeIndex, column4.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachJob<TJob, T1, T2, T3, T4> wrapper = new ForEachJob<TJob, T1, T2, T3, T4>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                Column4 = column4,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2, column3, column4 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            if (ForEachKernelOf<TJob, T1, T2, T3, T4>.Start != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1, T2, T3, T4>.Start(in wrapper, ref payload, in start);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            => ScheduleForEach<TJob, T1, T2, T3, T4, T5>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEach<TJob, T1, T2, T3, T4, T5>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEach<TJob, T1, T2, T3, T4, T5>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            ComponentType column3 = CheckColumn<T3>(ComponentType<T3>.Value);
            ComponentType column4 = CheckColumn<T4>(ComponentType<T4>.Value);
            ComponentType column5 = CheckColumn<T5>(ComponentType<T5>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex, column3.TypeIndex, column4.TypeIndex, column5.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachJob<TJob, T1, T2, T3, T4, T5> wrapper = new ForEachJob<TJob, T1, T2, T3, T4, T5>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                Column4 = column4,
                Column5 = column5,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2, column3, column4, column5 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            if (ForEachKernelOf<TJob, T1, T2, T3, T4, T5>.Start != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1, T2, T3, T4, T5>.Start(in wrapper, ref payload, in start);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5, T6>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
            => ScheduleForEach<TJob, T1, T2, T3, T4, T5, T6>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3, T4, T5, T6>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEach<TJob, T1, T2, T3, T4, T5, T6>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEach<TJob, T1, T2, T3, T4, T5, T6>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            ComponentType column3 = CheckColumn<T3>(ComponentType<T3>.Value);
            ComponentType column4 = CheckColumn<T4>(ComponentType<T4>.Value);
            ComponentType column5 = CheckColumn<T5>(ComponentType<T5>.Value);
            ComponentType column6 = CheckColumn<T6>(ComponentType<T6>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex, column3.TypeIndex, column4.TypeIndex, column5.TypeIndex, column6.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachJob<TJob, T1, T2, T3, T4, T5, T6> wrapper = new ForEachJob<TJob, T1, T2, T3, T4, T5, T6>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                Column4 = column4,
                Column5 = column5,
                Column6 = column6,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2, column3, column4, column5, column6 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            if (ForEachKernelOf<TJob, T1, T2, T3, T4, T5, T6>.Start != null && BurstCompiler.IsEnabled)
                return ForEachKernelOf<TJob, T1, T2, T3, T4, T5, T6>.Start(in wrapper, ref payload, in start);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEachWithEntity<TJob, T1>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachWithEntity<TJob, T1>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachWithEntityJob<TJob, T1> wrapper = new ForEachWithEntityJob<TJob, T1>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1, T2>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEachWithEntity<TJob, T1, T2>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachWithEntity<TJob, T1, T2>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEachWithEntity<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachWithEntityJob<TJob, T1, T2> wrapper = new ForEachWithEntityJob<TJob, T1, T2>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1, T2, T3>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEachWithEntity<TJob, T1, T2, T3>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachWithEntity<TJob, T1, T2, T3>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            ComponentType column3 = CheckColumn<T3>(ComponentType<T3>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex, column3.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachWithEntityJob<TJob, T1, T2, T3> wrapper = new ForEachWithEntityJob<TJob, T1, T2, T3>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2, column3 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1, T2, T3, T4>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEachWithEntity<TJob, T1, T2, T3, T4>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachWithEntity<TJob, T1, T2, T3, T4>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            ComponentType column3 = CheckColumn<T3>(ComponentType<T3>.Value);
            ComponentType column4 = CheckColumn<T4>(ComponentType<T4>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex, column3.TypeIndex, column4.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachWithEntityJob<TJob, T1, T2, T3, T4> wrapper = new ForEachWithEntityJob<TJob, T1, T2, T3, T4>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                Column4 = column4,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2, column3, column4 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEachWithEntity<TJob, T1, T2, T3, T4, T5>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachWithEntity<TJob, T1, T2, T3, T4, T5>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            ComponentType column3 = CheckColumn<T3>(ComponentType<T3>.Value);
            ComponentType column4 = CheckColumn<T4>(ComponentType<T4>.Value);
            ComponentType column5 = CheckColumn<T5>(ComponentType<T5>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex, column3.TypeIndex, column4.TypeIndex, column5.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5> wrapper = new ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                Column4 = column4,
                Column5 = column5,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2, column3, column4, column5 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return Start(wrapper, ref payload, in start);
        }

        /// <summary>Schedules <paramref name="job"/> for every entity of <paramref name="query"/> on Unity's workers, as Burst code.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
            => ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(query, job, in world, default(SystemDesc), dependsOn);

        /// <summary>The same, for a job that also reaches the types of <paramref name="additionalAccess"/> through lookups.</summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc additionalAccess, JobHandle dependsOn = default)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            CheckWorld(in query, in world);
            return StartForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(query, in job, in additionalAccess, FrentJobMode.Parallel, dependsOn);
        }

        /// <summary>What the generated <c>job.ScheduleParallel</c>, <c>job.Schedule</c> and <c>job.Run</c> call.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            ComponentType column1 = CheckColumn<T1>(ComponentType<T1>.Value);
            ComponentType column2 = CheckColumn<T2>(ComponentType<T2>.Value);
            ComponentType column3 = CheckColumn<T3>(ComponentType<T3>.Value);
            ComponentType column4 = CheckColumn<T4>(ComponentType<T4>.Value);
            ComponentType column5 = CheckColumn<T5>(ComponentType<T5>.Value);
            ComponentType column6 = CheckColumn<T6>(ComponentType<T6>.Value);
            CheckDistinct(stackalloc int[] { column1.TypeIndex, column2.TypeIndex, column3.TypeIndex, column4.TypeIndex, column5.TypeIndex, column6.TypeIndex });
            if (!JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount))
                return dependsOn;
            NativeWorld world = query.World;
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5, T6> wrapper = new ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5, T6>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = column1,
                Column2 = column2,
                Column3 = column3,
                Column4 = column4,
                Column5 = column5,
                Column6 = column6,
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, stackalloc ComponentType[] { column1, column2, column3, column4, column5, column6 });
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return Start(wrapper, ref payload, in start);
        }
    }
}
