using System;
using NUnit.Framework;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Transforms;

namespace UnityCompatTests
{
    public unsafe struct WarmChunkJob : IJobChunk
    {
        public ComponentTypeHandle<Pos> PosHandle;
        [ReadOnly] public ComponentTypeHandle<Vel> VelHandle;
        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var p = (Pos*)chunk.GetRequiredComponentDataPtrRW(ref PosHandle);
            var v = (Vel*)chunk.GetRequiredComponentDataPtrRO(ref VelHandle);
            for (int i = 0; i < chunk.Count; i++) p[i].X += v[i].X;
        }
    }

    public partial struct WarmEntityJob : IJobEntity
    {
        public void Execute(ref Pos p, in Vel v) => p.X += v.X;
    }

    public struct WarmSysApiSystem : ISystem
    {
        private EntityQuery _q;

        public void OnCreate(ref SystemState state)
        {
            _q = state.GetEntityQuery(ComponentType.ReadWrite<Pos>(), ComponentType.ReadOnly<Vel>());
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach ((RefRW<Pos> p, RefRO<Vel> v) in SystemAPI.Query<RefRW<Pos>, RefRO<Vel>>())
                p.ValueRW.X += v.ValueRO.X;

            new WarmChunkJob
            {
                PosHandle = SystemAPI.GetComponentTypeHandle<Pos>(false),
                VelHandle = SystemAPI.GetComponentTypeHandle<Vel>(true)
            }.Run(_q);

            new WarmEntityJob().Run(_q);
            new WarmEntityJob().ScheduleParallel(_q).Complete();
        }
    }

    public class MultiWorldAndAllocTests
    {
        [Test]
        public void TwoWorlds_AreIsolated_AndDisposeReclaimsNativeMemory()
        {
            long baseBlocks = UnsafeUtility.LiveBlocks;
            long baseBytes = UnsafeUtility.LiveBytes;

            var worldA = new World("A");
            var worldB = new World("B");
            Entity a = worldA.EntityManager.CreateEntity(ComponentType.ReadWrite<Pos>());
            Entity b = worldB.EntityManager.CreateEntity(ComponentType.ReadWrite<Pos>());
            worldA.EntityManager.SetComponentData(a, new Pos { X = 11f });
            worldB.EntityManager.SetComponentData(b, new Pos { X = 22f });

            worldA.EntityManager.SetComponentData(a, new Pos { X = 99f });
            Assert.That(worldB.EntityManager.GetComponentData<Pos>(b).X, Is.EqualTo(22f));

            using var allocA = new NativeArray<int>(128, Allocator.Persistent);
            Assert.That(UnsafeUtility.LiveBlocks, Is.GreaterThan(baseBlocks));
            Assert.That(UnsafeUtility.LiveBytes, Is.GreaterThan(baseBytes));
            allocA.Dispose();

            worldA.Dispose();
            Assert.That(worldB.IsCreated, Is.True);
            Assert.That(worldB.EntityManager.GetComponentData<Pos>(b).X, Is.EqualTo(22f));
            worldB.EntityManager.SetComponentData(b, new Pos { X = 44f });
            Assert.That(worldB.EntityManager.GetComponentData<Pos>(b).X, Is.EqualTo(44f));

            worldB.Dispose();
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(baseBlocks));
            Assert.That(UnsafeUtility.LiveBytes, Is.EqualTo(baseBytes));
        }

        [Test]
        public void WarmPaths_AllocateZeroManagedBytes()
        {
            using var world = new World("alloc");
            EntityManager em = world.EntityManager;
            TransformSystemGroup tsg = world.GetOrCreateSystemManaged<TransformSystemGroup>();
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<ParentSystem>());
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<LocalToWorldSystem>());
            SystemHandle warmSys = world.GetOrCreateSystem<WarmSysApiSystem>();
            world.GetOrCreateSystemManaged<SimulationSystemGroup>().AddSystemToUpdateList(warmSys);

            EntityArchetype arch = em.CreateArchetype(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Vel>());
            using var entities = new NativeArray<Entity>(512, Allocator.Temp);
            em.CreateEntity(arch, entities);
            for (int i = 0; i < entities.Length; i++)
                em.SetComponentData(entities[i], new Vel { X = 1f });

            Entity root = em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>());
            Entity child = em.CreateEntity(ComponentType.ReadWrite<LocalTransform>(), ComponentType.ReadWrite<LocalToWorld>(), ComponentType.ReadWrite<Parent>());
            em.SetComponentData(child, new Parent { Value = root });

            for (int w = 0; w < 20; w++)
            {
                world.Update();
                using var ecb = new EntityCommandBuffer(Allocator.Temp);
                ecb.SetComponent(entities[0], new Pos { X = w });
                ecb.Playback(em);
                ComponentLookup<Pos> lookup = em.GetComponentLookup<Pos>(true);
                _ = lookup[entities[0]];
            }

            _ = GC.GetAllocatedBytesForCurrentThread();
            long minAllocated = long.MaxValue;
            for (int window = 0; window < 5; window++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                {
                    world.Update();
                    using var ecb = new EntityCommandBuffer(Allocator.Temp);
                    ecb.SetComponent(entities[0], new Pos { X = i });
                    ecb.Playback(em);
                    ComponentLookup<Pos> lookup = em.GetComponentLookup<Pos>(true);
                    _ = lookup[entities[0]];
                }
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated < minAllocated) minAllocated = allocated;
            }
            if (minAllocated != 0) Assert.Fail($"Expected 0 allocated bytes, got minimum {minAllocated} across 5 windows.");
        }
    }
}
