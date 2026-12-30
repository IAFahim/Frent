using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public class QuerySingletonValueTests
    {
        static Pos Value(float seed) => new Pos { X = seed, Y = -seed, Z = seed + 0.5f };

        static Entity Add(EntityManager em, float seed, params ComponentType[] types)
        {
            Entity entity = em.CreateEntity(types);
            em.SetComponentData(entity, Value(seed));
            return entity;
        }

        static EntityQuery Build(EntityManager em, int mode)
        {
            Add(em, -10, typeof(Pos));
            switch (mode)
            {
                case 1: Add(em, 11, typeof(Pos), typeof(MarkerA)); break;
                case 2: Add(em, 22, typeof(Pos), typeof(MarkerB)); break;
                case 3: Add(em, 33, typeof(Pos), typeof(MarkerA), typeof(MarkerB)); break;
                case 4:
                    Add(em, 11, typeof(Pos), typeof(MarkerA));
                    Add(em, 22, typeof(Pos), typeof(MarkerB));
                    break;
                case 5:
                    Add(em, 33, typeof(Pos), typeof(MarkerA), typeof(MarkerB));
                    Add(em, 22, typeof(Pos), typeof(MarkerB));
                    break;
                case 6:
                    Add(em, 11, typeof(Pos), typeof(MarkerA));
                    Add(em, 12, typeof(Pos), typeof(MarkerA));
                    break;
                case 7:
                case 8:
                    Add(em, 33, typeof(Pos), typeof(MarkerA), typeof(MarkerB), typeof(Health));
                    if (mode == 8) Add(em, 44, typeof(Pos), typeof(Health));
                    return new EntityQueryBuilder(Allocator.Temp)
                        .WithAll<Pos, MarkerA>().AddAdditionalQuery()
                        .WithAll<Pos, MarkerB>().AddAdditionalQuery()
                        .WithAll<Pos, Health>().Build(em);
                case 9:
                case 10:
                    Entity first = Add(em, 11, typeof(Pos), typeof(MarkerA), typeof(ActiveFlag));
                    Entity second = Add(em, 22, typeof(Pos), typeof(MarkerB), typeof(ActiveFlag));
                    Entity both = Add(em, 33, typeof(Pos), typeof(MarkerA), typeof(MarkerB), typeof(ActiveFlag));
                    em.SetComponentEnabled<ActiveFlag>(first, mode == 10);
                    em.SetComponentEnabled<ActiveFlag>(second, true);
                    em.SetComponentEnabled<ActiveFlag>(both, false);
                    return new EntityQueryBuilder(Allocator.Temp)
                        .WithAll<Pos, MarkerA, ActiveFlag>().AddAdditionalQuery()
                        .WithAll<Pos, MarkerB, ActiveFlag>().Build(em);
            }
            return new EntityQueryBuilder(Allocator.Temp)
                .WithAll<Pos, MarkerA>().AddAdditionalQuery().WithAll<Pos, MarkerB>().Build(em);
        }

        static EntityQuery Single(EntityManager em, int count)
        {
            Add(em, 22, typeof(Pos), typeof(MarkerB));
            for (int i = 0; i < count; i++) Add(em, 11 + i, typeof(Pos), typeof(MarkerA));
            return new EntityQueryBuilder(Allocator.Temp).WithAll<Pos, MarkerA>().Build(em);
        }

        static void Equal(Pos actual, Pos expected)
        {
            Assert.That(actual.X, Is.EqualTo(expected.X));
            Assert.That(actual.Y, Is.EqualTo(expected.Y));
            Assert.That(actual.Z, Is.EqualTo(expected.Z));
        }

        static Entity CheckUnion(EntityManager em, EntityQuery query, int count, float seed)
        {
            using var selected = query.ToEntityArray(Allocator.Temp);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(count));
            Assert.That(selected.Length, Is.EqualTo(count));
            foreach (Entity entity in selected)
                Assert.That(em.HasComponent<Pos>(entity), Is.True);
            Assert.That(query.HasSingleton<Pos>(), Is.EqualTo(count == 1));
            if (count != 1) return Entity.Null;
            Equal(em.GetComponentData<Pos>(selected[0]), Value(seed));
            return selected[0];
        }

        static void CheckGet(EntityManager em, EntityQuery query, int count, float seed)
        {
            Entity sole = CheckUnion(em, query, count, seed);
            if (count != 1)
            {
                Assert.Throws<InvalidOperationException>(() => query.GetSingleton<Pos>());
                return;
            }
            Pos copy = query.GetSingleton<Pos>();
            Equal(copy, Value(seed));
            copy.X = -999;
            Equal(em.GetComponentData<Pos>(sole), Value(seed));
        }

        static void CheckTry(EntityManager em, EntityQuery query, int count, float seed)
        {
            Entity sole = CheckUnion(em, query, count, seed);
            bool ok = query.TryGetSingleton<Pos>(out Pos copy);
            Assert.That(ok, Is.EqualTo(count == 1));
            if (!ok)
            {
                Equal(copy, default);
                return;
            }
            Equal(copy, Value(seed));
            copy.Y = -999;
            Equal(em.GetComponentData<Pos>(sole), Value(seed));
        }

        [TestCase(0, 0, 0)]
        [TestCase(1, 1, 11)]
        [TestCase(2, 1, 22)]
        [TestCase(3, 1, 33)]
        [TestCase(4, 2, 0)]
        [TestCase(5, 2, 0)]
        [TestCase(6, 2, 0)]
        [TestCase(7, 1, 33)]
        [TestCase(8, 2, 0)]
        [TestCase(9, 1, 22)]
        [TestCase(10, 2, 0)]
        public void GetReturnsTheOrdinarySingletonValueCopyForTheWholeUnion(int mode, int count, float seed)
        {
            using var world = new World("singleton-value-get-union");
            EntityManager em = world.EntityManager;
            CheckGet(em, Build(em, mode), count, seed);
        }

        [TestCase(0, 0, 0)]
        [TestCase(1, 1, 11)]
        [TestCase(2, 1, 22)]
        [TestCase(3, 1, 33)]
        [TestCase(4, 2, 0)]
        [TestCase(5, 2, 0)]
        [TestCase(6, 2, 0)]
        [TestCase(7, 1, 33)]
        [TestCase(8, 2, 0)]
        [TestCase(9, 1, 22)]
        [TestCase(10, 2, 0)]
        public void TryReturnsTheOrdinarySingletonValueCopyForTheWholeUnion(int mode, int count, float seed)
        {
            using var world = new World("singleton-value-try-union");
            EntityManager em = world.EntityManager;
            CheckTry(em, Build(em, mode), count, seed);
        }

        static bool CheckWarm(EntityQuery query, int mode)
        {
            bool ok = query.TryGetSingleton<Pos>(out Pos tried);
            if (mode == 4)
                return !ok && tried.X == 0 && tried.Y == 0 && tried.Z == 0;
            Pos expected = Value(mode == 2 ? 22 : 33);
            Pos got = query.GetSingleton<Pos>();
            return ok && tried.X == expected.X && tried.Y == expected.Y && tried.Z == expected.Z
                && got.X == expected.X && got.Y == expected.Y && got.Z == expected.Z;
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void WarmOrdinaryUnionValueCopiesAllocateNoManagedBytes(int mode)
        {
            using var world = new World("singleton-value-warm");
            EntityQuery query = Build(world.EntityManager, mode);
            bool valid = true;
            for (int i = 0; i < 100; i++) valid &= CheckWarm(query, mode);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) valid &= CheckWarm(query, mode);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(valid, Is.True);
            Assert.That(allocated, Is.EqualTo(0L));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ExistingSingleClauseGetReturnsByValueOnlyWhenUnique(int count)
        {
            using var world = new World("singleton-value-get-single");
            EntityManager em = world.EntityManager;
            CheckGet(em, Single(em, count), count, 11);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void ExistingSingleClauseTryReturnsByValueOnlyWhenUnique(int count)
        {
            using var world = new World("singleton-value-try-single");
            EntityManager em = world.EntityManager;
            CheckTry(em, Single(em, count), count, 11);
        }
    }
}
