using Arch.Core;
using Schedulers;
using AEntity = Arch.Core.Entity;
using AWorld = Arch.Core.World;

namespace Frent.HeadToHead.Libraries;

internal struct ArchMove : IForEach<Position, Velocity>
{
    public void Update(ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

internal struct ArchSum : IForEach<Position>
{
    public double Sum;
    public void Update(ref Position p) => Sum += (double)p.X + p.Y + p.Z;
}

/// <summary>Arch (genaray/Arch) from NuGet.</summary>
public sealed class ArchBench : IEcsBench
{
    public string Name => "Arch";

    private static readonly Dictionary<string, string> s_apis = new()
    {
        ["Iterate"] = "world.InlineQuery<ArchMove, Position, Velocity>(in desc, ref job) (struct IForEach<Position, Velocity>)",
        ["CreateDestroy"] = "world.Create(pos, vel); world.Destroy(e)",
        ["CreateDestroyBulk"] = "world.Create(Span<Entity>, in Signature, n) (default values); world.Destroy(in QueryDescription)",
        ["AddRemove"] = "world.Add(e, new Health()); world.Remove<Health>(e)",
        ["QueryWide"] = "world.Add(in QueryDescription, new Tag()) / world.Remove<Tag>(in QueryDescription)",
        ["MultithreadIterate"] = "world.InlineParallelQuery<ArchMove, Position, Velocity>(in desc, ref job) on World.SharedJobScheduler = new JobScheduler(0 = all cores, default idle policy)",
        ["Memory"] = "world.Create(pos, vel)",
    };
    public IReadOnlyDictionary<string, string> Apis => s_apis;

    private static readonly object s_schedulerLock = new();
    private static JobScheduler? s_scheduler;

    private static readonly QueryDescription s_posVel = Desc(static (ref QueryDescription q) => q.WithAll<Position, Velocity>());
    private static readonly QueryDescription s_pos = Desc(static (ref QueryDescription q) => q.WithAll<Position>());
    private static readonly QueryDescription s_health = Desc(static (ref QueryDescription q) => q.WithAll<Health>());
    private static readonly QueryDescription s_noTag = Desc(static (ref QueryDescription q) => q.WithAll<Position>().WithNone<Tag>());
    private static readonly QueryDescription s_tagged = Desc(static (ref QueryDescription q) => q.WithAll<Position, Tag>());

    private delegate void Configure(ref QueryDescription q);
    private static QueryDescription Desc(Configure configure)
    {
        var q = new QueryDescription();
        configure(ref q);
        return q;
    }
    private static readonly Signature s_posVelSig = new(Component<Position>.ComponentType, Component<Velocity>.ComponentType);

    private AWorld? _world;
    private AEntity[] _entities = [];
    private int _stored;
    private AEntity _probe;

    private AWorld W => _world ?? throw new InvalidOperationException("no world");

    public void NewWorld()
    {
        DisposeWorld();
        _world = AWorld.Create();
    }

    public void DisposeWorld()
    {
        if (_world is not null) AWorld.Destroy(_world);
        _world = null;
        _stored = 0;
        _probe = default;
    }

    public void Dispose() => DisposeWorld();

    public int EntityCount => W.Size;

    public void Reserve(int n)
    {
        if (_entities.Length < n) _entities = new AEntity[n];
    }

    public void CreateStored(int n)
    {
        AWorld w = W;
        AEntity[] es = _entities;
        for (int i = 0; i < n; i++)
            es[i] = w.Create(new Position(i, 0, 0), new Velocity(1, 1, 1));
        _stored = n;
        _probe = es[0];
    }

    public void DestroyStored()
    {
        AWorld w = W;
        AEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            w.Destroy(es[i]);
        _stored = 0;
    }

    public void CreateUnstored(int start, int n)
    {
        AWorld w = W;
        for (int i = 0; i < n; i++)
            w.Create(new Position(start + i, 0, 0), new Velocity(1, 1, 1));
    }

    public bool HasBulk => true;

    public void CreateBulk(int n) => W.Create(_entities.AsSpan(0, n), in s_posVelSig, n);

    public void DestroyBulk() => W.Destroy(in s_posVel);

    public void PrepareIterate() { }

    public void Iterate()
    {
        var job = default(ArchMove);
        W.InlineQuery<ArchMove, Position, Velocity>(in s_posVel, ref job);
    }

    public double Checksum()
    {
        var sum = default(ArchSum);
        W.InlineQuery<ArchSum, Position>(in s_pos, ref sum);
        return sum.Sum;
    }

    public float Probe() => W.Get<Position>(_probe).X;

    public bool HasParallel => true;

    public void PopulateParallel(int n)
    {
        NewWorld();
        Reserve(n);
        CreateStored(n);
    }

    public void PrepareParallel()
    {
        lock (s_schedulerLock)
        {
            if (s_scheduler is null)
            {
                s_scheduler = new JobScheduler(0, null);
                AWorld.SharedJobScheduler = s_scheduler;
            }
        }
    }

    public void IterateParallel()
    {
        var job = default(ArchMove);
        W.InlineParallelQuery<ArchMove, Position, Velocity>(in s_posVel, ref job);
    }

    public double ChecksumParallel() => Checksum();

    public void AddHealthStored()
    {
        AWorld w = W;
        AEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            w.Add(es[i], new Health());
    }

    public void RemoveHealthStored()
    {
        AWorld w = W;
        AEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            w.Remove<Health>(es[i]);
    }

    public int CountHealth() => W.CountEntities(in s_health);

    public void PrepareQueryWide() { }

    public void TagByQuery() => W.Add(in s_noTag, new Tag());

    public void UntagByQuery() => W.Remove<Tag>(in s_tagged);

    public int CountTagged() => W.CountEntities(in s_tagged);
}
