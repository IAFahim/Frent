using System;
using NUnit.Framework;
using Unity.Entities;

namespace UnityCompatTests
{
    public class SystemHandleWorldTests
    {
        public struct Marker : IComponentData
        {
            public int Value;
        }

        public struct OwnerSystem : ISystem
        {
            public int Updates;
            public void OnCreate(ref SystemState state)
                => state.EntityManager.AddComponentData(state.SystemHandle, new Marker { Value = 42 });
            public void OnUpdate(ref SystemState state)
            {
                Updates++;
                state.EntityManager.SetComponentData(state.SystemHandle, new Marker { Value = 42 + Updates });
            }
        }

        [Test]
        public void ForeignSystemHandleCannotUpdateSameIndexInAnotherLiveWorld()
        {
            using var left = new World("left");
            using var right = new World("right");
            SystemHandle a = left.CreateSystem<OwnerSystem>();
            SystemHandle b = right.CreateSystem<OwnerSystem>();
            Assert.That(a.Index, Is.EqualTo(b.Index));
            Assert.That(a, Is.Not.EqualTo(b));
            Assert.That(left.Unmanaged.IsSystemValid(a), Is.True);
            Assert.That(right.Unmanaged.IsSystemValid(b), Is.True);
            Assert.That(right.Unmanaged.IsSystemValid(a), Is.False);

            a.Update(right.Unmanaged);
            right.Unmanaged.UpdateSystem(a);
            Assert.That(right.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(b).Updates, Is.Zero);
            Assert.That(right.EntityManager.GetComponentData<Marker>(b).Value, Is.EqualTo(42));
            Assert.That(left.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(a).Updates, Is.Zero);

            b.Update(right.Unmanaged);
            Assert.That(right.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(b).Updates, Is.EqualTo(1));
            Assert.That(right.EntityManager.GetComponentData<Marker>(b).Value, Is.EqualTo(43));
        }

        [Test]
        public void ForeignHandleCannotResolveOrMutateLocalSystemOrItsEntity()
        {
            using var left = new World("left");
            using var right = new World("right");
            SystemHandle a = left.CreateSystem<OwnerSystem>();
            SystemHandle b = right.CreateSystem<OwnerSystem>();
            Assert.That(a.Index, Is.EqualTo(b.Index));
            Assert.That(right.Unmanaged.IsSystemValid(a), Is.False);
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => right.Unmanaged.ResolveSystemStateRef(a).Enabled = false);
                Assert.That(right.Unmanaged.ResolveSystemStateRef(b).Enabled, Is.True);
                Assert.Throws<ArgumentException>(() => right.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(a).Updates = 99);
                Assert.That(right.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(b).Updates, Is.Zero);
                Assert.Throws<ArgumentException>(() => right.EntityManager.SetComponentData(a, new Marker { Value = 99 }));
                Assert.That(right.EntityManager.GetComponentData<Marker>(b).Value, Is.EqualTo(42));
                Assert.That(left.EntityManager.GetComponentData<Marker>(a).Value, Is.EqualTo(42));
            });
        }

        [Test]
        public void ForeignHandleCannotAddOrRemoveLocalGroupSystem()
        {
            using var left = new World("left");
            using var right = new World("right");
            SystemHandle a = left.CreateSystem<OwnerSystem>();
            SystemHandle b = right.CreateSystem<OwnerSystem>();
            var group = right.GetOrCreateSystemManaged<SimulationSystemGroup>();
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => group.AddSystemToUpdateList(a));
                right.Update();
                Assert.That(right.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(b).Updates, Is.Zero);
                group.AddSystemToUpdateList(b);
                right.Update();
                Assert.That(right.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(b).Updates, Is.EqualTo(1));
                Assert.Throws<ArgumentException>(() => group.RemoveSystemFromUpdateList(a));
                right.Update();
                Assert.That(right.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(b).Updates, Is.EqualTo(2));
                group.RemoveSystemFromUpdateList(b);
                right.Update();
                Assert.That(right.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(b).Updates, Is.EqualTo(2));
            });
        }

        [Test]
        public void ClosedOwnerHandleCannotUpdateOrResolveReplacementWorld()
        {
            SystemHandle stale;
            using (var old = new World("closed")) stale = old.CreateSystem<OwnerSystem>();
            using var live = new World("live");
            SystemHandle handle = live.CreateSystem<OwnerSystem>();
            Assert.That(stale.Index, Is.EqualTo(handle.Index));
            Assert.That(live.Unmanaged.IsSystemValid(stale), Is.False);
            stale.Update(live.Unmanaged);
            Assert.Multiple(() =>
            {
                Assert.That(live.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(handle).Updates, Is.Zero);
                Assert.Throws<ArgumentException>(() => { _ = live.Unmanaged.ResolveSystemStateRef(stale).Enabled; });
                Assert.Throws<ArgumentException>(() => { _ = live.EntityManager.GetComponentData<Marker>(stale); });
            });
        }

        [Test]
        public void OwnerOnCreateAndNormalHandleOperationsRemainValid()
        {
            using var world = new World("owner");
            SystemHandle first = world.GetOrCreateSystem<OwnerSystem>();
            Assert.That(world.GetOrCreateSystem<OwnerSystem>(), Is.EqualTo(first));
            SystemHandle second = world.CreateSystem<OwnerSystem>();
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(world.Unmanaged.IsSystemValid(first), Is.True);
            Assert.That(world.Unmanaged.IsSystemValid(second), Is.True);
            Assert.That(world.EntityManager.GetComponentData<Marker>(first).Value, Is.EqualTo(42));
            Assert.That(world.EntityManager.GetComponentData<Marker>(second).Value, Is.EqualTo(42));
            first.Update(world.Unmanaged);
            Assert.That(world.EntityManager.GetComponentData<Marker>(first).Value, Is.EqualTo(43));
            Assert.That(world.EntityManager.GetComponentData<Marker>(second).Value, Is.EqualTo(42));
            SystemHandle.Null.Update(world.Unmanaged);
            Assert.That(world.Unmanaged.IsSystemValid(SystemHandle.Null), Is.False);
            Assert.Throws<ArgumentOutOfRangeException>(() => { _ = world.Unmanaged.ResolveSystemStateRef(SystemHandle.Null).Enabled; });
            Assert.That(world.Unmanaged.GetUnsafeSystemRef<OwnerSystem>(first).Updates, Is.EqualTo(1));
        }
    }
}
