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
    /// <summary>
    /// Size in bytes of one element when the column lives in native memory, 0 when the column is a managed array.
    /// </summary>
    internal abstract int NativeElementSize { get; }
    /// <summary>
    /// <see langword="true"/> when the component type has a destroy callback.
    /// </summary>
    internal abstract bool HasDestroyer { get; }
    /// <summary>
    /// Deletes a component from the storage.
    /// </summary>
    internal abstract void Delete(in ComponentStorageRecord buffer, DeleteComponentData deleteComponentData);
    /// <summary>
    /// Calls the destroyer on every live component (unless deferred) and frees the storage.
    /// </summary>
    internal abstract void Release(ref ComponentStorageRecord buffer, Archetype archetype, int capacity, bool isDeferredCreate);
    /// <summary>
    /// Resizes internal buffer to the specified size. Does not call the destroyer.
    /// </summary>
    internal abstract void ResizeBuffer(ref ComponentStorageRecord buffer, int oldSize, int size);
    internal abstract void ClearCopiedReferences(in ComponentStorageRecord buffer, int count);
    /// <summary>
    /// Clears references in rows [<paramref name="start"/>, <paramref name="start"/> + <paramref name="count"/>) of a managed column so the GC can collect them. Does nothing for native columns.
    /// </summary>
    internal abstract void ClearRange(in ComponentStorageRecord buffer, int start, int count);
    /// <summary>
    /// Only copies component. Initer and Destroyer not called.
    /// </summary>
    internal abstract void PullComponentFromAndClear(in ComponentStorageRecord buffer, in ComponentStorageRecord otherRunner, int me, int other, int otherRemove);
    /// <summary>
    /// Copies component from storage without disposing component handle - just copies.
    /// </summary>
    internal abstract void PullComponentFrom(in ComponentStorageRecord buffer, IDTable storage, int me, int other);
    /// <summary>
    /// Copies a contiguous range of components between columns of the same type.
    /// </summary>
    internal abstract void CopyRange(in ComponentStorageRecord source, int sourceIndex, in ComponentStorageRecord destination, int destinationIndex, int count);
    /// <summary>
    /// Invokes generic event if not null.
    /// </summary>
    internal abstract void InvokeGenericActionWith(in ComponentStorageRecord buffer, GenericEvent? action, Entity entity, int index);
    /// <summary>
    /// Invokes the generic action if not null.
    /// </summary>
    internal abstract void InvokeGenericActionWith(in ComponentStorageRecord buffer, IGenericAction action, int index);
    /// <summary>
    /// Note: this method is pretty specialized. It creates a component handle and calls the destroyer.
    /// </summary>
    internal abstract ComponentHandle Store(in ComponentStorageRecord buffer, int index);
    /// <summary>
    /// Sets the component at the index. Invokes lifetime if component type isn't a struct, the new component is different, and parent is not null.
    /// </summary>
    internal abstract void SetAt(in ComponentStorageRecord buffer, Entity? parent, object component, int index);
    /// <summary>
    /// Sets the component at the index. Invokes lifetime if component type isn't a struct, the new component is different, and parent is not null.
    /// </summary>
    internal abstract void SetAt(in ComponentStorageRecord buffer, Entity? self, ComponentHandle component, int index);
    /// <summary>
    /// Boxes the component at the index.
    /// </summary>
    internal abstract object GetBoxed(in ComponentStorageRecord buffer, int index);
    /// <summary>
    /// Calls the initer at the location.
    /// </summary>
    internal abstract void CallIniter(in ComponentStorageRecord buffer, Entity self, int index);
    /// <summary>
    /// Calls the destroyer at the location.
    /// </summary>
    internal abstract void CallDestroyer(in ComponentStorageRecord buffer, int index);
    #endregion
}

internal sealed unsafe class ComponentBufferManager<TComponent> : ComponentBufferManager
{
    private static bool IsNative => ComponentStorageRecord.IsNative<TComponent>();

    internal sealed override int NativeElementSize => IsNative ? Unsafe.SizeOf<TComponent>() : 0;

    internal sealed override bool HasDestroyer => Component<TComponent>.Destroyer is not null;

    internal sealed override ComponentStorageRecord Create(int capacity)
    {
        if (IsNative)
            return new(capacity == 0 ? ComponentStorageRecord.EmptyColumn : NativeAlloc.AllocZeroed((nuint)capacity * (nuint)Unsafe.SizeOf<TComponent>()), this);
        return new(capacity == 0 ? Array.Empty<TComponent>() : new TComponent[capacity], this);
    }

    internal sealed override IDTable CreateTable() => new IDTable<TComponent>();
    internal sealed override ComponentSparseSetBase CreateSparseSet() => new ComponentSparseSet<TComponent>();

    internal sealed override void Release(ref ComponentStorageRecord buffer, Archetype archetype, int capacity, bool isDeferredCreate)
    {
        if (!isDeferredCreate && Component<TComponent>.Destroyer is { } destroyer)
        {
            foreach (ref var component in buffer.AsSpan<TComponent>(archetype.EntityCount))
            {
                destroyer.Invoke(ref component);
            }
        }

        if (IsNative)
        {
            if (buffer.Native != ComponentStorageRecord.EmptyColumn)
                NativeAlloc.Free(buffer.Native, (nuint)capacity * (nuint)Unsafe.SizeOf<TComponent>());
            buffer.Native = ComponentStorageRecord.EmptyColumn;
        }
        else
        {
            buffer.Buffer = Array.Empty<TComponent>();
        }
    }

    internal sealed override void ClearCopiedReferences(in ComponentStorageRecord buffer, int count)
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            Array.Clear(buffer.Buffer, 0, count);
    }

    internal sealed override void ClearRange(in ComponentStorageRecord buffer, int start, int count)
    {
        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>() && count > 0)
            Array.Clear(buffer.Buffer, start, count);
    }

    internal sealed override void ResizeBuffer(ref ComponentStorageRecord buffer, int oldSize, int size)
    {
        if (IsNative)
        {
            nuint elementSize = (nuint)Unsafe.SizeOf<TComponent>();
            void* current = buffer.Native == ComponentStorageRecord.EmptyColumn ? null : buffer.Native;
            if (current == null)
                oldSize = 0;
            // rows past the live count are always written before they are read, so the new tail is not zeroed
            void* next = NativeAlloc.ReallocUninitialized(current, (nuint)oldSize * elementSize, (nuint)size * elementSize);
            buffer.Native = next == null ? ComponentStorageRecord.EmptyColumn : next;
            return;
        }
#if DEBUG
        TComponent[] arr = (TComponent[])buffer.Buffer;
        Array.Resize(ref arr, size);
        buffer.Buffer = arr;
#else
        Array.Resize(ref Unsafe.As<Array, TComponent[]>(ref buffer.Buffer), size);
#endif
    }

    internal sealed override void CopyRange(in ComponentStorageRecord source, int sourceIndex, in ComponentStorageRecord destination, int destinationIndex, int count)
    {
        if (count == 0)
            return;
        if (IsNative)
        {
            nuint elementSize = (nuint)Unsafe.SizeOf<TComponent>();
            NativeAlloc.Copy(
                (byte*)source.Native + (nuint)sourceIndex * elementSize,
                (byte*)destination.Native + (nuint)destinationIndex * elementSize,
                (nuint)count * elementSize);
            return;
        }
        Array.Copy(source.Buffer, sourceIndex, destination.Buffer, destinationIndex, count);
    }

    //Note - no unsafe here
    internal sealed override void SetAt(in ComponentStorageRecord buffer, Entity? self, object component, int index)
    {
        ref TComponent slot = ref Index(buffer, index);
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
    internal sealed override void SetAt(in ComponentStorageRecord buffer, Entity? parent, ComponentHandle component, int index)
    {
        ref TComponent slot = ref Index(buffer, index);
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

    internal sealed override object GetBoxed(in ComponentStorageRecord buffer, int index) => Index(buffer, index)!;
    internal sealed override void CallIniter(in ComponentStorageRecord buffer, Entity parent, int index) => Component<TComponent>.Initer?.Invoke(parent, ref Index(buffer, index));
    internal sealed override void CallDestroyer(in ComponentStorageRecord buffer, int index) => Component<TComponent>.Destroyer?.Invoke(ref Index(buffer, index));
    internal sealed override void InvokeGenericActionWith(in ComponentStorageRecord buffer, GenericEvent? action, Entity e, int index) => action?.Invoke(e, ref Index(buffer, index));
    internal sealed override void InvokeGenericActionWith(in ComponentStorageRecord buffer, IGenericAction action, int index) => action?.Invoke(ref Index(buffer, index));
    internal sealed override void PullComponentFromAndClear(in ComponentStorageRecord buffer, in ComponentStorageRecord otherRunnerBuffer, int me, int other, int otherRemoveIndex)
    {
        ref var item = ref Index(otherRunnerBuffer, other);
        Index(buffer, me) = item;

        ref var downItem = ref Index(otherRunnerBuffer, otherRemoveIndex);
        item = downItem;

        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
        {
            downItem = default;
        }
    }

    internal sealed override void PullComponentFrom(in ComponentStorageRecord buffer, IDTable storage, int me, int other)
    {
        ref var item = ref ((IDTable<TComponent>)storage).Buffer[other];
        Index(buffer, me) = item;
    }

    internal sealed override void Delete(in ComponentStorageRecord buffer, DeleteComponentData data)
    {
        ref var to = ref Index(buffer, data.ToIndex);
        Component<TComponent>.Destroyer?.Invoke(ref to);
        ref var from = ref Index(buffer, data.FromIndex);
        to = from;


        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            from = default;
    }

    internal sealed override ComponentHandle Store(in ComponentStorageRecord buffer, int componentIndex)
    {
        ref var item = ref Index(buffer, componentIndex);

        var handle = ComponentHandle.Create(item);

        if (RuntimeHelpers.IsReferenceOrContainsReferences<TComponent>())
            item = default;
        return handle;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref TComponent Index(in ComponentStorageRecord buffer, int componentIndex)
    {
        return ref buffer.UnsafeIndex<TComponent>(componentIndex);
    }
}
