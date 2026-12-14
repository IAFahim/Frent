using System;
using Frent.Systems;
using Unity.Collections;
using Unity.Jobs;

namespace Frent.Unmanaged.UnityBridge
{
    /// <summary>
    /// Schedules Burst jobs over a <see cref="NativeQueryView"/> of an ordinary Frent <see cref="World"/>.
    /// </summary>
    /// <remarks>
    /// The caller owns the view: keep it alive and the world free of structural changes until the returned handle is
    /// complete, then dispose the view on the main thread. Each schedule copies the job struct and the view handle into
    /// one TempJob block that a small job frees after the work.
    /// </remarks>
    public static unsafe class NativeQueryViewJobExtensions
    {
        /// <summary>Rows each worker takes per batch index; one batch is already up to <see cref="NativeQueryView.RowsPerBatch"/> rows.</summary>
        public const int InnerloopBatchCount = 1;

        /// <summary>Schedules <paramref name="job"/> once per archetype of the view.</summary>
        public static JobHandle ScheduleArchetypes<TJob>(this NativeQueryView view, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, INativeArchetypeJob
        {
            CheckView(in view);
            if (view.ArchetypeCount == 0)
                return dependsOn;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            JobHandle work = new ArchetypeViewJobParallel<TJob>
            {
                JobData = block.JobData,
                View = block.View,
            }.Schedule(view.ArchetypeCount, InnerloopBatchCount, dependsOn);
            return block.FreeAfter(work);
        }

        /// <summary>Runs <paramref name="job"/> once per archetype of the view on the calling thread, through Burst.</summary>
        public static void RunArchetypesBurst<TJob>(this NativeQueryView view, TJob job)
            where TJob : unmanaged, INativeArchetypeJob
        {
            CheckView(in view);
            if (view.ArchetypeCount == 0)
                return;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            new ArchetypeViewJobParallel<TJob>
            {
                JobData = block.JobData,
                View = block.View,
            }.Run(view.ArchetypeCount);
            block.FreeNow();
        }

        /// <summary>
        /// Schedules <paramref name="job"/> over every archetype of the view, in view order, as one
        /// <see cref="ArchetypeViewJob{TJob}"/> on one worker thread, with one copy of the job struct for all archetypes.
        /// </summary>
        public static JobHandle ScheduleArchetypesSingleThreaded<TJob>(this NativeQueryView view, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, INativeArchetypeJob
        {
            CheckView(in view);
            if (view.ArchetypeCount == 0)
                return dependsOn;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            JobHandle work = new ArchetypeViewJob<TJob>
            {
                JobData = block.JobData,
                View = block.View,
                ArchetypeCount = view.ArchetypeCount,
            }.Schedule(dependsOn);
            return block.FreeAfter(work);
        }

        /// <summary>
        /// Runs <paramref name="job"/> over every archetype of the view as one <see cref="ArchetypeViewJob{TJob}"/> on the
        /// calling thread, through Burst, then copies the job struct's final state back into <paramref name="job"/>.
        /// A view with no archetype leaves it unchanged.
        /// </summary>
        public static void RunArchetypesSingleThreaded<TJob>(this NativeQueryView view, ref TJob job)
            where TJob : unmanaged, INativeArchetypeJob
        {
            CheckView(in view);
            if (view.ArchetypeCount == 0)
                return;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            try
            {
                new ArchetypeViewJob<TJob>
                {
                    JobData = block.JobData,
                    View = block.View,
                    ArchetypeCount = view.ArchetypeCount,
                }.Run();
                job = *block.JobData;
            }
            finally
            {
                block.FreeNow();
            }
        }

        /// <summary>
        /// Schedules <paramref name="job"/> over every row of the view, one parallel-for index per batch.
        /// View slot n is argument n of <c>Run</c>; archetypes that lack one of the components are skipped.
        /// </summary>
        public static JobHandle ScheduleForEach<TJob, T1>(this NativeQueryView view, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, IAction<T1>
            where T1 : unmanaged
        {
            CheckView(in view);
            int batches = view.BatchCount;
            if (batches == 0)
                return dependsOn;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            JobHandle work = new ViewForEachJob<TJob, T1>
            {
                JobData = block.JobData,
                View = block.View,
            }.Schedule(batches, InnerloopBatchCount, dependsOn);
            return block.FreeAfter(work);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> over every row of the view, one parallel-for index per batch.
        /// View slot n is argument n of <c>Run</c>; archetypes that lack one of the components are skipped.
        /// </summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2>(this NativeQueryView view, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, IAction<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            CheckView(in view);
            int batches = view.BatchCount;
            if (batches == 0)
                return dependsOn;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            JobHandle work = new ViewForEachJob<TJob, T1, T2>
            {
                JobData = block.JobData,
                View = block.View,
            }.Schedule(batches, InnerloopBatchCount, dependsOn);
            return block.FreeAfter(work);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> over every row of the view, one parallel-for index per batch.
        /// View slot n is argument n of <c>Run</c>; archetypes that lack one of the components are skipped.
        /// </summary>
        public static JobHandle ScheduleForEach<TJob, T1, T2, T3>(this NativeQueryView view, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, IAction<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            CheckView(in view);
            int batches = view.BatchCount;
            if (batches == 0)
                return dependsOn;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            JobHandle work = new ViewForEachJob<TJob, T1, T2, T3>
            {
                JobData = block.JobData,
                View = block.View,
            }.Schedule(batches, InnerloopBatchCount, dependsOn);
            return block.FreeAfter(work);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> over every row of the view with its entity, one parallel-for index per batch.
        /// View slot n is argument n of <c>Run</c>; archetypes that lack one of the components are skipped.
        /// </summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1>(this NativeQueryView view, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, IEntityAction<T1>
            where T1 : unmanaged
        {
            CheckView(in view);
            int batches = view.BatchCount;
            if (batches == 0)
                return dependsOn;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            JobHandle work = new ViewForEachWithEntityJob<TJob, T1>
            {
                JobData = block.JobData,
                View = block.View,
            }.Schedule(batches, InnerloopBatchCount, dependsOn);
            return block.FreeAfter(work);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> over every row of the view with its entity, one parallel-for index per batch.
        /// View slot n is argument n of <c>Run</c>; archetypes that lack one of the components are skipped.
        /// </summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2>(this NativeQueryView view, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, IEntityAction<T1, T2>
            where T1 : unmanaged
            where T2 : unmanaged
        {
            CheckView(in view);
            int batches = view.BatchCount;
            if (batches == 0)
                return dependsOn;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            JobHandle work = new ViewForEachWithEntityJob<TJob, T1, T2>
            {
                JobData = block.JobData,
                View = block.View,
            }.Schedule(batches, InnerloopBatchCount, dependsOn);
            return block.FreeAfter(work);
        }

        /// <summary>
        /// Schedules <paramref name="job"/> over every row of the view with its entity, one parallel-for index per batch.
        /// View slot n is argument n of <c>Run</c>; archetypes that lack one of the components are skipped.
        /// </summary>
        public static JobHandle ScheduleForEachWithEntity<TJob, T1, T2, T3>(this NativeQueryView view, TJob job, JobHandle dependsOn = default)
            where TJob : unmanaged, IEntityAction<T1, T2, T3>
            where T1 : unmanaged
            where T2 : unmanaged
            where T3 : unmanaged
        {
            CheckView(in view);
            int batches = view.BatchCount;
            if (batches == 0)
                return dependsOn;
            ViewJobBlock<TJob> block = ViewJobBlock<TJob>.Create(in view, in job, Allocator.TempJob);
            JobHandle work = new ViewForEachWithEntityJob<TJob, T1, T2, T3>
            {
                JobData = block.JobData,
                View = block.View,
            }.Schedule(batches, InnerloopBatchCount, dependsOn);
            return block.FreeAfter(work);
        }

        private static void CheckView(in NativeQueryView view)
        {
            if (!view.IsCreated)
                throw new InvalidOperationException("The NativeQueryView was not created or is disposed.");
            if (!view.IsValid())
                throw new InvalidOperationException("The NativeQueryView is stale: the world changed structurally after it was created. Create a new view.");
        }
    }
}
