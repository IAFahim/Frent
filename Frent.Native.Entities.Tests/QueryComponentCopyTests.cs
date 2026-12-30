using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;

namespace UnityCompatTests
{
    public class QueryComponentCopyTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void CopyKeepsEntityArrayOrderAcrossChunksAndOnlyWritesMatchedRows(bool masked)
        {
            using var world = new World("query-component-copy");
            EntityManager em = world.EntityManager;
            var first = em.CreateArchetype(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Score>(), ComponentType.ReadWrite<ActiveFlag>());
            var second = em.CreateArchetype(ComponentType.ReadWrite<Pos>(), ComponentType.ReadWrite<Score>(), ComponentType.ReadWrite<ActiveFlag>(), ComponentType.ReadWrite<MarkerA>());
            using var entities = new NativeArray<Entity>(2400, Allocator.Temp);
            using var firstHalf = new NativeArray<Entity>(1200, Allocator.Temp);
            using var secondHalf = new NativeArray<Entity>(1200, Allocator.Temp);
            em.CreateEntity(first, firstHalf);
            em.CreateEntity(second, secondHalf);
            for (int i = 0; i < 1200; i++)
            {
                entities[i] = firstHalf[i];
                entities[1200 + i] = secondHalf[i];
            }
            for (int i = 0; i < entities.Length; i++)
            {
                em.SetComponentData(entities[i], new Pos { X = i, Y = -i, Z = 3 });
                em.SetComponentData(entities[i], new Score { Value = i + 7 });
                if (masked && i % 3 == 1)
                    em.SetComponentEnabled<ActiveFlag>(entities[i], false);
            }
            var untouched = em.CreateEntity(ComponentType.ReadWrite<Pos>());
            em.SetComponentData(untouched, new Pos { X = -99 });
            EntityQuery query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<Pos>().WithAll<ActiveFlag>().Build(em);
            using var selected = query.ToEntityArray(Allocator.Temp);
            using var values = query.ToComponentDataArray<Pos>(Allocator.Temp);
            Assert.That(selected.Length, Is.EqualTo(masked ? 1600 : 2400));
            Assert.That(query.CalculateChunkCount(), Is.GreaterThan(2));
            for (int i = 0; i < values.Length; i++)
            {
                Assert.That(values[i].X, Is.EqualTo(em.GetComponentData<Pos>(selected[i]).X));
                values[i] = new Pos { X = values[i].X + 10000, Y = 500 + i, Z = -3 };
            }
            var blockCount = UnsafeUtility.LiveBlocks;
            var byteCount = UnsafeUtility.LiveBytes;
            for (int i = 0; i < 256; i++)
                query.CopyFromComponentDataArray(values);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
                query.CopyFromComponentDataArray(values);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blockCount));
            Assert.That(UnsafeUtility.LiveBytes, Is.EqualTo(byteCount));
            for (int i = 0; i < values.Length; i++)
            {
                var actual = em.GetComponentData<Pos>(selected[i]);
                Assert.That(actual.X, Is.EqualTo(values[i].X));
                Assert.That(actual.Y, Is.EqualTo(values[i].Y));
                Assert.That(actual.Z, Is.EqualTo(values[i].Z));
            }
            for (int i = 0; i < entities.Length; i++)
            {
                Assert.That(em.GetComponentData<Score>(entities[i]).Value, Is.EqualTo(i + 7));
                if (masked && i % 3 == 1)
                {
                    var actual = em.GetComponentData<Pos>(entities[i]);
                    Assert.That(actual.X, Is.EqualTo(i));
                    Assert.That(actual.Y, Is.EqualTo(-i));
                    Assert.That(actual.Z, Is.EqualTo(3));
                }
            }
            Assert.That(em.GetComponentData<Pos>(untouched).X, Is.EqualTo(-99));
        }

        [Test]
        public void LengthAndTypeMismatchRejectBeforeAnyWritesAndEmptyQueryWorks()
        {
            using var world = new World("query-copy-validation");
            EntityManager em = world.EntityManager;
            Entity a = em.CreateEntity(typeof(Pos), typeof(Score));
            Entity b = em.CreateEntity(typeof(Pos), typeof(Score));
            em.SetComponentData(a, new Pos { X = 10 });
            em.SetComponentData(b, new Pos { X = 20 });
            var query = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Pos>().Build(em);
            using var shortValues = new NativeArray<Pos>(1, Allocator.Temp);
            using var longValues = new NativeArray<Pos>(3, Allocator.Temp);
            Assert.Throws<ArgumentException>(() => query.CopyFromComponentDataArray(shortValues));
            Assert.Throws<ArgumentException>(() => query.CopyFromComponentDataArray(longValues));
            var scoreQuery = new EntityQueryBuilder(Allocator.Temp).WithAll<Score>().Build(em);
            using var sameLength = new NativeArray<Pos>(2, Allocator.Temp);
            Assert.Throws<InvalidOperationException>(() => scoreQuery.CopyFromComponentDataArray(sameLength));
            Assert.That(em.GetComponentData<Pos>(a).X, Is.EqualTo(10));
            Assert.That(em.GetComponentData<Pos>(b).X, Is.EqualTo(20));
            var empty = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Pos>().WithAll<MarkerA>().Build(em);
            using var noValues = new NativeArray<Pos>(0, Allocator.Temp);
            Assert.That(empty.CalculateEntityCount(), Is.Zero);
            empty.CopyFromComponentDataArray(noValues);
            Assert.Throws<ArgumentException>(() => empty.CopyFromComponentDataArray(shortValues));
        }

        [Test]
        public void AnyClauseWithoutDataOnEveryMatchedEntityRejectsBeforeWrites()
        {
            using var world = new World("query-copy-shape");
            EntityManager em = world.EntityManager;
            var a = em.CreateEntity(typeof(Pos));
            var b = em.CreateEntity(typeof(Score));
            em.SetComponentData(a, new Pos { X = 7 });
            em.SetComponentData(b, new Score { Value = 11 });
            var query = new EntityQueryBuilder(Allocator.Temp).WithAny<Pos, Score>().Build(em);
            using var values = new NativeArray<Pos>(2, Allocator.Temp);
            Assert.Throws<InvalidOperationException>(() => query.CopyFromComponentDataArray(values));
            Assert.That(em.GetComponentData<Pos>(a).X, Is.EqualTo(7));
            Assert.That(em.GetComponentData<Score>(b).Value, Is.EqualTo(11));
        }

        [Test]
        public void MultiQueryCopyUsesTheExistingDeduplicatedEntityArrayOrder()
        {
            using var world = new World("query-copy-multi");
            EntityManager em = world.EntityManager;
            var a = em.CreateEntity(typeof(Pos), typeof(MarkerA));
            var b = em.CreateEntity(typeof(Pos), typeof(MarkerB));
            var both = em.CreateEntity(typeof(Pos), typeof(MarkerA), typeof(MarkerB));
            var unselected = em.CreateEntity(typeof(Pos));
            em.SetComponentData(a, new Pos { X = 1 });
            em.SetComponentData(b, new Pos { X = 2 });
            em.SetComponentData(both, new Pos { X = 3 });
            em.SetComponentData(unselected, new Pos { X = 4 });
            var query = new EntityQueryBuilder(Allocator.Temp)
                .WithAllRW<Pos>().WithAll<MarkerA>().AddAdditionalQuery()
                .WithAllRW<Pos>().WithAll<MarkerB>().Build(em);
            using var entities = query.ToEntityArray(Allocator.Temp);
            using var data = query.ToComponentDataArray<Pos>(Allocator.Temp);
            Assert.That(data.Length, Is.EqualTo(3));
            for (int i = 0; i < data.Length; i++)
            {
                Assert.That(data[i].X, Is.EqualTo(em.GetComponentData<Pos>(entities[i]).X));
                data[i] = new Pos { X = data[i].X + 10, Y = i };
            }
            query.CopyFromComponentDataArray(data);
            for (int i = 0; i < data.Length; i++)
            {
                var actual = em.GetComponentData<Pos>(entities[i]);
                Assert.That(actual.X, Is.EqualTo(data[i].X));
                Assert.That(actual.Y, Is.EqualTo(data[i].Y));
            }
            Assert.That(em.GetComponentData<Pos>(unselected).X, Is.EqualTo(4));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void UnsupportedFilterShapesRejectWithoutChangingDataOrVersions(int mode)
        {
            using var world = new World("query-copy-filter");
            EntityManager em = world.EntityManager;
            var a = em.CreateEntity(typeof(Pos), typeof(MarkerA));
            var b = em.CreateEntity(typeof(Pos), typeof(MarkerB));
            em.SetComponentData(a, new Pos { X = 5 });
            em.SetComponentData(b, new Pos { X = 6 });
            var posHandle = em.GetComponentTypeHandle<Pos>(true);
            uint aVersion = em.GetChunk(a).GetChangeVersion(ref posHandle);
            uint bVersion = em.GetChunk(b).GetChangeVersion(ref posHandle);
            EntityQuery query;
            if (mode == 1)
            {
                var first = new Frent.Native.QueryDesc()
                    .WithAll(Frent.Native.ComponentType<Pos>.Value)
                    .WithAll(Frent.Native.ComponentType<MarkerA>.Value);
                var second = new Frent.Native.QueryDesc()
                    .WithAll(Frent.Native.ComponentType<Pos>.Value)
                    .WithAll(Frent.Native.ComponentType<MarkerB>.Value)
                    .WithOrderVersionFilter();
                query = em.CreateEntityQuery(new[] { first, second });
            }
            else if (mode >= 2)
            {
                query = new EntityQueryBuilder(Allocator.Temp)
                    .WithAllRW<Pos>().WithAll<MarkerA>().AddAdditionalQuery()
                    .WithAllRW<Pos>().WithAll<MarkerB>().Build(em);
                if (mode == 2) query.SetOrderVersionFilter();
                else query.SetChangedVersionFilter(ComponentType.ReadWrite<Pos>());
            }
            else
            {
                query = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Pos>().Build(em);
                query.SetOrderVersionFilter();
            }
            using var input = new NativeArray<Pos>(2, Allocator.Temp);
            Assert.Throws<NotSupportedException>(() => query.CopyFromComponentDataArray(input));
            Assert.That(em.GetComponentData<Pos>(a).X, Is.EqualTo(5));
            Assert.That(em.GetComponentData<Pos>(b).X, Is.EqualTo(6));
            Assert.That(em.GetChunk(a).GetChangeVersion(ref posHandle), Is.EqualTo(aVersion));
            Assert.That(em.GetChunk(b).GetChangeVersion(ref posHandle), Is.EqualTo(bVersion));
        }

        public struct VersionObserver : ISystem
        {
            EntityQuery changed;
            public int Count;
            public void OnCreate(ref SystemState state)
            {
                changed = state.GetEntityQuery(ComponentType.ReadOnly<Pos>());
                changed.SetChangedVersionFilter(ComponentType.ReadOnly<Pos>());
            }
            public void OnUpdate(ref SystemState state) => Count = changed.CalculateEntityCount();
        }

        [Test]
        public void CopyCompletesDependenciesAndMarksOnlyItsTargetColumnAndChunks()
        {
            using var world = new World("query-copy-version");
            EntityManager em = world.EntityManager;
            var a = em.CreateEntity(typeof(Pos), typeof(Vel), typeof(MarkerA));
            var b = em.CreateEntity(typeof(Pos), typeof(Vel), typeof(MarkerB));
            em.SetComponentData(a, new Pos { X = 1 });
            em.SetComponentData(a, new Vel { X = 3 });
            em.SetComponentData(b, new Pos { X = 2 });
            var observer = world.GetOrCreateSystem<VersionObserver>();
            observer.Update(world.Unmanaged);
            observer.Update(world.Unmanaged);
            Assert.That(world.Unmanaged.GetUnsafeSystemRef<VersionObserver>(observer).Count, Is.Zero);
            var query = new EntityQueryBuilder(Allocator.Temp).WithAllRW<Pos>().WithAll<Vel, MarkerA>().Build(em);
            using var data = new NativeArray<Pos>(1, Allocator.Temp);
            data[0] = new Pos { X = 99 };
            var velHandle = em.GetComponentTypeHandle<Vel>(true);
            var posHandle = em.GetComponentTypeHandle<Pos>(true);
            uint beforeVel = em.GetChunk(a).GetChangeVersion(ref velHandle);
            uint beforeOther = em.GetChunk(b).GetChangeVersion(ref posHandle);
            var dependency = new MoveJobEntity { Dt = 2 }.ScheduleParallel(query, default);
            query.AddDependency(dependency);
            query.CopyFromComponentDataArray(data);
            Assert.That(dependency.IsCompleted, Is.True);
            Assert.That(em.GetComponentData<Pos>(a).X, Is.EqualTo(99));
            Assert.That(em.GetComponentData<Pos>(b).X, Is.EqualTo(2));
            Assert.That(em.GetChunk(a).GetChangeVersion(ref posHandle), Is.EqualTo(em.GlobalSystemVersion));
            Assert.That(em.GetChunk(a).GetChangeVersion(ref velHandle), Is.EqualTo(beforeVel));
            Assert.That(em.GetChunk(b).GetChangeVersion(ref posHandle), Is.EqualTo(beforeOther));
            observer.Update(world.Unmanaged);
            Assert.That(world.Unmanaged.GetUnsafeSystemRef<VersionObserver>(observer).Count, Is.EqualTo(1));
        }
    }
}
