using Frent.Collections;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Core.Events;
using Frent.Core.Memory;
using System.Runtime.CompilerServices;

namespace Frent.Updating;

// Updating strategy
// Use ComponentBufferManager class as a kind of vtable
// Individual update methods are called 

/// <summary>
/// Defines an object for creating component runners
/// </summary>
/// <remarks>This is really a glorified method table. Maybe replace with void**???</remarks>
/// <remarks>Used only in source generation</remarks>
internal abstract class ComponentBufferManager
{
    #region Things That Dont Need Buffer

    /// <summary>
    /// Used only in source generation
    /// </summary>
    internal abstract ComponentStorageRecord Create(int capacity);
    /// <summary>
    /// Used only in source generation
    /// </summary>
    internal abstract IDTable CreateTable();
    /// <summary>
    /// Used only in source generation
    /// </summary>
    internal abstract ComponentSparseSetBase CreateSparseSet();
    #endregion

    #region Things That Need Buffer & <T>
    internal abstract int Capacity(in ComponentStorageRecord storage);
    /// <summary>
    /// Frees native memory owned by the storage, including buffers retired by growth.
    /// </summary>
    internal abstract void Free(ref ComponentStorageRecord storage);
    /// <summary>
    /// Deletes a component from the storage.
    /// </summary>
    internal abstract void Delete(in ComponentStorageRecord storage, DeleteComponentData deleteComponentData);
    /// <summary>
    /// Calls the destroyer on every component.
    /// </summary>
    internal abstract void Release(in ComponentStorageRecord storage, Archetype archetype, bool isDeferredCreate);
    /// <summary>
    /// Resizes internal buffer to the specified size. Does not call the destroyer.
    /// </summary>
    internal abstract void ResizeBuffer(ref ComponentStorageRecord storage, int size);
    internal abstract void ClearCopiedReferences(in ComponentStorageRecord storage, int count);
    internal abstract void Copy(in ComponentStorageRecord source, int sourceIndex, in ComponentStorageRecord destination, int destinationIndex, int count);
    /// <summary>
    /// Only copies component. Initer and Destroyer not called.
    /// </summary>
    internal abstract void PullComponentFromAndClear(in ComponentStorageRecord storage, in ComponentStorageRecord other, int me, int otherIndex, int otherRemove);
    /// <summary>
    /// Copies component from storage without disposing component handle - just copies.
    /// </summary>
    internal abstract void PullComponentFrom(in ComponentStorageRecord storage, IDTable table, int me, int other);
    /// <summary>
    /// Invokes generic event if not null.
    /// </summary>
    internal abstract void InvokeGenericActionWith(in ComponentStorageRecord storage, GenericEvent? action, Entity entity, int index);
    /// <summary>
    /// Invokes the generic action if not null.
    /// </summary>
    internal abstract void InvokeGenericActionWith(in ComponentStorageRecord storage, IGenericAction action, int index);
    /// <summary>
    /// Note: this method is pretty specialized. It creates a component handle and calls the destroyer.
    /// </summary>
    internal abstract ComponentHandle Store(in ComponentStorageRecord storage, int index);
    /// <summary>
    /// Sets the component at the index. Invokes lifetime if component type isn't a struct, the new component is different, and parent is not null.
    /// </summary>
    internal abstract void SetAt(in ComponentStorageRecord storage, Entity? parent, object component, int index);
    /// <summary>
    /// Sets the component at the index. Invokes lifetime if component type isn't a struct, the new component is different, and parent is not null.
    /// </summary>
    internal abstract void SetAt(in ComponentStorageRecord storage, Entity? self, ComponentHandle component, int index);
    internal abstract object GetAt(in ComponentStorageRecord storage, int index);
    /// <summary>
    /// Calls the initer at the location.
    /// </summary>
    internal abstract void CallIniter(in ComponentStorageRecord storage, Entity self, int index);
    /// <summary>
    /// Calls the destroyer at the location.
    /// </summary>
    internal abstract void CallDestroyer(in ComponentStorageRecord storage, int index);
    #endregion
}

internal sealed unsafe class ComponentBufferManager<TComponent> : ComponentBufferManager
{
    internal sealed override ComponentStorageRecord Create(int capacity)
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            return new(null, NativeStorage.Allocate(Bytes(capacity)), this);
        return new(new TComponent[capacity], null, this);
    }

    internal sealed override IDTable CreateTable() => new IDTable<TComponent>();
    internal sealed override ComponentSparseSetBase CreateSparseSet() => new ComponentSparseSet<TComponent>();

    private static nuint Bytes(int count) => checked((nuint)count * (nuint)Unsafe.SizeOf<TComponent>());

    internal sealed override int Capacity(in ComponentStorageRecord storage)
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            return (int)(NativeStorage.Capacity(storage.Native) / (nuint)Unsafe.SizeOf<TComponent>());
        return storage.Buffer!.Length;
    }

    internal sealed override void Free(ref ComponentStorageRecord storage)
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            NativeStorage.Free(ref storage.Native);
    }

    internal sealed override void Release(in ComponentStorageRecord storage, Archetype archetype, bool isDeferredCreate)
    {
        if (!isDeferredCreate && Component<TComponent>.Destroyer is { } destroyer)
        {
            foreach (ref var component in storage.AsSpan<TComponent>(archetype.EntityCount))
            {
                destroyer.Invoke(ref component);
            }
        }
    }

    internal sealed override void ClearCopiedReferences(in ComponentStorageRecord storage, int count)
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            Array.Clear(storage.Buffer!, 0, count);
    }

    internal sealed override void Copy(in ComponentStorageRecord source, int sourceIndex, in ComponentStorageRecord destination, int destinationIndex, int count)
    {
        if (count == 0)
            return;
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
        {
            new Span<TComponent>(source.Native, sourceIndex + count).Slice(sourceIndex)
                .CopyTo(new Span<TComponent>(destination.Native, destinationIndex + count).Slice(destinationIndex));
            return;
        }
        Array.Copy(source.Buffer!, sourceIndex, destination.Buffer!, destinationIndex, count);
    }

    internal sealed override void ResizeBuffer(ref ComponentStorageRecord storage, int size)
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
        {
            storage.Native = NativeStorage.Grow(storage.Native, Bytes(size));
            return;
        }
        Array.Resize(ref Unsafe.As<Array?, TComponent[]>(ref storage.Buffer), size);
    }

    internal sealed override void SetAt(in ComponentStorageRecord storage, Entity? self, object component, int index)
    {
        ref TComponent slot = ref Index(in storage, index);
        if (!typeof(TComponent).IsValueType)
        {
            if (ReferenceEquals(slot, component))
            {
                return;
            }

            // for reference types, if we know its a new class we process lifetime
            if (self is { } entity)
            {
                Component<TComponent>.Destroyer?.Invoke(ref slot);
                slot = (TComponent)component;
                Component<TComponent>.Initer?.Invoke(entity, ref slot);
                return;
            }
        }

        // for value types (or when parent is null, so we dumbly set), treat modifications like writing a byref
        slot = (TComponent)component;
    }

    // copy behavior above
    internal sealed override void SetAt(in ComponentStorageRecord storage, Entity? parent, ComponentHandle component, int index)
    {
        ref TComponent slot = ref Index(in storage, index);
        if (!typeof(TComponent).IsValueType)
        {
            TComponent value = component.Retrieve<TComponent>();

            if (ReferenceEquals(slot, value))
            {
                return;
            }

            if (parent is { } entity)
            {
                Component<TComponent>.Destroyer?.Invoke(ref slot);
                slot = value;
                Component<TComponent>.Initer?.Invoke(entity, ref slot);
                return;
            }
        }

        slot = component.Retrieve<TComponent>();
    }

    internal sealed override object GetAt(in ComponentStorageRecord storage, int index) => Index(in storage, index)!;
    internal sealed override void CallIniter(in ComponentStorageRecord storage, Entity parent, int index) => Component<TComponent>.Initer?.Invoke(parent, ref Index(in storage, index));
    internal sealed override void CallDestroyer(in ComponentStorageRecord storage, int index) => Component<TComponent>.Destroyer?.Invoke(ref Index(in storage, index));
    internal sealed override void InvokeGenericActionWith(in ComponentStorageRecord storage, GenericEvent? action, Entity e, int index) => action?.Invoke(e, ref Index(in storage, index));
    internal sealed override void InvokeGenericActionWith(in ComponentStorageRecord storage, IGenericAction action, int index) => action?.Invoke(ref Index(in storage, index));
    internal sealed override void PullComponentFromAndClear(in ComponentStorageRecord storage, in ComponentStorageRecord other, int me, int otherIndex, int otherRemoveIndex)
    {
        ref var item = ref Index(in other, otherIndex);
        Index(in storage, me) = item;

        ref var downItem = ref Index(in other, otherRemoveIndex);
        item = downItem;

        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
        {
            downItem = default;
        }
    }

    internal sealed override void PullComponentFrom(in ComponentStorageRecord storage, IDTable table, int me, int other)
    {
        ref var item = ref ((IDTable<TComponent>)table).Buffer[other];
        Index(in storage, me) = item;
    }

    internal sealed override void Delete(in ComponentStorageRecord storage, DeleteComponentData data)
    {
        ref var to = ref Index(in storage, data.ToIndex);
        Component<TComponent>.Destroyer?.Invoke(ref to);
        ref var from = ref Index(in storage, data.FromIndex);
        to = from;


        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            from = default;
    }

    internal sealed override ComponentHandle Store(in ComponentStorageRecord storage, int componentIndex)
    {
        ref var item = ref Index(in storage, componentIndex);

        var handle = ComponentHandle.Create(item);

        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            item = default;
        return handle;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref TComponent Index(in ComponentStorageRecord storage, int componentIndex) => ref storage.UnsafeIndex<TComponent>(componentIndex);
}
