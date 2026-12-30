using Frent.Native;
using NUnit.Framework;

namespace Frent.Native.Tests;

[NonParallelizable]
public unsafe class SharedRejectedValueTests
{
    private struct Payload { public int Value; }
    private struct SharedRecord : ISharedComponentData { public int Value; }
    private struct Seed { }
    private struct Zero<T> { }
    private struct One<T> { }

    private static ComponentType[] FullTypes()
    {
        var result = new ComponentType[128];
        result[0] = ComponentType<Payload>.Value;
        for (int i = 0; i < 127; i++)
        {
            Type type = typeof(Seed);
            for (int bit = 0; bit < 7; bit++)
                type = ((i & (1 << bit)) == 0 ? typeof(Zero<>) : typeof(One<>)).MakeGenericType(type);
            result[i + 1] = ComponentType.FromType(type);
            Assert.That(result[i + 1].IsTag, Is.True);
        }
        Assert.That(result.Select(t => t.TypeIndex).Distinct().Count(), Is.EqualTo(128));
        return result;
    }

    private static Entity Create(NativeWorld world, ComponentType[] types, out Archetype archetype)
    {
        archetype = world.GetOrCreateArchetype(types);
        Entity entity = world.CreateEntity(archetype);
        world.SetComponent(entity, new Payload { Value = 0x13579 });
        return entity;
    }

    private static void Rejected(Action add)
    {
        var error = Assert.Throws<InvalidOperationException>(() => add());
        Assert.That(error!.Message, Is.EqualTo("Too many component types for one archetype."));
    }

    private static void Unchanged(NativeWorld world, Entity entity, Archetype original, ComponentType[] types)
    {
        Assert.That(world.Exists(entity), Is.True);
        Assert.That(world.GetArchetype(entity), Is.EqualTo(original));
        Assert.That(world.GetComponent<Payload>(entity).Value, Is.EqualTo(0x13579));
        Assert.That(world.HasSharedComponent<SharedRecord>(entity), Is.False);
        foreach (var type in types) Assert.That(world.HasComponent(entity, type), Is.True);
    }

    [Test]
    public void RejectedDirectSharedAddsDoNotRetainUnownedValues()
    {
        var types = FullTypes();
        ComponentType sharedType = SharedComponentType<SharedRecord>.Value;
        long initialBytes = NativeAllocator.DefaultLiveBytes, initialBlocks = NativeAllocator.DefaultLiveBlocks;
        int orphaned = 0, count = 0;
        long growth = 0;
        bool store = false;
        using (var world = NativeWorld.Create(8))
        {
            Entity entity = Create(world, types, out Archetype original);
            Assert.That(original.ComponentCount, Is.EqualTo(128));
            Assert.That(world.EntityCount, Is.EqualTo(1));
            Assert.That(world.ArchetypeCount, Is.EqualTo(2));
            Assert.That(world.GetSharedValueCount<SharedRecord>(), Is.EqualTo(1));
            long before = NativeAllocator.DefaultLiveBytes;

            Rejected(() => world.AddSharedComponent<SharedRecord>(entity));
            for (int i = 1; i <= 32; i++)
            {
                var value = new SharedRecord { Value = (i % 2 == 0 ? 1 : -1) * (10_000 + i) };
                Assert.That(world.GetSharedValueIndex(value), Is.EqualTo(-1));
                Rejected(() => world.AddSharedComponent(entity, value));
                Unchanged(world, entity, original, types);
                Assert.That(world.EntityCount, Is.EqualTo(1));
                Assert.That(world.ArchetypeCount, Is.EqualTo(2));
                if (world.GetSharedValueIndex(value) >= 0) orphaned++;
            }
            Rejected(() => world.AddSharedComponent(entity, default(SharedRecord)));
            count = world.GetSharedValueCount<SharedRecord>();
            growth = NativeAllocator.DefaultLiveBytes - before;
            store = SharedOps.TryGetStore(world._data, sharedType.TypeIndex) != null;
        }
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(initialBytes));
        Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(initialBlocks));
        TestContext.WriteLine($"rejected=32; orphaned={orphaned}; sharedCount={count}; nativeGrowth={growth}B; storeCreated={store}");
        Assert.Multiple(() =>
        {
            Assert.That(orphaned, Is.Zero, "no entity and no pin must leave no shared value");
            Assert.That(count, Is.EqualTo(1), "only the default value");
            Assert.That(growth, Is.Zero, "deterministic capacity rejection creates no shared store");
            Assert.That(store, Is.False);
        });
    }

    [Test]
    public void ValidBoundaryAndFullExistingSharedTypeRemainSupported()
    {
        var types = FullTypes()[..127];
        long initial = NativeAllocator.DefaultLiveBytes, blocks = NativeAllocator.DefaultLiveBlocks;
        using (var world = NativeWorld.Create(8))
        {
            Entity entity = Create(world, types, out Archetype original);
            var first = new SharedRecord { Value = 201 };
            var second = new SharedRecord { Value = -202 };
            world.AddSharedComponent(entity, first);
            Assert.That(world.GetArchetype(entity).ComponentCount, Is.EqualTo(128));
            Assert.That(world.GetSharedComponent<SharedRecord>(entity).Value, Is.EqualTo(201));
            world.AddSharedComponent(entity, second);
            Assert.That(world.GetArchetype(entity).ComponentCount, Is.EqualTo(128));
            Assert.That(world.GetSharedComponent<SharedRecord>(entity).Value, Is.EqualTo(-202));
            Assert.That(world.GetSharedValueIndex(first), Is.EqualTo(-1));
            Assert.That(world.GetSharedValueCount<SharedRecord>(), Is.EqualTo(2));
            world.AddSharedComponent<SharedRecord>(entity);
            Assert.That(world.GetSharedComponent<SharedRecord>(entity).Value, Is.EqualTo(-202));
            world.AddSharedComponent(entity, default(SharedRecord));
            Assert.That(world.GetSharedComponent<SharedRecord>(entity).Value, Is.Zero);
            Assert.That(world.GetSharedValueIndex(second), Is.EqualTo(-1));
            Assert.That(world.GetSharedValueCount<SharedRecord>(), Is.EqualTo(1));
            world.RemoveSharedComponent<SharedRecord>(entity);
            Unchanged(world, entity, original, types);
        }
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(initial));
        Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));
    }

    [Test]
    public void RejectedAddPreservesPinnedAndAttachedSharedValues()
    {
        var types = FullTypes();
        long initial = NativeAllocator.DefaultLiveBytes, blocks = NativeAllocator.DefaultLiveBlocks;
        using (var world = NativeWorld.Create(8))
        {
            Entity full = Create(world, types, out Archetype original);
            var pinned = new SharedRecord { Value = 77 };
            int index = world.InternSharedValue(pinned);
            Rejected(() => world.AddSharedComponent(full, pinned));
            Unchanged(world, full, original, types);
            Assert.That(world.GetSharedValueIndex(pinned), Is.EqualTo(index));
            Assert.That(world.ReleaseSharedValue(pinned), Is.True);
            Assert.That(world.GetSharedValueCount<SharedRecord>(), Is.EqualTo(1));

            Entity owner = world.CreateEntity();
            var owned = new SharedRecord { Value = 88 };
            world.AddSharedComponent(owner, owned);
            int ownedIndex = world.GetSharedComponentIndex<SharedRecord>(owner);
            Rejected(() => world.AddSharedComponent(full, owned));
            Unchanged(world, full, original, types);
            Assert.That(world.GetSharedComponent<SharedRecord>(owner).Value, Is.EqualTo(88));
            Assert.That(world.GetSharedValueIndex(owned), Is.EqualTo(ownedIndex));
            world.RemoveSharedComponent<SharedRecord>(owner);
            Assert.That(world.GetSharedValueIndex(owned), Is.EqualTo(-1));
            Assert.That(world.GetSharedValueCount<SharedRecord>(), Is.EqualTo(1));
        }
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(initial));
        Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));
    }

    [Test]
    public void BulkRejectedSharedAddStillReleasesItsUnownedValue()
    {
        var types = FullTypes();
        long initial = NativeAllocator.DefaultLiveBytes, blocks = NativeAllocator.DefaultLiveBlocks;
        using (var world = NativeWorld.Create(8))
        {
            Entity entity = Create(world, types, out Archetype original);
            var query = world.Query().With<Payload>().Build();
            Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
            var value = new SharedRecord { Value = 1234 };
            Rejected(() => world.AddSharedComponent(query, value));
            Unchanged(world, entity, original, types);
            Assert.That(world.GetSharedValueIndex(value), Is.EqualTo(-1));
            Assert.That(world.GetSharedValueCount<SharedRecord>(), Is.EqualTo(1));
        }
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(initial));
        Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));
    }
}
