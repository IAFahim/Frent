using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.Samples;
using Unity.Jobs;
using UnityEngine;

[assembly: RegisterGenericJobType(typeof(ForEachJob<MoveByVelocityThisFrame, SamplePosition, SampleVelocity>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DespawnOutsideRadius>))]

namespace Frent.Native.UnityBridge.Samples
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct SamplePosition { public float X, Y; }

    public struct SampleVelocity { public float X, Y; }

    public struct MoveByVelocityThisFrame : IForEach<SamplePosition, SampleVelocity>
    {
        public float DeltaTime;

        public void Execute(ref SamplePosition position, ref SampleVelocity velocity)
        {
            position.X += velocity.X * DeltaTime;
            position.Y += velocity.Y * DeltaTime;
        }
    }

    /// <summary>Records a destroy for every entity farther than <see cref="Radius"/> from the origin.</summary>
    public unsafe struct DespawnOutsideRadius : IChunkJob
    {
        public float Radius;
        public ComponentType PositionColumn;
        public EntityCommandBuffer.ParallelWriter Commands;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            SamplePosition* positions = rows.GetComponents<SamplePosition>(PositionColumn);
            float radiusSquared = Radius * Radius;
            for (int row = 0; row < rows.Count; row++)
            {
                SamplePosition p = positions[row];
                if (p.X * p.X + p.Y * p.Y > radiusSquared)
                    Commands.DestroyEntity(chunkIndexInQuery, rows.Entities[row]);
            }
        }
    }

    /// <summary>
    /// Spawns entities, moves them with a Burst ForEach job and despawns far ones through a parallel command buffer played
    /// back at the next sync point. Assign a <see cref="FrentWorldBehaviour"/> in the Inspector.
    /// </summary>
    [AddComponentMenu("Frent/Samples/Burst Movement Sample")]
    public sealed class BurstMovementSample : MonoBehaviour
    {
        [SerializeField] FrentWorldBehaviour frentWorld = null;
        [SerializeField, Min(1)] int entityCount = 100000;
        [SerializeField, Min(1)] float despawnRadius = 500f;

        NativeQuery movers;
        SystemDesc despawnAccess;

        void Start()
        {
            ref NativeWorld world = ref frentWorld.World;
            for (int i = 0; i < entityCount; i++)
            {
                float angle = i * 0.618034f * 6.2831855f;
                float speed = 1f + i % 17;
                world.CreateEntity(new SamplePosition(), new SampleVelocity { X = Mathf.Cos(angle) * speed, Y = Mathf.Sin(angle) * speed });
            }
            movers = world.Query().With<SamplePosition>().With<SampleVelocity>().Build();
            // the despawn job only reads positions; declaring that lets other readers of Position run beside it
            despawnAccess = default(SystemDesc).Read<SamplePosition>();
        }

        void Update()
        {
            ref NativeWorld world = ref frentWorld.World;
            JobHandle moved = movers.ScheduleForEach<MoveByVelocityThisFrame, SamplePosition, SampleVelocity>(
                new MoveByVelocityThisFrame { DeltaTime = Time.deltaTime }, world);
            JobHandle despawned = movers.ScheduleBurst(new DespawnOutsideRadius
            {
                Radius = despawnRadius,
                PositionColumn = ComponentType<SamplePosition>.Value,
                Commands = frentWorld.CreateCommandBufferPlayedBackAtSyncPoint().AsParallelWriter(),
            }, world, despawnAccess, moved);
            frentWorld.CompleteAtSyncPoint(despawned);
        }
    }
}
