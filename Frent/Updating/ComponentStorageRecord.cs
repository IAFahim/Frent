using Frent.Collections;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Core.Events;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Updating;

/// <summary>
/// One component column of an archetype.
/// </summary>
/// <remarks>
/// Component types that contain no managed references (<c>unmanaged</c> structs) are stored in native memory at <see cref="Native"/>
/// and <see cref="Buffer"/> is <see langword="null"/>. Types that contain references (classes, structs with reference fields) keep a managed
/// <c>T[]</c> in <see cref="Buffer"/>. The choice is a JIT-time constant per component type, so every accessor below compiles to a single path.
/// </remarks>
internal unsafe struct ComponentStorageRecord
{
    // not readonly - resize
    // we reduce another level of pointer indirection by "inlining" these fields
    public Array Buffer;
    public void* Native;
    public readonly ComponentBufferManager BufferManager;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsNative<T>() => !RuntimeHelpers.IsReferenceOrContainsReferences<T>();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ref T DataReference<T>()
    {
        if (IsNative<T>())
        {
            // A null native pointer only happens for the null slot 0 (component missing from the archetype).
            // Zero capacity columns point at EmptyColumn instead, so this matches the managed path, which faults on the null array.
            if (Native == null)
                ThrowMissingColumn();
            return ref Unsafe.AsRef<T>(Native);
        }
        return ref MemoryMarshal.GetArrayDataReference(UnsafeExtensions.UnsafeCast<T[]>(Buffer));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ref T UnsafeIndex<T>(int index) => ref Unsafe.Add(ref DataReference<T>(), index);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Span<T> AsSpan<T>(int length)
    {
        if (IsNative<T>())
            return new Span<T>(Native, length);
#if NETSTANDARD2_1
        return UnsafeExtensions.UnsafeCast<T[]>(Buffer).AsSpan(0, length);
#else
        return MemoryMarshal.CreateSpan(ref MemoryMarshal.GetArrayDataReference(UnsafeExtensions.UnsafeCast<T[]>(Buffer)), length);
#endif
    }

    /// <summary>
    /// Shared non-null base pointer for native columns with zero capacity.
    /// </summary>
    internal static readonly void* EmptyColumn = NativeMemoryEmptyColumn();

    private static void* NativeMemoryEmptyColumn() => (void*)System.Runtime.InteropServices.Marshal.AllocHGlobal(64);

    [MethodImpl(MethodImplOptions.NoInlining)]
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void ThrowMissingColumn() => throw new NullReferenceException("Component column does not exist in this archetype.");

    public ComponentStorageRecord(Array array, ComponentBufferManager bufferManager)
    {
        Buffer = array;
        BufferManager = bufferManager;
    }

    public ComponentStorageRecord(void* native, ComponentBufferManager bufferManager)
    {
        Buffer = null!;
        Native = native;
        BufferManager = bufferManager;
    }

    internal void ResizeBuffer(int oldSize, int size) => BufferManager.ResizeBuffer(ref this, oldSize, size);
    internal readonly void Delete(DeleteComponentData deleteComponentData) => BufferManager.Delete(in this, deleteComponentData);
    internal void Release(Archetype archetype, int capacity, bool isDeferredCreate) => BufferManager.Release(ref this, archetype, capacity, isDeferredCreate);
    internal readonly void PullComponentFromAndClear(in ComponentStorageRecord other, int me, int otherIndex, int otherRemove) => BufferManager.PullComponentFromAndClear(in this, in other, me, otherIndex, otherRemove);
    internal readonly void PullComponentFrom(IDTable storage, int me, int other) => BufferManager.PullComponentFrom(in this, storage, me, other);
    internal readonly void InvokeGenericActionWith(GenericEvent? action, Entity entity, int index) => BufferManager.InvokeGenericActionWith(in this, action, entity, index);
    internal readonly void InvokeGenericActionWith(IGenericAction action, int index) => BufferManager.InvokeGenericActionWith(in this, action, index);
    internal readonly ComponentHandle Store(int index) => BufferManager.Store(in this, index);
    internal readonly void SetAt(Entity? parent, object component, int index) => BufferManager.SetAt(in this, parent, component, index);
    internal readonly void SetAt(Entity? parent, ComponentHandle component, int index) => BufferManager.SetAt(in this, parent, component, index);
    internal readonly object GetAt(int index) => BufferManager.GetBoxed(in this, index);
    internal readonly void CallIniter(Entity self, int index) => BufferManager.CallIniter(in this, self, index);
    internal readonly void CallDestroyer(int index) => BufferManager.CallDestroyer(in this, index);
    internal readonly void ClearRange(int start, int count) => BufferManager.ClearRange(in this, start, count);
    internal readonly void CopyTo(int sourceIndex, in ComponentStorageRecord destination, int destinationIndex, int count) => BufferManager.CopyRange(in this, sourceIndex, in destination, destinationIndex, count);
}
