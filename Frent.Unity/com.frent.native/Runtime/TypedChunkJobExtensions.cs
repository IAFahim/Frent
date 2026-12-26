// Written by Frent.Unity/tools/gen_foreach.py: change that script, not this file.
using System;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// Runs <c>IChunkJob&lt;T1, ...&gt;</c> jobs over a typed query on Unity's job system, as Burst code. They read the
    /// query's types and write its type arguments, except those that the query declares with <c>ReadOnly&lt;T&gt;()</c>.
    /// </summary>
    public static class TypedChunkJobExtensions
    {
        /// <summary>Schedules the job over the chunks of <paramref name="query"/>, many at the same time on Unity's workers.</summary>
        public static JobHandle ScheduleParallel<TJob, T1>(this TJob job, NativeQuery<T1> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1>
            where T1 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value });
            return new ChunkRunJob<TJob, T1>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).ScheduleParallel(query.Query, in access, dependsOn);
        }

        /// <summary>Schedules the job on one worker: every chunk in order, with one copy of the job struct.</summary>
        public static JobHandle Schedule<TJob, T1>(this TJob job, NativeQuery<T1> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1>
            where T1 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value });
            return new ChunkRunJob<TJob, T1>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).Schedule(query.Query, in access, dependsOn);
        }

        /// <summary>Runs the job now on the main thread over every chunk in order.</summary>
        public static void Run<TJob, T1>(this TJob job, NativeQuery<T1> query)
            where TJob : unmanaged, IChunkJob<T1>
            where T1 : unmanaged
            => RunByRef(ref job, query);

        /// <summary>The same, and hands you back the job struct as <c>Execute</c> left it.</summary>
        public static void RunByRef<TJob, T1>(this ref TJob job, NativeQuery<T1> query)
            where TJob : unmanaged, IChunkJob<T1>
            where T1 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value });
            ChunkRunJob<TJob, T1> runs = new ChunkRunJob<TJob, T1>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask);
            runs.RunByRef(query.Query, in access);
            job = runs.Job;
        }

        /// <summary>Schedules the job over the chunks of <paramref name="query"/>, many at the same time on Unity's workers.</summary>
        public static JobHandle ScheduleParallel<TJob, T1, T2>(this TJob job, NativeQuery<T1, T2> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value });
            return new ChunkRunJob<TJob, T1, T2>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).ScheduleParallel(query.Query, in access, dependsOn);
        }

        /// <summary>Schedules the job on one worker: every chunk in order, with one copy of the job struct.</summary>
        public static JobHandle Schedule<TJob, T1, T2>(this TJob job, NativeQuery<T1, T2> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value });
            return new ChunkRunJob<TJob, T1, T2>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).Schedule(query.Query, in access, dependsOn);
        }

        /// <summary>Runs the job now on the main thread over every chunk in order.</summary>
        public static void Run<TJob, T1, T2>(this TJob job, NativeQuery<T1, T2> query)
            where TJob : unmanaged, IChunkJob<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
            => RunByRef(ref job, query);

        /// <summary>The same, and hands you back the job struct as <c>Execute</c> left it.</summary>
        public static void RunByRef<TJob, T1, T2>(this ref TJob job, NativeQuery<T1, T2> query)
            where TJob : unmanaged, IChunkJob<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value });
            ChunkRunJob<TJob, T1, T2> runs = new ChunkRunJob<TJob, T1, T2>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask);
            runs.RunByRef(query.Query, in access);
            job = runs.Job;
        }

        /// <summary>Schedules the job over the chunks of <paramref name="query"/>, many at the same time on Unity's workers.</summary>
        public static JobHandle ScheduleParallel<TJob, T1, T2, T3>(this TJob job, NativeQuery<T1, T2, T3> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value });
            return new ChunkRunJob<TJob, T1, T2, T3>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).ScheduleParallel(query.Query, in access, dependsOn);
        }

        /// <summary>Schedules the job on one worker: every chunk in order, with one copy of the job struct.</summary>
        public static JobHandle Schedule<TJob, T1, T2, T3>(this TJob job, NativeQuery<T1, T2, T3> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value });
            return new ChunkRunJob<TJob, T1, T2, T3>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).Schedule(query.Query, in access, dependsOn);
        }

        /// <summary>Runs the job now on the main thread over every chunk in order.</summary>
        public static void Run<TJob, T1, T2, T3>(this TJob job, NativeQuery<T1, T2, T3> query)
            where TJob : unmanaged, IChunkJob<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            => RunByRef(ref job, query);

        /// <summary>The same, and hands you back the job struct as <c>Execute</c> left it.</summary>
        public static void RunByRef<TJob, T1, T2, T3>(this ref TJob job, NativeQuery<T1, T2, T3> query)
            where TJob : unmanaged, IChunkJob<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value });
            ChunkRunJob<TJob, T1, T2, T3> runs = new ChunkRunJob<TJob, T1, T2, T3>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask);
            runs.RunByRef(query.Query, in access);
            job = runs.Job;
        }

        /// <summary>Schedules the job over the chunks of <paramref name="query"/>, many at the same time on Unity's workers.</summary>
        public static JobHandle ScheduleParallel<TJob, T1, T2, T3, T4>(this TJob job, NativeQuery<T1, T2, T3, T4> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value });
            return new ChunkRunJob<TJob, T1, T2, T3, T4>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).ScheduleParallel(query.Query, in access, dependsOn);
        }

        /// <summary>Schedules the job on one worker: every chunk in order, with one copy of the job struct.</summary>
        public static JobHandle Schedule<TJob, T1, T2, T3, T4>(this TJob job, NativeQuery<T1, T2, T3, T4> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value });
            return new ChunkRunJob<TJob, T1, T2, T3, T4>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).Schedule(query.Query, in access, dependsOn);
        }

        /// <summary>Runs the job now on the main thread over every chunk in order.</summary>
        public static void Run<TJob, T1, T2, T3, T4>(this TJob job, NativeQuery<T1, T2, T3, T4> query)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            => RunByRef(ref job, query);

        /// <summary>The same, and hands you back the job struct as <c>Execute</c> left it.</summary>
        public static void RunByRef<TJob, T1, T2, T3, T4>(this ref TJob job, NativeQuery<T1, T2, T3, T4> query)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value });
            ChunkRunJob<TJob, T1, T2, T3, T4> runs = new ChunkRunJob<TJob, T1, T2, T3, T4>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask);
            runs.RunByRef(query.Query, in access);
            job = runs.Job;
        }

        /// <summary>Schedules the job over the chunks of <paramref name="query"/>, many at the same time on Unity's workers.</summary>
        public static JobHandle ScheduleParallel<TJob, T1, T2, T3, T4, T5>(this TJob job, NativeQuery<T1, T2, T3, T4, T5> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value, ComponentType<T5>.Value });
            return new ChunkRunJob<TJob, T1, T2, T3, T4, T5>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).ScheduleParallel(query.Query, in access, dependsOn);
        }

        /// <summary>Schedules the job on one worker: every chunk in order, with one copy of the job struct.</summary>
        public static JobHandle Schedule<TJob, T1, T2, T3, T4, T5>(this TJob job, NativeQuery<T1, T2, T3, T4, T5> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value, ComponentType<T5>.Value });
            return new ChunkRunJob<TJob, T1, T2, T3, T4, T5>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).Schedule(query.Query, in access, dependsOn);
        }

        /// <summary>Runs the job now on the main thread over every chunk in order.</summary>
        public static void Run<TJob, T1, T2, T3, T4, T5>(this TJob job, NativeQuery<T1, T2, T3, T4, T5> query)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            => RunByRef(ref job, query);

        /// <summary>The same, and hands you back the job struct as <c>Execute</c> left it.</summary>
        public static void RunByRef<TJob, T1, T2, T3, T4, T5>(this ref TJob job, NativeQuery<T1, T2, T3, T4, T5> query)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4, T5>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value, ComponentType<T5>.Value });
            ChunkRunJob<TJob, T1, T2, T3, T4, T5> runs = new ChunkRunJob<TJob, T1, T2, T3, T4, T5>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask);
            runs.RunByRef(query.Query, in access);
            job = runs.Job;
        }

        /// <summary>Schedules the job over the chunks of <paramref name="query"/>, many at the same time on Unity's workers.</summary>
        public static JobHandle ScheduleParallel<TJob, T1, T2, T3, T4, T5, T6>(this TJob job, NativeQuery<T1, T2, T3, T4, T5, T6> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value, ComponentType<T5>.Value, ComponentType<T6>.Value });
            return new ChunkRunJob<TJob, T1, T2, T3, T4, T5, T6>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).ScheduleParallel(query.Query, in access, dependsOn);
        }

        /// <summary>Schedules the job on one worker: every chunk in order, with one copy of the job struct.</summary>
        public static JobHandle Schedule<TJob, T1, T2, T3, T4, T5, T6>(this TJob job, NativeQuery<T1, T2, T3, T4, T5, T6> query, JobHandle dependsOn = default)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value, ComponentType<T5>.Value, ComponentType<T6>.Value });
            return new ChunkRunJob<TJob, T1, T2, T3, T4, T5, T6>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask).Schedule(query.Query, in access, dependsOn);
        }

        /// <summary>Runs the job now on the main thread over every chunk in order.</summary>
        public static void Run<TJob, T1, T2, T3, T4, T5, T6>(this TJob job, NativeQuery<T1, T2, T3, T4, T5, T6> query)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
            => RunByRef(ref job, query);

        /// <summary>The same, and hands you back the job struct as <c>Execute</c> left it.</summary>
        public static void RunByRef<TJob, T1, T2, T3, T4, T5, T6>(this ref TJob job, NativeQuery<T1, T2, T3, T4, T5, T6> query)
            where TJob : unmanaged, IChunkJob<T1, T2, T3, T4, T5, T6>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
            where T4 : unmanaged
            where T5 : unmanaged
            where T6 : unmanaged
        {
            ComponentAccess access = Access(query.Query.Desc, query.ReadOnlyMask, stackalloc ComponentType[] { ComponentType<T1>.Value, ComponentType<T2>.Value, ComponentType<T3>.Value, ComponentType<T4>.Value, ComponentType<T5>.Value, ComponentType<T6>.Value });
            ChunkRunJob<TJob, T1, T2, T3, T4, T5, T6> runs = new ChunkRunJob<TJob, T1, T2, T3, T4, T5, T6>(job, query.Query.World.GlobalVersion, query.ReadOnlyMask);
            runs.RunByRef(query.Query, in access);
            job = runs.Job;
        }

        static ComponentAccess Access(in QueryDesc query, int readOnly, ReadOnlySpan<ComponentType> arguments)
        {
            ComponentAccess access = ComponentAccess.FromQuery(in query);
            for (int i = 0; i < arguments.Length; i++)
                if ((readOnly >> i & 1) == 0)
                    access.AddWrite(arguments[i]);
            return access;
        }
    }
}
