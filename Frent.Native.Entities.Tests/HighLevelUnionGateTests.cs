using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public struct HighLevelUnionGateSystem : ISystem
    {
        EntityQuery _query;

        internal static EntityQuery Build(ref SystemState state, bool reverse)
        {
            using var builder = new EntityQueryBuilder(Allocator.Temp);
            return state.GetEntityQuery(reverse
                ? builder.WithAll<GateHitPoints, GateSecond>().AddAdditionalQuery().WithAll<GateHitPoints, GateFirst>()
                : builder.WithAll<GateHitPoints, GateFirst>().AddAdditionalQuery().WithAll<GateHitPoints, GateSecond>());
        }

        public void OnCreate(ref SystemState state)
        {
            bool reverse = state.GetEntityQuery(ComponentType.ReadOnly<GateSetup>()).GetSingleton<GateSetup>().Reverse;
            _query = Build(ref state, reverse);
            state.RequireForUpdate(_query);
        }

        public void OnUpdate(ref SystemState state)
        {
            using var actors = _query.ToEntityArray(Allocator.Temp);
            foreach (Entity actor in actors)
            {
                GateHitPoints hp = state.EntityManager.GetComponentData<GateHitPoints>(actor);
                hp.Value--;
                state.EntityManager.SetComponentData(actor, hp);
            }
        }
    }

    public class HighLevelUnionGateTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void FinalClauseOnlyStillRunsThroughHighLevelBuilder(bool reverse)
        {
            using var world = new World("high_level_final_clause_gate");
            EntityManager em = world.EntityManager;
            em.CreateSingleton(new GateSetup { Reverse = reverse });
            Entity actor = em.CreateEntity(ComponentType.ReadWrite<GateHitPoints>(),
                reverse ? ComponentType.ReadWrite<GateFirst>() : ComponentType.ReadWrite<GateSecond>());
            em.SetComponentData(actor, new GateHitPoints { Value = 100 });
            SystemHandle handle = world.GetOrCreateSystem<HighLevelUnionGateSystem>();
            world.GetOrCreateSystemManaged<SimulationSystemGroup>().AddSystemToUpdateList(handle);
            using var observed = HighLevelUnionGateSystem.Build(ref world.Unmanaged.ResolveSystemStateRef(handle), reverse);
            Assert.That(observed.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(observed.IsEmpty, Is.False);
            using var rows = observed.ToEntityArray(Allocator.Temp);
            Assert.That(rows.ToArray(), Is.EqualTo(new[] { actor }));
            bool should = world.Unmanaged.ResolveSystemStateRef(handle).ShouldRunSystem();
            world.Update();
            int hp = em.GetComponentData<GateHitPoints>(actor).Value;
            TestContext.Out.WriteLine($"reverse={reverse} query=1 IsEmpty=false gate={should} hp={hp}");
            Assert.That((should, hp), Is.EqualTo((true, 99)));
        }
    }
}

