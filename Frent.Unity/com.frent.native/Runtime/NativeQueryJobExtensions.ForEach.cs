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
            if (!BuildForEach<TJob, T1>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1> wrapper, out FrentJobStart start))
                return dependsOn;
            bool started = false;
            JobHandle handle = default;
            StartRegisteredKernel(ref wrapper, in start, ref handle, ref started);
            if (started)
                return handle;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>The same for a job whose row loop the generator wrote (<typeparamref name="TKernel"/>).</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachKernel<TJob, TKernel, T1>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1>
            where TKernel : unmanaged, IForEachKernel<TJob, T1>
            where T1 : unmanaged
        {
            if (!BuildForEach<TJob, T1>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1> wrapper, out FrentJobStart start))
                return dependsOn;
            return UsesBurst()
                ? Start(new ForEachKernelJob<TJob, TKernel, T1> { Loop = wrapper }, ref wrapper.Payload, in start)
                : Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>Managed code finds the row loop of a job by the job's type. Burst code cannot, and runs <c>Execute</c>.</summary>
        [BurstDiscard]
        static void StartRegisteredKernel<TJob, T1>(ref ForEachJob<TJob, T1> wrapper, in FrentJobStart start, ref JobHandle handle, ref bool started)
            where TJob : unmanaged, IForEach<T1>
            where T1 : unmanaged
        {
            if (ForEachKernelOf<TJob, T1>.Start == null || !BurstCompiler.IsEnabled)
                return;
            started = true;
            handle = ForEachKernelOf<TJob, T1>.Start(in wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEach<TJob, T1>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachJob<TJob, T1> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEach<T1>
            where T1 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[1];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 1);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachJob<TJob, T1>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEach<TJob, T1, T2>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2> wrapper, out FrentJobStart start))
                return dependsOn;
            bool started = false;
            JobHandle handle = default;
            StartRegisteredKernel(ref wrapper, in start, ref handle, ref started);
            if (started)
                return handle;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>The same for a job whose row loop the generator wrote (<typeparamref name="TKernel"/>).</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachKernel<TJob, TKernel, T1, T2>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            if (!BuildForEach<TJob, T1, T2>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2> wrapper, out FrentJobStart start))
                return dependsOn;
            return UsesBurst()
                ? Start(new ForEachKernelJob<TJob, TKernel, T1, T2> { Loop = wrapper }, ref wrapper.Payload, in start)
                : Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>Managed code finds the row loop of a job by the job's type. Burst code cannot, and runs <c>Execute</c>.</summary>
        [BurstDiscard]
        static void StartRegisteredKernel<TJob, T1, T2>(ref ForEachJob<TJob, T1, T2> wrapper, in FrentJobStart start, ref JobHandle handle, ref bool started)
            where TJob : unmanaged, IForEach<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            if (ForEachKernelOf<TJob, T1, T2>.Start == null || !BurstCompiler.IsEnabled)
                return;
            started = true;
            handle = ForEachKernelOf<TJob, T1, T2>.Start(in wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEach<TJob, T1, T2>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachJob<TJob, T1, T2> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEach<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[2];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            CheckDistinct(columns, 2);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 2);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachJob<TJob, T1, T2>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEach<TJob, T1, T2, T3>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2, T3> wrapper, out FrentJobStart start))
                return dependsOn;
            bool started = false;
            JobHandle handle = default;
            StartRegisteredKernel(ref wrapper, in start, ref handle, ref started);
            if (started)
                return handle;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>The same for a job whose row loop the generator wrote (<typeparamref name="TKernel"/>).</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachKernel<TJob, TKernel, T1, T2, T3>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            if (!BuildForEach<TJob, T1, T2, T3>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2, T3> wrapper, out FrentJobStart start))
                return dependsOn;
            return UsesBurst()
                ? Start(new ForEachKernelJob<TJob, TKernel, T1, T2, T3> { Loop = wrapper }, ref wrapper.Payload, in start)
                : Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>Managed code finds the row loop of a job by the job's type. Burst code cannot, and runs <c>Execute</c>.</summary>
        [BurstDiscard]
        static void StartRegisteredKernel<TJob, T1, T2, T3>(ref ForEachJob<TJob, T1, T2, T3> wrapper, in FrentJobStart start, ref JobHandle handle, ref bool started)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            if (ForEachKernelOf<TJob, T1, T2, T3>.Start == null || !BurstCompiler.IsEnabled)
                return;
            started = true;
            handle = ForEachKernelOf<TJob, T1, T2, T3>.Start(in wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEach<TJob, T1, T2, T3>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachJob<TJob, T1, T2, T3> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEach<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[3];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            columns[2] = CheckColumn<T3>(ComponentType<T3>.Value);
            CheckDistinct(columns, 3);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 3);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachJob<TJob, T1, T2, T3>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                Column3 = columns[2],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEach<TJob, T1, T2, T3, T4>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2, T3, T4> wrapper, out FrentJobStart start))
                return dependsOn;
            bool started = false;
            JobHandle handle = default;
            StartRegisteredKernel(ref wrapper, in start, ref handle, ref started);
            if (started)
                return handle;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>The same for a job whose row loop the generator wrote (<typeparamref name="TKernel"/>).</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachKernel<TJob, TKernel, T1, T2, T3, T4>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            if (!BuildForEach<TJob, T1, T2, T3, T4>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2, T3, T4> wrapper, out FrentJobStart start))
                return dependsOn;
            return UsesBurst()
                ? Start(new ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4> { Loop = wrapper }, ref wrapper.Payload, in start)
                : Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>Managed code finds the row loop of a job by the job's type. Burst code cannot, and runs <c>Execute</c>.</summary>
        [BurstDiscard]
        static void StartRegisteredKernel<TJob, T1, T2, T3, T4>(ref ForEachJob<TJob, T1, T2, T3, T4> wrapper, in FrentJobStart start, ref JobHandle handle, ref bool started)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            if (ForEachKernelOf<TJob, T1, T2, T3, T4>.Start == null || !BurstCompiler.IsEnabled)
                return;
            started = true;
            handle = ForEachKernelOf<TJob, T1, T2, T3, T4>.Start(in wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEach<TJob, T1, T2, T3, T4>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachJob<TJob, T1, T2, T3, T4> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[4];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            columns[2] = CheckColumn<T3>(ComponentType<T3>.Value);
            columns[3] = CheckColumn<T4>(ComponentType<T4>.Value);
            CheckDistinct(columns, 4);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 4);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachJob<TJob, T1, T2, T3, T4>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                Column3 = columns[2],
                Column4 = columns[3],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEach<TJob, T1, T2, T3, T4, T5>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2, T3, T4, T5> wrapper, out FrentJobStart start))
                return dependsOn;
            bool started = false;
            JobHandle handle = default;
            StartRegisteredKernel(ref wrapper, in start, ref handle, ref started);
            if (started)
                return handle;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>The same for a job whose row loop the generator wrote (<typeparamref name="TKernel"/>).</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachKernel<TJob, TKernel, T1, T2, T3, T4, T5>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            if (!BuildForEach<TJob, T1, T2, T3, T4, T5>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2, T3, T4, T5> wrapper, out FrentJobStart start))
                return dependsOn;
            return UsesBurst()
                ? Start(new ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4, T5> { Loop = wrapper }, ref wrapper.Payload, in start)
                : Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>Managed code finds the row loop of a job by the job's type. Burst code cannot, and runs <c>Execute</c>.</summary>
        [BurstDiscard]
        static void StartRegisteredKernel<TJob, T1, T2, T3, T4, T5>(ref ForEachJob<TJob, T1, T2, T3, T4, T5> wrapper, in FrentJobStart start, ref JobHandle handle, ref bool started)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            if (ForEachKernelOf<TJob, T1, T2, T3, T4, T5>.Start == null || !BurstCompiler.IsEnabled)
                return;
            started = true;
            handle = ForEachKernelOf<TJob, T1, T2, T3, T4, T5>.Start(in wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEach<TJob, T1, T2, T3, T4, T5>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachJob<TJob, T1, T2, T3, T4, T5> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[5];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            columns[2] = CheckColumn<T3>(ComponentType<T3>.Value);
            columns[3] = CheckColumn<T4>(ComponentType<T4>.Value);
            columns[4] = CheckColumn<T5>(ComponentType<T5>.Value);
            CheckDistinct(columns, 5);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 5);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachJob<TJob, T1, T2, T3, T4, T5>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                Column3 = columns[2],
                Column4 = columns[3],
                Column5 = columns[4],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEach<TJob, T1, T2, T3, T4, T5, T6>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2, T3, T4, T5, T6> wrapper, out FrentJobStart start))
                return dependsOn;
            bool started = false;
            JobHandle handle = default;
            StartRegisteredKernel(ref wrapper, in start, ref handle, ref started);
            if (started)
                return handle;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>The same for a job whose row loop the generator wrote (<typeparamref name="TKernel"/>).</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartForEachKernel<TJob, TKernel, T1, T2, T3, T4, T5, T6>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
            where TKernel : unmanaged, IForEachKernel<TJob, T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            if (!BuildForEach<TJob, T1, T2, T3, T4, T5, T6>(query, in job, in additionalAccess, mode, dependsOn, out ForEachJob<TJob, T1, T2, T3, T4, T5, T6> wrapper, out FrentJobStart start))
                return dependsOn;
            return UsesBurst()
                ? Start(new ForEachKernelJob<TJob, TKernel, T1, T2, T3, T4, T5, T6> { Loop = wrapper }, ref wrapper.Payload, in start)
                : Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>Managed code finds the row loop of a job by the job's type. Burst code cannot, and runs <c>Execute</c>.</summary>
        [BurstDiscard]
        static void StartRegisteredKernel<TJob, T1, T2, T3, T4, T5, T6>(ref ForEachJob<TJob, T1, T2, T3, T4, T5, T6> wrapper, in FrentJobStart start, ref JobHandle handle, ref bool started)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            if (ForEachKernelOf<TJob, T1, T2, T3, T4, T5, T6>.Start == null || !BurstCompiler.IsEnabled)
                return;
            started = true;
            handle = ForEachKernelOf<TJob, T1, T2, T3, T4, T5, T6>.Start(in wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEach<TJob, T1, T2, T3, T4, T5, T6>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachJob<TJob, T1, T2, T3, T4, T5, T6> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEach<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[6];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            columns[2] = CheckColumn<T3>(ComponentType<T3>.Value);
            columns[3] = CheckColumn<T4>(ComponentType<T4>.Value);
            columns[4] = CheckColumn<T5>(ComponentType<T5>.Value);
            columns[5] = CheckColumn<T6>(ComponentType<T6>.Value);
            CheckDistinct(columns, 6);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 6);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachJob<TJob, T1, T2, T3, T4, T5, T6>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                Column3 = columns[2],
                Column4 = columns[3],
                Column5 = columns[4],
                Column6 = columns[5],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEachWithEntity<TJob, T1>(query, in job, in additionalAccess, mode, dependsOn, out ForEachWithEntityJob<TJob, T1> wrapper, out FrentJobStart start))
                return dependsOn;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEachWithEntity<TJob, T1>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachWithEntityJob<TJob, T1> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEachWithEntity<T1>
            where T1 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[1];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 1);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachWithEntityJob<TJob, T1>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEachWithEntity<TJob, T1, T2>(query, in job, in additionalAccess, mode, dependsOn, out ForEachWithEntityJob<TJob, T1, T2> wrapper, out FrentJobStart start))
                return dependsOn;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEachWithEntity<TJob, T1, T2>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachWithEntityJob<TJob, T1, T2> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEachWithEntity<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[2];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            CheckDistinct(columns, 2);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 2);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachWithEntityJob<TJob, T1, T2>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEachWithEntity<TJob, T1, T2, T3>(query, in job, in additionalAccess, mode, dependsOn, out ForEachWithEntityJob<TJob, T1, T2, T3> wrapper, out FrentJobStart start))
                return dependsOn;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEachWithEntity<TJob, T1, T2, T3>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachWithEntityJob<TJob, T1, T2, T3> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[3];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            columns[2] = CheckColumn<T3>(ComponentType<T3>.Value);
            CheckDistinct(columns, 3);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 3);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachWithEntityJob<TJob, T1, T2, T3>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                Column3 = columns[2],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEachWithEntity<TJob, T1, T2, T3, T4>(query, in job, in additionalAccess, mode, dependsOn, out ForEachWithEntityJob<TJob, T1, T2, T3, T4> wrapper, out FrentJobStart start))
                return dependsOn;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEachWithEntity<TJob, T1, T2, T3, T4>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachWithEntityJob<TJob, T1, T2, T3, T4> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[4];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            columns[2] = CheckColumn<T3>(ComponentType<T3>.Value);
            columns[3] = CheckColumn<T4>(ComponentType<T4>.Value);
            CheckDistinct(columns, 4);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 4);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachWithEntityJob<TJob, T1, T2, T3, T4>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                Column3 = columns[2],
                Column4 = columns[3],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEachWithEntity<TJob, T1, T2, T3, T4, T5>(query, in job, in additionalAccess, mode, dependsOn, out ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5> wrapper, out FrentJobStart start))
                return dependsOn;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEachWithEntity<TJob, T1, T2, T3, T4, T5>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[5];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            columns[2] = CheckColumn<T3>(ComponentType<T3>.Value);
            columns[3] = CheckColumn<T4>(ComponentType<T4>.Value);
            columns[4] = CheckColumn<T5>(ComponentType<T5>.Value);
            CheckDistinct(columns, 5);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 5);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                Column3 = columns[2],
                Column4 = columns[3],
                Column5 = columns[4],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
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
            if (!BuildForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(query, in job, in additionalAccess, mode, dependsOn, out ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5, T6> wrapper, out FrentJobStart start))
                return dependsOn;
            return Start(wrapper, ref wrapper.Payload, in start);
        }

        /// <summary>False when the query has no chunk. Otherwise the jobs in the way are done, and the Unity job is ready to start.</summary>
        static bool BuildForEachWithEntity<TJob, T1, T2, T3, T4, T5, T6>(NativeQuery query, in TJob job, in SystemDesc additionalAccess, FrentJobMode mode, JobHandle dependsOn, out ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5, T6> wrapper, out FrentJobStart start)
            where TJob : unmanaged, IForEachWithEntity<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            wrapper = default;
            start = default;
            ComponentType* columns = stackalloc ComponentType[6];
            columns[0] = CheckColumn<T1>(ComponentType<T1>.Value);
            columns[1] = CheckColumn<T2>(ComponentType<T2>.Value);
            columns[2] = CheckColumn<T3>(ComponentType<T3>.Value);
            columns[3] = CheckColumn<T4>(ComponentType<T4>.Value);
            columns[4] = CheckColumn<T5>(ComponentType<T5>.Value);
            columns[5] = CheckColumn<T6>(ComponentType<T6>.Value);
            CheckDistinct(columns, 6);
            if (query.UpdateChunkCache() <= 0)
                return false;
            NativeWorld world = query.World;
            ComponentAccess access = ForEachAccess(query.Desc, in additionalAccess, columns, 6);
            FrentJobStart.Prepare(in world, in access, mode);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = mode == FrentJobMode.Parallel ? FrentJobBatching.GetChunksPerBatch(chunkCount) : chunkCount;
            wrapper = new ForEachWithEntityJob<TJob, T1, T2, T3, T4, T5, T6>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Column1 = columns[0],
                Column2 = columns[1],
                Column3 = columns[2],
                Column4 = columns[3],
                Column5 = columns[4],
                Column6 = columns[5],
                ChangeVersion = world.GlobalVersion,
                Filtered = IsFiltered(in query),
            };
            start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn);
            return true;
        }
    }
}
