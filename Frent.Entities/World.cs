using Frent.Native;
using Unity.Core;
using JobHandle = Unity.Jobs.JobHandle;

namespace Unity.Entities;

public interface ISystem
{
    void OnCreate(ref SystemState state) { }
    void OnUpdate(ref SystemState state) { }
    void OnDestroy(ref SystemState state) { }
}

public partial struct SystemState
{
    private readonly World _world;
    private List<NativeQuery>? _requirements;

    internal SystemState(World world)
    {
        _world = world;
        Enabled = true;
    }

    public bool Enabled { get; set; }
    public uint LastSystemVersion { get; internal set; }
    public readonly uint GlobalSystemVersion => _world.Version;
    public JobHandle Dependency { readonly get => _world.Dependency; set => _world.Dependency = value; }
    public readonly EntityManager EntityManager => _world.EntityManager;
    public readonly WorldUnmanaged WorldUnmanaged => new(_world);
    public readonly TimeData Time => _world.Time;
    public readonly void CompleteDependency() => Dependency.Complete();

    public void RequireForUpdate<T>() where T : unmanaged, IComponentData
    {
        if (typeof(T) == typeof(EndSimulationEntityCommandBufferSystem.Singleton)) return;
        Require(_world.Storage.Query().With<T>().Build());
    }

    public void RequireForUpdate(EntityQuery query) => Require(query.For(_world));

    private void Require(NativeQuery query)
    {
        _requirements ??= [];
        if (!_requirements.Contains(query)) _requirements.Add(query);
    }

    internal readonly bool ShouldRun()
    {
        if (!Enabled) return false;
        if (_requirements != null)
            foreach (var query in _requirements)
                if (query.CalculateEntityCountWithoutFiltering() == 0) return false;
        return true;
    }
}

/// <summary>A single-owner simulation. Jobs finish before the tick returns.</summary>
public sealed partial class World : IDisposable
{
    // Box each system once so its fields persist across all three callbacks.
    private sealed class Entry(ISystem system, World world)
    {
        internal readonly ISystem System = system;
        internal SystemState State = new(world);
    }

    private readonly List<Entry> _systems = [];
    private readonly Dictionary<Type, NativeQuery> _queries = [];
    private NativeWorld _storage = NativeWorld.Create();
    private int _busy;

    public World(string name)
    {
        Name = name;
        Owners.TryAdd(Id, this);
        EntityManager = new EntityManager(this);
    }

    public string Name { get; }
    public EntityManager EntityManager { get; }
    public WorldUnmanaged Unmanaged => new(this);
    public TimeData Time { get; private set; }
    public bool IsCreated => _storage.IsCreated;

    internal int ActiveQueries;

    internal uint Version => _storage.GlobalVersion;
    internal ulong BufferVersion;
    internal ulong StructuralVersion;
    internal uint LastSystemVersion;

    internal NativeWorld StructuralAccess
    {
        get
        {
            if (ActiveQueries != 0)
                throw new InvalidOperationException("Structural changes during an active query or job invalidate component references.");
            var storage = Storage; // Complete readers before invalidating their lookups.
            BufferVersion++;
            StructuralVersion++;
            return storage;
        }
    }

    internal NativeWorld Storage
    {
        get
        {
            ObjectDisposedException.ThrowIf(!IsCreated, this);
            CompleteJobs();
            return _storage;
        }
    }

    internal NativeQuery JobQuery<T>() where T : struct, IJobEntity
    {
        if (!_queries.TryGetValue(typeof(T), out var query))
        {
            query = _storage.CreateQuery(T.GetQueryDesc());
            _queries.Add(typeof(T), query);
        }
        return query;
    }

    public void AddSystem<T>() where T : unmanaged, ISystem
    {
        World? previous = Enter();
        try { Register(new T()); }
        finally { Leave(previous); }
    }

    public void Update(float deltaTime)
    {
        World? previous = Enter();
        try
        {
            if (_order == null) BuildOrder();
            Time = new TimeData(Time.ElapsedTime + deltaTime, deltaTime);
            for (int i = 0; i < _order!.Length; ++i)
            {
                if (i == _endOfSimulation) FlushCommands(true);
                var entry = _order[i];
                if (!entry.State.ShouldRun()) continue;
                _storage.IncrementVersion();
                LastSystemVersion = entry.State.LastSystemVersion;
                entry.System.OnUpdate(ref entry.State);
                entry.State.LastSystemVersion = _storage.GlobalVersion;
            }
            if (_endOfSimulation == _order.Length) FlushCommands(true);
            _storage.IncrementVersion();
        }
        catch
        {
            FlushCommands(false);
            throw;
        }
        finally { Leave(previous); }
    }

    private World? Enter()
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0)
            throw new InvalidOperationException("This world is already running a system.");
        if (IsCreated) return SystemAPI.Swap(this);
        Volatile.Write(ref _busy, 0);
        throw new ObjectDisposedException(nameof(World));
    }

    private void Leave(World? previous)
    {
        try { CompleteJobs(); }
        finally
        {
            SystemAPI.Swap(previous);
            Volatile.Write(ref _busy, 0);
        }
    }

    public void Dispose()
    {
        if (!IsCreated) return;
        World? previous = Enter();
        List<Exception>? errors = null;
        try
        {
            for (int i = _systems.Count - 1; i >= 0; --i)
            {
                Entry entry = _systems[i];
                try { entry.System.OnDestroy(ref entry.State); }
                catch (Exception e) { (errors ??= []).Add(e); }
            }
        }
        finally
        {
            try { CompleteJobs(); }
            finally
            {
                foreach (var slot in _endSimulation) slot.Release();
                Owners.TryRemove(Id, out _);
                try { _storage.Dispose(); }
                finally { Leave(previous); }
            }
        }
        if (errors != null) throw new AggregateException(errors);
    }
}

public static partial class SystemAPI
{
    [ThreadStatic] private static World? _current;

    internal static World? Swap(World? world)
    {
        var previous = _current;
        _current = world;
        return previous;
    }

    internal static World? ActiveWorld => _current;
    internal static World Current => _current ??
        throw new InvalidOperationException("SystemAPI requires an active system callback.");

    public static TimeData Time => Current.Time;
    public static bool HasSingleton<T>() where T : unmanaged, IComponentData
        => typeof(T) == typeof(EndSimulationEntityCommandBufferSystem.Singleton) ? Current.IsCreated : Current.Storage.HasSingleton<T>();
    public static T GetSingleton<T>() where T : unmanaged, IComponentData
    {
        var world = Current;
        return typeof(T) == typeof(EndSimulationEntityCommandBufferSystem.Singleton) ? default : world.Storage.GetSingleton<T>();
    }
    public static void SetSingleton<T>(T value) where T : unmanaged, IComponentData => Current.Storage.SetSingleton(value);
    public static bool TryGetSingleton<T>(out T value) where T : unmanaged, IComponentData
    {
        if (typeof(T) != typeof(EndSimulationEntityCommandBufferSystem.Singleton)) return Current.Storage.TryGetSingleton(out value);
        value = default;
        return Current.IsCreated;
    }
    public static Entity GetSingletonEntity<T>() where T : unmanaged, IComponentData => Current.Storage.GetSingletonEntity<T>();
    public static bool Exists(Entity entity) => Current.EntityManager.Exists(entity);
    public static bool HasComponent<T>(Entity entity) where T : unmanaged, IComponentData => Current.EntityManager.HasComponent<T>(entity);
    public static T GetComponent<T>(Entity entity) where T : unmanaged, IComponentData => Current.EntityManager.GetComponentData<T>(entity);
    public static void SetComponent<T>(Entity entity, T value) where T : unmanaged, IComponentData => Current.EntityManager.SetComponentData(entity, value);
}
