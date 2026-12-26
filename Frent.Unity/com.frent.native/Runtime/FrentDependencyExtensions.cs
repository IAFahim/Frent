using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// The jobs a world knows about, as <c>EntityQuery.GetDependency</c>, <c>AddDependency</c> and <c>CompleteDependency</c>
    /// give them to you for Unity's own worlds. Main thread only.
    /// </summary>
    public static class FrentDependencyExtensions
    {
        /// <summary>
        /// The jobs that touch the types of <paramref name="query"/> now. Pass it on when you schedule a job over the query:
        /// <c>job.ScheduleParallel(query, query.GetDependency())</c>.
        /// </summary>
        public static JobHandle GetDependency(this NativeQuery query)
            => FrentJobHost.Instance.GetDependency(query.World, ComponentAccess.FromChunkJob(query.Desc));

        /// <summary>The jobs of <paramref name="world"/> that a job with this <paramref name="access"/> has to wait for.</summary>
        public static JobHandle GetDependency(this NativeWorld world, in ComponentAccess access)
            => FrentJobHost.Instance.GetDependency(in world, in access);

        /// <summary>
        /// Tells the world about a job of your own (an <c>IJob</c> that holds a <see cref="ComponentLookup{T}"/>, for example)
        /// that may write every type <paramref name="query"/> requires. The world then completes it where it must be done.
        /// </summary>
        public static void AddDependency(this NativeQuery query, JobHandle job)
            => FrentJobHost.Instance.Add(query.World, ComponentAccess.FromChunkJob(query.Desc), job);

        /// <summary>Tells <paramref name="world"/> about a job of your own that touches <paramref name="access"/>.</summary>
        public static void AddDependency(this NativeWorld world, in ComponentAccess access, JobHandle job)
            => FrentJobHost.Instance.Add(in world, in access, job);

        /// <summary>How many Unity jobs of <paramref name="world"/> were scheduled and not completed since.</summary>
        public static int CountRunningJobs(this NativeWorld world) => FrentJobHost.Instance.CountRunning(in world);

        /// <summary>Completes the jobs that touch the types of <paramref name="query"/>.</summary>
        public static void CompleteDependency(this NativeQuery query)
            => query.World.CompleteJobs(ComponentAccess.FromChunkJob(query.Desc));
    }
}
