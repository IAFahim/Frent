using System.ComponentModel;
using Native = Frent.Native;

namespace Unity.Entities;

internal readonly struct LookupScope(World world)
{
    private readonly long _id = world.Id;
    private readonly ulong _version = world.StructuralVersion;

    internal World Check()
    {
        var owner = World.Resolve(_id);
        if (_version != owner.StructuralVersion)
            throw new InvalidOperationException("Update the lookup after structural changes.");
        if (SystemAPI.ActiveWorld == owner) owner.CompleteJobs();
        return owner;
    }

    internal void Validate(World owner, bool readOnly, bool requireReadOnly)
    {
        if (owner.Id != _id || owner.StructuralVersion != _version)
            throw new InvalidOperationException("Update the lookup for this world before scheduling.");
        if (requireReadOnly && !readOnly)
            throw new InvalidOperationException("Parallel jobs and [ReadOnly] fields require a read-only lookup.");
    }
}

public struct ComponentLookup<T> where T : unmanaged, IComponentData
{
    private readonly Native.ComponentLookup<T> _lookup;
    private readonly LookupScope _scope;

    internal ComponentLookup(World world, bool isReadOnly)
    {
        _lookup = world.Storage.GetComponentLookup<T>(isReadOnly);
        _scope = new(world);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public readonly void ValidateForJob(World world, bool requireReadOnly)
        => _scope.Validate(world, _lookup.IsReadOnly, requireReadOnly);

    public void Update(ref SystemState state) => this = state.GetComponentLookup<T>(_lookup.IsReadOnly);
    public readonly bool HasComponent(Entity entity)
    {
        _scope.Check();
        return _lookup.HasComponent(entity.Handle);
    }

    public readonly bool TryGetComponent(Entity entity, out T value)
    {
        _scope.Check();
        return _lookup.TryGetComponent(entity.Handle, out value);
    }

    public readonly T this[Entity entity]
    {
        get => TryGetComponent(entity, out var value) ? value :
            throw new InvalidOperationException("Entity is missing the component.");
        set
        {
            if (_lookup.IsReadOnly) throw new InvalidOperationException("This lookup is read-only.");
            if (!HasComponent(entity)) throw new InvalidOperationException("Entity is missing the component.");
            _lookup.SetComponent(entity.Handle, value);
        }
    }
}

public struct BufferLookup<T> where T : unmanaged, IBufferElementData
{
    private readonly Native.BufferLookup<T> _lookup;
    private readonly LookupScope _scope;

    internal BufferLookup(World world, bool isReadOnly)
    {
        _lookup = world.Storage.GetBufferLookup<T>(isReadOnly);
        _scope = new(world);
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    public readonly void ValidateForJob(World world, bool requireReadOnly)
        => _scope.Validate(world, _lookup.IsReadOnly, requireReadOnly);

    public void Update(ref SystemState state) => this = state.GetBufferLookup<T>(_lookup.IsReadOnly);
    public readonly bool HasBuffer(Entity entity)
    {
        _scope.Check();
        return _lookup.HasBuffer(entity.Handle);
    }

    public readonly DynamicBuffer<T> this[Entity entity]
    {
        get
        {
            var world = _scope.Check();
            var buffer = _lookup[entity.Handle];
            return SystemAPI.ActiveWorld == world ? new(buffer, _lookup.IsReadOnly, world) : new(buffer, _lookup.IsReadOnly);
        }
    }
}

public partial struct SystemState
{
    public readonly ComponentLookup<T> GetComponentLookup<T>(bool isReadOnly = false) where T : unmanaged, IComponentData
        => new(_world, isReadOnly);
    public readonly BufferLookup<T> GetBufferLookup<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
        => new(_world, isReadOnly);
}

public static partial class SystemAPI
{
    public static ComponentLookup<T> GetComponentLookup<T>(bool isReadOnly = false) where T : unmanaged, IComponentData
        => new(Current, isReadOnly);
    public static BufferLookup<T> GetBufferLookup<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
        => new(Current, isReadOnly);
}
