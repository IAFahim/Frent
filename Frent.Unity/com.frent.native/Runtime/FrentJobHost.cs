using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Jobs;
using Unity.Profiling;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// Unity's job system as the <see cref="HostJobSystem"/> of every Frent world: remembers each Unity job scheduled on a
    /// world with the component types it touches, and completes the ones in the way when the main thread changes the
    /// world's structure, touches a component or disposes the world. What <c>EntityManager</c> does for Unity's own worlds.
    /// </summary>
    sealed class FrentJobHost : HostJobSystem
    {
        struct RunningJob
        {
            public JobHandle Handle;
            public ComponentAccess Access;
        }

        sealed class WorldJobs
        {
            public RunningJob[] Jobs = new RunningJob[8];
            public int Count;
        }

        readonly Dictionary<NativeWorld, WorldJobs> worlds = new Dictionary<NativeWorld, WorldJobs>();
        readonly int mainThread = Thread.CurrentThread.ManagedThreadId;
        readonly ProfilerMarker completeMarker = new ProfilerMarker("Frent.CompleteJobs");

        // Worlds and their jobs outlive a play session (an edit-mode tool may own one), and each world removes itself.
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static FrentJobHost s_instance;

        /// <summary>The host, connected on first use (always the main thread: scheduling is).</summary>
        internal static FrentJobHost Instance
        {
            get
            {
                if (s_instance == null)
                    Connect(s_instance = new FrentJobHost());
                return s_instance;
            }
        }

        /// <summary>A job of <paramref name="world"/> was scheduled (main thread).</summary>
        internal void Add(in NativeWorld world, in ComponentAccess access, JobHandle job)
        {
            if (!worlds.TryGetValue(world, out WorldJobs running))
                worlds.Add(world, running = new WorldJobs());
            if (running.Count == running.Jobs.Length)
            {
                DropFinished(running);
                if (running.Count > running.Jobs.Length / 2)
                    Array.Resize(ref running.Jobs, running.Jobs.Length * 2);
            }
            running.Jobs[running.Count++] = new RunningJob { Handle = job, Access = access };
            JobsRunning(world);
        }

        /// <summary>The jobs that a job with <paramref name="access"/> would have to wait for, as one handle.</summary>
        internal JobHandle GetDependency(in NativeWorld world, in ComponentAccess access)
        {
            JobHandle dependency = default;
            if (!worlds.TryGetValue(world, out WorldJobs running))
                return dependency;
            for (int i = 0; i < running.Count; i++)
                if (running.Jobs[i].Access.ConflictsWith(in access))
                    dependency = JobHandle.CombineDependencies(dependency, running.Jobs[i].Handle);
            return dependency;
        }

        /// <summary>Jobs of <paramref name="world"/> that were scheduled and not completed since.</summary>
        internal int CountRunning(in NativeWorld world) => worlds.TryGetValue(world, out WorldJobs running) ? running.Count : 0;

        protected override void Complete(NativeWorld world, in ComponentAccess access)
        {
            if (Thread.CurrentThread.ManagedThreadId != mainThread)
                throw new InvalidOperationException(
                    "Frent: a NativeWorld was used outside the main thread while Unity jobs run on it, and Unity completes jobs " +
                    "on the main thread only. Call world.CompleteAllJobs() on the main thread first.");
            if (!worlds.TryGetValue(world, out WorldJobs running))
                return;
            if (running.Count > 0)
            {
                using (completeMarker.Auto())
                {
                    int kept = 0;
                    for (int i = 0; i < running.Count; i++)
                    {
                        if (running.Jobs[i].Access.ConflictsWith(in access))
                            running.Jobs[i].Handle.Complete();
                        else
                            running.Jobs[kept++] = running.Jobs[i];
                    }
                    running.Count = kept;
                }
            }
            if (running.Count == 0)
                JobsCompleted(world);
        }

        protected override void WorldDisposing(NativeWorld world)
        {
            FrentJobSafety.ReleaseWorld(in world); // throws, and the world stays, when a job this host does not know still uses it
            worlds.Remove(world);
        }

        static void DropFinished(WorldJobs running)
        {
            int kept = 0;
            for (int i = 0; i < running.Count; i++)
            {
                // a finished job still needs its Complete call: until then Unity's safety checks count it as running
                if (running.Jobs[i].Handle.IsCompleted)
                    running.Jobs[i].Handle.Complete();
                else
                    running.Jobs[kept++] = running.Jobs[i];
            }
            running.Count = kept;
        }
    }

    /// <summary>How a job over a query runs.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public enum FrentJobMode
    {
        /// <summary>On Unity's workers, batches of chunks at the same time.</summary>
        Parallel = 0,
        /// <summary>On one worker, chunk after chunk.</summary>
        SingleWorker = 1,
        /// <summary>Now, on the main thread.</summary>
        MainThread = 2,
    }

    /// <summary>Everything the start of a wrapper job needs besides the wrapper.</summary>
    readonly struct FrentJobStart
    {
        public readonly NativeWorld World;
        public readonly ComponentAccess Access;
        public readonly int BatchCount;
        public readonly FrentJobMode Mode;
        public readonly JobHandle DependsOn;

        public FrentJobStart(in NativeWorld world, in ComponentAccess access, int batchCount, FrentJobMode mode, JobHandle dependsOn)
        {
            World = world;
            Access = access;
            BatchCount = batchCount;
            Mode = mode;
            DependsOn = dependsOn;
        }
    }
}
