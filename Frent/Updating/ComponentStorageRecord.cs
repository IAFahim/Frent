using Frent.Collections;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Core.Events;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Updating;

internal unsafe struct ComponentStorageRecord
{
    public Array? Buffer;
    public void* Native;
    public readonly ComponentBufferManager BufferManager;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ref T DataReference<T>()
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            void* native = Native;
            if (native == null)
                ThrowMissingStorage();
            return ref Unsafe.AsRef<T>(native);
        }
        return ref MemoryMarshal.GetArrayDataReference(UnsafeExtensions.UnsafeCast<T[]>(Buffer!));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowMissingStorage() => throw new NullReferenceException();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ref T UnsafeIndex<T>(int index) => ref Unsafe.Add(ref DataReference<T>(), (nint)(uint)index);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Span<T> AsSpan<T>(int length)
    {
        if (!RuntimeHelpers.IsReferenceOrContainsReferences<T>())
            return new Span<T>(Unsafe.AsPointer(ref DataReference<T>()), length);
        return UnsafeExtensions.UnsafeCast<T[]>(Buffer!).AsSpan(0, length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Ref<T> RefAt<T>(int index)
    {
#if NETSTANDARD2_1
        return new Ref<T>(AsSpan<T>(index + 1), index);
#else
        return new Ref<T>(ref UnsafeIndex<T>(index));
#endif
    }

    public ComponentStorageRecord(Array? array, void* native, ComponentBufferManager bufferManager)
    {
        Buffer = array;
        Native = native;
        BufferManager = bufferManager;
    }

    internal readonly int Capacity => BufferManager.Capacity(in this);
    internal void ResizeBuffer(int size) => BufferManager.ResizeBuffer(ref this, size);
    internal void Free() => BufferManager.Free(ref this);
    internal readonly void Delete(DeleteComponentData deleteComponentData) => BufferManager.Delete(in this, deleteComponentData);
    internal readonly void Release(Archetype archetype, bool isDeferredCreate) => BufferManager.Release(in this, archetype, isDeferredCreate);
    internal readonly void PullComponentFromAndClear(in ComponentStorageRecord other, int me, int otherIndex, int otherRemove) => BufferManager.PullComponentFromAndClear(in this, in other, me, otherIndex, otherRemove);
    internal readonly void PullComponentFrom(IDTable storage, int me, int other) => BufferManager.PullComponentFrom(in this, storage, me, other);
    internal readonly void CopyTo(int sourceIndex, in ComponentStorageRecord destination, int destinationIndex, int count) => BufferManager.Copy(in this, sourceIndex, in destination, destinationIndex, count);
    internal readonly void ClearCopiedReferences(int count) => BufferManager.ClearCopiedReferences(in this, count);
    internal readonly void InvokeGenericActionWith(GenericEvent? action, Entity entity, int index) => BufferManager.InvokeGenericActionWith(in this, action, entity, index);
    internal readonly void InvokeGenericActionWith(IGenericAction action, int index) => BufferManager.InvokeGenericActionWith(in this, action, index);
    internal readonly ComponentHandle Store(int index) => BufferManager.Store(in this, index);
    internal readonly void SetAt(Entity? parent, object component, int index) => BufferManager.SetAt(in this, parent, component, index);
    internal readonly void SetAt(Entity? parent, ComponentHandle component, int index) => BufferManager.SetAt(in this, parent, component, index);
    internal readonly object GetAt(int index) => BufferManager.GetAt(in this, index);
    internal readonly void CallIniter(Entity self, int index) => BufferManager.CallIniter(in this, self, index);
    internal readonly void CallDestroyer(int index) => BufferManager.CallDestroyer(in this, index);
}
