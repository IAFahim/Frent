using Native = Frent.Native;

namespace Unity.Entities;

public interface IComponentData { }
public interface IEnableableComponent : Native.IEnableableComponent { }

public readonly record struct Entity
{
    internal readonly Native.Entity Handle;
    private Entity(Native.Entity handle) => Handle = handle;
    public static Entity Null => default;
    public int Index => Handle.Index;
    public int Version => Handle.Version;
    public static implicit operator Entity(Native.Entity handle) => new(handle);
}

public readonly partial struct EntityManager
{
    private readonly World _world;
    internal World Owner => _world;
    internal EntityManager(World world) => _world = world;

    public Entity CreateEntity() => _world.StructuralAccess.CreateEntity();
    public Entity Instantiate(Entity source) => _world.StructuralAccess.Instantiate(source.Handle);
    public void DestroyEntity(Entity entity) => _world.StructuralAccess.DestroyEntity(entity.Handle);
    public bool Exists(Entity entity) => _world.Storage.Exists(entity.Handle);

    public bool HasComponent<T>(Entity entity) where T : unmanaged, IComponentData
        => _world.Storage.HasComponent<T>(entity.Handle);

    public bool AddComponentData<T>(Entity entity, T value) where T : unmanaged, IComponentData
    {
        bool added = !HasComponent<T>(entity);
        _world.StructuralAccess.AddComponent(entity.Handle, value);
        return added;
    }

    public bool AddComponent<T>(Entity entity) where T : unmanaged, IComponentData
    {
        if (HasComponent<T>(entity)) return false;
        _world.StructuralAccess.AddComponent<T>(entity.Handle);
        return true;
    }

    public bool RemoveComponent<T>(Entity entity) where T : unmanaged, IComponentData
    {
        if (!HasComponent<T>(entity)) return false;
        _world.StructuralAccess.RemoveComponent<T>(entity.Handle);
        return true;
    }

    public T GetComponentData<T>(Entity entity) where T : unmanaged, IComponentData
        => _world.Storage.GetComponent<T>(entity.Handle);

    public void SetComponentData<T>(Entity entity, T value) where T : unmanaged, IComponentData
        => _world.Storage.SetComponent(entity.Handle, value);

    public void SetComponentEnabled<T>(Entity entity, bool enabled) where T : unmanaged, IEnableableComponent
        => _world.Storage.SetComponentEnabled<T>(entity.Handle, enabled);

    public bool IsComponentEnabled<T>(Entity entity) where T : unmanaged, IEnableableComponent
        => _world.Storage.IsComponentEnabled<T>(entity.Handle);
}
