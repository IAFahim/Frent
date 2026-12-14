using System.Runtime.CompilerServices;
using Frent.Native;

namespace Unity.Entities;

public static partial class SystemAPI
{
    public static QueryEnumerable<T> Query<T>() where T : struct, IQueryType<T>, allows ref struct
        => new();

    public static QueryEnumerable<QueryPair<T1, T2>> Query<T1, T2>()
        where T1 : struct, IQueryType<T1>, allows ref struct
        where T2 : struct, IQueryType<T2>, allows ref struct
        => new();
}

// A column is bound once per chunk. At() advances a reference within that chunk.
public interface IQueryType<T> where T : struct, IQueryType<T>, allows ref struct
{
    internal static abstract void Describe(ref QueryDesc desc);
    internal static abstract T Bind(ChunkView chunk, uint version);
    internal T At(int row);
}

internal readonly struct ReferenceLifetime(World world)
{
    private readonly World? _world = world;
    private readonly ulong _version = world.BufferVersion;

    internal void Check()
    {
        if (_world != null && (!_world.IsCreated || _version != _world.BufferVersion))
            throw new InvalidOperationException("Reacquire the component reference after structural changes or scheduling work.");
    }
}

public readonly ref struct RefRO<T>(ref T value) : IQueryType<RefRO<T>> where T : unmanaged, IComponentData
{
    private readonly ref T _value = ref value;
    private readonly ReferenceLifetime _lifetime;

    internal RefRO(ref T value, World world) : this(ref value) => _lifetime = new(world);
    public ref readonly T ValueRO { get { _lifetime.Check(); return ref _value; } }

    static void IQueryType<RefRO<T>>.Describe(ref QueryDesc desc) => QueryColumn<T>.Require(ref desc);
    static unsafe RefRO<T> IQueryType<RefRO<T>>.Bind(ChunkView chunk, uint version)
        => new(ref *chunk.GetComponents<T>(QueryColumn<T>.Type));
    RefRO<T> IQueryType<RefRO<T>>.At(int row) => new(ref Unsafe.Add(ref _value, row));
}

public readonly ref struct RefRW<T>(ref T value) : IQueryType<RefRW<T>> where T : unmanaged, IComponentData
{
    private readonly ref T _value = ref value;
    private readonly ReferenceLifetime _lifetime;

    internal RefRW(ref T value, World world) : this(ref value) => _lifetime = new(world);
    public ref readonly T ValueRO { get { _lifetime.Check(); return ref _value; } }
    public ref T ValueRW { get { _lifetime.Check(); return ref _value; } }

    static void IQueryType<RefRW<T>>.Describe(ref QueryDesc desc) => QueryColumn<T>.Require(ref desc);
    static unsafe RefRW<T> IQueryType<RefRW<T>>.Bind(ChunkView chunk, uint version)
    {
        chunk.MarkChanged(QueryColumn<T>.Type, version);
        return new(ref *chunk.GetComponents<T>(QueryColumn<T>.Type));
    }
    RefRW<T> IQueryType<RefRW<T>>.At(int row) => new(ref Unsafe.Add(ref _value, row));
}

internal static class QueryColumn<T> where T : unmanaged
{
    internal static readonly Frent.Native.ComponentType Type = JobEntityRuntime.RequireColumn(ComponentType<T>.Value);

    internal static void Require(ref QueryDesc desc)
    {
        for (int i = 0; i < desc.AllCount; i++)
            if (desc.GetAll(i) == Type.TypeIndex) return;
        for (int i = 0; i < desc.DisabledCount; i++)
            if (desc.GetDisabled(i) == Type.TypeIndex) return;
        for (int i = 0; i < desc.PresentCount; i++)
            if (desc.GetPresent(i) == Type.TypeIndex) return;
        desc.AddAll(Type);
    }
}

public readonly ref struct QueryPair<T1, T2>(T1 first, T2 second) : IQueryType<QueryPair<T1, T2>>
    where T1 : struct, IQueryType<T1>, allows ref struct
    where T2 : struct, IQueryType<T2>, allows ref struct
{
    private readonly T1 _first = first;
    private readonly T2 _second = second;

    public void Deconstruct(out T1 a, out T2 b) { a = _first; b = _second; }

    static void IQueryType<QueryPair<T1, T2>>.Describe(ref QueryDesc desc)
    {
        T1.Describe(ref desc);
        T2.Describe(ref desc);
    }

    static QueryPair<T1, T2> IQueryType<QueryPair<T1, T2>>.Bind(ChunkView chunk, uint version)
        => new(T1.Bind(chunk, version), T2.Bind(chunk, version));
    QueryPair<T1, T2> IQueryType<QueryPair<T1, T2>>.At(int row) => new(_first.At(row), _second.At(row));
}

public readonly ref struct QueryWithEntity<T> : IQueryType<QueryWithEntity<T>> where T : struct, IQueryType<T>, allows ref struct
{
    private readonly T _items;
    private readonly ChunkEntities _entities;
    private readonly Entity _entity;

    private QueryWithEntity(T items, ChunkEntities entities, Entity entity)
    {
        _items = items;
        _entities = entities;
        _entity = entity;
    }

    public void Deconstruct(out T items, out Entity entity) { items = _items; entity = _entity; }

    static void IQueryType<QueryWithEntity<T>>.Describe(ref QueryDesc desc) => T.Describe(ref desc);
    static QueryWithEntity<T> IQueryType<QueryWithEntity<T>>.Bind(ChunkView chunk, uint version)
        => new(T.Bind(chunk, version), chunk.Entities, default);
    QueryWithEntity<T> IQueryType<QueryWithEntity<T>>.At(int row) => new(_items.At(row), default, _entities[row]);
}

public ref struct QueryEnumerable<T> where T : struct, IQueryType<T>, allows ref struct
{
    private QueryDesc _desc;

    internal QueryEnumerable(QueryDesc desc) => _desc = desc;

    public readonly QueryEnumerable<QueryWithEntity<T>> WithEntityAccess() => new(_desc);

    public QueryEnumerable<T> WithAny<T1, T2>() where T1 : unmanaged, IComponentData where T2 : unmanaged, IComponentData
    {
        _desc.AddAny(ComponentType<T1>.Value);
        _desc.AddAny(ComponentType<T2>.Value);
        return this;
    }

    public QueryEnumerable<T> WithDisabled<TComponent>() where TComponent : unmanaged, IEnableableComponent
    {
        _desc.AddDisabled(ComponentType<TComponent>.Value);
        return this;
    }

    public QueryEnumerable<T> WithPresent<TComponent>() where TComponent : unmanaged, IComponentData
    {
        _desc.AddPresent(ComponentType<TComponent>.Value);
        return this;
    }

    public QueryEnumerable<T> WithChangeFilter<TComponent>() where TComponent : unmanaged, IComponentData
    {
        _desc.AddAll(ComponentType<TComponent>.Value);
        _desc.AddChangeFilter(ComponentType<TComponent>.Value);
        return this;
    }

    public QueryEnumerable<T> WithAll<T1, T2>() where T1 : unmanaged, IComponentData where T2 : unmanaged, IComponentData
        => WithAll<T1>().WithAll<T2>();

    public QueryEnumerable<T> WithNone<T1, T2>() where T1 : unmanaged, IComponentData where T2 : unmanaged, IComponentData
        => WithNone<T1>().WithNone<T2>();

    public QueryEnumerable<T> WithAll<TComponent>() where TComponent : unmanaged, IComponentData
    {
        _desc.AddAll(ComponentType<TComponent>.Value);
        return this;
    }

    public QueryEnumerable<T> WithNone<TComponent>() where TComponent : unmanaged, IComponentData
    {
        _desc.AddNone(ComponentType<TComponent>.Value);
        return this;
    }

    public readonly Enumerator GetEnumerator()
    {
        var desc = _desc;
        T.Describe(ref desc);
        return new Enumerator(SystemAPI.Current, desc);
    }

    public unsafe ref struct Enumerator
    {
        private World? _world;
        private RunCursor _cursor;
        private T _columns;
        private int _row;

        internal Enumerator(World world, QueryDesc desc)
        {
            _cursor = new RunCursor(world.Storage.CreateQuery(desc).WithChangeVersion(world.LastSystemVersion));
            _world = world;
            world.ActiveQueries++;
        }

        public readonly T Current => _row < _cursor.RunEnd
            ? _columns.At(_row)
            : throw new InvalidOperationException("The query is not positioned on a row.");

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext() => ++_row < _cursor.RunEnd || NextRun();

        private bool NextRun()
        {
            if (_world == null || !_cursor.MoveNext()) return false;
            if (_cursor.NewChunk)
                _columns = T.Bind(new ChunkView(_cursor.Chunk, _cursor.Query), _cursor.World->GlobalVersion);
            _row = _cursor.RunStart;
            return true;
        }

        public void Dispose()
        {
            if (_world == null) return;
            _world.ActiveQueries--;
            _row = _cursor.RunEnd;
            _world = null;
        }
    }
}
