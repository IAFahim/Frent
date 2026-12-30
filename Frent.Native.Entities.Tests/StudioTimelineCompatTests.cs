using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using UComponentType = global::Unity.Entities.ComponentType;

namespace Frent.Native.Entities.Tests;

[TestFixture]
[NonParallelizable]
public unsafe class StudioTimelineCompatTests
{
    public struct Buffer : global::Unity.Entities.IBufferElementData { public int Value; }
    public struct Data : global::Unity.Entities.IComponentData { public int Value; }
    public struct Tag : global::Unity.Entities.IComponentData { }
    public struct TagB : global::Unity.Entities.IComponentData { }
    public struct Shared : global::Unity.Entities.ISharedComponentData { public int Value; }
    public struct CounterSystem : Unity.Entities.ISystem
    {
        public int Created;
        public int Updated;
        public void OnCreate(ref SystemState state) => Created++;
        public void OnUpdate(ref SystemState state) => Updated++;
    }

    [DisableAutoCreation]
    public struct ManagedReferenceSystem : global::Unity.Entities.ISystem { public object? Reference; }

    [Test]
    public void RuntimeTypeCreatesDistinctSystemsAndRejectsInvalidTypes()
    {
        using var world = new World("runtime-type");
        var a = world.CreateSystem(typeof(CounterSystem));
        var b = world.CreateSystem(typeof(CounterSystem));
        Assert.That(a, Is.Not.EqualTo(b));
        Assert.That(world.GetExistingSystem<CounterSystem>(), Is.EqualTo(a));
        Assert.That(world.GetOrCreateSystem<CounterSystem>(), Is.EqualTo(a));
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<CounterSystem>(a).Created, Is.EqualTo(1));
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<CounterSystem>(b).Created, Is.EqualTo(1));
        a.Update(world.Unmanaged);
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<CounterSystem>(a).Updated, Is.EqualTo(1));
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<CounterSystem>(b).Updated, Is.Zero);
        Assert.Throws<ArgumentNullException>(() => world.CreateSystem(null!));
        Assert.Throws<ArgumentException>(() => world.CreateSystem(typeof(string)));
        Assert.Throws<ArgumentException>(() => world.CreateSystem(typeof(ManagedReferenceSystem)));
        Assert.Throws<ArgumentException>(() => world.CreateSystem(typeof(Data)));
        world.Dispose();
        Assert.Throws<ObjectDisposedException>(() => world.CreateSystem(typeof(CounterSystem)));
    }

    [Test]
    public void BufferTypeIndexUsesActualRegistry()
    {
        Assert.That(((TypeIndex)UComponentType.ReadWrite<Buffer>().TypeIndex).IsBuffer, Is.True);
        Assert.That(TypeManager.GetTypeIndex<Buffer>().IsBuffer, Is.True);
        Assert.That(((TypeIndex)UComponentType.ReadOnly<Buffer>().TypeIndex).IsBuffer, Is.True);
        Assert.That(((TypeIndex)UComponentType.ReadWrite<Data>().TypeIndex).IsBuffer, Is.False);
        Assert.That(((TypeIndex)UComponentType.ReadWrite<Tag>().TypeIndex).IsBuffer, Is.False);
        Assert.That(((TypeIndex)UComponentType.ReadWrite<Shared>().TypeIndex).IsBuffer, Is.False);
        Assert.That(TypeIndex.Null.IsBuffer, Is.False);
    }

    public struct DynamicOnlyBuffer : global::Unity.Entities.IBufferElementData { public int Value; }
    public struct GenericOnlyData : global::Unity.Entities.IComponentData { public long Value; }

    [Test]
    public void TypeInfoHydratesFromNativeRegistryOnFirstLookup()
    {
        var component = UComponentType.ReadWrite(typeof(DynamicOnlyBuffer));
        TypeIndex index = component.TypeIndex;
        var info = TypeManager.GetTypeInfo(index);
        Assert.That(info.Category, Is.EqualTo(TypeCategory.BufferData));
        Assert.That(info.ElementSize, Is.EqualTo(sizeof(int)));
        Assert.That(info.BufferCapacity, Is.EqualTo(component.Native.BufferInlineCapacity));
        Assert.That(TypeManager.GetType(index), Is.EqualTo(typeof(DynamicOnlyBuffer)));
        Assert.That(TypeManager.GetTypeIndexFromStableTypeHash(info.StableTypeHash), Is.EqualTo(index));
        Assert.That(UComponentType.ReadOnly(index).TypeIndex, Is.EqualTo(component.TypeIndex));
        Assert.That(UComponentType.ReadOnly(index).IsReadOnly, Is.True);
        Assert.That(UComponentType.FromTypeIndex(index).Native, Is.EqualTo(component.Native));
        var dataIndex = (TypeIndex)UComponentType.ReadWrite<GenericOnlyData>().TypeIndex;
        Assert.That(TypeManager.GetType(dataIndex), Is.EqualTo(typeof(GenericOnlyData)));
        Assert.That(TypeManager.GetTypeInfo(dataIndex).ElementSize, Is.EqualTo(sizeof(long)));
        Assert.That(TypeManager.GetType(TypeIndex.Null), Is.Null);
        Assert.Throws<InvalidOperationException>(() => TypeManager.GetTypeInfo(TypeIndex.Null));
        Assert.Throws<ArgumentException>(() => UComponentType.FromTypeIndex(TypeIndex.Null));
    }

    [Test]
    public void WorldIdentityAndIndependentSystems()
    {
        using var first = new World("same-name");
        using var second = new World("same-name");
        ulong id = first.SequenceNumber;
        Assert.That(id, Is.Not.Zero);
        Assert.That(second.SequenceNumber, Is.Not.EqualTo(id));
        Assert.That(first.EntityManager.World.SequenceNumber, Is.EqualTo(id));
        var a = first.GetOrCreateSystem<CounterSystem>();
        var b = first.CreateSystem<CounterSystem>();
        var c = first.Unmanaged.CreateUnmanagedSystem<CounterSystem>();
        var foreign = second.GetOrCreateSystem<CounterSystem>();
        Assert.That(a, Is.Not.EqualTo(b));
        Assert.That(a, Is.Not.EqualTo(c));
        Assert.That(b, Is.Not.EqualTo(c));
        Assert.That(first.GetOrCreateSystem<CounterSystem>(), Is.EqualTo(a));
        Assert.That(first.GetExistingSystem<CounterSystem>(), Is.EqualTo(a));
        Assert.That(first.Unmanaged.IsSystemValid(foreign), Is.False);
        Assert.That(second.Unmanaged.IsSystemValid(a), Is.False);
        Assert.That(first.Unmanaged.IsSystemValid(a), Is.True);
        Assert.That(first.Unmanaged.IsSystemValid(b), Is.True);
        a.Update(first.Unmanaged); a.Update(first.Unmanaged); b.Update(first.Unmanaged);
        Assert.That(first.Unmanaged.GetUnsafeSystemRef<CounterSystem>(a).Created, Is.EqualTo(1));
        Assert.That(first.Unmanaged.GetUnsafeSystemRef<CounterSystem>(b).Created, Is.EqualTo(1));
        Assert.That(first.Unmanaged.GetUnsafeSystemRef<CounterSystem>(c).Created, Is.EqualTo(1));
        Assert.That(first.Unmanaged.GetUnsafeSystemRef<CounterSystem>(a).Updated, Is.EqualTo(2));
        Assert.That(first.Unmanaged.GetUnsafeSystemRef<CounterSystem>(b).Updated, Is.EqualTo(1));
        Assert.That(first.Unmanaged.GetUnsafeSystemRef<CounterSystem>(c).Updated, Is.Zero);
        first.Dispose();
        Assert.That(first.SequenceNumber, Is.EqualTo(id));
        using var third = new World("same-name");
        Assert.That(third.SequenceNumber, Is.Not.EqualTo(id));
        Assert.That(third.SequenceNumber, Is.Not.EqualTo(second.SequenceNumber));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void NoDataEntityAddPreservesExisting(bool buffer)
    {
        using var world = new World("zero-data-entity");
        var em = world.EntityManager;
        var entity = em.CreateEntity();
        if (buffer)
        {
            em.AddComponent<Buffer>(entity);
            Assert.That(em.GetBuffer<Buffer>(entity).Length, Is.Zero);
            for (int i = 0; i < 64; i++) em.GetBuffer<Buffer>(entity).Add(new Buffer { Value = i + 17 });
            em.AddComponent<Buffer>(entity);
            Assert.That(em.GetBuffer<Buffer>(entity).Length, Is.EqualTo(64));
            for (int i = 0; i < 64; i++) Assert.That(em.GetBuffer<Buffer>(entity)[i].Value, Is.EqualTo(i + 17));
        }
        else
        {
            em.AddComponent<Data>(entity);
            Assert.That(em.GetComponentData<Data>(entity).Value, Is.Zero);
            em.SetComponentData(entity, new Data { Value = 91 });
            em.AddComponent<Data>(entity);
            Assert.That(em.GetComponentData<Data>(entity).Value, Is.EqualTo(91));
        }
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void NoDataQueryAddPreservesExisting(bool multi, bool buffer)
    {
        using var world = new World("zero-data-query");
        var em = world.EntityManager;
        var existing = em.CreateEntity(typeof(Tag), typeof(TagB), typeof(Data), typeof(Buffer));
        var missing = em.CreateEntity(typeof(Tag));
        var other = em.CreateEntity(typeof(TagB));
        var outside = em.CreateEntity();
        em.SetComponentData(existing, new Data { Value = 91 });
        for (int i = 0; i < 64; i++) em.GetBuffer<Buffer>(existing).Add(new Buffer { Value = i + 17 });
        var query = multi ? new EntityQueryBuilder(Allocator.Temp).WithAll<Tag>().AddAdditionalQuery().WithAll<TagB>().Build(em) : new EntityQueryBuilder(Allocator.Temp).WithAll<Tag>().Build(em);
        if (buffer)
        {
            em.AddComponent<Buffer>(query);
            Assert.That(em.GetBuffer<Buffer>(missing).Length, Is.Zero);
            Assert.That(em.HasBuffer<Buffer>(other), Is.EqualTo(multi));
            Assert.That(em.HasBuffer<Buffer>(outside), Is.False);
            if (multi) Assert.That(em.GetBuffer<Buffer>(other).Length, Is.Zero);
            Assert.That(em.GetBuffer<Buffer>(existing).Length, Is.EqualTo(64));
            for (int i = 0; i < 64; i++) Assert.That(em.GetBuffer<Buffer>(existing)[i].Value, Is.EqualTo(i + 17));
        }
        else
        {
            em.AddComponent<Data>(query);
            Assert.That(em.GetComponentData<Data>(missing).Value, Is.Zero);
            Assert.That(em.HasComponent<Data>(other), Is.EqualTo(multi));
            Assert.That(em.HasComponent<Data>(outside), Is.False);
            if (multi) Assert.That(em.GetComponentData<Data>(other).Value, Is.Zero);
            Assert.That(em.GetComponentData<Data>(existing).Value, Is.EqualTo(91));
        }
    }

    [Test]
    public void NativeListReturnsItsActualStableUnsafeListHeader()
    {
        long blocks = UnsafeUtility.LiveBlocks, bytes = UnsafeUtility.LiveBytes;
        var list = new NativeList<int>(4, Allocator.Persistent);
        var foreign = new NativeList<int>(4, Allocator.Persistent);
        try
        {
            var header = list.GetUnsafeList(); var alias = list; var id = (IntPtr)header;
            Assert.That(id, Is.Not.EqualTo(IntPtr.Zero));
            Assert.That((IntPtr)foreign.GetUnsafeList(), Is.Not.EqualTo(id));
            Assert.That((IntPtr)alias.GetUnsafeList(), Is.EqualTo(id));
            Assert.That((IntPtr)header->Ptr, Is.EqualTo((IntPtr)list.GetUnsafePtr()));
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blocks + 4));
            list.Add(17); header->Add(29);
            Assert.That(list.Length, Is.EqualTo(2)); Assert.That(list[1], Is.EqualTo(29));
            var oldPayload = (IntPtr)list.GetUnsafePtr(); list.EnsureCapacity(128);
            Assert.That((IntPtr)list.GetUnsafeList(), Is.EqualTo(id));
            Assert.That((IntPtr)alias.GetUnsafeList(), Is.EqualTo(id));
            Assert.That((IntPtr)header->Ptr, Is.Not.EqualTo(oldPayload));
            Assert.That((IntPtr)header->Ptr, Is.EqualTo((IntPtr)list.GetUnsafePtr()));
            Assert.That(header->Length, Is.EqualTo(2)); Assert.That(header->Capacity, Is.EqualTo(list.Capacity));
            Assert.That(header->Ptr[0], Is.EqualTo(17)); Assert.That(header->Ptr[1], Is.EqualTo(29));
            Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blocks + 4));
            header->Clear(); header->SetCapacity(0);
            Assert.That(list.Capacity, Is.Zero); Assert.That(list.Length, Is.Zero);
            list.Add(41); Assert.That((IntPtr)list.GetUnsafeList(), Is.EqualTo(id));
            Assert.That(header->Length, Is.EqualTo(1)); Assert.That(header->Ptr[0], Is.EqualTo(41));
            list.AsParallelWriter().AddNoResize(53);
            Assert.That(header->Length, Is.EqualTo(2)); Assert.That(list[1], Is.EqualTo(53));
        }
        finally { foreign.Dispose(); list.Dispose(); }
        Assert.That((IntPtr)list.GetUnsafeList(), Is.EqualTo(IntPtr.Zero));
        Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(blocks)); Assert.That(UnsafeUtility.LiveBytes, Is.EqualTo(bytes));
    }

    private readonly struct Descending : IComparer<int>
    {
        public int Compare(int x, int y) => y.CompareTo(x);
    }

    [Test]
    public void NativeListSortOverloadsUseSharedHeader()
    {
        using var list = new NativeList<int>(1, Allocator.Persistent);
        foreach (var value in new[] { 5, 1, 9, -2, 1, 0 }) list.Add(value);
        var header = list.GetUnsafeList();
        list.Sort();
        Assert.That(new[] { list[0], list[1], list[2], list[3], list[4], list[5] }, Is.EqualTo(new[] { -2, 0, 1, 1, 5, 9 }));
        list.Sort(default(Descending));
        Assert.That(new[] { list[0], list[1], list[2], list[3], list[4], list[5] }, Is.EqualTo(new[] { 9, 5, 1, 1, 0, -2 }));
        Assert.That((IntPtr)list.GetUnsafeList(), Is.EqualTo((IntPtr)header));
        Assert.That(header->Length, Is.EqualTo(6));
    }

    [TestCase(0u, 0u, 0u, 0u, 0x7AA07CD3u)]
    [TestCase(1u, 0u, 0u, 0u, 0x2F333BE8u)]
    [TestCase(0u, 1u, 0u, 0u, 0x4E129DB6u)]
    [TestCase(0u, 0u, 1u, 0u, 0xF5433F90u)]
    [TestCase(0u, 0u, 0u, 1u, 0x5C0C4570u)]
    [TestCase(1u, 2u, 3u, 4u, 0xCBAEE859u)]
    [TestCase(uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue, 0x968D1181u)]
    [TestCase(0x12345678u, 0x9ABCDEF0u, 0x80000000u, 0xFFFFFFFFu, 0x3CAB02DEu)]
    [TestCase(11u, 2u, 3u, 42u, 0x4F6A2679u)]
    [TestCase(0x3B98F9B9u, 0u, 0u, 0u, 0u)]
    public void Uint4HashMatchesKnownUnityValues(uint x, uint y, uint z, uint w, uint expected)
        => Assert.That(math.hash(new uint4(x, y, z, w)), Is.EqualTo(expected));

    [Test]
    public void UintMaxPreservesFullKeyBits()
    {
        Assert.That(math.max(1u, 0u), Is.EqualTo(1u));
        Assert.That(math.max(1u, uint.MaxValue), Is.EqualTo(uint.MaxValue));
        Assert.That(math.max(0xF0000001u, 0xF0000000u), Is.EqualTo(0xF0000001u));
    }
}
