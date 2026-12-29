using System;
using System.ComponentModel;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// Runs jobs over a <see cref="NativeQuery"/> on Unity's job system, as Burst code. Main thread only.
    /// <para>
    /// <see cref="ScheduleParallel{TJob}(TJob, NativeQuery, JobHandle)"/>, <c>Schedule</c> and <c>Run</c> work as on Unity's
    /// <c>IJobChunk</c>. <c>IForEach</c> and <c>IJobEntity</c> jobs get the same three from Frent.Native.Generator, without
    /// type arguments. No job needs a <c>RegisterGenericJobType</c> line: the generator writes those too.
    /// </para>
    /// <para>
    /// The world remembers every job scheduled here. It completes the ones in the way before a structural change, a command
    /// buffer playback, a component read or write on the main thread, and a dispose, as Unity's <c>EntityManager</c> does.
    /// Between jobs you pass the handles yourself (<see cref="FrentDependencyExtensions.GetDependency(NativeQuery)"/> gives
    /// you the right one), and in the Editor Unity's job safety checks report what you forgot.
    /// </para>
    /// <para>
    /// A chunk job counts as writing every type its query requires, unless you declare what it touches with a
    /// <see cref="ComponentAccess"/> (a <see cref="SystemDesc"/> will do): then other readers may run beside it. Declare the
    /// types it reaches through a <see cref="ComponentLookup{T}"/> as well.
    /// </para>
    /// </summary>
    public static unsafe partial class NativeQueryJobExtensions
    {
        // ---- the verbs of Unity's IJobChunk ----

        /// <summary>Schedules the job over the chunks of <paramref name="query"/>, many at the same time on Unity's workers.</summary>
        public static JobHandle ScheduleParallel<TJob>(this TJob job, NativeQuery query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
            => StartChunks(query, ref job, ComponentAccess.FromChunkJob(query.Desc), FrentJobMode.Parallel, false, dependsOn);

        /// <summary>The same, for a job that touches only what <paramref name="access"/> declares.</summary>
        public static JobHandle ScheduleParallel<TJob>(this TJob job, NativeQuery query, in ComponentAccess access, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
            => StartChunks(query, ref job, in access, FrentJobMode.Parallel, false, dependsOn);

        /// <summary>
        /// Schedules the job on one worker: every chunk of <paramref name="query"/> in order, with one copy of the job struct,
        /// so what <c>Execute</c> changes in its fields carries over to the next chunk.
        /// </summary>
        public static JobHandle Schedule<TJob>(this TJob job, NativeQuery query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
            => StartChunks(query, ref job, ComponentAccess.FromChunkJob(query.Desc), FrentJobMode.SingleWorker, false, dependsOn);

        /// <summary>The same, for a job that touches only what <paramref name="access"/> declares.</summary>
        public static JobHandle Schedule<TJob>(this TJob job, NativeQuery query, in ComponentAccess access, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
            => StartChunks(query, ref job, in access, FrentJobMode.SingleWorker, false, dependsOn);

        /// <summary>Runs the job now on the main thread, as Burst code, over every chunk of <paramref name="query"/> in order.</summary>
        public static void Run<TJob>(this TJob job, NativeQuery query)
            where TJob : unmanaged, IChunkJob
            => StartChunks(query, ref job, ComponentAccess.FromChunkJob(query.Desc), FrentJobMode.MainThread, false, default);

        /// <summary>The same, for a job that touches only what <paramref name="access"/> declares.</summary>
        public static void Run<TJob>(this TJob job, NativeQuery query, in ComponentAccess access)
            where TJob : unmanaged, IChunkJob
            => StartChunks(query, ref job, in access, FrentJobMode.MainThread, false, default);

        /// <summary><see cref="Run{TJob}(TJob, NativeQuery)"/> that hands you back the job struct as <c>Execute</c> left it.</summary>
        public static void RunByRef<TJob>(this ref TJob job, NativeQuery query)
            where TJob : unmanaged, IChunkJob
            => StartChunks(query, ref job, ComponentAccess.FromChunkJob(query.Desc), FrentJobMode.MainThread, true, default);

        /// <summary>The same, for a job that touches only what <paramref name="access"/> declares.</summary>
        public static void RunByRef<TJob>(this ref TJob job, NativeQuery query, in ComponentAccess access)
            where TJob : unmanaged, IChunkJob
            => StartChunks(query, ref job, in access, FrentJobMode.MainThread, true, default);

        // ---- the same from the query's side ----

        /// <summary><see cref="ScheduleParallel{TJob}(TJob, NativeQuery, JobHandle)"/> written from the query.</summary>
        public static JobHandle ScheduleBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            CheckWorld(in query, in world);
            return ScheduleParallel(job, query, dependsOn);
        }

        /// <summary><see cref="ScheduleParallel{TJob}(TJob, NativeQuery, in ComponentAccess, JobHandle)"/> written from the query.</summary>
        public static JobHandle ScheduleBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            CheckWorld(in query, in world);
            return ScheduleParallel(job, query, ComponentAccess.FromSystem(in access), dependsOn);
        }

        /// <summary>Runs <paramref name="job"/> once per chunk at once on the calling thread, each time with a fresh copy of the struct.</summary>
        public static void RunBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world)
            where TJob : unmanaged, IChunkJob
        {
            CheckWorld(in query, in world);
            RunChunkBatches(query, in job, ComponentAccess.FromChunkJob(query.Desc));
        }

        /// <summary>The same, with declared access.</summary>
        public static void RunBurst<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access)
            where TJob : unmanaged, IChunkJob
        {
            CheckWorld(in query, in world);
            RunChunkBatches(query, in job, ComponentAccess.FromSystem(in access));
        }

        /// <summary><see cref="Schedule{TJob}(TJob, NativeQuery, JobHandle)"/> written from the query.</summary>
        public static JobHandle ScheduleBurstSingleThreaded<TJob>(this NativeQuery query, TJob job, in NativeWorld world, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            CheckWorld(in query, in world);
            return Schedule(job, query, dependsOn);
        }

        /// <summary><see cref="Schedule{TJob}(TJob, NativeQuery, in ComponentAccess, JobHandle)"/> written from the query.</summary>
        public static JobHandle ScheduleBurstSingleThreaded<TJob>(this NativeQuery query, TJob job, in NativeWorld world, in SystemDesc access, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob
        {
            CheckWorld(in query, in world);
            return Schedule(job, query, ComponentAccess.FromSystem(in access), dependsOn);
        }

        /// <summary><see cref="RunByRef{TJob}(ref TJob, NativeQuery)"/> written from the query.</summary>
        public static void RunBurstSingleThreaded<TJob>(this NativeQuery query, ref TJob job, in NativeWorld world)
            where TJob : unmanaged, IChunkJob
        {
            CheckWorld(in query, in world);
            RunByRef(ref job, query);
        }

        /// <summary><see cref="RunByRef{TJob}(ref TJob, NativeQuery, in ComponentAccess)"/> written from the query.</summary>
        public static void RunBurstSingleThreaded<TJob>(this NativeQuery query, ref TJob job, in NativeWorld world, in SystemDesc access)
            where TJob : unmanaged, IChunkJob
        {
            CheckWorld(in query, in world);
            RunByRef(ref job, query, ComponentAccess.FromSystem(in access));
        }

        // ---- IJobEntity (called by generated code) ----

        /// <summary>
        /// Starts the chunk loop that Frent.Native.Generator wrote for an <c>IJobEntity</c>. <paramref name="entityIndexBases"/>
        /// (null when the job has no <c>[EntityIndexInQuery]</c>) comes from <see cref="AllocateEntityIndexBases"/> and is
        /// freed after the job. With <see cref="FrentJobMode.MainThread"/> the job struct comes back as <c>Execute</c> left it.
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static JobHandle StartJobEntity<TChunkJob>(NativeQuery query, ref TChunkJob job, in SystemDesc access, int* entityIndexBases, FrentJobMode mode, JobHandle dependsOn)
            where TChunkJob : unmanaged, IChunkJob
        {
            return StartChunks(query, ref job, ComponentAccess.FromSystem(in access), mode, mode == FrentJobMode.MainThread, dependsOn, entityIndexBases);
        }

        /// <summary>Room for the <c>[EntityIndexInQuery]</c> bases of <paramref name="query"/>'s chunks.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static int* AllocateEntityIndexBases(NativeQuery query)
        {
            long bytes = ((long)query.UpdateChunkCache() + 1) * sizeof(int);
            return (int*)global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.Malloc(bytes, 64, Allocator.TempJob);
        }

        /// <summary>Frees memory from <see cref="AllocateEntityIndexBases"/> that no job got.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public static void FreeEntityIndexBases(int* bases)
            => global::Unity.Collections.LowLevel.Unsafe.UnsafeUtility.Free(bases, Allocator.TempJob);

        // ---- shared ----

        static JobHandle StartChunks<TJob>(NativeQuery query, ref TJob job, in ComponentAccess access, FrentJobMode mode, bool copyBack, JobHandle dependsOn, int* block = null)
            where TJob : unmanaged, IChunkJob
        {
            NativeWorld world = query.World;
            JobPayload payload;
            int chunkCount;
            bool ready = false;
            try
            {
                ready = query.UpdateChunkCache() > 0;
                if (ready)
                {
                    ready = false; // Prepare may throw
                    FrentJobStart.Prepare(in world, in access, mode);
                    ready = true;
                }
            }
            finally
            {
                if (!ready && block != null)
                    FreeEntityIndexBases(block);
            }
            if (!ready || !JobPayload.TryCreate(query, in job, Allocator.TempJob, copyBack, out payload, out chunkCount))
                return dependsOn;
            byte filtered = query.HasChangeFilter ? (byte)1 : (byte)0;
            if (mode == FrentJobMode.Parallel)
            {
                int chunksPerBatch = FrentJobBatching.GetChunksPerBatch(chunkCount);
                FrentJobStart parallel = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), mode, dependsOn, block);
                return Start(new ChunkJobParallel<TJob> { Payload = payload, ChunkCount = chunkCount, ChunksPerBatch = chunksPerBatch, Filtered = filtered }, ref payload, in parallel);
            }
            FrentJobStart start = new FrentJobStart(in world, in access, 1, mode, dependsOn, block);
            return StartSingle(new ChunkJob<TJob> { Payload = payload, ChunkCount = chunkCount, Filtered = filtered }, ref payload, in start, ref job, copyBack);
        }

        static void RunChunkBatches<TJob>(NativeQuery query, in TJob job, in ComponentAccess access)
            where TJob : unmanaged, IChunkJob
        {
            if (query.UpdateChunkCache() <= 0)
                return;
            NativeWorld world = query.World;
            FrentJobStart.Prepare(in world, in access, FrentJobMode.MainThread);
            JobPayload.TryCreate(query, in job, Allocator.TempJob, false, out JobPayload payload, out int chunkCount);
            int chunksPerBatch = FrentJobBatching.GetChunksPerBatch(chunkCount);
            FrentJobStart start = new FrentJobStart(in world, in access, FrentJobBatching.BatchCount(chunkCount, chunksPerBatch), FrentJobMode.MainThread, default);
            Start(new ChunkJobParallel<TJob>
            {
                Payload = payload,
                ChunkCount = chunkCount,
                ChunksPerBatch = chunksPerBatch,
                Filtered = query.HasChangeFilter ? (byte)1 : (byte)0,
            }, ref payload, in start);
        }

        /// <summary>Schedules or runs an <see cref="IJobParallelFor"/> wrapper: one index per batch of chunks.</summary>
        internal static JobHandle Start<TWrapper>(TWrapper wrapper, ref JobPayload payload, in FrentJobStart start)
            where TWrapper : struct, IJobParallelFor
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = FrentJobSafety.Begin(in start.World, in start.Access);
            wrapper.SetSafety(in pending.Slots);
#endif
            bool scheduled = false;
            JobHandle work = default;
            try
            {
                if (start.Mode == FrentJobMode.MainThread)
                {
                    wrapper.Run(start.BatchCount);
                }
                else
                {
                    // One parallel-for index per batch of chunks (FrentJobBatching), so innerloopBatchCount stays 1.
                    work = wrapper.Schedule(start.BatchCount, 1, start.DependsOn);
                    scheduled = true;
                }
            }
            finally
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.End(ref pending);
#endif
                if (!scheduled)
                    start.FreeNow(ref payload);
            }
            return scheduled ? Track(ref payload, in start, work) : work;
        }

        /// <summary>The <see cref="IJob"/> twin of <see cref="Start{TWrapper}"/>; with <paramref name="copyBack"/> it reads the job struct back after a run.</summary>
        static JobHandle StartSingle<TWrapper, TJob>(TWrapper wrapper, ref JobPayload payload, in FrentJobStart start, ref TJob job, bool copyBack)
            where TWrapper : struct, IJob
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            , IFrentSafetyJob
#endif
            where TJob : unmanaged
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentJobSafety.PendingJob pending = FrentJobSafety.Begin(in start.World, in start.Access);
            wrapper.SetSafety(in pending.Slots);
#endif
            bool scheduled = false;
            JobHandle work = default;
            try
            {
                if (start.Mode == FrentJobMode.MainThread)
                {
                    wrapper.Run();
                    // Run works on a copy of the wrapper, so the job struct comes back from the payload block, not from it
                    if (copyBack)
                        job = *payload.ExternalJob<TJob>();
                }
                else
                {
                    work = wrapper.Schedule(start.DependsOn);
                    scheduled = true;
                }
            }
            finally
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                FrentJobSafety.End(ref pending);
#endif
                if (!scheduled)
                    start.FreeNow(ref payload);
            }
            return scheduled ? Track(ref payload, in start, work) : work;
        }

        static JobHandle Track(ref JobPayload payload, in FrentJobStart start, JobHandle work)
        {
            JobHandle done = start.FreeAfter(ref payload, work);
            FrentWorldJobs.Add(in start.World, in start.Access, done);
            return done;
        }

        static ComponentAccess ForEachAccess(in QueryDesc query, in SystemDesc additionalAccess, ComponentType* written, int writtenCount)
        {
            int types = query.AllCount + query.AnyCount + query.DisabledCount + query.PresentCount + query.NoneCount
                + additionalAccess.ReadCount + additionalAccess.WriteCount;
            if (additionalAccess.IsExclusive || types > ComponentAccess.MaxTypes)
                return ComponentAccess.Everything;
            ComponentAccess access = default;
            for (int i = 0; i < writtenCount; i++)
                access.AddWrite(written[i]);
            access.AddQuery(in query);
            return additionalAccess.ReadCount + additionalAccess.WriteCount == 0 ? access : access | ComponentAccess.FromSystem(in additionalAccess);
        }

        static byte IsFiltered(in NativeQuery query) => query.HasChangeFilter || JobEntityRuntime.HasEnabledFilter(in query) ? (byte)1 : (byte)0;

        /// <summary>True in Burst code, and in managed code while Burst is on: then a job's generated row loop runs instead of <c>Execute</c>.</summary>
        internal static bool UsesBurst()
        {
            bool enabled = true;
            AskBurst(ref enabled);
            return enabled;
        }

        [BurstDiscard]
        static void AskBurst(ref bool enabled) => enabled = BurstCompiler.IsEnabled;

        static ComponentType CheckColumn<T>(ComponentType type) where T : unmanaged
        {
            if (type.Size == 0)
            {
                ThrowTag<T>();
                throw new InvalidOperationException("A per-entity job cannot take a tag by ref: it has no data. Put it in the query instead (With<T>()).");
            }
            if (type.IsBuffer)
            {
                ThrowBuffer<T>();
                throw new InvalidOperationException("A per-entity job cannot take a dynamic buffer by ref in Unity. Use an IJobEntity with a DynamicBuffer<T> parameter, or a chunk job with GetBufferAccessor.");
            }
            return type;
        }

        // Burst code cannot build a message, so it drops these calls and throws the plain ones above.

        [BurstDiscard]
        static void ThrowTag<T>() where T : unmanaged
            => throw new InvalidOperationException("A per-entity job cannot take the tag " + typeof(T).Name + " by ref: it has no data. Put it in the query instead (With<" + typeof(T).Name + ">()).");

        [BurstDiscard]
        static void ThrowBuffer<T>() where T : unmanaged
            => throw new InvalidOperationException("A per-entity job cannot take a dynamic buffer by ref in Unity. Use an IJobEntity with a DynamicBuffer<" + typeof(T).Name + "> parameter, or a chunk job with GetBufferAccessor.");

        static void CheckDistinct(ComponentType* columns, int count)
        {
            // The wrappers hand the columns to the row loop as [NoAlias] pointers, so a repeated type would be a lie to Burst.
            for (int i = 1; i < count; i++)
                for (int j = 0; j < i; j++)
                    if (columns[i] == columns[j])
                        throw new InvalidOperationException("A per-entity job cannot take the same component type twice.");
        }

        static void CheckWorld(in NativeQuery query, in NativeWorld world)
        {
            if (query.World != world)
                throw new ArgumentException("The query belongs to another world.");
        }
    }
}
