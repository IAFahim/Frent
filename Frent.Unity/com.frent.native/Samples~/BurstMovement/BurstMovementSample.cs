using Frent.Native;
using Frent.Native.UnityBridge;
using Unity.Jobs;
using UnityEngine;

namespace Frent.Native.UnityBridge.Samples
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct SamplePosition { public float X, Y; }

    public struct SampleVelocity { public float X, Y; }

    public partial struct MoveByVelocityThisFrame : IJobEntity
    {
        public float DeltaTime;

        void Execute(ref SamplePosition position, in SampleVelocity velocity)
        {
            position.X += velocity.X * DeltaTime;
            position.Y += velocity.Y * DeltaTime;
        }
    }

    /// <summary>Records a destroy for every entity farther than <see cref="Radius"/> from the origin.</summary>
    public partial struct DespawnOutsideRadius : IJobEntity
    {
        public float Radius;
        public EntityCommandBuffer.ParallelWriter Commands;

        void Execute(Entity entity, [ChunkIndexInQuery] int chunkIndex, in SamplePosition position)
        {
            if (position.X * position.X + position.Y * position.Y > Radius * Radius)
                Commands.DestroyEntity(chunkIndex, entity);
        }
    }

    /// <summary>
    /// Spawns entities, moves them with a Burst job and destroys far ones through a parallel command buffer that the next
    /// sync point plays back. Assign a <see cref="FrentWorldBehaviour"/> in the Inspector.
    /// </summary>
    [AddComponentMenu("Frent/Samples/Burst Movement Sample")]
    public sealed class BurstMovementSample : MonoBehaviour
    {
        [SerializeField] FrentWorldBehaviour frentWorld = null;
        [SerializeField, Min(1)] int entityCount = 100000;
        [SerializeField, Min(1)] float despawnRadius = 500f;

        void Start()
        {
            NativeWorld world = frentWorld.World;
            for (int i = 0; i < entityCount; i++)
            {
                float angle = i * 0.618034f * 6.2831855f;
                float speed = 1f + i % 17;
                world.CreateEntity(new SamplePosition(), new SampleVelocity { X = Mathf.Cos(angle) * speed, Y = Mathf.Sin(angle) * speed });
            }
        }

        void Update()
        {
            NativeWorld world = frentWorld.World;
            JobHandle moved = new MoveByVelocityThisFrame { DeltaTime = Time.deltaTime }.ScheduleParallel(world);
            new DespawnOutsideRadius
            {
                Radius = despawnRadius,
                Commands = frentWorld.CreateCommandBufferPlayedBackAtSyncPoint().AsParallelWriter(),
            }.ScheduleParallel(world, moved);
        }
    }
}
