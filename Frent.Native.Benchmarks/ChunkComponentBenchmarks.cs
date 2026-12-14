using BenchmarkDotNet.Attributes;

namespace Frent.Native.Benchmarks;

// ------------------------------------------------------------------------------------------------ jobs

/// <summary>Reads the per-entity <see cref="Scale"/> column for every row.</summary>
public unsafe struct PerEntityScaleChunkJob : IChunkJob
{
    public ComponentType Pos, Scl;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(Pos);
        Scale* s = chunk.GetComponents<Scale>(Scl);
        int n = chunk.Count;
        for (int i = 0; i < n; i++) p[i].X += s[i].Value;
    }
}

/// <summary>Reads the chunk component <see cref="ChunkScale"/> once per chunk.</summary>
public unsafe struct ChunkScaleChunkJob : IChunkJob
{
    public ComponentType Pos, ChunkScl;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(Pos);
        float s = chunk.GetChunkComponent<ChunkScale>(ChunkScl).Value;
        int n = chunk.Count;
        for (int i = 0; i < n; i++) p[i].X += s;
    }
}

public struct PerEntityScaleForEach : IForEach<Position, Scale>
{
    public void Execute(ref Position p, ref Scale s) => p.X += s.Value;
}

/// <summary>Worst case: looks the chunk value up through the entity record for every entity.</summary>
public struct ChunkScaleLookupForEach : IForEachWithEntity<Position>
{
    public NativeWorld World;
    public void Execute(Entity e, ref Position p) => p.X += World.GetChunkComponent<ChunkScale>(e).Value;
}

/// <summary>Writes the same value to the per-entity <see cref="Scale"/> column of every row.</summary>
public unsafe struct WriteScaleChunkJob : IChunkJob
{
    public ComponentType Scl;
    public float Value;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Scale* s = chunk.GetComponents<Scale>(Scl);
        int n = chunk.Count;
        for (int i = 0; i < n; i++) s[i].Value = Value;
    }
}

/// <summary>Writes the chunk value of <see cref="ChunkScale"/> through <see cref="ChunkView.SetChunkComponent{T}"/>.</summary>
public struct WriteChunkScaleChunkJob : IChunkJob
{
    public ComponentType ChunkScl;
    public float Value;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery) => chunk.SetChunkComponent(ChunkScl, new ChunkScale(Value));
}

// ------------------------------------------------------------------------------------------------ iteration

/// <summary>
/// 100k entities (Position, Velocity, Scale, chunk component ChunkScale) spread evenly over <see cref="Archetypes"/>
/// archetypes. Compares reading a per-entity component with reading a chunk component once per chunk.
/// </summary>
[MemoryDiagnoser]
public class ChunkComponentIterationBenchmarks
{
    public const int EntityCount = 100_000;

    [Params(1, 16, 64)]
    public int Archetypes;

    private NativeWorld _world;
    private NativeQuery _query;
    private PerEntityScaleChunkJob _perEntityChunkJob;
    private ChunkScaleChunkJob _chunkJob;
    private PerEntityScaleForEach _perEntityForEach;
    private ChunkScaleLookupForEach _lookupForEach;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(EntityCount);
        ComponentType[] baseTypes =
        {
            ComponentType<Position>.Value, ComponentType<Velocity>.Value, ComponentType<Scale>.Value,
            ChunkComponentType<ChunkScale>.Value,
        };
        int per = EntityCount / Archetypes;
        for (int a = 0; a < Archetypes; a++)
        {
            var arch = _world.GetOrCreateArchetype(Tags.With(baseTypes, a));
            var es = new Entity[a == Archetypes - 1 ? EntityCount - per * (Archetypes - 1) : per];
            _world.CreateEntities(arch, es);
            foreach (var e in es) _world.SetComponent(e, new Scale(1f));
        }
        _query = _world.Query().With<Position>().With<Scale>().WithChunkComponent<ChunkScale>().Build();
        _world.SetChunkComponent(_query, new ChunkScale(1f));
        if (_query.CalculateEntityCount() != EntityCount) throw new InvalidOperationException("setup: entity count");

        _perEntityChunkJob = new PerEntityScaleChunkJob { Pos = ComponentType<Position>.Value, Scl = ComponentType<Scale>.Value };
        _chunkJob = new ChunkScaleChunkJob { Pos = ComponentType<Position>.Value, ChunkScl = ChunkComponentType<ChunkScale>.Value };
        _lookupForEach = new ChunkScaleLookupForEach { World = _world };
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark(Baseline = true, Description = "per-entity Scale, RunChunks")]
    public void PerEntityComponent_RunChunks() => _query.RunChunks(ref _perEntityChunkJob);

    [Benchmark(Description = "chunk ChunkScale via ChunkView, RunChunks")]
    public void ChunkComponent_ChunkView_RunChunks() => _query.RunChunks(ref _chunkJob);

    [Benchmark(Description = "per-entity Scale, ForEach")]
    public void PerEntityComponent_ForEach() => _query.ForEach<PerEntityScaleForEach, Position, Scale>(ref _perEntityForEach);

    [Benchmark(Description = "chunk ChunkScale via world.GetChunkComponent(e) per entity")]
    public void ChunkComponent_PerEntityLookup() => _query.ForEachWithEntity<ChunkScaleLookupForEach, Position>(ref _lookupForEach);
}

// ------------------------------------------------------------------------------------------------ writes

/// <summary>
/// Writing one value for all 100k entities: a chunk component (bulk by query, per chunk, per entity) against the same
/// value written to a per-entity component.
/// </summary>
[MemoryDiagnoser]
public class ChunkComponentWriteBenchmarks
{
    public const int EntityCount = 100_000;

    [Params(1, 16)]
    public int Archetypes;

    private NativeWorld _world;
    private NativeQuery _query;
    private Entity[] _entities = null!;
    private WriteScaleChunkJob _writeScale;
    private WriteChunkScaleChunkJob _writeChunkScale;
    private float _value;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(EntityCount);
        ComponentType[] baseTypes =
        {
            ComponentType<Position>.Value, ComponentType<Scale>.Value, ChunkComponentType<ChunkScale>.Value,
        };
        _entities = new Entity[EntityCount];
        int per = EntityCount / Archetypes;
        for (int a = 0; a < Archetypes; a++)
        {
            int start = a * per;
            int count = a == Archetypes - 1 ? EntityCount - start : per;
            _world.CreateEntities(_world.GetOrCreateArchetype(Tags.With(baseTypes, a)), _entities.AsSpan(start, count));
        }
        _query = _world.Query().With<Scale>().WithChunkComponent<ChunkScale>().Build();
        if (_query.CalculateEntityCount() != EntityCount) throw new InvalidOperationException("setup: entity count");
        _writeScale = new WriteScaleChunkJob { Scl = ComponentType<Scale>.Value };
        _writeChunkScale = new WriteChunkScaleChunkJob { ChunkScl = ChunkComponentType<ChunkScale>.Value };
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    [Benchmark(Baseline = true, Description = "per-entity Scale column write, RunChunks")]
    public void PerEntityComponent_ColumnWrite()
    {
        _writeScale.Value = ++_value;
        _query.RunChunks(ref _writeScale);
    }

    [Benchmark(Description = "per-entity world.SetComponent<Scale>(e) x100k")]
    public void PerEntityComponent_SetComponentPerEntity()
    {
        var v = new Scale(++_value);
        var es = _entities;
        for (int i = 0; i < es.Length; i++) _world.SetComponent(es[i], v);
    }

    [Benchmark(Description = "world.SetChunkComponent(query, v)")]
    public void ChunkComponent_BulkByQuery() => _world.SetChunkComponent(_query, new ChunkScale(++_value));

    [Benchmark(Description = "ChunkView.SetChunkComponent per chunk, RunChunks")]
    public void ChunkComponent_PerChunk()
    {
        _writeChunkScale.Value = ++_value;
        _query.RunChunks(ref _writeChunkScale);
    }

    [Benchmark(Description = "world.SetChunkComponent(e, v) x100k")]
    public void ChunkComponent_SetPerEntity()
    {
        var v = new ChunkScale(++_value);
        var es = _entities;
        for (int i = 0; i < es.Length; i++) _world.SetChunkComponent(es[i], v);
    }
}

// ------------------------------------------------------------------------------------------------ structural

/// <summary>
/// Structural changes on 10k entities, as add + remove round trips so the world returns to its start state each
/// invocation. Times are per entity (OperationsPerInvoke = 10k): one add and one remove, or one set for the ECB set rows.
/// A tag (<see cref="Marker"/>) is the baseline: a chunk component has the same row layout as a tag, plus the value.
/// </summary>
[MemoryDiagnoser]
public class ChunkComponentStructuralBenchmarks
{
    public const int N = 10_000;

    private NativeWorld _world;
    private Entity[] _movers = null!;   // Position, Velocity (gain / lose Marker or ChunkScale)
    private Entity[] _setters = null!;  // Position, Scale, ChunkScale, GroupB (values set through the ECB)
    private NativeQuery _moverQuery;
    private EntityCommandBuffer _ecb;
    private float _value;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(2 * N);
        _movers = new Entity[N];
        _world.CreateEntities(_world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value), _movers);
        _setters = new Entity[N];
        _world.CreateEntities(_world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Scale>.Value,
            ChunkComponentType<ChunkScale>.Value, ComponentType<GroupB>.Value), _setters);
        _moverQuery = _world.Query().With<Position>().Without<GroupB>().Build();
        if (_moverQuery.CalculateEntityCount() != N) throw new InvalidOperationException("setup: entity count");
        _ecb = _world.CreateCommandBuffer();

        // warm the archetype edges and the ECB blocks once so the first measured invocation does not create them
        TagPerEntity();
        ChunkComponentPerEntity();
        EcbTag();
        EcbChunkComponent();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _ecb.Dispose();
        _world.Dispose();
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = N, Description = "tag add+remove, per entity")]
    public void TagPerEntity()
    {
        var es = _movers;
        for (int i = 0; i < es.Length; i++) _world.AddComponent<Marker>(es[i]);
        for (int i = 0; i < es.Length; i++) _world.RemoveComponent<Marker>(es[i]);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "AddChunkComponent(e, v)+Remove, per entity")]
    public void ChunkComponentPerEntity()
    {
        var es = _movers;
        var v = new ChunkScale(++_value);
        for (int i = 0; i < es.Length; i++) _world.AddChunkComponent(es[i], v);
        for (int i = 0; i < es.Length; i++) _world.RemoveChunkComponent<ChunkScale>(es[i]);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "tag add+remove, bulk by query")]
    public void TagBulk()
    {
        _world.AddComponent<Marker>(_moverQuery);
        _world.RemoveComponent<Marker>(_moverQuery);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "AddChunkComponent(query, v)+Remove, bulk")]
    public void ChunkComponentBulk()
    {
        _world.AddChunkComponent(_moverQuery, new ChunkScale(++_value));
        _world.RemoveChunkComponent<ChunkScale>(_moverQuery);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "ECB tag add+remove (2 playbacks)")]
    public void EcbTag()
    {
        var es = _movers;
        for (int i = 0; i < es.Length; i++) _ecb.AddComponent(es[i], ComponentType<Marker>.Value);
        _ecb.Playback(ref _world);
        for (int i = 0; i < es.Length; i++) _ecb.RemoveComponent<Marker>(es[i]);
        _ecb.Playback(ref _world);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "ECB AddChunkComponent(e, v)+Remove (2 playbacks)")]
    public void EcbChunkComponent()
    {
        var es = _movers;
        var v = new ChunkScale(++_value);
        for (int i = 0; i < es.Length; i++) _ecb.AddChunkComponent(es[i], v);
        _ecb.Playback(ref _world);
        for (int i = 0; i < es.Length; i++) _ecb.RemoveChunkComponent<ChunkScale>(es[i]);
        _ecb.Playback(ref _world);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "ECB SetComponent<Scale>(e, v)")]
    public void EcbSetComponent()
    {
        var es = _setters;
        var v = new Scale(++_value);
        for (int i = 0; i < es.Length; i++) _ecb.SetComponent(es[i], v);
        _ecb.Playback(ref _world);
    }

    [Benchmark(OperationsPerInvoke = N, Description = "ECB SetChunkComponent(e, v)")]
    public void EcbSetChunkComponent()
    {
        var es = _setters;
        var v = new ChunkScale(++_value);
        for (int i = 0; i < es.Length; i++) _ecb.SetChunkComponent(es[i], v);
        _ecb.Playback(ref _world);
    }
}
