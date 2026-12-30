using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Entities;
using Unity.Collections;

[assembly: RegisterGenericSystemType(typeof(UnityCompatTests.RegisteredVisualSystem<int>))]
[assembly: RegisterGenericSystemType(typeof(UnityCompatTests.RegisteredVisualSystem<int>))]
[assembly: RegisterGenericSystemType(typeof(UnityCompatTests.EditorOnlyVisualSystem<int>))]
[assembly: RegisterGenericSystemType(typeof(UnityCompatTests.DisabledVisualSystem<int>))]

namespace UnityCompatTests;

[WorldSystemFilter(WorldSystemFilterFlags.Default)]
[UpdateInGroup(typeof(SimulationSystemGroup))]
public struct RegisteredVisualSystem<T> : ISystem where T : unmanaged
{
    public int Created, Updated;
    public void OnCreate(ref SystemState s) => Created++;
    public void OnUpdate(ref SystemState s) => Updated++;
}

[WorldSystemFilter(WorldSystemFilterFlags.Editor)]
public struct EditorOnlyVisualSystem<T> : ISystem where T : unmanaged { }

[DisableAutoCreation]
public struct DisabledVisualSystem<T> : ISystem where T : unmanaged { }

public struct ManagedVisualSystem<T> : ISystem where T : unmanaged { public string? Reference; }

[TestFixture]
[NonParallelizable]
public class GenericRegistrationTests
{
    public struct GeneratedOnlyBuffer : IBufferElementData { public int Value; }
    public struct GeneratedOnlyData : IComponentData { public long Value; }
    public struct UnregisteredComponent : IComponentData { public int Value; }
    public struct ManagedComponent : IComponentData { public string? Reference; }
    public struct SelectedA : IComponentData { }
    public struct SelectedB : IComponentData { }
    public struct Unselected : IComponentData { }

    [Test]
    public void InvalidRegistrationsAreRejectedBeforeDiscovery()
    {
        Assert.Throws<ArgumentException>(() => DefaultWorldInitialization.ValidateRegisteredSystemType(typeof(RegisteredVisualSystem<>)));
        Assert.Throws<ArgumentException>(() => DefaultWorldInitialization.ValidateRegisteredSystemType(typeof(ValueTuple<int>)));
        Assert.Throws<ArgumentException>(() => DefaultWorldInitialization.ValidateRegisteredSystemType(typeof(ManagedVisualSystem<int>)));
        Assert.DoesNotThrow(() => DefaultWorldInitialization.ValidateRegisteredSystemType(typeof(RegisteredVisualSystem<int>)));
    }

    [Test]
    public void ExplicitComponentRegistrationPublishesRealNativeMetadataBeforeAnyGenericLookup()
    {
        var bufferHash = TypeManager.ComputeStableTypeHash(typeof(GeneratedOnlyBuffer));
        var dataHash = TypeManager.ComputeStableTypeHash(typeof(GeneratedOnlyData));
        var unregisteredHash = TypeManager.ComputeStableTypeHash(typeof(UnregisteredComponent));
        Assert.That(TypeManager.GetTypeIndexFromStableTypeHash(bufferHash), Is.EqualTo(TypeIndex.Null));
        Assert.That(TypeManager.GetTypeIndexFromStableTypeHash(dataHash), Is.EqualTo(TypeIndex.Null));
        Assert.Throws<InvalidOperationException>(() => UnityEngine.Internal.TypeManagerV2.RegisterComponentType(typeof(GeneratedOnlyBuffer).TypeHandle));
        using (UnityEngine.Internal.TypeManagerV2.BeginRegistration(typeof(GenericRegistrationTests).TypeHandle))
        {
            using (UnityEngine.Internal.TypeManagerV2.BeginRegistration(typeof(RegisteredVisualSystem<int>).TypeHandle))
                UnityEngine.Internal.TypeManagerV2.RegisterComponentType(typeof(GeneratedOnlyData).TypeHandle);
            UnityEngine.Internal.TypeManagerV2.RegisterComponentType(typeof(GeneratedOnlyBuffer).TypeHandle);
            UnityEngine.Internal.TypeManagerV2.RegisterComponentType(typeof(GeneratedOnlyBuffer).TypeHandle);
            Assert.Throws<ArgumentException>(() => UnityEngine.Internal.TypeManagerV2.RegisterComponentType(typeof(string).TypeHandle));
            Assert.Throws<ArgumentException>(() => UnityEngine.Internal.TypeManagerV2.RegisterComponentType(typeof(ManagedComponent).TypeHandle));
        }
        Assert.Throws<InvalidOperationException>(() => UnityEngine.Internal.TypeManagerV2.RegisterComponentType(typeof(UnregisteredComponent).TypeHandle));
        Assert.That(TypeManager.GetTypeIndexFromStableTypeHash(unregisteredHash), Is.EqualTo(TypeIndex.Null));

        var bufferIndex = TypeManager.GetTypeIndexFromStableTypeHash(bufferHash);
        var dataIndex = TypeManager.GetTypeIndexFromStableTypeHash(dataHash);
        Assert.That(bufferIndex, Is.Not.EqualTo(TypeIndex.Null));
        Assert.That(dataIndex, Is.Not.EqualTo(TypeIndex.Null));
        Assert.That(bufferIndex.IsBuffer, Is.True);
        Assert.That(dataIndex.IsBuffer, Is.False);
        var info = TypeManager.GetTypeInfo(bufferIndex);
        Assert.That(info.Category, Is.EqualTo(TypeCategory.BufferData));
        Assert.That(info.ElementSize, Is.EqualTo(sizeof(int)));
        Assert.That(info.StableTypeHash, Is.EqualTo(bufferHash));
        Assert.That(TypeManager.GetType(bufferIndex), Is.EqualTo(typeof(GeneratedOnlyBuffer)));
        Assert.That(TypeManager.GetTypeInfo(dataIndex).ElementSize, Is.EqualTo(sizeof(long)));
        Assert.That(TypeManager.GetType(dataIndex), Is.EqualTo(typeof(GeneratedOnlyData)));

        using var world = new World("registered metadata");
        var entity = world.EntityManager.CreateEntity(ComponentType.FromTypeIndex(bufferIndex), ComponentType.FromTypeIndex(dataIndex));
        world.EntityManager.GetBuffer<GeneratedOnlyBuffer>(entity).Add(new GeneratedOnlyBuffer { Value = 19 });
        world.EntityManager.SetComponentData(entity, new GeneratedOnlyData { Value = 29 });
        Assert.That(world.EntityManager.GetBuffer<GeneratedOnlyBuffer>(entity, true)[0].Value, Is.EqualTo(19));
        Assert.That(world.EntityManager.GetComponentData<GeneratedOnlyData>(entity).Value, Is.EqualTo(29));
    }

    [Test]
    public void RegistrationScopesMustBeDisposedInOrder()
    {
        using var outer = UnityEngine.Internal.TypeManagerV2.BeginRegistration(typeof(GenericRegistrationTests).TypeHandle);
        using var inner = UnityEngine.Internal.TypeManagerV2.BeginRegistration(typeof(RegisteredVisualSystem<int>).TypeHandle);
        Assert.Throws<InvalidOperationException>(() => outer.Dispose());
        inner.Dispose();
        outer.Dispose();
        Assert.Throws<InvalidOperationException>(() => UnityEngine.Internal.TypeManagerV2.RegisterComponentType(typeof(UnregisteredComponent).TypeHandle));
    }

    [Test]
    public void NativeListAnyAddsUniqueTypesToExistingClause()
    {
        var types = new NativeList<ComponentType>(Allocator.Temp);
        try
        {
            // More duplicates than the native description's 16 slots, but only two unique types.
            for (var i = 0; i < 20; i++) types.Add(ComponentType.ReadOnly<SelectedA>());
            types.Add(ComponentType.ReadWrite<SelectedB>());
            VerifyUnion(ref types);
        }
        finally { types.Dispose(); }
    }

    [Test]
    public void FixedListAnyAddsUniqueTypesToExistingClause()
    {
        var types = new FixedList128Bytes<ComponentType>();
        types.Add(ComponentType.ReadOnly<SelectedA>());
        types.Add(ComponentType.ReadWrite<SelectedB>());
        types.Add(ComponentType.ReadWrite<SelectedA>());
        VerifyUnion(ref types);
    }

    private static void VerifyUnion<TList>(ref TList types) where TList : INativeList<ComponentType>
    {
        var before = new ComponentType[types.Length];
        for (var i = 0; i < before.Length; i++) before[i] = types[i];
        using var world = new World("any union");
        var em = world.EntityManager;
        var a = em.CreateEntity(typeof(SelectedA));
        var b = em.CreateEntity(typeof(SelectedB));
        var both = em.CreateEntity(typeof(SelectedA), typeof(SelectedB));
        var neither = em.CreateEntity(typeof(Unselected));
        var builder = new EntityQueryBuilder(Allocator.Temp).WithAny<SelectedA>();
        try
        {
            // Generated TL code relies on mutation of the builder, not assigning its return value.
            builder.WithAny(ref types);
            Assert.That(builder._desc.AnyCount, Is.EqualTo(2));
            using var query = builder.Build(em);
            using var rows = query.ToEntityArray(Allocator.Temp);
            CollectionAssert.AreEquivalent(new[] { a, b, both }, rows.ToArray());
            CollectionAssert.DoesNotContain(rows.ToArray(), neither);
            Assert.That(types.Length, Is.EqualTo(before.Length));
            for (var i = 0; i < before.Length; i++) Assert.That(types[i], Is.EqualTo(before[i]));
        }
        finally { builder.Dispose(); }
    }

    [Test]
    public void DynamicAnyRejectsInvalidTypeWithoutPartiallyUpdatingBuilder()
    {
        using var world = new World("invalid any");
        var em = world.EntityManager;
        var a = em.CreateEntity(typeof(SelectedA));
        em.CreateEntity(typeof(SelectedB));
        var list = new NativeList<ComponentType>(Allocator.Temp);
        try
        {
            list.Add(ComponentType.ReadOnly<SelectedB>());
            list.Add(default);
            var builder = new EntityQueryBuilder(Allocator.Temp).WithAny<SelectedA>();
            try
            {
                Assert.Throws<ArgumentException>(() => builder.WithAny(ref list));
                Assert.That(builder._desc.AnyCount, Is.EqualTo(1));
                using var query = builder.Build(em);
                using var rows = query.ToEntityArray(Allocator.Temp);
                CollectionAssert.AreEquivalent(new[] { a }, rows.ToArray());
            }
            finally { builder.Dispose(); }
        }
        finally { list.Dispose(); }
    }

    [Test]
    public void ClosedRegisteredSystemIsDiscoveredFilteredAndExecuted()
    {
        using var all = DefaultWorldInitialization.GetAllSystemTypeIndices(WorldSystemFilterFlags.Default);
        var types = new List<Type>();
        for (int i = 0; i < all.Length; i++) { var t = TypeManager.GetSystemType(all[i]); if (t != null) types.Add(t); }
        Assert.That(types.FindAll(t => t == typeof(RegisteredVisualSystem<int>)).Count, Is.EqualTo(1));
        CollectionAssert.DoesNotContain(types, typeof(RegisteredVisualSystem<>));
        CollectionAssert.DoesNotContain(types, typeof(RegisteredVisualSystem<float>));
        CollectionAssert.DoesNotContain(types, typeof(EditorOnlyVisualSystem<int>));
        CollectionAssert.DoesNotContain(types, typeof(DisabledVisualSystem<int>));
        using var editor = DefaultWorldInitialization.GetAllSystemTypeIndices(WorldSystemFilterFlags.Editor);
        var ed = new List<Type>();
        for (int i = 0; i < editor.Length; i++) { var t = TypeManager.GetSystemType(editor[i]); if (t != null) ed.Add(t); }
        CollectionAssert.Contains(ed, typeof(EditorOnlyVisualSystem<int>));
        using var world = new World("generic registration");
        var selected = types.Find(t => t == typeof(RegisteredVisualSystem<int>))!;
        DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(world, new[] { selected, selected });
        var handle = world.GetExistingSystem<RegisteredVisualSystem<int>>();
        Assert.That(world.Unmanaged.IsSystemValid(handle), Is.True);
        world.Update();
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<RegisteredVisualSystem<int>>(handle).Created, Is.EqualTo(1));
        Assert.That(world.Unmanaged.GetUnsafeSystemRef<RegisteredVisualSystem<int>>(handle).Updated, Is.EqualTo(1));
    }
}
