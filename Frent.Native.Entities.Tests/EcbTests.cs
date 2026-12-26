using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace UnityCompatTests
{
    public struct ParallelEcbJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<Entity> Targets;
        public EntityCommandBuffer.ParallelWriter Ecb;

        public void Execute(int index)
        {
            Ecb.AddComponent(index, Targets[index], new Acc { Value = index * 2f });
        }
    }

    public struct ParallelCreateEcbJob : IJobParallelFor
    {
        public EntityCommandBuffer.ParallelWriter Ecb;

        public void Execute(int index)
        {
            Entity e = Ecb.CreateEntity(index);
            Ecb.AddComponent(index, e, new Score { Value = index + 1 });
        }
    }

    public struct BeginSimProducerSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            var ecbSingleton = SystemAPI.GetSingleton<BeginSimulationEntityCommandBufferSystem.Singleton>();
            EntityCommandBuffer ecb = ecbSingleton.CreateCommandBuffer(state.WorldUnmanaged);
            Entity e = ecb.CreateEntity();
            ecb.AddComponent(e, new Score { Value = 11 });
        }
    }

    public struct EndSimProducerSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            var ecbSingleton = SystemAPI.GetSingleton<EndSimulationEntityCommandBufferSystem.Singleton>();
            EntityCommandBuffer ecb = ecbSingleton.CreateCommandBuffer(state.WorldUnmanaged);
            foreach ((RefRW<Score> s, Entity e) in SystemAPI.Query<RefRW<Score>>().WithEntityAccess())
                ecb.SetComponent(e, new Score { Value = s.ValueRO.Value + 5 });
        }
    }

    public class EcbTests
    {
        [Test]
        public void DirectAndParallelWriter_DeterministicPlayback()
        {
            using var world = new World("ecb");
            EntityManager em = world.EntityManager;
            using var direct = new EntityCommandBuffer(Allocator.Temp);
            Entity created = direct.CreateEntity();
            direct.AddComponent(created, new Pos { X = 3f, Y = 4f, Z = 5f });
            direct.Playback(em);

            EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Pos>());
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(q.GetSingleton<Pos>().Y, Is.EqualTo(4f));

            const int n = 200;
            using var targets = new NativeArray<Entity>(n, Allocator.Temp);
            em.CreateEntity(em.CreateArchetype(ComponentType.ReadWrite<Pos>()), targets);

            using var parallel = new EntityCommandBuffer(Allocator.TempJob);
            var job = new ParallelEcbJob
            {
                Targets = targets,
                Ecb = parallel.AsParallelWriter()
            };
            JobHandle h = job.Schedule(n, 16);
            h.Complete();
            parallel.Playback(em);

            for (int i = 0; i < n; i++)
            {
                Assert.That(em.HasComponent<Acc>(targets[i]), Is.True);
                Assert.That(em.GetComponentData<Acc>(targets[i]).Value, Is.EqualTo(i * 2f));
            }

            using var createEcb = new EntityCommandBuffer(Allocator.TempJob);
            new ParallelCreateEcbJob { Ecb = createEcb.AsParallelWriter() }.Schedule(n, 16).Complete();
            createEcb.Playback(em);
            EntityQuery qScores = em.CreateEntityQuery(ComponentType.ReadOnly<Score>());
            Assert.That(qScores.CalculateEntityCount(), Is.EqualTo(n));
            using NativeArray<Score> scores = qScores.ToComponentDataArray<Score>(Allocator.Temp);
            long sum = 0;
            for (int i = 0; i < scores.Length; i++) sum += scores[i].Value;
            Assert.That(sum, Is.EqualTo((long)n * (n + 1) / 2));
        }

        [Test]
        public void BeginAndEndSimulationEcbSystems_PlayBackInWorldUpdate()
        {
            using var world = new World("ecb_sys");
            SimulationSystemGroup sim = world.GetOrCreateSystemManaged<SimulationSystemGroup>();
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<BeginSimProducerSystem>());
            sim.AddSystemToUpdateList(world.GetOrCreateSystem<EndSimProducerSystem>());

            world.Update();

            EntityQuery q = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<Score>());
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(0));

            world.Update();
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(q.GetSingleton<Score>().Value, Is.EqualTo(16));

            world.Update();
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(2));
        }
    }
}
