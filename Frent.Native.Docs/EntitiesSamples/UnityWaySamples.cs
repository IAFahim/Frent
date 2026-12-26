using System;
using NUnit.Framework;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace UnityWayDocsSamples
{
    #region components
    public struct Position : IComponentData
    {
        public float3 Value;
    }

    public struct Velocity : IComponentData
    {
        public float3 Value;
    }

    public struct Frozen : IComponentData, IEnableableComponent
    {
    }

    [InternalBufferCapacity(8)]
    public struct Waypoint : IBufferElementData
    {
        public float3 Value;
    }

    public struct Team : ISharedComponentData
    {
        public int Id;
    }

    public struct LifetimeCleanup : ICleanupComponentData
    {
        public int Tag;
    }

    public struct MovementStats
    {
        public float SpeedScale;
        public BlobArray<float> Multipliers;
    }
    #endregion

    #region job-entity
    [BurstCompile]
    [WithAll(typeof(Position))]
    public partial struct MoveUnitsJob : IJobEntity
    {
        public float DeltaTime;

        public void Execute(ref Position pos, in Velocity vel)
        {
            pos.Value += vel.Value * DeltaTime;
        }
    }
    #endregion

    #region job-chunk
    [BurstCompile]
    public unsafe struct MoveUnitsChunkJob : IJobChunk
    {
        public ComponentTypeHandle<Position> PositionHandle;
        [ReadOnly] public ComponentTypeHandle<Velocity> VelocityHandle;
        public float DeltaTime;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            Position* positions = (Position*)chunk.GetRequiredComponentDataPtrRW(ref PositionHandle);
            Velocity* velocities = (Velocity*)chunk.GetRequiredComponentDataPtrRO(ref VelocityHandle);
            var enumerator = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
            while (enumerator.NextEntityIndexBatch(out int start, out int count))
            {
                int end = start + count;
                for (int i = start; i < end; i++)
                {
                    positions[i].Value += velocities[i].Value * DeltaTime;
                }
            }
        }
    }
    #endregion

    #region system-and-query
    [BurstCompile]
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public partial struct MovementSystem : ISystem
    {
        public float DeltaTime;
        public int DisabledCount;
        private EntityQuery _activeQuery;

        public void OnCreate(ref SystemState state)
        {
            _activeQuery = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<Position>()
                .WithAll<Velocity>()
                .WithNone<Frozen>()
                .Build(ref state);
        }

        public void OnUpdate(ref SystemState state)
        {
            int disabled = 0;
            foreach ((RefRO<Position> _, EnabledRefRO<Frozen> _) in SystemAPI.Query<RefRO<Position>, EnabledRefRO<Frozen>>().WithDisabled<Frozen>())
            {
                disabled++;
            }
            DisabledCount = disabled;

            var job = new MoveUnitsJob { DeltaTime = DeltaTime };
            state.Dependency = job.ScheduleParallel(_activeQuery, state.Dependency);
        }
    }
    #endregion

    #region ecb-and-lookups
    [BurstCompile]
    public struct SpawnCleanupJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Entities;
        [ReadOnly] public ComponentLookup<Position> Positions;
        public EntityCommandBuffer.ParallelWriter Ecb;
        public float MaxX;

        public void Execute(int index)
        {
            Entity entity = Entities[index];
            if (Positions.HasComponent(entity) && Positions[entity].Value.x > MaxX)
            {
                Ecb.AddComponent(index, entity, new LifetimeCleanup { Tag = 1 });
            }
        }
    }

    [DisableAutoCreation]
    public partial struct TagFarUnitsSystem : ISystem
    {
        public float MaxX;
        private EntityQuery _query;

        public void OnCreate(ref SystemState state)
        {
            _query = state.GetEntityQuery(ComponentType.ReadOnly<Position>());
        }

        public void OnUpdate(ref SystemState state)
        {
            if (_query.IsEmptyIgnoreFilter) return;
            var ecbSingleton = SystemAPI.GetSingleton<BeginSimulationEntityCommandBufferSystem.Singleton>();
            EntityCommandBuffer ecb = ecbSingleton.CreateCommandBuffer(state.WorldUnmanaged);
            NativeArray<Entity> entities = _query.ToEntityArray(Allocator.TempJob);
            var job = new SpawnCleanupJob
            {
                Entities = entities,
                Positions = state.GetComponentLookup<Position>(true),
                Ecb = ecb.AsParallelWriter(),
                MaxX = MaxX
            };
            JobHandle handle = job.Schedule(entities.Length, 16, state.Dependency);
            entities.Dispose(handle);
            state.Dependency = handle;
        }
    }
    #endregion

    #region transforms-and-blobs
    public static class TransformAndBlobExample
    {
        public static BlobAssetReference<MovementStats> BuildStats(float speedScale, float[] values)
        {
            var builder = new BlobBuilder(Allocator.Temp);
            ref MovementStats root = ref builder.ConstructRoot<MovementStats>();
            root.SpeedScale = speedScale;
            BlobBuilderArray<float> arr = builder.Allocate(ref root.Multipliers, values.Length);
            for (int i = 0; i < values.Length; i++) arr[i] = values[i];
            BlobAssetReference<MovementStats> blob = builder.CreateBlobAssetReference<MovementStats>(Allocator.Persistent);
            builder.Dispose();
            return blob;
        }

        public static Entity CreateChild(EntityManager em, Entity parent, float3 localOffset)
        {
            Entity child = em.CreateEntity(
                ComponentType.ReadWrite<LocalTransform>(),
                ComponentType.ReadWrite<LocalToWorld>(),
                ComponentType.ReadWrite<Parent>());
            em.SetComponentData(child, LocalTransform.FromPosition(localOffset));
            em.SetComponentData(child, new Parent { Value = parent });
            return child;
        }
    }
    #endregion

    #region run-world
    public class UnityWaySamplesTests
    {
        [Test]
        public void FullUnityWay_RunsStandaloneInDotNet10_WithZeroWarmAlloc()
        {
            using var world = new World("unity-way-docs");
            EntityManager em = world.EntityManager;

            SimulationSystemGroup sim = world.GetOrCreateSystemManaged<SimulationSystemGroup>();
            TransformSystemGroup tsg = world.GetOrCreateSystemManaged<TransformSystemGroup>();
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<ParentSystem>());
            tsg.AddSystemToUpdateList(world.GetOrCreateSystem<LocalToWorldSystem>());

            SystemHandle moveHandle = world.GetOrCreateSystem<MovementSystem>();
            world.Unmanaged.GetUnsafeSystemRef<MovementSystem>(moveHandle).DeltaTime = 0.5f;
            sim.AddSystemToUpdateList(moveHandle);

            SystemHandle tagHandle = world.GetOrCreateSystem<TagFarUnitsSystem>();
            world.Unmanaged.GetUnsafeSystemRef<TagFarUnitsSystem>(tagHandle).MaxX = 5f;
            sim.AddSystemToUpdateList(tagHandle);

            EntityArchetype unitArch = em.CreateArchetype(
                ComponentType.ReadWrite<Position>(),
                ComponentType.ReadWrite<Velocity>(),
                ComponentType.ReadWrite<Frozen>(),
                ComponentType.ReadWrite<Waypoint>());

            using var units = new NativeArray<Entity>(4, Allocator.Temp);
            em.CreateEntity(unitArch, units);
            for (int i = 0; i < units.Length; i++)
            {
                em.SetComponentData(units[i], new Position { Value = new float3(i * 2f, 0f, 0f) });
                em.SetComponentData(units[i], new Velocity { Value = new float3(2f, 0f, 0f) });
                em.SetComponentEnabled<Frozen>(units[i], i == 0);
                em.AddSharedComponent(units[i], new Team { Id = i % 2 });
                DynamicBuffer<Waypoint> buf = em.GetBuffer<Waypoint>(units[i]);
                buf.Add(new Waypoint { Value = new float3(10f, 0f, 0f) });
            }

            Entity root = em.CreateEntity(
                ComponentType.ReadWrite<LocalTransform>(),
                ComponentType.ReadWrite<LocalToWorld>());
            em.SetComponentData(root, LocalTransform.FromPosition(10f, 0f, 0f));
            Entity child = TransformAndBlobExample.CreateChild(em, root, new float3(0f, 3f, 0f));

            using BlobAssetReference<MovementStats> stats = TransformAndBlobExample.BuildStats(2f, new[] { 1f, 1.5f });
            Assert.That(stats.Value.SpeedScale, Is.EqualTo(2f));
            Assert.That(stats.Value.Multipliers[1], Is.EqualTo(1.5f));

            world.Update();
            em.CompleteAllTrackedJobs();

            Assert.That(em.GetComponentData<Position>(units[0]).Value.x, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(em.GetComponentData<Position>(units[1]).Value.x, Is.EqualTo(3f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(child).Position.x, Is.EqualTo(10f).Within(1e-4f));
            Assert.That(em.GetComponentData<LocalToWorld>(child).Position.y, Is.EqualTo(3f).Within(1e-4f));

            world.Update();
            em.CompleteAllTrackedJobs();
            Assert.That(em.HasComponent<LifetimeCleanup>(units[3]), Is.True);

            var chunkJob = new MoveUnitsChunkJob
            {
                PositionHandle = em.GetComponentTypeHandle<Position>(false),
                VelocityHandle = em.GetComponentTypeHandle<Velocity>(true),
                DeltaTime = 1f
            };
            EntityQuery movingQuery = em.CreateEntityQuery(
                ComponentType.ReadWrite<Position>(),
                ComponentType.ReadOnly<Velocity>());
            chunkJob.Run(movingQuery);

            for (int w = 0; w < 20; w++)
            {
                world.Update();
                em.CompleteAllTrackedJobs();
            }

            world.Unmanaged.GetUnsafeSystemRef<TagFarUnitsSystem>(tagHandle).MaxX = 100000f;
            sim.RemoveSystemFromUpdateList(tagHandle);
            for (int w = 0; w < 10; w++)
            {
                world.Update();
                em.CompleteAllTrackedJobs();
            }

            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++)
            {
                world.Update();
                em.CompleteAllTrackedJobs();
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated != 0) Assert.Fail($"Expected 0 allocated bytes, got {allocated}.");
        }
    }
    #endregion
}
