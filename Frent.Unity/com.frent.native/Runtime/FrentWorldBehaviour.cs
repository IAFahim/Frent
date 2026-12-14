using System.Collections.Generic;
using Unity.Jobs;
using UnityEngine;

namespace Frent.Native.UnityBridge
{
    [DefaultExecutionOrder(-10000)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Frent/Frent World")]
    public sealed class FrentWorldBehaviour : MonoBehaviour
    {
        [SerializeField, Min(1)]
        [Tooltip("Entity slots reserved when the world is created, in entities. The world grows past this on demand.")]
        int initialEntityCapacity = 1024;

        FrentUnityAllocator allocatorKeptAliveForWorld;
        NativeWorld world;
        JobHandle jobsToCompleteAtSyncPoint;
        readonly List<EntityCommandBuffer> commandBuffersToPlayBackAtSyncPoint = new List<EntityCommandBuffer>();

        public ref NativeWorld World => ref world;

        public bool IsCreated => world.IsCreated;

        public JobHandle JobsToCompleteAtSyncPoint => jobsToCompleteAtSyncPoint;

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

        public void CompleteJobsAndPlayBackCommandBuffers()
        {
            jobsToCompleteAtSyncPoint.Complete();
            jobsToCompleteAtSyncPoint = default;
            for (int i = 0; i < commandBuffersToPlayBackAtSyncPoint.Count; i++)
            {
                EntityCommandBuffer commandBuffer = commandBuffersToPlayBackAtSyncPoint[i];
                commandBuffer.Playback(ref world);
                commandBuffer.Dispose();
            }
            commandBuffersToPlayBackAtSyncPoint.Clear();
        }

        void Awake()
        {
            allocatorKeptAliveForWorld = new FrentUnityAllocator();
            world = allocatorKeptAliveForWorld.CreateWorld(initialEntityCapacity);
        }

        void Update()
        {
            CompleteJobsAndPlayBackCommandBuffers();
            world.IncrementVersion();
        }

        void OnDestroy()
        {
            jobsToCompleteAtSyncPoint.Complete();
            jobsToCompleteAtSyncPoint = default;
            for (int i = 0; i < commandBuffersToPlayBackAtSyncPoint.Count; i++)
            {
                EntityCommandBuffer commandBuffer = commandBuffersToPlayBackAtSyncPoint[i];
                commandBuffer.Dispose();
            }
            commandBuffersToPlayBackAtSyncPoint.Clear();
            if (world.IsCreated)
                world.Dispose();
            world = default;
            allocatorKeptAliveForWorld = null;
        }
    }
}
