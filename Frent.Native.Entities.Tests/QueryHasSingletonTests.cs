using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public class QueryHasSingletonTests
    {
        static Entity Add(EntityManager em, int mode)
        {
            Entity e = mode switch
            {
                0 => em.CreateEntity(typeof(Pos), typeof(MarkerA)),
                1 => em.CreateEntity(typeof(Pos), typeof(MarkerB)),
                _ => em.CreateEntity(typeof(Pos), typeof(MarkerA), typeof(MarkerB))
            };
            em.SetComponentData(e, new Pos { X = mode + 1, Y = -mode, Z = 3 });
            return e;
        }

        static EntityQuery Build(EntityManager em) => new EntityQueryBuilder(Allocator.Temp)
            .WithAll<Pos, MarkerA>().AddAdditionalQuery().WithAll<Pos, MarkerB>().Build(em);

        static void Check(EntityManager em, EntityQuery query, int expected)
        {
            using var selected = query.ToEntityArray(Allocator.Temp);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(expected));
            Assert.That(selected.Length, Is.EqualTo(expected));
            foreach (Entity entity in selected)
                Assert.That(em.HasComponent<Pos>(entity), Is.True);
            Assert.That(query.HasSingleton<Pos>(), Is.EqualTo(expected == 1));
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 1)]
        [TestCase(3, 1)]
        [TestCase(4, 2)]
        [TestCase(5, 2)]
        [TestCase(6, 2)]
        public void OrdinaryUnionHasSingletonOnlyWhenItsDistinctEntityCountIsOne(int mode, int expected)
        {
            using var world = new World("has-singleton-union");
            EntityManager em = world.EntityManager;
            em.CreateEntity(typeof(Pos));
            switch (mode)
            {
                case 1: Add(em, 0); break;
                case 2: Add(em, 1); break;
                case 3: Add(em, 2); break;
                case 4: Add(em, 0); Add(em, 1); break;
                case 5: Add(em, 2); Add(em, 1); break;
                case 6: Add(em, 0); Add(em, 0); break;
            }
            Check(em, Build(em), expected);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ExistingSingleClauseHasSingletonOnlyWhenItMatchesExactlyOne(int count)
        {
            using var world = new World("has-singleton-simple");
            EntityManager em = world.EntityManager;
            Add(em, 1);
            for (int i = 0; i < count; i++) Add(em, 0);
            Check(em, new EntityQueryBuilder(Allocator.Temp).WithAll<Pos, MarkerA>().Build(em), count);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThreeClausesDeduplicateOneEntityButNotADifferentLaterMember(bool conflict)
        {
            using var world = new World("has-singleton-three-clauses");
            EntityManager em = world.EntityManager;
            em.CreateEntity(typeof(Pos), typeof(MarkerA), typeof(MarkerB), typeof(Health));
            if (conflict) em.CreateEntity(typeof(Pos), typeof(Health));
            EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos, MarkerA>().AddAdditionalQuery()
                .WithAll<Pos, MarkerB>().AddAdditionalQuery()
                .WithAll<Pos, Health>().Build(em);
            Check(em, query, conflict ? 2 : 1);
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 1)]
        [TestCase(3, 2)]
        public void OrdinaryEnabledRowsDetermineHasSingletonOfNonEnableablePos(int mode, int expected)
        {
            using var world = new World("has-singleton-enabled");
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
            Check(em, query, expected);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void WarmOrdinaryUnionHasSingletonAllocatesNoManagedBytes(int mode)
        {
            using var world = new World("has-singleton-warm");
            EntityManager em = world.EntityManager;
            if (mode == 3) { Add(em, 0); Add(em, 1); }
            else Add(em, mode);
            EntityQuery query = Build(em);
            bool expected = mode != 3;
            bool valid = true;
            for (int i = 0; i < 100; i++) valid &= query.HasSingleton<Pos>() == expected;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) valid &= query.HasSingleton<Pos>() == expected;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(valid, Is.True);
            Assert.That(allocated, Is.EqualTo(0L));
        }
    }
}
