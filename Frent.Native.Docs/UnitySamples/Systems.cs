using Frent.Native;
using Frent.Native.UnityBridge;
using Unity.Burst;
using UnityEngine;

namespace Frent.Native.Docs.UnitySamples
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct Lifetime { public float Seconds; }

    public partial struct CountDown : IJobEntity
    {
        public float DeltaTime;
        void Execute(ref Lifetime l) => l.Seconds -= DeltaTime;
    }

    public partial struct DestroyExpired : IJobEntity
    {
        public EntityCommandBuffer.ParallelWriter Commands;

        void Execute(Entity entity, [ChunkIndexInQuery] int chunkIndex, in Lifetime l)
        {
            if (l.Seconds <= 0)
                Commands.DestroyEntity(chunkIndex, entity);
        }
    }

    #region systems
    [BurstCompile]
    public struct MoveSystem : IFrentJobSystem
    {
        NativeQuery movers;

        public void OnCreate(ref FrentSystemContext c) => movers = Drift.CreateQuery(c.World);

        [BurstCompile]
        public JobHandle OnUpdate(ref FrentSystemContext c)
            => new Drift { DeltaTime = c.DeltaTime }.ScheduleParallel(movers, c.Dependency);

        public void OnDestroy(ref FrentSystemContext c) { }
    }

    [BurstCompile]
    public struct AgeSystem : IFrentJobSystem
    {
        NativeQuery aging;

        public void OnCreate(ref FrentSystemContext c) => aging = CountDown.CreateQuery(c.World);

        [BurstCompile]
        public JobHandle OnUpdate(ref FrentSystemContext c)
            => new CountDown { DeltaTime = c.DeltaTime }.ScheduleParallel(aging, c.Dependency);

        public void OnDestroy(ref FrentSystemContext c) { }
    }

    [BurstCompile]
    public struct DespawnSystem : IFrentJobSystem
    {
        NativeQuery expiring;

        public void OnCreate(ref FrentSystemContext c) => expiring = DestroyExpired.CreateQuery(c.World);

        [BurstCompile]
        public JobHandle OnUpdate(ref FrentSystemContext c)
            => new DestroyExpired { Commands = c.CommandBuffer.AsParallelWriter() }.ScheduleParallel(expiring, c.Dependency);

        public void OnDestroy(ref FrentSystemContext c) { }
    }
    #endregion

    #region burst-main-thread
    [BurstCompile]
    public static class Waves
    {
        [BurstCompile]
        public static void Spawn(ref NativeWorld world, ref NativeQuery movers, int count, float seconds)
        {
            new Drift { DeltaTime = seconds }.ScheduleParallel(movers);
            for (int i = 0; i < count; i++)                 // the first one waits for the job
                world.CreateEntity(new Position { X = i }, new Velocity { X = 1 });
        }
    }
    #endregion

    #region register-systems
    public sealed class GameSystems : MonoBehaviour
    {
        [SerializeField] public FrentWorldBehaviour frentWorld;

        void Start()
        {
            FrentSystemGroup systems = frentWorld.Systems;
            // the generator knows what each job reads and writes; the group orders the systems by that
            systems.Add(new MoveSystem(), Drift.GetSystemDesc());
            systems.Add(new AgeSystem(), CountDown.GetSystemDesc());              // independent of MoveSystem: runs beside it
            systems.Add(new DespawnSystem(), DestroyExpired.GetSystemDesc());     // reads what AgeSystem writes: runs after it
        }
    }
    #endregion
}
