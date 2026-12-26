using NUnit.Framework;
using Unity.Core;
using Unity.Entities;

namespace UnityCompatTests
{
    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    public struct FirstSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            RefRW<OrderLog> log = SystemAPI.GetSingletonRW<OrderLog>();
            log.ValueRW.Sequence = log.ValueRO.Sequence * 10 + 1;
            log.ValueRW.Step++;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderLast = true)]
    public struct LastSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            RefRW<OrderLog> log = SystemAPI.GetSingletonRW<OrderLog>();
            log.ValueRW.Sequence = log.ValueRO.Sequence * 10 + 4;
            log.ValueRW.Step++;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(MiddleBSystem))]
    public struct MiddleASystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            RefRW<OrderLog> log = SystemAPI.GetSingletonRW<OrderLog>();
            log.ValueRW.Sequence = log.ValueRO.Sequence * 10 + 2;
            log.ValueRW.Step++;
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateAfter(typeof(MiddleASystem))]
    public struct MiddleBSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            RefRW<OrderLog> log = SystemAPI.GetSingletonRW<OrderLog>();
            log.ValueRW.Sequence = log.ValueRO.Sequence * 10 + 3;
            log.ValueRW.Step++;
        }
    }

    public struct LifecycleSystem : ISystem
    {
        public int Created;
        public int Updated;
        public int Destroyed;
        public float LastDt;
        public double LastElapsed;

        public void OnCreate(ref SystemState state)
        {
            Created++;
            state.RequireForUpdate<GameConfig>();
        }

        public void OnUpdate(ref SystemState state)
        {
            Updated++;
            LastDt = SystemAPI.Time.DeltaTime;
            LastElapsed = SystemAPI.Time.ElapsedTime;
        }

        public void OnDestroy(ref SystemState state)
        {
            Destroyed++;
        }
    }

    public struct GatedByQuerySystem : ISystem
    {
        public int Runs;

        public void OnCreate(ref SystemState state)
        {
            EntityQuery q = state.GetEntityQuery(ComponentType.ReadOnly<MarkerA>());
            state.RequireForUpdate(q);
        }

        public void OnUpdate(ref SystemState state) => Runs++;
    }

    public class SystemAndGroupTests
    {
        [Test]
        public void GroupOrdering_RespectsOrderFirstBeforeAfterOrderLast()
        {
            using var world = new World("ordering");
            world.EntityManager.CreateSingleton(new OrderLog());
            SimulationSystemGroup sim = world.GetOrCreateSystemManaged<SimulationSystemGroup>();
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<LastSystem>());
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<MiddleBSystem>());
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<MiddleASystem>());
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<FirstSystem>());

            world.Update();

            OrderLog log = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<OrderLog>()).GetSingleton<OrderLog>();
            Assert.That(log.Step, Is.EqualTo(4));
            Assert.That(log.Sequence, Is.EqualTo(1234));
        }

        [Test]
        public void Lifecycle_Time_RequireForUpdate_AndEnabledToggle()
        {
            using var world = new World("lifecycle");
            SystemHandle lifeHandle = world.GetOrCreateSystem<LifecycleSystem>();
            SystemHandle gateHandle = world.GetOrCreateSystem<GatedByQuerySystem>();
            ref LifecycleSystem life = ref world.Unmanaged.World.GetEntry<LifecycleSystem>(lifeHandle);
            ref GatedByQuerySystem gate = ref world.Unmanaged.World.GetEntry<GatedByQuerySystem>(gateHandle);

            Assert.That(life.Created, Is.EqualTo(1));
            world.Time = new TimeData(10.5, 0.25f);
            lifeHandle.Update(world.Unmanaged);
            gateHandle.Update(world.Unmanaged);
            Assert.That(life.Updated, Is.EqualTo(0));
            Assert.That(gate.Runs, Is.EqualTo(0));

            world.EntityManager.CreateSingleton(new GameConfig { Gravity = 9.81f });
            Entity marker = world.EntityManager.CreateEntity(ComponentType.ReadWrite<MarkerA>());
            lifeHandle.Update(world.Unmanaged);
            gateHandle.Update(world.Unmanaged);
            Assert.That(life.Updated, Is.EqualTo(1));
            Assert.That(life.LastDt, Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(life.LastElapsed, Is.EqualTo(10.5).Within(1e-9));
            Assert.That(gate.Runs, Is.EqualTo(1));

            world.GetEntry(lifeHandle).State.Enabled = false;
            lifeHandle.Update(world.Unmanaged);
            Assert.That(life.Updated, Is.EqualTo(1));

            world.EntityManager.DestroyEntity(marker);
            gateHandle.Update(world.Unmanaged);
            Assert.That(gate.Runs, Is.EqualTo(1));

            world.Dispose();
            Assert.That(life.Destroyed, Is.EqualTo(1));
        }
    }

    internal static class WorldTestExt
    {
        public static ref T GetEntry<T>(this World world, SystemHandle handle) where T : struct, ISystem
            => ref ((UnmanagedSystemEntry<T>)world.GetEntry(handle)).Instance;
    }
}
