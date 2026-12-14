// Shared component benchmarks, written against the fixed API in the shared components brief (NativeWorld
// Add/Set/RemoveSharedComponent incl. bulk by query, QueryBuilder WithSharedComponent / WithoutSharedComponent /
// WithSharedComponentFilter, NativeQuery.SetSharedComponentFilter, ChunkView.GetSharedComponent<T>(), ECB
// SetSharedComponent). Compiled only with FRENT_SHARED (dotnet build -p:FrentShared=true) until shared components are
// merged; the integrator then removes the #if and the FrentShared switch in the csproj.
#if FRENT_SHARED
using BenchmarkDotNet.Attributes;

namespace Frent.Native.Benchmarks;

/// <summary>Shared component used by the benchmarks (one archetype per value).</summary>
public struct Team : ISharedComponentData
{
    public int Value;
    public Team(int v) => Value = v;
}

// ------------------------------------------------------------------------------------------------ jobs

public struct SharedMoveForEach : IForEach<Position, Velocity>
{
    public void Execute(ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

/// <summary>Naive baseline: visits every entity and compares a per-entity id.</summary>
public struct NaiveTeamFilterForEach : IForEach<Position, Velocity, TeamId>
{
    public int Wanted;

    public void Execute(ref Position p, ref Velocity v, ref TeamId t)
    {
        if (t.Value != Wanted) return;
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

public unsafe struct SharedMoveChunkJob : IChunkJob
{
    public ComponentType Pos, Vel;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(Pos);
        Velocity* v = chunk.GetComponents<Velocity>(Vel);
        int n = chunk.Count;
        for (int i = 0; i < n; i++)
        {
            p[i].X += v[i].X; p[i].Y += v[i].Y; p[i].Z += v[i].Z;
        }
    }
}

/// <summary>Reads the chunk's shared value once per chunk (group-by-value pattern).</summary>
public struct SharedValuePerChunkJob : IChunkJob
{
    public long Sum;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        => Sum += (long)chunk.GetSharedComponent<Team>().Value * chunk.Count;
}

public unsafe struct WriteTeamIdChunkJob : IChunkJob
{
    public ComponentType Id;
    public int Value;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        TeamId* t = chunk.GetComponents<TeamId>(Id);
        int n = chunk.Count;
        for (int i = 0; i < n; i++) t[i].Value = Value;
    }
}

// ------------------------------------------------------------------------------------------------ iteration

/// <summary>
/// 100k entities (Position, Velocity) split evenly across <see cref="Values"/> shared values of <see cref="Team"/>
/// (values 1..Values, contiguous groups). A filter on one value visits only that value's chunks; the naive baseline
/// is a second world with a per-entity <see cref="TeamId"/> that visits all 100k entities and compares.
/// </summary>
[MemoryDiagnoser]
public class SharedComponentIterationBenchmarks
{
    public const int EntityCount = 100_000;
    public const int FilterValue = 3;

    [Params(16, 256)]
    public int Values;

    private NativeWorld _world;
    private NativeWorld _naiveWorld;
    private NativeQuery _filtered;
    private NativeQuery _switching;
    private NativeQuery _all;
    private NativeQuery _naive;
    private SharedMoveForEach _move;
    private SharedMoveChunkJob _moveChunks;
    private NaiveTeamFilterForEach _naiveJob;
    private SharedValuePerChunkJob _perChunk;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(EntityCount);
        _naiveWorld = NativeWorld.Create(EntityCount);
        var plain = _world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        var naiveArch = _naiveWorld.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value, ComponentType<TeamId>.Value);
        var unlabeled = _world.Query().With<Position>().WithoutSharedComponent<Team>().Build();

        int per = EntityCount / Values;
        for (int v = 1; v <= Values; v++)
        {
            int count = v == Values ? EntityCount - per * (Values - 1) : per;
            _world.CreateEntities(plain, count);
            _world.AddSharedComponent(unlabeled, new Team(v)); // only the batch just created lacks Team

            var es = new Entity[count];
            _naiveWorld.CreateEntities(naiveArch, es);
            foreach (var e in es) _naiveWorld.SetComponent(e, new TeamId(v));
        }

        _filtered = _world.Query().With<Position>().With<Velocity>().WithSharedComponentFilter(new Team(FilterValue)).Build();
        _switching = _world.Query().With<Position>().With<Velocity>().WithSharedComponent<Team>().Build();
        _all = _world.Query().With<Position>().With<Velocity>().WithSharedComponent<Team>().Build();
        _naive = _naiveWorld.Query().With<Position>().With<Velocity>().With<TeamId>().Build();

        if (_all.CalculateEntityCount() != EntityCount) throw new InvalidOperationException("setup: entity count");
        if (_filtered.CalculateEntityCount() != per) throw new InvalidOperationException("setup: filtered count");
        if (_world.GetSharedValueIndex(new Team(FilterValue)) < 0) throw new InvalidOperationException("setup: value not interned");

        _moveChunks = new SharedMoveChunkJob { Pos = ComponentType<Position>.Value, Vel = ComponentType<Velocity>.Value };
        _naiveJob = new NaiveTeamFilterForEach { Wanted = FilterValue };
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _world.Dispose();
        _naiveWorld.Dispose();
    }

    [Benchmark(Baseline = true, Description = "naive: all 100k, compare per-entity TeamId")]
    public void Naive_PerEntityCompare() => _naive.ForEach<NaiveTeamFilterForEach, Position, Velocity, TeamId>(ref _naiveJob);

    [Benchmark(Description = "shared filter on one value, ForEach")]
    public void SharedFilter_ForEach() => _filtered.ForEach<SharedMoveForEach, Position, Velocity>(ref _move);

    [Benchmark(Description = "shared filter on one value, RunChunks")]
    public void SharedFilter_RunChunks() => _filtered.RunChunks(ref _moveChunks);

    [Benchmark(Description = "SetSharedComponentFilter over all values + ForEach each")]
    public void SharedFilter_SwitchAllValues()
    {
        for (int v = 1; v <= Values; v++)
        {
            _switching.SetSharedComponentFilter(new Team(v));
            _switching.ForEach<SharedMoveForEach, Position, Velocity>(ref _move);
        }
        _switching.ResetFilter();
    }

    [Benchmark(Description = "no filter: all 100k, ForEach")]
    public void AllValues_ForEach() => _all.ForEach<SharedMoveForEach, Position, Velocity>(ref _move);

    [Benchmark(Description = "no filter: ChunkView.GetSharedComponent per chunk")]
    public long AllValues_SharedValuePerChunk()
    {
        _perChunk.Sum = 0;
        _all.RunChunks(ref _perChunk);
        return _perChunk.Sum;
    }
}

// ------------------------------------------------------------------------------------------------ per entity

/// <summary>
/// Per-entity shared component changes on 10k entities; times are per entity (OperationsPerInvoke = 10k). The baseline
/// writes a per-entity id (non-structural); a shared value change moves the entity to another archetype.
/// </summary>
[MemoryDiagnoser]
public class SharedComponentPerEntityBenchmarks
{
    public const int N = 10_000;

    private NativeWorld _world;
    private Entity[] _labeled = null!; // Position, Velocity, TeamId, Team
    private Entity[] _plain = null!;   // Position, Velocity, GroupB (gain / lose Team)
    private EntityCommandBuffer _ecb;
    private bool _flip;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(2 * N);
        _labeled = new Entity[N];
        _world.CreateEntities(_world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value,
            ComponentType<TeamId>.Value), _labeled);
        _world.AddSharedComponent(_world.Query().With<TeamId>().Build(), new Team(1));
        _plain = new Entity[N];
        _world.CreateEntities(_world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value,
            ComponentType<GroupB>.Value), _plain);
        _ecb = _world.CreateCommandBuffer();

        if (_world.GetSharedComponent<Team>(_labeled[N - 1]).Value != 1) throw new InvalidOperationException("setup: shared value");

        // create both destination archetypes and the ECB blocks before measuring
        SetSharedComponentPerEntity();
        SetSharedComponentPerEntity();
        AddRemoveSharedComponentPerEntity();
        EcbSetSharedComponent();
        EcbSetSharedComponent();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _ecb.Dispose();
        _world.Dispose();
    }

    private Team Next()
    {
        _flip = !_flip;
        return new Team(_flip ? 2 : 1);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = N, Description = "per-entity SetComponent<TeamId> (no move)")]
    public void SetPerEntityIdBaseline()
    {
        var v = new TeamId(Next().Value);
        var es = _labeled;
        for (int i = 0; i < es.Length; i++) _world.SetComponent(es[i], v);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "SetSharedComponent(e, v) (move)")]
    public void SetSharedComponentPerEntity()
    {
        var v = Next();
        var es = _labeled;
        for (int i = 0; i < es.Length; i++) _world.SetSharedComponent(es[i], v);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "AddSharedComponent(e, v)+Remove")]
    public void AddRemoveSharedComponentPerEntity()
    {
        var v = Next();
        var es = _plain;
        for (int i = 0; i < es.Length; i++) _world.AddSharedComponent(es[i], v);
        for (int i = 0; i < es.Length; i++) _world.RemoveSharedComponent<Team>(es[i]);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "ECB SetComponent<TeamId>(e, v)")]
    public void EcbSetComponentBaseline()
    {
        var v = new TeamId(Next().Value);
        var es = _labeled;
        for (int i = 0; i < es.Length; i++) _ecb.SetComponent(es[i], v);
        _ecb.Playback(ref _world);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "ECB SetSharedComponent(e, v) x10k + playback")]
    public void EcbSetSharedComponent()
    {
        var v = Next();
        var es = _labeled;
        for (int i = 0; i < es.Length; i++) _ecb.SetSharedComponent(es[i], v);
        _ecb.Playback(ref _world);
    }
}

// ------------------------------------------------------------------------------------------------ bulk

/// <summary>
/// Bulk shared component changes on 100k entities (time per call). Relabel moves all entities of one value to another
/// (back and forth between 1 and 2); add/remove is a round trip by query; baselines are a per-entity id column write
/// and a bulk tag add/remove.
/// </summary>
[MemoryDiagnoser]
public class SharedComponentBulkBenchmarks
{
    public const int EntityCount = 100_000;

    private NativeWorld _world;
    private NativeQuery _relabel;     // Team, GroupB absent; filter switched per call
    private NativeQuery _ids;         // TeamId (per-entity baseline)
    private NativeQuery _unlabeled;   // GroupB entities (gain / lose Team or Marker)
    private WriteTeamIdChunkJob _writeIds;
    private int _from = 1;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(2 * EntityCount);
        _world.CreateEntities(_world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value,
            ComponentType<TeamId>.Value), EntityCount);
        _world.AddSharedComponent(_world.Query().With<TeamId>().Build(), new Team(1));
        _world.CreateEntities(_world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value,
            ComponentType<GroupB>.Value), EntityCount);

        _relabel = _world.Query().With<Position>().Without<GroupB>().WithSharedComponent<Team>().Build();
        _ids = _world.Query().With<TeamId>().Build();
        _unlabeled = _world.Query().With<GroupB>().Build();
        _writeIds = new WriteTeamIdChunkJob { Id = ComponentType<TeamId>.Value };

        _relabel.SetSharedComponentFilter(new Team(1));
        if (_relabel.CalculateEntityCount() != EntityCount) throw new InvalidOperationException("setup: entity count");

        // create the destination archetypes before measuring
        Relabel();
        Relabel();
        AddRemoveSharedComponentBulk();
        AddRemoveTagBulk();
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark(Baseline = true, Description = "per-entity TeamId column write, 100k")]
    public void RelabelPerEntityIdBaseline()
    {
        _writeIds.Value = _writeIds.Value == 1 ? 2 : 1;
        _ids.RunChunks(ref _writeIds);
    }

    [Benchmark(Description = "SetSharedComponent(query, v) relabel 100k")]
    public void Relabel()
    {
        int to = _from == 1 ? 2 : 1;
        _relabel.SetSharedComponentFilter(new Team(_from));
        _world.SetSharedComponent(_relabel, new Team(to));
        _from = to;
    }

    [Benchmark(Description = "AddSharedComponent(query, v)+Remove, 100k")]
    public void AddRemoveSharedComponentBulk()
    {
        _world.AddSharedComponent(_unlabeled, new Team(7));
        _world.RemoveSharedComponent<Team>(_unlabeled);
    }

    [Benchmark(Description = "tag add+remove by query, 100k")]
    public void AddRemoveTagBulk()
    {
        _world.AddComponent<Marker>(_unlabeled);
        _world.RemoveComponent<Marker>(_unlabeled);
    }
}
#endif
