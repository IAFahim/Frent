using System;
using System.Runtime.InteropServices;
using System.Threading;
using AOT;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Profiling;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// The Unity jobs that run on one world, each with the component types it touches. Native memory that the world points
    /// to, so managed code and Burst code on the main thread keep the same list.
    /// </summary>
    unsafe struct FrentWorldJobs
    {
        struct RunningJob
        {
            public JobHandle Handle;
            public ComponentAccess Access;
        }

        static readonly ProfilerMarker s_complete = new ProfilerMarker("Frent.CompleteJobs");

        RunningJob* jobs;
        int count;
        int capacity;
#if ENABLE_UNITY_COLLECTIONS_CHECKS
        internal FrentWorldSafety Safety;
#endif

        /// <summary>The list of <paramref name="world"/>, or null when no job ever ran on it.</summary>
        internal static FrentWorldJobs* Of(in NativeWorld world) => (FrentWorldJobs*)HostJobSystem.GetState(world);

        internal static FrentWorldJobs* GetOrCreate(in NativeWorld world)
        {
            FrentWorldJobs* list = Of(in world);
            if (list != null)
                return list;
            FrentJobHost.Connect();
            list = (FrentWorldJobs*)UnsafeUtility.Malloc(sizeof(FrentWorldJobs), 16, Allocator.Persistent);
            UnsafeUtility.MemClear(list, sizeof(FrentWorldJobs));
            HostJobSystem.SetState(world, list);
            return list;
        }

        /// <summary>A job of <paramref name="world"/> was scheduled.</summary>
        internal static void Add(in NativeWorld world, in ComponentAccess access, JobHandle job)
        {
            FrentWorldJobs* list = GetOrCreate(in world);
            if (list->count == list->capacity)
                list->MakeRoom();
            RunningJob* slot = list->jobs + list->count++;
            slot->Handle = job;
            slot->Access = access;
            if (list->count == 1)
                HostJobSystem.JobsRunning(world);
        }

        /// <summary>The jobs that a job with <paramref name="access"/> would have to wait for, as one handle.</summary>
        internal static JobHandle GetDependency(in NativeWorld world, in ComponentAccess access)
        {
            JobHandle dependency = default;
            FrentWorldJobs* list = Of(in world);
            if (list == null)
                return dependency;
            for (int i = 0; i < list->count; i++)
                if (list->jobs[i].Access.ConflictsWith(in access))
                    dependency = JobHandle.CombineDependencies(dependency, list->jobs[i].Handle);
            return dependency;
        }

        /// <summary>Jobs of <paramref name="world"/> that were scheduled and not completed since.</summary>
        internal static int CountRunning(in NativeWorld world)
        {
            FrentWorldJobs* list = Of(in world);
            return list == null ? 0 : list->count;
        }

        /// <summary>Completes the jobs of <paramref name="world"/> that conflict with <paramref name="access"/>.</summary>
        internal static void Complete(in NativeWorld world, in ComponentAccess access)
        {
            FrentWorldJobs* list = Of(in world);
            if (list == null || list->count == 0)
                return;
            s_complete.Begin();
            int kept = 0;
            for (int i = 0; i < list->count; i++)
            {
                RunningJob* job = list->jobs + i;
                if (job->Access.ConflictsWith(in access))
                    job->Handle.Complete();
                else if (kept++ != i)
                    list->jobs[kept - 1] = *job;
            }
            list->count = kept;
            s_complete.End();
            if (kept == 0)
                HostJobSystem.JobsCompleted(world);
        }

        internal static void Free(in NativeWorld world)
        {
            FrentWorldJobs* list = Of(in world);
            if (list == null)
                return;
            if (list->capacity > 0)
                UnsafeUtility.Free(list->jobs, Allocator.Persistent);
            UnsafeUtility.Free(list, Allocator.Persistent);
            HostJobSystem.SetState(world, null);
        }

        void MakeRoom()
        {
            int kept = 0;
            for (int i = 0; i < count; i++)
            {
                // a finished job still needs its Complete call: until then Unity's safety checks count it as running
                if (jobs[i].Handle.IsCompleted)
                    jobs[i].Handle.Complete();
                else if (kept++ != i)
                    jobs[kept - 1] = jobs[i];
            }
            count = kept;
            if (count <= capacity / 2 && capacity > 0)
                return;
            int newCapacity = capacity == 0 ? 8 : capacity * 2;
            RunningJob* grown = (RunningJob*)UnsafeUtility.Malloc((long)newCapacity * sizeof(RunningJob), 16, Allocator.Persistent);
            if (capacity > 0)
            {
                UnsafeUtility.MemCpy(grown, jobs, (long)count * sizeof(RunningJob));
                UnsafeUtility.Free(jobs, Allocator.Persistent);
            }
            jobs = grown;
            capacity = newCapacity;
        }
    }

    /// <summary>
    /// Unity's job system as the <see cref="HostJobSystem"/> of every Frent world: completes the jobs in the way when the
    /// main thread changes the world's structure, touches a component or disposes the world. What <c>EntityManager</c> does
    /// for Unity's own worlds.
    /// </summary>
    [BurstCompile]
    sealed unsafe class FrentJobHost : HostJobSystem
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void CompleteDelegate(NativeWorld* world, ComponentAccess* access);

        // Worlds and their jobs outlive a play session (an edit-mode tool may own one), and each world removes itself.
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static FrentJobHost s_instance;

        // Burst code calls it through a native pointer, so the delegate must never be collected.
        [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly CompleteDelegate s_complete = CompleteFromBurst;

        readonly int mainThread = Thread.CurrentThread.ManagedThreadId;

        /// <summary>
        /// Makes Unity the host. It runs when the project loads, because Burst code can only find a host that is connected,
        /// and again from managed code that creates a world or schedules a job before that.
        /// </summary>
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        [BurstDiscard]
        internal static void Connect()
        {
            if (s_instance != null)
                return;
            Connect(s_instance = new FrentJobHost());
            SetNativeComplete((delegate* unmanaged[Cdecl]<NativeWorld*, ComponentAccess*, void>)(void*)BurstCompiler.CompileFunctionPointer(s_complete).Value);
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentSafetyNames.Load();
#endif
        }

        [BurstCompile]
        [MonoPInvokeCallback(typeof(CompleteDelegate))]
        internal static void CompleteFromBurst(NativeWorld* world, ComponentAccess* access) => FrentWorldJobs.Complete(in *world, in *access);

        protected override void Complete(NativeWorld world, in ComponentAccess access)
        {
            if (Thread.CurrentThread.ManagedThreadId != mainThread)
                throw new InvalidOperationException(
                    "Frent: a NativeWorld was used outside the main thread while Unity jobs run on it, and Unity completes jobs " +
                    "on the main thread only. Call world.CompleteAllJobs() on the main thread first.");
            FrentWorldJobs.Complete(in world, in access);
        }

        protected override void WorldDisposing(NativeWorld world)
        {
            FrentJobSafety.ReleaseWorld(in world); // throws, and the world stays, when a job this host does not know still uses it
            FrentWorldJobs.Free(in world);
            FrentWorlds.Remove(in world);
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

        /// <summary>
        /// Before Unity gets the job: a run completes every job it conflicts with, as the main-thread work it is. A schedule
        /// waits only for this world's jobs on .NET threads, which no Unity handle covers.
        /// </summary>
        public static void Prepare(in NativeWorld world, in ComponentAccess access, FrentJobMode mode)
        {
            FrentJobHost.Connect();
            HostJobSystem.BeforeSchedule(world, in access);
            if (mode == FrentJobMode.MainThread)
                FrentWorldJobs.Complete(in world, in access);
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
