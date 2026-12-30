using System;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;

namespace UnityCompatTests
{
    public class EntityQueryReceiverOwnershipTests
    {
        public struct SelectorA : IComponentData { public int Value; }
        public struct SelectorB : IComponentData { public int Value; }
        public struct MutationA : IComponentData { public int Value; }
        public struct MutationB : IComponentData { public int Value; }
        public struct Neighbor : IComponentData { public int Value; }

        private static (Entity a, Entity b) Pair(EntityManager manager, int value, bool mutations = false)
        {
            Entity a = manager.CreateEntity(ComponentType.ReadWrite<SelectorA>());
            Entity b = manager.CreateEntity(ComponentType.ReadWrite<SelectorB>());
            manager.SetComponentData(a, new SelectorA { Value = value });
            manager.SetComponentData(b, new SelectorB { Value = value + 1 });
            if (mutations)
            {
                foreach (Entity entity in new[] { a, b })
                {
                    manager.AddComponentData(entity, new MutationA { Value = value + 10 });
                    manager.AddComponentData(entity, new MutationB { Value = value + 20 });
                }
            }
            return (a, b);
        }

        private static EntityQuery Query(EntityManager manager, bool multi)
            => multi ? manager.CreateEntityQuery(
                new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<SelectorA>() } },
                new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<SelectorB>() } })
                : manager.CreateEntityQuery(ComponentType.ReadOnly<SelectorA>());

        private static void PairUnchanged(EntityManager manager, (Entity a, Entity b) pair, int value)
        {
            Assert.That(manager.Exists(pair.a), Is.True);
            Assert.That(manager.Exists(pair.b), Is.True);
            if (manager.Exists(pair.a)) Assert.That(manager.GetComponentData<SelectorA>(pair.a).Value, Is.EqualTo(value));
            if (manager.Exists(pair.b)) Assert.That(manager.GetComponentData<SelectorB>(pair.b).Value, Is.EqualTo(value + 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ForeignQueryCannotDestroySourceOrReceiverRows(bool multi)
        {
            using var source = new World("source");
            using var receiver = new World("receiver");
            var a = Pair(source.EntityManager, 11);
            var b = Pair(receiver.EntityManager, 22);
            Assert.That(a, Is.EqualTo(b));
            EntityQuery query = Query(source.EntityManager, multi);
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(multi ? 2 : 1));

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => receiver.EntityManager.DestroyEntity(query));
                PairUnchanged(source.EntityManager, a, 11);
                PairUnchanged(receiver.EntityManager, b, 22);
            });
        }

        [TestCase(false, 0)]
        [TestCase(false, 1)]
        [TestCase(false, 2)]
        [TestCase(false, 3)]
        [TestCase(false, 4)]
        [TestCase(false, 5)]
        [TestCase(true, 0)]
        [TestCase(true, 1)]
        [TestCase(true, 2)]
        [TestCase(true, 3)]
        [TestCase(true, 4)]
        [TestCase(true, 5)]
        public void ForeignQueryCannotAddOrRemoveReceiverComponents(bool multi, int operation)
        {
            using var source = new World("source");
            using var receiver = new World("receiver");
            bool remove = operation >= 3;
            var a = Pair(source.EntityManager, 11);
            var b = Pair(receiver.EntityManager, 22, mutations: remove);
            Assert.That(a, Is.EqualTo(b));
            EntityQuery query = Query(source.EntityManager, multi);
            var set = new ComponentTypeSet(ComponentType.ReadWrite<MutationA>(), ComponentType.ReadWrite<MutationB>());

            void Invoke()
            {
                switch (operation)
                {
                    case 0: receiver.EntityManager.AddComponent<MutationA>(query); break;
                    case 1: receiver.EntityManager.AddComponent(query, ComponentType.ReadWrite<MutationA>()); break;
                    case 2: receiver.EntityManager.AddComponent(query, set); break;
                    case 3: receiver.EntityManager.RemoveComponent<MutationA>(query); break;
                    case 4: receiver.EntityManager.RemoveComponent(query, ComponentType.ReadWrite<MutationA>()); break;
                    case 5: receiver.EntityManager.RemoveComponent(query, set); break;
                    default: throw new ArgumentOutOfRangeException(nameof(operation));
                }
            }

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(Invoke);
                PairUnchanged(source.EntityManager, a, 11);
                PairUnchanged(receiver.EntityManager, b, 22);
                foreach (Entity entity in new[] { a.a, a.b })
                {
                    Assert.That(source.EntityManager.HasComponent<MutationA>(entity), Is.False);
                    Assert.That(source.EntityManager.HasComponent<MutationB>(entity), Is.False);
                }
                foreach (Entity entity in new[] { b.a, b.b })
                {
                    bool hasA = receiver.EntityManager.HasComponent<MutationA>(entity);
                    bool hasB = receiver.EntityManager.HasComponent<MutationB>(entity);
                    Assert.That(hasA, Is.EqualTo(remove));
                    Assert.That(hasB, Is.EqualTo(remove));
                    if (remove && hasA) Assert.That(receiver.EntityManager.GetComponentData<MutationA>(entity).Value, Is.EqualTo(32));
                    if (remove && hasB) Assert.That(receiver.EntityManager.GetComponentData<MutationB>(entity).Value, Is.EqualTo(42));
                }
            });
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ForeignMoveQueryIsRejectedBeforeAnyDestinationClone(bool multi)
        {
            using var source = new World("source");
            using var foreign = new World("foreign");
            using var receiver = new World("receiver");
            var a = Pair(source.EntityManager, 11);
            var f = Pair(foreign.EntityManager, 101);
            Assert.That(a, Is.EqualTo(f));
            Entity neighbor = receiver.EntityManager.CreateEntity(ComponentType.ReadWrite<Neighbor>());
            receiver.EntityManager.SetComponentData(neighbor, new Neighbor { Value = 99 });
            var dstProbe = Query(receiver.EntityManager, true);
            EntityQuery query = Query(foreign.EntityManager, multi);
            NativeArray<Entity> moved = default;
            try
            {
                Assert.Multiple(() =>
                {
                    Assert.Throws<ArgumentException>(() => receiver.EntityManager.MoveEntitiesFrom(out moved, source.EntityManager, query));
                    Assert.That(moved.IsCreated, Is.False);
                    Assert.That(dstProbe.CalculateEntityCount(), Is.Zero);
                    PairUnchanged(source.EntityManager, a, 11);
                    PairUnchanged(foreign.EntityManager, f, 101);
                    Assert.That(receiver.EntityManager.GetComponentData<Neighbor>(neighbor).Value, Is.EqualTo(99));
                });
            }
            finally { if (moved.IsCreated) moved.Dispose(); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OwnerQueryMutatorsAndDestroyPreserveValidNeighbors(bool multi)
        {
            using var world = new World("owner");
            var manager = world.EntityManager;
            var pair = Pair(manager, 11);
            Entity overlap = manager.CreateEntity(ComponentType.ReadWrite<SelectorA>(), ComponentType.ReadWrite<SelectorB>());
            Entity neighbor = manager.CreateEntity(ComponentType.ReadWrite<Neighbor>());
            manager.SetComponentData(neighbor, new Neighbor { Value = 55 });
            EntityQuery query = Query(manager, multi);
            Entity[] selected = multi ? new[] { pair.a, pair.b, overlap } : new[] { pair.a, overlap };
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(selected.Length));
            var set = new ComponentTypeSet(ComponentType.ReadWrite<MutationA>(), ComponentType.ReadWrite<MutationB>());
            manager.AddComponent<MutationA>(query);
            manager.AddComponent(query, ComponentType.ReadWrite<MutationB>());
            manager.AddComponent(query, set);
            foreach (Entity entity in selected)
            {
                Assert.That(manager.HasComponent<MutationA>(entity), Is.True);
                Assert.That(manager.HasComponent<MutationB>(entity), Is.True);
            }
            manager.RemoveComponent<MutationA>(query);
            manager.RemoveComponent(query, ComponentType.ReadWrite<MutationB>());
            manager.AddComponent(query, set);
            manager.RemoveComponent(query, set);
            foreach (Entity entity in selected)
            {
                Assert.That(manager.HasComponent<MutationA>(entity), Is.False);
                Assert.That(manager.HasComponent<MutationB>(entity), Is.False);
            }
            manager.DestroyEntity(query);
            foreach (Entity entity in selected) Assert.That(manager.Exists(entity), Is.False);
            if (!multi) Assert.That(manager.Exists(pair.b), Is.True);
            Assert.That(manager.GetComponentData<Neighbor>(neighbor).Value, Is.EqualTo(55));
            Assert.That(query.CalculateEntityCount(), Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MoveWithOwnedSourceQueryTransfersOnlySelectedRows(bool multi)
        {
            using var source = new World("source");
            using var receiver = new World("receiver");
            var pair = Pair(source.EntityManager, 11);
            Entity neighbor = receiver.EntityManager.CreateEntity(ComponentType.ReadWrite<Neighbor>());
            receiver.EntityManager.SetComponentData(neighbor, new Neighbor { Value = 99 });
            EntityQuery query = Query(source.EntityManager, multi);
            receiver.EntityManager.MoveEntitiesFrom(out NativeArray<Entity> moved, source.EntityManager, query);
            try
            {
                Assert.That(moved.Length, Is.EqualTo(multi ? 2 : 1));
                bool seenA = false, seenB = false;
                foreach (Entity entity in moved)
                {
                    if (receiver.EntityManager.HasComponent<SelectorA>(entity))
                    {
                        Assert.That(receiver.EntityManager.GetComponentData<SelectorA>(entity).Value, Is.EqualTo(11));
                        seenA = true;
                    }
                    if (receiver.EntityManager.HasComponent<SelectorB>(entity))
                    {
                        Assert.That(receiver.EntityManager.GetComponentData<SelectorB>(entity).Value, Is.EqualTo(12));
                        seenB = true;
                    }
                }
                Assert.That(seenA, Is.True);
                Assert.That(seenB, Is.EqualTo(multi));
                Assert.That(source.EntityManager.Exists(pair.a), Is.False);
                Assert.That(source.EntityManager.Exists(pair.b), Is.EqualTo(!multi));
                Assert.That(receiver.EntityManager.GetComponentData<Neighbor>(neighbor).Value, Is.EqualTo(99));
            }
            finally { moved.Dispose(); }
        }
    }
}
