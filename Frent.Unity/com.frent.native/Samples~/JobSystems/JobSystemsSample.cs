using Frent.Native;
using Frent.Native.UnityBridge;
using UnityEngine;

namespace Frent.Native.UnityBridge.Samples.JobSystems
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct SystemsPosition { public float X, Y; }

    public struct SystemsVelocity { public float X, Y; }

    public struct SystemsLifetime { public float Seconds; }

    public partial struct Integrate : IJobEntity
    {
        public float DeltaTime;

        void Execute(ref SystemsPosition position, in SystemsVelocity velocity)
        {
            position.X += velocity.X * DeltaTime;
            position.Y += velocity.Y * DeltaTime;
        }
    }

    public partial struct Age : IJobEntity
    {
        public float DeltaTime;

        void Execute(ref SystemsLifetime lifetime) => lifetime.Seconds -= DeltaTime;
    }

    public partial struct DespawnExpiredOrFar : IJobEntity
    {
        public float RadiusSquared;
        public EntityCommandBuffer.ParallelWriter Commands;

        void Execute(Entity entity, [ChunkIndexInQuery] int chunkIndex, in SystemsPosition p, in SystemsLifetime lifetime)
        {
            if (lifetime.Seconds <= 0f || p.X * p.X + p.Y * p.Y > RadiusSquared)
                Commands.DestroyEntity(chunkIndex, entity);
        }
    }

    /// <summary>System 1: writes Position.</summary>
    public struct MovementSystem : IFrentJobSystem
    {
        NativeQuery movers;

        public void OnCreate(ref FrentSystemContext context) => movers = Integrate.CreateQuery(context.World);

        public JobHandle OnUpdate(ref FrentSystemContext context)
            => new Integrate { DeltaTime = context.DeltaTime }.ScheduleParallel(movers, context.Dependency);

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>System 2: writes Lifetime only, so it runs at the same time as <see cref="MovementSystem"/>.</summary>
    public struct AgingSystem : IFrentJobSystem
    {
        NativeQuery aging;

        public void OnCreate(ref FrentSystemContext context) => aging = Age.CreateQuery(context.World);

        public JobHandle OnUpdate(ref FrentSystemContext context)
            => new Age { DeltaTime = context.DeltaTime }.ScheduleParallel(aging, context.Dependency);

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    /// <summary>
    /// System 3: reads Position and Lifetime, so it waits for both systems above. It records destroys in its command buffer;
    /// they apply at the sync point.
    /// </summary>
    public struct DespawnSystem : IFrentJobSystem
    {
        public float Radius;
        NativeQuery candidates;

        public void OnCreate(ref FrentSystemContext context) => candidates = DespawnExpiredOrFar.CreateQuery(context.World);

        public JobHandle OnUpdate(ref FrentSystemContext context)
            => new DespawnExpiredOrFar
            {
                RadiusSquared = Radius * Radius,
                Commands = context.CommandBuffer.AsParallelWriter(),
            }.ScheduleParallel(candidates, context.Dependency);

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

            // the generator knows what each job reads and writes, and the group orders the systems by that
            FrentSystemGroup systems = frentWorld.Systems;
            SystemId movement = systems.Add(new MovementSystem(), Integrate.GetSystemDesc());
            SystemId aging = systems.Add(new AgingSystem(), Age.GetSystemDesc());
            SystemId despawn = systems.Add(new DespawnSystem { Radius = despawnRadius }, DespawnExpiredOrFar.GetSystemDesc());
            Debug.Log("Frent systems: Movement " + movement.Index + " and Aging " + aging.Index + " run together; Despawn "
                + despawn.Index + " depends on " + systems.GetDependencies(despawn).Length + " systems.");
        }

        void Update()
        {
            // Update runs after FrentWorldBehaviour.Update and before its LateUpdate: the world is quiet here.
            NativeWorld world = frentWorld.World;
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
