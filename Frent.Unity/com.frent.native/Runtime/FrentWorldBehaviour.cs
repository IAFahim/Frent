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
    /// <item>The sync point, at <see cref="SyncPoint"/>: complete every job of the world, play the systems' command buffers
    /// back in registration order, then the buffers from <see cref="CreateCommandBufferPlayedBackAtSyncPoint"/> in creation
    /// order.</item>
    /// </list>
    /// You need not collect job handles: the world knows the jobs scheduled on it. <see cref="CompleteAtSyncPoint"/> is for
    /// jobs it cannot know, such as an <c>IJob</c> of your own that fills a command buffer.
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

        /// <summary>The world, created in <c>Awake</c>.</summary>
        public ref NativeWorld World => ref world;

        /// <summary>True from <c>Awake</c> until the behaviour is destroyed.</summary>
        public bool IsCreated => world.IsCreated;

        /// <summary>The systems scheduled every <c>LateUpdate</c>. Add systems in <c>Start</c> or later.</summary>
        public FrentSystemGroup Systems => systems;

        /// <summary>The jobs handed to <see cref="CompleteAtSyncPoint"/> since the last sync point.</summary>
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

        /// <summary>
        /// Has the next sync point complete <paramref name="scheduledJobs"/> as well, and this frame's systems wait for them.
        /// Only needed for jobs that were not scheduled through a query of this world.
        /// </summary>
        public void CompleteAtSyncPoint(JobHandle scheduledJobs)
        {
            jobsToCompleteAtSyncPoint = JobHandle.CombineDependencies(jobsToCompleteAtSyncPoint, scheduledJobs);
        }

        /// <summary>A command buffer that the next sync point plays back and disposes.</summary>
        public EntityCommandBuffer CreateCommandBufferPlayedBackAtSyncPoint()
        {
            EntityCommandBuffer commandBuffer = world.CreateCommandBuffer();
            commandBuffersToPlayBackAtSyncPoint.Add(commandBuffer);
            return commandBuffer;
        }

        /// <summary>
        /// The sync point, callable at any time on the main thread: complete every job of the world, then play the command
        /// buffers back.
        /// </summary>
        public void CompleteJobsAndPlayBackCommandBuffers()
        {
            jobsToCompleteAtSyncPoint.Complete();
            jobsToCompleteAtSyncPoint = default;
            world.CompleteAllJobs();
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
            if (world.IsCreated)
                world.Dispose();
            allocatorKeptAliveForWorld = null;
        }
    }
}
