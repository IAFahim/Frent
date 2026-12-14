using System.ComponentModel;
using Frent.Native;

namespace Unity.Entities;

public interface IBufferElementData : Frent.Native.IBufferElementData { }

[AttributeUsage(AttributeTargets.Struct)]
public sealed class InternalBufferCapacityAttribute(int capacity) : Frent.Native.InternalBufferCapacityAttribute(capacity);

/// <summary>A view of a buffer. Reacquire it after structural changes or scheduling work.</summary>
public readonly ref struct DynamicBuffer<T> : IQueryType<DynamicBuffer<T>> where T : unmanaged, IBufferElementData
{
    private readonly Frent.Native.DynamicBuffer<T> _data;
    private readonly BufferAccessor<T> _column;
    private readonly World? _world;
    private readonly ulong _version;
    private readonly bool _readOnly;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public DynamicBuffer(Frent.Native.DynamicBuffer<T> data, bool readOnly)
    {
        _data = data;
        _readOnly = readOnly;
    }

    internal DynamicBuffer(Frent.Native.DynamicBuffer<T> data, bool readOnly, World world) : this(data, readOnly)
    {
        _world = world;
        _version = world.BufferVersion;
    }

    private DynamicBuffer(BufferAccessor<T> column) => _column = column;

    public bool IsCreated => _data.IsCreated && (_world == null || (_world.IsCreated && _world.BufferVersion == _version));

    private void Check(bool write = false)
    {
        if (!IsCreated) throw new InvalidOperationException("The buffer is no longer valid.");
        if (write && _readOnly) throw new InvalidOperationException("This buffer is read-only.");
    }

    private void CheckIndex(int index)
    {
        if ((uint)index >= (uint)Length) throw new IndexOutOfRangeException();
    }

    public int Length
    {
        get { Check(); return _data.Length; }
        set { Check(true); ArgumentOutOfRangeException.ThrowIfNegative(value); _data.Resize(value); }
    }

    public int Capacity { get { Check(); return _data.Capacity; } }
    public T this[int index]
    {
        get { CheckIndex(index); return _data[index]; }
        set => ElementAt(index) = value;
    }

    public ref T ElementAt(int index)
    {
        Check(true);
        CheckIndex(index);
        return ref _data[index];
    }

    public int Add(T value) { Check(true); return _data.Add(value); }
    public void Clear() { Check(true); _data.Clear(); }
    public void RemoveAt(int index) { Check(true); CheckIndex(index); _data.RemoveAt(index); }
    public void RemoveAtSwapBack(int index) { Check(true); CheckIndex(index); _data.RemoveAtSwapBack(index); }
    public void EnsureCapacity(int count) { Check(true); ArgumentOutOfRangeException.ThrowIfNegative(count); _data.EnsureCapacity(count); }
    public void ResizeUninitialized(int count) { Check(true); ArgumentOutOfRangeException.ThrowIfNegative(count); _data.ResizeUninitialized(count); }
    public void TrimExcess() { Check(true); _data.TrimExcess(); }

    static void IQueryType<DynamicBuffer<T>>.Describe(ref QueryDesc desc) => QueryColumn<T>.Require(ref desc);
    static DynamicBuffer<T> IQueryType<DynamicBuffer<T>>.Bind(ChunkView chunk, uint version)
    {
        chunk.MarkChanged(QueryColumn<T>.Type, version);
        return new(chunk.GetBufferAccessor<T>(QueryColumn<T>.Type));
    }

    DynamicBuffer<T> IQueryType<DynamicBuffer<T>>.At(int row) => new(_column[row], false, SystemAPI.Current);
}

public readonly partial struct EntityManager
{
    public DynamicBuffer<T> AddBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData
        => new(_world.StructuralAccess.AddBuffer<T>(entity.Handle), false, _world);

    public bool HasBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData
        => _world.Storage.HasBuffer<T>(entity.Handle);

    public DynamicBuffer<T> GetBuffer<T>(Entity entity, bool isReadOnly = false) where T : unmanaged, IBufferElementData
    {
        var storage = _world.Storage;
        var buffer = storage.GetBufferLookup<T>(isReadOnly)[entity.Handle];
        return new(buffer, isReadOnly, _world);
    }

    public void CompleteAllTrackedJobs() => _world.CompleteJobs();
}

public static partial class SystemAPI
{
    public static bool HasBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData => Current.EntityManager.HasBuffer<T>(entity);
    public static DynamicBuffer<T> GetBuffer<T>(Entity entity, bool isReadOnly = false) where T : unmanaged, IBufferElementData
        => Current.EntityManager.GetBuffer<T>(entity, isReadOnly);
    public static DynamicBuffer<T> GetSingletonBuffer<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
        => GetBuffer<T>(Current.Storage.GetSingletonEntity<T>(), isReadOnly);
    public static RefRW<T> GetSingletonRW<T>() where T : unmanaged, IComponentData
        => new(ref Current.Storage.GetSingletonRW<T>(), Current);
    public static RefRO<T> GetComponentRO<T>(Entity entity) where T : unmanaged, IComponentData
        => new(ref Current.Storage.GetComponent<T>(entity.Handle), Current);
    public static RefRW<T> GetComponentRW<T>(Entity entity) where T : unmanaged, IComponentData
        => new(ref Current.Storage.GetComponentForWrite<T>(entity.Handle), Current);
    public static bool IsComponentEnabled<T>(Entity entity) where T : unmanaged, IEnableableComponent
        => Current.EntityManager.IsComponentEnabled<T>(entity);
    public static void SetComponentEnabled<T>(Entity entity, bool enabled) where T : unmanaged, IEnableableComponent
        => Current.EntityManager.SetComponentEnabled<T>(entity, enabled);
}
