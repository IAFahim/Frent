using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public class EnableableAndAbsentTests
    {
        [Test]
        public void WithNone_MatchesDisabled_WhileWithAbsent_IsStructuralOnly()
        {
            using var world = new World("absent");
            EntityManager em = world.EntityManager;
            Entity enabled = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<ActiveFlag>());
            Entity disabled = em.CreateEntity(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<ActiveFlag>());
            em.SetComponentEnabled<ActiveFlag>(disabled, false);
            Entity absent = em.CreateEntity(ComponentType.ReadWrite<Pos>());

            EntityQuery qNone = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos>()
                .WithNone<ActiveFlag>()
                .Build(em);
            Assert.That(qNone.CalculateEntityCount(), Is.EqualTo(2));

            EntityQuery qAbsent = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos>()
                .WithAbsent<ActiveFlag>()
                .Build(em);
            Assert.That(qAbsent.CalculateEntityCount(), Is.EqualTo(1));

            EntityQuery qIgnore = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos, ActiveFlag>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState)
                .Build(em);
            Assert.That(qIgnore.CalculateEntityCount(), Is.EqualTo(2));

            EntityQuery qDisabled = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos>()
                .WithDisabled<ActiveFlag>()
                .Build(em);
            Assert.That(qDisabled.CalculateEntityCount(), Is.EqualTo(1));

            EntityQuery qPresent = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos>()
                .WithPresent<ActiveFlag>()
                .Build(em);
            Assert.That(qPresent.CalculateEntityCount(), Is.EqualTo(2));

            Assert.That(em.IsComponentEnabled<ActiveFlag>(enabled), Is.True);
            Assert.That(em.IsComponentEnabled<ActiveFlag>(disabled), Is.False);
            Assert.That(em.HasComponent<ActiveFlag>(absent), Is.False);
        }
    }
}
