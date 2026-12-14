using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.Samples.JobSystems;
using Unity.Jobs;
using UnityEngine;

[assembly: RegisterGenericJobType(typeof(ForEachJob<Integrate, SystemsPosition, SystemsVelocity>))]
[assembly: RegisterGenericJobType(typeof(ForEachJob<Age, SystemsLifetime>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DespawnExpiredOrFar>))]

namespace Frent.Native.UnityBridge.Samples.JobSystems
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct SystemsPosition { public float X, Y; }

    public struct SystemsVelocity { public float X, Y; }

    public struct SystemsLifetime { public float Seconds; }

    public struct Integrate : IForEach<SystemsPosition, SystemsVelocity>
    {
        public float DeltaTime;

        public void Execute(ref SystemsPosition position, ref SystemsVelocity velocity)
        {
            position.X += velocity.X * DeltaTime;
            position.Y += velocity.Y * DeltaTime;
        }
    }

    public struct Age : IForEach<SystemsLifetime>
    {
        public float DeltaTime;

        public void Execute(ref SystemsLifetime lifetime)
        {
            lifetime.Seconds -= DeltaTime;
        }
    }

    public unsafe struct DespawnExpiredOrFar : IChunkJob
    {
        public float RadiusSquared;
        public ComponentType PositionColumn;
        public ComponentType LifetimeColumn;
        public EntityCommandBuffer.ParallelWriter Commands;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            SystemsPosition* positions = rows.GetComponents<SystemsPosition>(PositionColumn);
            SystemsLifetime* lifetimes = rows.GetComponents<SystemsLifetime>(LifetimeColumn);
            // one buffer per Unity worker: no atomics while recording
            EntityCommandBuffer.ParallelWriter commands = Commands.ForThread(rows.ThreadIndex);
            for (int row = 0; row < rows.Count; row++)
            {
                SystemsPosition p = positions[row];
                if (lifetimes[row].Seconds <= 0f || p.X * p.X + p.Y * p.Y > RadiusSquared)
                    commands.DestroyEntity(chunkIndexInQuery, rows.Entities[row]);
            }
        }
    }

    /// <summary>System 1: writes Position and Velocity (a ForEach writes every type it passes by ref).</summary>
    public struct MovementSystem : IFrentJobSystem
    {
        NativeQuery movers;

        public static SystemDesc Access => default(SystemDesc).Write<SystemsPosition>().Write<SystemsVelocity>();

        public void OnCreate(ref FrentSystemContext context)
        {
            movers = context.World.Query().With<SystemsPosition>().With<SystemsVelocity>().Build();
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            return movers.ScheduleForEach<Integrate, SystemsPosition, SystemsVelocity>(
                new Integrate { DeltaTime = context.DeltaTime }, context.World, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>System 2: writes Lifetime only, so it runs at the same time as <see cref="MovementSystem"/>.</summary>
    public struct AgingSystem : IFrentJobSystem
    {
        NativeQuery aging;

        public static SystemDesc Access => default(SystemDesc).Write<SystemsLifetime>();

        public void OnCreate(ref FrentSystemContext context)
        {
            aging = context.World.Query().With<SystemsLifetime>().Build();
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            return aging.ScheduleForEach<Age, SystemsLifetime>(new Age { DeltaTime = context.DeltaTime }, context.World, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>
    /// System 3: reads Position and Lifetime, so the graph makes it depend on both systems above. It records destroys in its
    /// command buffer; they apply at the sync point.
    /// </summary>
    public struct DespawnSystem : IFrentJobSystem
    {
        public float Radius;
        NativeQuery candidates;
        ComponentType positionColumn;
        ComponentType lifetimeColumn;

        public static SystemDesc Access => default(SystemDesc).Read<SystemsPosition>().Read<SystemsLifetime>();

        public void OnCreate(ref FrentSystemContext context)
        {
            candidates = context.World.Query().With<SystemsPosition>().With<SystemsLifetime>().Build();
            positionColumn = ComponentType<SystemsPosition>.Value;
            lifetimeColumn = ComponentType<SystemsLifetime>.Value;
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            DespawnExpiredOrFar job = new DespawnExpiredOrFar
            {
                RadiusSquared = Radius * Radius,
                PositionColumn = positionColumn,
                LifetimeColumn = lifetimeColumn,
                Commands = context.CommandBuffer.AsParallelWriter(),
            };
            // context.Access is the SystemDesc above: the job safety checks see exactly what the graph saw
            return candidates.ScheduleBurst(job, context.World, context.Access, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>
    /// Three systems on one <see cref="FrentWorldBehaviour"/>: Movement and Aging run in parallel, Despawn waits for both.
    /// The behaviour schedules them every LateUpdate and syncs at the end of the frame. Spawns a burst of entities every
    /// frame on the main thread, in Update, while no job runs.
    /// </summary>
    [AddComponentMenu("Frent/Samples/Job Systems Sample")]
    public sealed class JobSystemsSample : MonoBehaviour
    {
        [SerializeField] FrentWorldBehaviour frentWorld = null;
        [SerializeField, Min(0)] int spawnPerFrame = 500;
        [SerializeField, Min(0.1f)] float lifetimeSeconds = 5f;
        [SerializeField, Min(1)] float despawnRadius = 200f;

        int spawnedTotal;

        void Start()
        {
            frentWorld.SyncPoint = FrentSyncPoint.EndOfFrame;

            FrentSystemGroup systems = frentWorld.Systems;
            SystemId movement = systems.Add(new MovementSystem(), MovementSystem.Access);
            SystemId aging = systems.Add(new AgingSystem(), AgingSystem.Access);
            SystemId despawn = systems.Add(new DespawnSystem { Radius = despawnRadius }, DespawnSystem.Access);
            Debug.Log("Frent systems: Movement " + movement.Index + " and Aging " + aging.Index + " run together; Despawn "
                + despawn.Index + " depends on " + systems.GetDependencies(despawn).Length + " systems.");
        }

        void Update()
        {
            // Update runs after FrentWorldBehaviour.Update and before its LateUpdate: the world is quiet here.
            ref NativeWorld world = ref frentWorld.World;
            FrentJobSafety.CheckStructuralChange(world);
            for (int i = 0; i < spawnPerFrame; i++, spawnedTotal++)
            {
                float angle = spawnedTotal * 0.618034f * 6.2831855f;
                float speed = 2f + spawnedTotal % 23;
                world.CreateEntity(
                    new SystemsPosition(),
                    new SystemsVelocity { X = Mathf.Cos(angle) * speed, Y = Mathf.Sin(angle) * speed },
                    new SystemsLifetime { Seconds = lifetimeSeconds });
            }
        }
    }
}
