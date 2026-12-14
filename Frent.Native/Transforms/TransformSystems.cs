using System;

namespace Frent.Native.Transforms
{
    /// <summary>The two transform systems registered in a <see cref="SystemScheduler"/> by <see cref="TransformSystems.Add"/>.</summary>
    public readonly struct TransformSystemIds
    {
        /// <summary>The <see cref="ParentSystem"/> (exclusive).</summary>
        public readonly SystemId Parent;
        /// <summary>The <see cref="LocalToWorldSystem"/> (runs after it).</summary>
        public readonly SystemId LocalToWorld;

        internal TransformSystemIds(SystemId parent, SystemId localToWorld)
        {
            Parent = parent;
            LocalToWorld = localToWorld;
        }
    }

    /// <summary>
    /// Registration helpers for the transform systems (main thread). Register them after the systems that write
    /// <see cref="LocalTransform"/>, <see cref="Parent"/> or <see cref="PostTransformMatrix"/> and before those that read
    /// <see cref="LocalToWorld"/>: the scheduler orders conflicting systems by registration order, and the parent system is
    /// exclusive.
    /// </summary>
    public static class TransformSystems
    {
        /// <summary>
        /// Creates a <see cref="ParentSystem"/> and a <see cref="LocalToWorldSystem"/> for <paramref name="world"/> and adds
        /// them to <paramref name="scheduler"/>, the second declared to run after the first. Dispose them with
        /// <see cref="Dispose"/> when the scheduler is done with them.
        /// </summary>
        public static TransformSystemIds Add(SystemScheduler scheduler, NativeWorld world)
        {
            if (scheduler == null) throw new ArgumentNullException(nameof(scheduler));
            SystemId parent = scheduler.Add(ParentSystem.Create(world), ParentSystem.Describe());
            SystemId ltw = scheduler.Add(LocalToWorldSystem.Create(world), LocalToWorldSystem.Describe().After(parent));
            return new TransformSystemIds(parent, ltw);
        }

        /// <summary>Frees the native state of the two systems added by <see cref="Add"/>.</summary>
        public static void Dispose(SystemScheduler scheduler, in TransformSystemIds ids)
        {
            if (scheduler == null) throw new ArgumentNullException(nameof(scheduler));
            scheduler.Get<ParentSystem>(ids.Parent).Dispose();
            scheduler.Get<LocalToWorldSystem>(ids.LocalToWorld).Dispose();
        }

        /// <summary>
        /// Runs both systems once on the calling thread pool without a scheduler: the parent sync, then the LocalToWorld
        /// passes (parallel per <paramref name="options"/>).
        /// </summary>
        public static void Run(NativeWorld world, ParentSystem parents, LocalToWorldSystem localToWorld, in ScheduleOptions options = default)
        {
            parents.Run(world);
            localToWorld.Run(world, options);
        }
    }
}
