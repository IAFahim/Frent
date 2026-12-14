using System.Collections.Generic;
using Unity.Jobs;
using UnityEngine;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>Where <see cref="FrentWorldBehaviour"/> completes the frame's jobs and plays the command buffers back.</summary>
    public enum FrentSyncPoint
    {
        /// <summary>
        /// At the start of the next frame (this behaviour's <c>Update</c>, execution order -10000). Jobs overlap rendering
        /// and the next frame's early phases (FixedUpdate included): nothing there may touch the world.
        /// </summary>
        StartOfNextFrame = 0,

        /// <summary>
        /// At the end of this frame: the last step of the <c>PostLateUpdate</c> player-loop phase, after rendering
        /// (<see cref="FrentPlayerLoop"/>). The world is quiet from then until the next <c>LateUpdate</c>.
        /// </summary>
        EndOfFrame = 1,
    }

    /// <summary>
    /// Owns one <see cref="NativeWorld"/> and its frame:
    /// <list type="number">
    /// <item><c>Update</c> (execution order -10000, before other scripts): the sync point if it is still pending, then
    /// <see cref="NativeWorld.IncrementVersion"/>. Other scripts may change the world on the main thread during
    /// <c>Update</c>.</item>
    /// <item><c>LateUpdate</c> (also first): <see cref="Systems"/> schedule their jobs, depending on the jobs registered
    /// with <see cref="CompleteAtSyncPoint"/>.</item>
    /// <item>The sync point, at <see cref="SyncPoint"/>: complete every registered job and the systems' jobs, play the
    /// systems' command buffers back in registration order, then the buffers from
    /// <see cref="CreateCommandBufferPlayedBackAtSyncPoint"/> in creation order.</item>
    /// </list>
    /// With job safety checks on, the sync point throws when a job that uses the world was scheduled but not registered
    /// (it would still run while the buffers change the world), and so does destroying the behaviour.
    /// </summary>
    [DefaultExecutionOrder(-10000)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Frent/Frent World")]
    public sealed class FrentWorldBehaviour : MonoBehaviour
    {
        [SerializeField, Min(1)]
        [Tooltip("Entity slots reserved when the world is created, in entities. The world grows past this on demand.")]
        int initialEntityCapacity = 1024;

        [SerializeField]
        [Tooltip("Where the frame's jobs are completed and the command buffers are played back.")]
        FrentSyncPoint syncPoint = FrentSyncPoint.StartOfNextFrame;

        [SerializeField]
        [Tooltip("Where the world's 2 MiB chunk slabs come from. Auto: 2 MiB-aligned transparent huge pages on Linux, UnsafeUtility.Malloc elsewhere.")]
        FrentHugePages hugePages = FrentHugePages.Auto;

        FrentUnityAllocator allocatorKeptAliveForWorld;
        NativeWorld world;
        FrentSystemGroup systems;
        JobHandle jobsToCompleteAtSyncPoint;
        bool enabledForSync;
        readonly List<EntityCommandBuffer> commandBuffersToPlayBackAtSyncPoint = new List<EntityCommandBuffer>();

        public ref NativeWorld World => ref world;

        public bool IsCreated => world.IsCreated;

        /// <summary>The systems scheduled every <c>LateUpdate</c>. Add systems in <c>Start</c> or later.</summary>
        public FrentSystemGroup Systems => systems;

        public JobHandle JobsToCompleteAtSyncPoint => jobsToCompleteAtSyncPoint;

        /// <summary>Where the sync point runs. A change takes effect from the next sync.</summary>
        public FrentSyncPoint SyncPoint
        {
            get => syncPoint;
            set
            {
                if (syncPoint == value)
                    return;
                syncPoint = value;
                if (enabledForSync)
                    UpdatePlayerLoopRegistration();
            }
        }

        public void CompleteAtSyncPoint(JobHandle scheduledJobs)
        {
            jobsToCompleteAtSyncPoint = JobHandle.CombineDependencies(jobsToCompleteAtSyncPoint, scheduledJobs);
        }

        public EntityCommandBuffer CreateCommandBufferPlayedBackAtSyncPoint()
        {
            EntityCommandBuffer commandBuffer = world.CreateCommandBuffer();
            commandBuffersToPlayBackAtSyncPoint.Add(commandBuffer);
            return commandBuffer;
        }

        /// <summary>
        /// The sync point, callable at any time on the main thread: complete the registered jobs and the systems' jobs, then
        /// play the command buffers back. Read component data on the main thread only after it.
        /// </summary>
        public void CompleteJobsAndPlayBackCommandBuffers()
        {
            jobsToCompleteAtSyncPoint.Complete();
            jobsToCompleteAtSyncPoint = default;
            systems.Complete();
            // throws when a job of this world was scheduled and never handed to CompleteAtSyncPoint
            FrentJobSafety.CheckStructuralChange(in world);
            systems.CompleteAndPlayBack();
            for (int i = 0; i < commandBuffersToPlayBackAtSyncPoint.Count; i++)
            {
                EntityCommandBuffer commandBuffer = commandBuffersToPlayBackAtSyncPoint[i];
                commandBuffer.Playback(ref world);
                commandBuffer.Dispose();
            }
            commandBuffersToPlayBackAtSyncPoint.Clear();
        }

        internal void SyncAtEndOfFrame()
        {
            if (world.IsCreated)
                CompleteJobsAndPlayBackCommandBuffers();
        }

        void Awake()
        {
            allocatorKeptAliveForWorld = new FrentUnityAllocator(hugePages);
            world = allocatorKeptAliveForWorld.CreateWorld(initialEntityCapacity);
            systems = new FrentSystemGroup(in world);
        }

        void OnEnable()
        {
            enabledForSync = true;
            UpdatePlayerLoopRegistration();
        }

        void OnDisable()
        {
            enabledForSync = false;
            FrentPlayerLoop.Unregister(this);
        }

        void UpdatePlayerLoopRegistration()
        {
            if (syncPoint == FrentSyncPoint.EndOfFrame)
                FrentPlayerLoop.RegisterEndOfFrame(this);
            else
                FrentPlayerLoop.Unregister(this);
        }

        void Update()
        {
            CompleteJobsAndPlayBackCommandBuffers();
            world.IncrementVersion();
        }

        void LateUpdate()
        {
            if (systems.Count > 0)
                CompleteAtSyncPoint(systems.Update(Time.deltaTime, jobsToCompleteAtSyncPoint));
        }

        void OnDestroy()
        {
            FrentPlayerLoop.Unregister(this);
            jobsToCompleteAtSyncPoint.Complete();
            jobsToCompleteAtSyncPoint = default;
            if (systems != null)
                systems.Dispose();
            systems = null;
            for (int i = 0; i < commandBuffersToPlayBackAtSyncPoint.Count; i++)
            {
                EntityCommandBuffer commandBuffer = commandBuffersToPlayBackAtSyncPoint[i];
                commandBuffer.Dispose();
            }
            commandBuffersToPlayBackAtSyncPoint.Clear();
            // With checks on this throws, and leaks the world instead of freeing memory a job still uses, when a job that
            // was never registered with CompleteAtSyncPoint is still running.
            FrentJobSafety.DisposeWorld(ref world);
            allocatorKeptAliveForWorld = null;
        }
    }
}
