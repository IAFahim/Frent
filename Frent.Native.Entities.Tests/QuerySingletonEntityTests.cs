using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public class QuerySingletonEntityTests
    {
        static EntityQuery Build(EntityManager em) => new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Pos, MarkerA>().AddAdditionalQuery().WithAll<Pos, MarkerB>().Build(em);

        static Entity Add(EntityManager em, int mode, float value)
        {
            Entity e = mode switch
            {
                0 => em.CreateEntity(typeof(Pos), typeof(MarkerA)),
                1 => em.CreateEntity(typeof(Pos), typeof(MarkerB)),
                _ => em.CreateEntity(typeof(Pos), typeof(MarkerA), typeof(MarkerB))
            };
            em.SetComponentData(e, new Pos { X = value, Y = -value, Z = 3 });
            return e;
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void TryReturnsOnlyMatchingEntityRegardlessOfClauseOrOverlap(int mode)
        {
            using var world = new World("singleton-entity-try");
            EntityManager em = world.EntityManager;
            Entity expected = Add(em, mode, 21);
            Entity ignored = em.CreateEntity(typeof(Pos));
            em.SetComponentData(ignored, new Pos { X = 99 });
            EntityQuery query = Build(em);
            using var selected = query.ToEntityArray(Allocator.Temp);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(selected.Length, Is.EqualTo(1));
            Assert.That(selected[0], Is.EqualTo(expected));
            Assert.That(query.TryGetSingletonEntity(out Entity actual), Is.True);
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That(em.GetComponentData<Pos>(actual).X, Is.EqualTo(21));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void GetReturnsOnlyMatchingEntityRegardlessOfClauseOrOverlap(int mode)
        {
            using var world = new World("singleton-entity-get");
            EntityManager em = world.EntityManager;
            Entity expected = Add(em, mode, 31);
            em.CreateEntity(typeof(Pos));
            EntityQuery query = Build(em);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That(query.GetSingletonEntity(), Is.EqualTo(expected));
            Assert.That(em.GetComponentData<Pos>(expected).X, Is.EqualTo(31));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void TryRejectsEmptyOrMultipleDistinctUnionMembers(int mode)
        {
            using var world = new World("singleton-entity-try-cardinality");
            EntityManager em = world.EntityManager;
            em.CreateEntity(typeof(Pos));
            if (mode == 1) { Add(em, 0, 1); Add(em, 1, 2); }
            if (mode == 2) { Add(em, 2, 1); Add(em, 1, 2); }
            if (mode == 3) { Add(em, 0, 1); Add(em, 0, 2); }
            EntityQuery query = Build(em);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(mode == 0 ? 0 : 2));
            Assert.That(query.TryGetSingletonEntity(out Entity actual), Is.False);
            Assert.That(actual, Is.EqualTo(Entity.Null));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void GetRejectsEmptyOrMultipleDistinctUnionMembers(int mode)
        {
            using var world = new World("singleton-entity-get-cardinality");
            EntityManager em = world.EntityManager;
            em.CreateEntity(typeof(Pos));
            if (mode == 1) { Add(em, 0, 1); Add(em, 1, 2); }
            if (mode == 2) { Add(em, 2, 1); Add(em, 1, 2); }
            if (mode == 3) { Add(em, 0, 1); Add(em, 0, 2); }
            EntityQuery query = Build(em);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(mode == 0 ? 0 : 2));
            Assert.Throws<InvalidOperationException>(() => query.GetSingletonEntity());
        }

        [Test]
        public void ExistingSingleClauseStillResolvesItsOnlyEntity()
        {
            using var world = new World("singleton-entity-simple");
            EntityManager em = world.EntityManager;
            Entity expected = Add(em, 0, 41);
            Add(em, 1, 42);
            EntityQuery query = new EntityQueryBuilder(Allocator.Temp).WithAll<Pos, MarkerA>().Build(em);
            Assert.That(query.TryGetSingletonEntity(out Entity actual), Is.True);
            Assert.That(actual, Is.EqualTo(expected));
            Assert.That(query.GetSingletonEntity(), Is.EqualTo(expected));
        }

        [TestCase(1)]
        [TestCase(2)]
        public void WarmUnfilteredUnionResolutionAllocatesNoManagedBytes(int mode)
        {
            using var world = new World("singleton-entity-warm");
            EntityManager em = world.EntityManager;
            Entity expected = Add(em, mode, 51);
            em.CreateEntity(typeof(Pos));
            EntityQuery query = Build(em);
            bool valid = true;
            for (int i = 0; i < 100; i++)
                valid &= query.TryGetSingletonEntity(out Entity actual) && actual == expected && query.GetSingletonEntity() == expected;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                valid &= query.TryGetSingletonEntity(out Entity measured) && measured == expected && query.GetSingletonEntity() == expected;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(valid, Is.True);
            Assert.That(allocated, Is.EqualTo(0L));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThreeClausesDeduplicateOrRejectLaterDistinctMember(bool conflict)
        {
            using var world = new World("singleton-entity-three-clauses");
            EntityManager em = world.EntityManager;
            Entity expected = em.CreateEntity(typeof(Pos), typeof(MarkerA), typeof(MarkerB), typeof(Health));
            em.SetComponentData(expected, new Pos { X = 61 });
            if (conflict)
            {
                Entity other = em.CreateEntity(typeof(Pos), typeof(Health));
                em.SetComponentData(other, new Pos { X = 62 });
            }
            var query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos, MarkerA>().AddAdditionalQuery()
                .WithAll<Pos, MarkerB>().AddAdditionalQuery()
                .WithAll<Pos, Health>().Build(em);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(conflict ? 2 : 1));
            if (conflict)
            {
                Assert.That(query.TryGetSingletonEntity(out Entity actual), Is.False);
                Assert.That(actual, Is.EqualTo(Entity.Null));
                Assert.Throws<InvalidOperationException>(() => query.GetSingletonEntity());
            }
            else
            {
                Assert.That(query.TryGetSingletonEntity(out Entity actual), Is.True);
                Assert.That(actual, Is.EqualTo(expected));
                Assert.That(query.GetSingletonEntity(), Is.EqualTo(expected));
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void NormalEnabledStateDeterminesUnionCardinality(int mode)
        {
            using var world = new World("singleton-entity-enabled-rows");
            EntityManager em = world.EntityManager;
            Entity first = em.CreateEntity(typeof(Pos), typeof(MarkerA), typeof(ActiveFlag));
            Entity second = em.CreateEntity(typeof(Pos), typeof(MarkerB), typeof(ActiveFlag));
            Entity both = em.CreateEntity(typeof(Pos), typeof(MarkerA), typeof(MarkerB), typeof(ActiveFlag));
            em.SetComponentEnabled<ActiveFlag>(first, mode == 3);
            em.SetComponentEnabled<ActiveFlag>(second, mode == 1 || mode == 3);
            em.SetComponentEnabled<ActiveFlag>(both, mode == 2);
            EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos, MarkerA, ActiveFlag>().AddAdditionalQuery()
                .WithAll<Pos, MarkerB, ActiveFlag>().Build(em);
            int count = mode == 0 ? 0 : mode == 3 ? 2 : 1;
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(count));
            using var entities = query.ToEntityArray(Allocator.Temp);
            Assert.That(entities.Length, Is.EqualTo(count));
            if (count == 1)
            {
                Entity expected = mode == 1 ? second : both;
                Assert.That(entities[0], Is.EqualTo(expected));
                Assert.That(query.TryGetSingletonEntity(out Entity actual), Is.True);
                Assert.That(actual, Is.EqualTo(expected));
                Assert.That(query.GetSingletonEntity(), Is.EqualTo(expected));
            }
            else
            {
                Assert.That(query.TryGetSingletonEntity(out Entity actual), Is.False);
                Assert.That(actual, Is.EqualTo(Entity.Null));
                Assert.Throws<InvalidOperationException>(() => query.GetSingletonEntity());
            }
        }
    }
}
