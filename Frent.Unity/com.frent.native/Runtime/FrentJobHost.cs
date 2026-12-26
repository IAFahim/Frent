using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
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
        NativeWorld lastWorld; // most projects have one world, so most look-ups end here
        WorldJobs lastJobs;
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
            WorldJobs running = JobsOf(in world);
            if (running == null)
                worlds.Add(world, running = new WorldJobs());
            if (running.Count == running.Jobs.Length)
            {
                DropFinished(running);
                if (running.Count > running.Jobs.Length / 2)
                    Array.Resize(ref running.Jobs, running.Jobs.Length * 2);
            }
            ref RunningJob slot = ref running.Jobs[running.Count++];
            slot.Handle = job;
            slot.Access = access;
            if (running.Count == 1)
                JobsRunning(world);
        }

        WorldJobs JobsOf(in NativeWorld world)
        {
            if (lastJobs != null && lastWorld == world)
                return lastJobs;
            if (!worlds.TryGetValue(world, out WorldJobs jobs))
                return null;
            lastWorld = world;
            return lastJobs = jobs;
        }

        /// <summary>The jobs that a job with <paramref name="access"/> would have to wait for, as one handle.</summary>
        internal JobHandle GetDependency(in NativeWorld world, in ComponentAccess access)
        {
            JobHandle dependency = default;
            WorldJobs running = JobsOf(in world);
            if (running == null)
                return dependency;
            for (int i = 0; i < running.Count; i++)
                if (running.Jobs[i].Access.ConflictsWith(in access))
                    dependency = JobHandle.CombineDependencies(dependency, running.Jobs[i].Handle);
            return dependency;
        }

        /// <summary>Jobs of <paramref name="world"/> that were scheduled and not completed since.</summary>
        internal int CountRunning(in NativeWorld world) => JobsOf(in world)?.Count ?? 0;

        protected override void Complete(NativeWorld world, in ComponentAccess access)
        {
            if (Thread.CurrentThread.ManagedThreadId != mainThread)
                throw new InvalidOperationException(
                    "Frent: a NativeWorld was used outside the main thread while Unity jobs run on it, and Unity completes jobs " +
                    "on the main thread only. Call world.CompleteAllJobs() on the main thread first.");
            WorldJobs running = JobsOf(in world);
            if (running == null)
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
            lastWorld = default;
            lastJobs = null;
            FrentWorlds.Remove(in world);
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
    readonly unsafe struct FrentJobStart
    {
        public readonly NativeWorld World;
        public readonly ComponentAccess Access;
        public readonly int BatchCount;
        public readonly FrentJobMode Mode;
        public readonly JobHandle DependsOn;
        /// <summary>A <c>TempJob</c> block the job reads, freed after it, or null.</summary>
        readonly void* block;

        public FrentJobStart(in NativeWorld world, in ComponentAccess access, int batchCount, FrentJobMode mode, JobHandle dependsOn, void* block = null)
        {
            World = world;
            Access = access;
            BatchCount = batchCount;
            Mode = mode;
            DependsOn = dependsOn;
            this.block = block;
        }

        /// <summary>Frees the payload and the job's block after <paramref name="work"/>.</summary>
        public JobHandle FreeAfter(ref JobPayload payload, JobHandle work)
        {
            JobHandle done = payload.FreeAfter(work);
            return block == null ? done : new FreeJobBlockJob { Memory = (byte*)block, Allocator = Allocator.TempJob }.Schedule(done);
        }

        /// <summary>Frees both now: the job ran on the main thread, or Unity refused it.</summary>
        public void FreeNow(ref JobPayload payload)
        {
            payload.FreeNow();
            if (block != null)
                UnsafeUtility.Free(block, Allocator.TempJob);
        }
    }
}
