using Frent.Native;
using NEntity = Frent.Native.Entity;

namespace Frent.HeadToHead.Libraries;

internal struct NativeMove : IForEach<Position, Velocity>
{
    public void Execute(ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

internal struct NativeSum : IForEach<Position>
{
    public double Sum;
    public void Execute(ref Position p) => Sum += (double)p.X + p.Y + p.Z;
}

/// <summary>Frent.Native (this repository's Frent.Native/): unmanaged archetype ECS with 16 KiB chunks.</summary>
public sealed class NativeBench : IEcsBench
{
    public string Name => "Frent.Native";

    private static readonly Dictionary<string, string> s_apis = new()
    {
        ["Iterate"] = "query.ForEach<NativeMove, Position, Velocity>(ref job) (struct IForEach<Position, Velocity>)",
        ["CreateDestroy"] = "world.CreateEntity(pos, vel); world.DestroyEntity(e)",
        ["CreateDestroyBulk"] = "world.CreateEntities(archetype, n) (zeroed); world.DestroyEntities(query)",
        ["AddRemove"] = "world.AddComponent(e, new Health()); world.RemoveComponent<Health>(e)",
        ["QueryWide"] = "world.AddComponent<Tag>(query) / world.RemoveComponent<Tag>(query) (chunks relabelled in place)",
        ["MultithreadIterate"] = "query.ScheduleParallelForEach<NativeMove, Position, Velocity>(job) (default ScheduleOptions: all cores, runs inline below 16,384 entities per thread)",
        ["Memory"] = "world.CreateEntity(pos, vel)",
    };
    public IReadOnlyDictionary<string, string> Apis => s_apis;

    private NativeWorld _world;
    private NEntity[] _entities = [];
    private int _stored;
    private NativeQuery _move, _all, _noTag, _tagged, _health;
    private Archetype _posVel;
    private bool _hasArchetype;
    private NEntity _probe;

    public void NewWorld()
    {
        DisposeWorld();
        _world = NativeWorld.Create();
    }

    public void DisposeWorld()
    {
        if (_world.IsCreated) _world.Dispose();
        _world = default;
        _stored = 0;
        _move = _all = _noTag = _tagged = _health = default;
        _hasArchetype = false;
        _probe = default;
    }

    public void Dispose() => DisposeWorld();

    public int EntityCount => _world.EntityCount;

    public void Reserve(int n)
    {
        if (_entities.Length < n) _entities = new NEntity[n];
    }

    public void CreateStored(int n)
    {
        NativeWorld w = _world;
        NEntity[] es = _entities;
        for (int i = 0; i < n; i++)
            es[i] = w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        _stored = n;
        _probe = es[0];
    }

    public void DestroyStored()
    {
        NativeWorld w = _world;
        NEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            w.DestroyEntity(es[i]);
        _stored = 0;
    }

    public void CreateUnstored(int start, int n)
    {
        NativeWorld w = _world;
        for (int i = 0; i < n; i++)
            w.CreateEntity(new Position(start + i, 0, 0), new Velocity(1, 1, 1));
    }

    public bool HasBulk => true;

    /// <summary>Archetype and query lookups happen here, outside the timed region.</summary>
    public void PrepareBulk()
    {
        _posVel = _world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        _hasArchetype = true;
        _all = _world.Query().With<Position>().With<Velocity>().Build();
    }

    public void CreateBulk(int n)
    {
        if (!_hasArchetype) PrepareBulk();
        _world.CreateEntities(_posVel, n);
    }

    public void DestroyBulk() => _world.DestroyEntities(_all);

    public void PrepareIterate()
    {
        _move = _world.Query().With<Position>().With<Velocity>().Build();
    }

    public void Iterate()
    {
        var job = default(NativeMove);
        _move.ForEach<NativeMove, Position, Velocity>(ref job);
    }

    public double Checksum()
    {
        NativeQuery q = _world.Query().With<Position>().Build();
        var sum = default(NativeSum);
        q.ForEach<NativeSum, Position>(ref sum);
        return sum.Sum;
    }

    public float Probe() => _world.GetComponent<Position>(_probe).X;

    public bool HasParallel => true;

    public void PopulateParallel(int n)
    {
        NewWorld();
        Reserve(n);
        CreateStored(n);
    }

    public void PrepareParallel() => PrepareIterate();

    public void IterateParallel() => _move.ScheduleParallelForEach<NativeMove, Position, Velocity>(default);

    public double ChecksumParallel() => Checksum();

    public void AddHealthStored()
    {
        NativeWorld w = _world;
        NEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            w.AddComponent(es[i], new Health());
    }

    public void RemoveHealthStored()
    {
        NativeWorld w = _world;
        NEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            w.RemoveComponent<Health>(es[i]);
    }

    public int CountHealth()
    {
        if (!_health.IsCreated) _health = _world.Query().With<Health>().Build();
        return _health.CalculateEntityCount();
    }

    public void PrepareQueryWide()
    {
        _noTag = _world.Query().With<Position>().Without<Tag>().Build();
        _tagged = _world.Query().With<Position>().With<Tag>().Build();
    }

    public void TagByQuery() => _world.AddComponent<Tag>(_noTag);

    public void UntagByQuery() => _world.RemoveComponent<Tag>(_tagged);

    public int CountTagged() => _tagged.CalculateEntityCount();
}
