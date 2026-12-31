using Frent.Core;
using Frent.Core.Events;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Collections;

internal sealed class ComponentSparseSet<T>() : ComponentSparseSetBase(Array.Empty<T>(), typeof(T))
{
    internal ref T[] Dense => ref Unsafe.As<Array, T[]>(ref _dense);

    private List<T[]>? _overflow;
    private T[]? _tail;
    private int _tailStart;
    private int _borrowDepth;

    internal bool IsSplit => _overflow is not null;

    internal static StableLease Borrow(World world)
    {
        if (!Component<T>.IsSparseComponent || world._parallelUpdateActive)
            return default;
        var set = UnsafeExtensions.UnsafeCast<ComponentSparseSet<T>>(world.WorldSparseSetTable[Component<T>.SparseSetComponentIndex]);
        set.MakeContiguous(world, "Reentrant dispatch cannot borrow a split sparse set.");
        return set.Borrow();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void MakeContiguous(World world, string refusal)
    {
        if (_overflow is not null)
            JoinOrRefuse(world, refusal);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void JoinOrRefuse(World world, string refusal)
    {
        if (world.UseStableSparseUpdates)
            throw new InvalidOperationException(refusal);
        Join(_overflow!);
    }

    private StableLease Borrow()
    {
        _borrowDepth++;
        return new(this);
    }

    internal readonly struct StableLease(ComponentSparseSet<T>? set) : IDisposable
    {
        public void Dispose() => set?.ExitStableBorrow();
    }

    internal void ExitStableBorrow()
    {
        if (--_borrowDepth == 0 && _overflow is { } overflow)
            Join(overflow);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Join(List<T[]> overflow)
    {
        T[] merged = new T[overflow[^1].Length * 2];
        Dense.CopyTo(merged, 0);
        int offset = Dense.Length;
        foreach (T[] part in overflow)
        {
            part.CopyTo(merged, offset);
            offset += part.Length;
        }
        Dense = merged;
        _overflow = null;
        _tail = null;
    }

    internal ref T DenseRow(int index)
    {
        if ((uint)index < (uint)Dense.Length)
            return ref Dense[index];
        return ref OverflowRow(index);
    }

    private ref T OverflowRow(int index)
    {
        var tail = _tail;
        int offset = index - _tailStart;
        if (tail is not null && (uint)offset < (uint)tail.Length)
            return ref tail[offset];
        var segment = OverflowSegment(index, out int local);
        return ref segment[local];
    }

    private T[] OverflowSegment(int index, out int local)
    {
        int start = Dense.Length;
        if (_overflow is { } overflow)
        {
            foreach (T[] part in overflow)
            {
                if ((uint)(index - start) < (uint)part.Length)
                {
                    local = index - start;
                    return part;
                }
                start += part.Length;
            }
        }
        throw new IndexOutOfRangeException();
    }

    internal void EnsureInitialStorage()
    {
        if (Dense.Length != 0)
            return;
        var dense = new T[InitialCapacity];
        _ids = new int[InitialCapacity];
        Dense = dense;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RecordId(int index, int id)
    {
        var ids = _ids;
        if ((uint)index < (uint)ids.Length)
            ids[index] = id;
        else
            GrowIdsAndRecord(index, id);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowIdsAndRecord(int index, int id)
    {
        EnsureInitialStorage();
        MemoryHelpers.GetValueOrResize(ref _ids, index) = id;
    }

    private ref T AddRow(int index)
    {
        if (index < Dense.Length)
            return ref Dense[index];
        var tail = _tail;
        int offset = index - _tailStart;
        if (tail is not null && (uint)offset < (uint)tail.Length)
            return ref tail[offset];
        if (_borrowDepth == 0)
            return ref MemoryHelpers.GetValueOrResize(ref Dense, index);
        return ref AddOverflowRow(index);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ref T AddOverflowRow(int index)
    {
        var overflow = _overflow ??= [];
        int capacity = overflow.Count == 0 ? Dense.Length : overflow[^1].Length * 2;
        while (index >= capacity)
        {
            _tail = new T[capacity];
            _tailStart = capacity;
            overflow.Add(_tail);
            capacity *= 2;
        }
        return ref OverflowRow(index);
    }

    public ref T this[int id]
    {
        get
        {
            ref var denseIndex = ref EnsureSparseCapacityAndGetIndex(id);

            if (denseIndex == -1)
            {// creating new
                denseIndex = _nextIndex++;
                RecordId(denseIndex, id);
            }

            return ref AddRow(denseIndex);
        }
    }

    public ref T AddComponent(int id)
    {
        ref var denseIndex = ref EnsureSparseCapacityAndGetIndex(id);
        if (denseIndex != -1)
        {
            FrentExceptions.Throw_ComponentAlreadyExistsException<T>();
        }

        denseIndex = _nextIndex++;

        RecordId(denseIndex, id);
        return ref AddRow(denseIndex);
    }

    public override void AddOrSet(int id, ComponentHandle value) => this[id] = value.Retrieve<T>();
    public override void Add(int id, ComponentHandle value) => AddComponent(id) = value.Retrieve<T>();

    public override void CopyTo(int sourceId, ComponentSparseSetBase destination, int destinationId)
    {
        ComponentSparseSet<T> destinationSet = UnsafeExtensions.UnsafeCast<ComponentSparseSet<T>>(destination);
        destinationSet.AddComponent(destinationId) = GetExisting(sourceId);
    }

    // match behavior with archetypical set
    public override void Set(Entity e, object value)
    {
        ref T toSet = ref GetExisting(e.EntityID);
        if (typeof(T).IsValueType)
        {// treat like writing a byref
            toSet = (T)value;
        }
        else
        {
            if (ReferenceEquals(toSet, value))
                return;
            Component<T>.Destroyer?.Invoke(ref toSet);
            toSet = (T)value;
            Component<T>.Initer?.Invoke(e, ref toSet);
        }
    }

    private Ref<T> WrappedRow(int index)
    {
        if ((uint)index < (uint)Dense.Length)
            return new Ref<T>(Dense, index);
        var segment = OverflowSegment(index, out int local);
        return new Ref<T>(segment, local);
    }

    public Ref<T> GetUnsafe(int id) => WrappedRow(_sparse.UnsafeArrayIndex(id));

    public ref T GetExisting(int id)
    {
        var sparse = _sparse;
        Unsafe.SkipInit(out int denseIndex);

        if (!((uint)id < (uint)sparse.Length) || (uint)(denseIndex = sparse[id]) >= (uint)_nextIndex)
            FrentExceptions.Throw_ComponentNotFoundException<T>();

        return ref DenseRow(denseIndex);
    }

    public override object Get(int id) => GetExisting(id)!;

    public override void InvokeGenericEvent(Entity entity, GenericEvent @event) => @event.Invoke(entity, ref GetExisting(entity.EntityID));
    public override void InvokeGenericActionWith(IGenericAction action, int id) => action.Invoke(ref GetExisting(id));

    public override void Remove(int id, bool call)
    {
        if (_overflow is { } overflow)
            Join(overflow);
        var sparse = _sparse;
        var dense = Dense;
        var ids = _ids;

        if (!((uint)id < (uint)sparse.Length))
            return;
        ref int denseIndexRef = ref sparse[id];
        int denseIndex = denseIndexRef;

        if (!((uint)denseIndex < (uint)dense.Length))
            return;

        ref var toRemove = ref dense[denseIndex];
        ref int toRemoveId = ref ids.UnsafeArrayIndex(denseIndex);

        if (call) Component<T>.Destroyer?.Invoke(ref toRemove);

        ref var top = ref dense.UnsafeArrayIndex(--_nextIndex);
        ref var topId = ref ids.UnsafeArrayIndex(_nextIndex);

        sparse[topId] = denseIndex;
        denseIndexRef = -1;

        toRemove = top;
        toRemoveId = topId;

        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
            top = default;
    }

    public override bool TryGet(int id, [NotNullWhen(true)] out object? value)
    {
        var res = TryGet(id, out bool exists);

        value = exists ? res.Value : null;

        return exists;
    }

    public Ref<T> TryGet(int id, out bool value)
    {
        var sparse = _sparse;
        if ((uint)id < (uint)sparse.Length)
        {
            int denseIndex = sparse[id];
            if ((uint)denseIndex < (uint)_nextIndex)
            {
                value = true;
                return WrappedRow(denseIndex);
            }
        }
        value = false;
        return default;
    }

    internal ref T GetComponentDataReference() => ref MemoryMarshal.GetArrayDataReference(Dense);

    public override void Init(Entity entity) => Component<T>.Initer?.Invoke(entity, ref this[entity.EntityID]);
}

internal abstract class ComponentSparseSetBase
{
    protected ComponentSparseSetBase(Array dense, Type type)
    {
        Debug.Assert(dense.GetType().GetElementType() == type);
        _dense = dense;
        Type = type;
    }

    protected Array _dense;
    protected int[] _sparse = [];
    protected int[] _ids = [];
    protected int _nextIndex;
    internal readonly Type Type;

    public int Count => _nextIndex;
    public Array Components => _dense;

    protected const int InitialCapacity = 4;

    public abstract object Get(int id);
    public abstract void AddOrSet(int id, ComponentHandle value);
    public abstract void Add(int id, ComponentHandle value);
    public abstract void CopyTo(int sourceId, ComponentSparseSetBase destination, int destinationId);
    public abstract void Set(Entity e, object value);
    public abstract void Remove(int id, bool callDestroyer);
    public abstract bool TryGet(int id, [NotNullWhen(true)] out object? value);
    public abstract void Init(Entity id);
    public abstract void InvokeGenericEvent(Entity entity, GenericEvent @event);
    public abstract void InvokeGenericActionWith(IGenericAction action, int id);

    public bool Has(int id)
    {
        int[] arr = _sparse;
        return (uint)id < (uint)arr.Length && arr[id] != -1;
    }

    protected ref int EnsureSparseCapacityAndGetIndex(int id)
    {
        var localSparse = _sparse;
        if ((uint)id < (uint)localSparse.Length)
            return ref localSparse[id];

        ref int sparseIndex = ref ResizeArrayAndGet(ref _sparse, id);

        return ref sparseIndex;

        static ref int ResizeArrayAndGet(ref int[] sparse, int index)
        {
            int prevLen = sparse.Length;
            int newLen = (int)BitOperations.RoundUpToPowerOf2((uint)index + 1);
            Array.Resize(ref sparse, newLen);
            sparse.AsSpan(prevLen).Fill(-1);
            return ref sparse[index];
        }
    }

    internal ref int GetEntityIDsDataReference() => ref MemoryMarshal.GetArrayDataReference(_ids);
    internal Span<int> SparseSpan() => _sparse;

    internal Span<int> IDSpan() => _ids;
}
