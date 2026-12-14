using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.Docs.UnitySamples;
using Unity.Jobs;
using UnityEngine;

[assembly: RegisterGenericJobType(typeof(ForEachJob<CountDown, Lifetime>))]
[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DestroyExpired>))]

namespace Frent.Native.Docs.UnitySamples
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct Lifetime { public float Seconds; }

    public struct CountDown : IForEach<Lifetime>
    {
        public float DeltaTime;
        public void Execute(ref Lifetime l) => l.Seconds -= DeltaTime;
    }

    public unsafe struct DestroyExpired : IChunkJob
    {
        public ComponentType LifetimeType;
        public EntityCommandBuffer.ParallelWriter Commands;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            Lifetime* l = chunk.GetComponents<Lifetime>(LifetimeType);
            EntityCommandBuffer.ParallelWriter w = Commands.ForThread(chunk.ThreadIndex);
            for (int row = 0; row < chunk.Count; row++)
                if (l[row].Seconds <= 0)
                    w.DestroyEntity(chunkIndexInQuery, chunk.Entities[row]);
        }
    }

    #region systems
    public struct MoveSystem : IFrentJobSystem
    {
        NativeQuery movers;
        // A ForEach writes every type it passes by ref, so declare both as writes.
        public static SystemDesc Access => default(SystemDesc).Write<Position>().Write<Velocity>();

        public void OnCreate(ref FrentSystemContext c) => movers = c.World.Query().With<Position>().With<Velocity>().Build();

        public JobHandle OnUpdate(ref FrentSystemContext c)
            => movers.ScheduleForEach<Drift, Position, Velocity>(new Drift { DeltaTime = c.DeltaTime }, c.World, c.Dependency);

        public void OnDestroy(ref FrentSystemContext c) { }
    }

    public struct AgeSystem : IFrentJobSystem
    {
        NativeQuery aging;
        public static SystemDesc Access => default(SystemDesc).Write<Lifetime>();

        public void OnCreate(ref FrentSystemContext c) => aging = c.World.Query().With<Lifetime>().Build();

        public JobHandle OnUpdate(ref FrentSystemContext c)
            => aging.ScheduleForEach<CountDown, Lifetime>(new CountDown { DeltaTime = c.DeltaTime }, c.World, c.Dependency);

        public void OnDestroy(ref FrentSystemContext c) { }
    }

    public struct DespawnSystem : IFrentJobSystem
    {
        NativeQuery expiring;
        ComponentType lifetimeType;
        public static SystemDesc Access => default(SystemDesc).Read<Position>().Read<Lifetime>();

        public void OnCreate(ref FrentSystemContext c)
        {
            expiring = c.World.Query().With<Position>().With<Lifetime>().Build();
            lifetimeType = ComponentType<Lifetime>.Value;
        }

        public JobHandle OnUpdate(ref FrentSystemContext c)
            => expiring.ScheduleBurst(new DestroyExpired
            {
                LifetimeType = lifetimeType,
                Commands = c.CommandBuffer.AsParallelWriter(),   // played back at the sync point
            }, c.World, c.Access, c.Dependency);                 // c.Access: the safety checks see the same access

        public void OnDestroy(ref FrentSystemContext c) { }
    }
    #endregion

    #region register-systems
    public sealed class GameSystems : MonoBehaviour
    {
        [SerializeField] public FrentWorldBehaviour frentWorld;

        void Start()
        {
            FrentSystemGroup systems = frentWorld.Systems;
            systems.Add(new MoveSystem(), MoveSystem.Access);
            systems.Add(new AgeSystem(), AgeSystem.Access);         // independent of MoveSystem: runs beside it
            systems.Add(new DespawnSystem(), DespawnSystem.Access); // reads what both write: runs after both
        }
    }
    #endregion
}
