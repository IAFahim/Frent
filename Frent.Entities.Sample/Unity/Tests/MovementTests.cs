using NUnit.Framework;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace Movement.Tests
{
    public partial struct InlineMoveSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            float dt = SystemAPI.Time.DeltaTime;
            foreach (var (transform, velocity) in
                     SystemAPI.Query<RefRW<LocalTransform>, RefRO<Velocity>>().WithNone<Frozen>())
                transform.ValueRW.Position += velocity.ValueRO.Value * dt;
        }
    }

    [InternalBufferCapacity(1)]
    public struct Sample : IBufferElementData { public int Value; }

    public partial struct Record : IJobEntity
    {
        public EntityCommandBuffer.ParallelWriter Commands;
        [ReadOnly] public ComponentLookup<Velocity> Velocities;

        void Execute(Entity entity, [ChunkIndexInQuery] int key, ref DynamicBuffer<Sample> samples)
        {
            samples.Add(new Sample { Value = samples[0].Value + (int)Velocities[entity].Value.x });
            Commands.AddComponent<Frozen>(key, entity);
        }
    }

    public partial struct RecordSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate(SystemAPI.QueryBuilder().WithAll<Velocity, Sample>().Build());
        }

        public void OnUpdate(ref SystemState state)
        {
            foreach (var (velocity, samples, entity) in
                     SystemAPI.Query<RefRO<Velocity>, DynamicBuffer<Sample>>().WithEntityAccess())
            {
                if (entity != Entity.Null)
                    samples.ElementAt(0).Value += (int)velocity.ValueRO.Value.x;
            }
            var end = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>();
            var commands = end.CreateCommandBuffer(state.WorldUnmanaged);
            state.Dependency = new Record
            {
                Commands = commands.AsParallelWriter(),
                Velocities = SystemAPI.GetComponentLookup<Velocity>(true)
            }.ScheduleParallel(state.Dependency);
        }
    }

    public class MovementTests
    {
        [Test]
        public void GeneratedJob() => CheckMovement<MoveSystem>();

        [Test]
        public void InlineQuery() => CheckMovement<InlineMoveSystem>();

        [Test]
        public void BufferGrowthAndDeferredStructuralChanges()
        {
            using var world = new World("Buffers");
            var em = world.EntityManager;
            using (var commands = new EntityCommandBuffer(Allocator.Temp))
            {
                var pending = commands.CreateEntity();
                commands.AddComponent(pending, new Velocity { Value = new float3(5, 0, 0) });
                commands.AddBuffer<Sample>(pending);
                commands.AppendToBuffer(pending, new Sample { Value = 7 });
                commands.Playback(em);
            }
#if UNITY_EDITOR
            var end = world.GetOrCreateSystemManaged<EndSimulationEntityCommandBufferSystem>();
            var system = world.CreateSystem<RecordSystem>();
            system.Update(world.Unmanaged);
            end.Update();
#else
            world.AddSystem<RecordSystem>();
            world.Update(1);
#endif
            var entity = em.CreateEntityQuery(typeof(Velocity)).GetSingletonEntity();
            Assert.That(em.HasComponent<Frozen>(entity), Is.True);
            var samples = em.GetBuffer<Sample>(entity);
            Assert.That(samples.Length, Is.EqualTo(2));
            Assert.That(samples[1].Value, Is.EqualTo(17));
        }

        private static void CheckMovement<T>() where T : unmanaged, ISystem
        {
            using var world = new World("Movement");
#if UNITY_EDITOR
            var system = world.CreateSystem<T>();
            void Tick(float dt)
            {
                world.SetTime(new TimeData(world.Time.ElapsedTime + dt, dt));
                system.Update(world.Unmanaged);
            }
#else
            world.AddSystem<T>();
            void Tick(float dt) => world.Update(dt);
#endif
            var entities = world.EntityManager;
            var mover = entities.CreateEntity();
            entities.AddComponentData(mover, LocalTransform.Identity);
            entities.AddComponentData(mover, new Velocity { Value = new float3(4, 0, 0) });
            var frozen = entities.Instantiate(mover);
            entities.AddComponent<Frozen>(frozen);

            Tick(0.25f);
            Assert.That(entities.GetComponentData<LocalTransform>(mover).Position.x, Is.EqualTo(1));
            Assert.That(entities.GetComponentData<LocalTransform>(frozen).Position.x, Is.Zero);

            entities.RemoveComponent<Frozen>(frozen);
            Tick(0.5f);
            Assert.That(entities.GetComponentData<LocalTransform>(mover).Position.x, Is.EqualTo(3));
            Assert.That(entities.GetComponentData<LocalTransform>(frozen).Position.x, Is.EqualTo(2));
        }
    }
}
