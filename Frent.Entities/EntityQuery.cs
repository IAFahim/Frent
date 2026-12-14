using System.Collections.Concurrent;
using Frent.Native;

namespace Unity.Entities;

public readonly struct ComponentType
{
    internal readonly Frent.Native.ComponentType Type;

    private ComponentType(Frent.Native.ComponentType type) => Type = type;
    public static implicit operator ComponentType(Type type)
    {
        if (!typeof(IComponentData).IsAssignableFrom(type) && !typeof(IBufferElementData).IsAssignableFrom(type))
            throw new ArgumentException($"{type} is not a component or buffer element.", nameof(type));
        return new(Frent.Native.ComponentType.FromType(type));
    }
    public static ComponentType ReadOnly<T>() where T : unmanaged => typeof(T);
    public static ComponentType ReadWrite<T>() where T : unmanaged => typeof(T);
}

public sealed partial class World
{
    // A query kept in an unmanaged system must never dereference a disposed world's storage.
    private static readonly ConcurrentDictionary<long, World> Owners = new();
    private static long _nextId;
    internal readonly long Id = Interlocked.Increment(ref _nextId);

    internal static World Resolve(long id)
    {
        var active = SystemAPI.ActiveWorld;
        if (active != null && active.Id == id) return active;
        if (!Owners.TryGetValue(id, out var world)) throw new ObjectDisposedException(nameof(World));
        return world;
    }
}

public readonly struct EntityQuery : IDisposable
{
    private readonly NativeQuery _query;
    private readonly long _owner;

    internal EntityQuery(World world, QueryDesc desc)
    {
        _owner = world.Id;
        _query = world.Storage.CreateQuery(desc);
    }

    internal NativeQuery For(World world) => world.Id == _owner ? _query :
        throw new InvalidOperationException("Query belongs to another world.");

    private NativeQuery Query
    {
        get
        {
            World.Resolve(_owner).CompleteJobs();
            return _query;
        }
    }

    public bool IsEmpty => Query.IsEmpty;
    public bool IsEmptyIgnoreFilter => CalculateEntityCountWithoutFiltering() == 0;
    public int CalculateEntityCount() => Query.CalculateEntityCount();
    public int CalculateEntityCountWithoutFiltering() => Query.CalculateEntityCountWithoutFiltering();
    public Entity GetSingletonEntity() => Query.GetSingletonEntity();
    public T GetSingleton<T>() where T : unmanaged, IComponentData => Query.GetSingleton<T>();
    public void Dispose() { } // Native queries are interned and owned by the world.
}

public ref struct SystemAPIQueryBuilder
{
    private QueryDesc _desc;

    public SystemAPIQueryBuilder WithAll<T>() where T : unmanaged
    {
        _desc.AddAll(ComponentType<T>.Value);
        return this;
    }

    public SystemAPIQueryBuilder WithAll<T1, T2>() where T1 : unmanaged where T2 : unmanaged
        => WithAll<T1>().WithAll<T2>();

    public SystemAPIQueryBuilder WithNone<T>() where T : unmanaged
    {
        _desc.AddNone(ComponentType<T>.Value);
        return this;
    }

    public SystemAPIQueryBuilder WithAny<T1, T2>() where T1 : unmanaged where T2 : unmanaged
    {
        _desc.AddAny(ComponentType<T1>.Value);
        _desc.AddAny(ComponentType<T2>.Value);
        return this;
    }

    public readonly EntityQuery Build() => new(SystemAPI.Current, _desc);
}

public static partial class SystemAPI
{
    public static SystemAPIQueryBuilder QueryBuilder() => new();
}

public readonly partial struct EntityManager
{
    public Entity CreateEntity(params ReadOnlySpan<ComponentType> types)
    {
        Span<Frent.Native.ComponentType> components = types.Length <= 64
            ? stackalloc Frent.Native.ComponentType[types.Length] : new Frent.Native.ComponentType[types.Length];
        for (int i = 0; i < types.Length; ++i) components[i] = types[i].Type;
        var storage = _world.StructuralAccess;
        unsafe
        {
            fixed (Frent.Native.ComponentType* ptr = components)
                return storage.CreateEntity(storage.GetOrCreateArchetype(ptr, types.Length));
        }
    }

    public void DestroyEntity(EntityQuery query) => _world.StructuralAccess.DestroyEntities(query.For(_world));
    public void AddComponent<T>(EntityQuery query) where T : unmanaged, IComponentData
        => _world.StructuralAccess.AddComponent<T>(query.For(_world));
    public void RemoveComponent<T>(EntityQuery query) where T : unmanaged, IComponentData
        => _world.StructuralAccess.RemoveComponent<T>(query.For(_world));

    public EntityQuery CreateEntityQuery(params ReadOnlySpan<ComponentType> types)
    {
        QueryDesc desc = default;
        foreach (var component in types) desc.AddAll(component.Type);
        return new(_world, desc);
    }
}
