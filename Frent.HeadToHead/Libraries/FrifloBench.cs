using Friflo.Engine.ECS;
using FEntity = Friflo.Engine.ECS.Entity;

namespace Frent.HeadToHead.Libraries;

// Friflo needs its marker interfaces, so these mirror Position / Velocity / Health / Tag field for field.
public struct FPosition : IComponent
{
    public float X, Y, Z;
    public FPosition(float x, float y, float z) { X = x; Y = y; Z = z; }
}

public struct FVelocity : IComponent
{
    public float X, Y, Z;
    public FVelocity(float x, float y, float z) { X = x; Y = y; Z = z; }
}

public struct FHealth : IComponent
{
    public int Value;
}

public struct FTag : ITag
{
}

/// <summary>Friflo.Engine.ECS from NuGet.</summary>
public sealed class FrifloBench : IEcsBench
{
    public string Name => "Friflo";

    private static readonly Dictionary<string, string> s_apis = new()
    {
        ["Iterate"] = "foreach (var (pos, vel, _) in query.Chunks) span loop over pos.Span / vel.Span",
        ["CreateDestroy"] = "store.CreateEntity(pos, vel); entity.DeleteEntity()",
        ["CreateDestroyBulk"] = "archetype.CreateEntities(n) (default values); no bulk delete API, so entity.DeleteEntity() per created entity",
        ["AddRemove"] = "entity.AddComponent(new FHealth()); entity.RemoveComponent<FHealth>()",
        ["QueryWide"] = "query.Entities.ApplyBatch(new EntityBatch().AddTag<FTag>()) / .RemoveTag<FTag>()",
        ["MultithreadIterate"] = "query.ForEach((pos, vel, _) => span loop).RunParallel() with new EntityStore { JobRunner = new ParallelJobRunner(Environment.ProcessorCount) }",
        ["Memory"] = "store.CreateEntity(pos, vel)",
    };
    public IReadOnlyDictionary<string, string> Apis => s_apis;

    private static readonly object s_runnerLock = new();
    private static ParallelJobRunner? s_runner;

    private EntityStore? _store;
    private FEntity[] _entities = [];
    private int _stored;
    private ArchetypeQuery<FPosition, FVelocity>? _move;
    private ArchetypeQuery<FPosition>? _noTag, _tagged;
    private ArchetypeQuery<FHealth>? _health;
    private EntityBatch? _addTag, _removeTag;
    private QueryJob<FPosition, FVelocity>? _job;
    private Archetype? _posVel;
    private Entities _bulk;
    private FEntity _probe;

    private EntityStore S => _store ?? throw new InvalidOperationException("no world");

    public void NewWorld()
    {
        DisposeWorld();
        _store = new EntityStore();
    }

    public void DisposeWorld()
    {
        _store = null;
        _stored = 0;
        _move = null; _noTag = _tagged = null; _health = null;
        _addTag = _removeTag = null; _job = null; _posVel = null;
        _bulk = default;
        _probe = default;
    }

    public void Dispose() => DisposeWorld();

    public int EntityCount => S.Count;

    public void Reserve(int n)
    {
        if (_entities.Length < n) _entities = new FEntity[n];
    }

    public void CreateStored(int n)
    {
        EntityStore s = S;
        FEntity[] es = _entities;
        for (int i = 0; i < n; i++)
            es[i] = s.CreateEntity(new FPosition(i, 0, 0), new FVelocity(1, 1, 1));
        _stored = n;
        _probe = es[0];
    }

    public void DestroyStored()
    {
        FEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            es[i].DeleteEntity();
        _stored = 0;
    }

    public void CreateUnstored(int start, int n)
    {
        EntityStore s = S;
        for (int i = 0; i < n; i++)
            s.CreateEntity(new FPosition(start + i, 0, 0), new FVelocity(1, 1, 1));
    }

    public bool HasBulk => true;

    public void PrepareBulk() => _posVel = S.GetArchetype(ComponentTypes.Get<FPosition, FVelocity>());

    public void CreateBulk(int n)
    {
        _posVel ??= S.GetArchetype(ComponentTypes.Get<FPosition, FVelocity>());
        _bulk = _posVel.CreateEntities(n);
    }

    public void DestroyBulk()
    {
        foreach (FEntity e in _bulk)
            e.DeleteEntity();
        _bulk = default;
    }

    public void PrepareIterate() => _move = S.Query<FPosition, FVelocity>();

    public void Iterate()
    {
        foreach (var (pos, vel, _) in _move!.Chunks)
        {
            Span<FPosition> ps = pos.Span;
            Span<FVelocity> vs = vel.Span.Slice(0, ps.Length);
            for (int i = 0; i < ps.Length; i++)
            {
                ref FPosition p = ref ps[i];
                FVelocity v = vs[i];
                p.X += v.X; p.Y += v.Y; p.Z += v.Z;
            }
        }
    }

    public double Checksum()
    {
        double sum = 0;
        foreach (var (pos, _) in S.Query<FPosition>().Chunks)
            foreach (ref FPosition p in pos.Span)
                sum += (double)p.X + p.Y + p.Z;
        return sum;
    }

    public float Probe() => _probe.GetComponent<FPosition>().X;

    public bool HasParallel => true;

    private static ParallelJobRunner Runner
    {
        get
        {
            lock (s_runnerLock)
                return s_runner ??= new ParallelJobRunner(Environment.ProcessorCount, "friflo-h2h");
        }
    }

    public void PopulateParallel(int n)
    {
        DisposeWorld();
        _store = new EntityStore { JobRunner = Runner }; // JobRunner is init-only
        Reserve(n);
        CreateStored(n);
    }

    public void PrepareParallel()
    {
        PrepareIterate();
        _job = _move!.ForEach(static (pos, vel, _) =>
        {
            Span<FPosition> ps = pos.Span;
            Span<FVelocity> vs = vel.Span.Slice(0, ps.Length);
            for (int i = 0; i < ps.Length; i++)
            {
                ref FPosition p = ref ps[i];
                FVelocity v = vs[i];
                p.X += v.X; p.Y += v.Y; p.Z += v.Z;
            }
        });
    }

    public void IterateParallel() => _job!.RunParallel();

    public double ChecksumParallel() => Checksum();

    public void AddHealthStored()
    {
        FEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            es[i].AddComponent(new FHealth());
    }

    public void RemoveHealthStored()
    {
        FEntity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            es[i].RemoveComponent<FHealth>();
    }

    public int CountHealth() => (_health ??= S.Query<FHealth>()).Count;

    public void PrepareQueryWide()
    {
        var tags = Tags.Get<FTag>();
        _noTag = S.Query<FPosition>().WithoutAllTags(tags);
        _tagged = S.Query<FPosition>().AllTags(tags);
        _addTag = new EntityBatch().AddTag<FTag>();
        _removeTag = new EntityBatch().RemoveTag<FTag>();
    }

    public void TagByQuery() => _noTag!.Entities.ApplyBatch(_addTag!);

    public void UntagByQuery() => _tagged!.Entities.ApplyBatch(_removeTag!);

    public int CountTagged() => _tagged!.Count;
}
