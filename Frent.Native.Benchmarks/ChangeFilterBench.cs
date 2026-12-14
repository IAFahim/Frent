using BenchmarkDotNet.Attributes;

namespace Frent.Native.Benchmarks;

public enum WriteLayout
{
    /// <summary>Every 100th entity: touches every chunk, so the change filter cannot skip any.</summary>
    Spread,
    /// <summary>The first N/100 entities: touches about 1% of the chunks.</summary>
    Clustered,
}

/// <summary>
/// One "frame": remember the version, IncrementVersion, write 1% of the Positions through world.SetComponent, then
/// process. WritesOnly isolates the cost of the writes so the processing cost can be read off by subtraction. The
/// filtered cases use the documented manual pattern:
/// <c>uint since = world.GlobalVersion; world.IncrementVersion(); ...writes...; query.WithChangeVersion(since)</c>.
/// </summary>
[MemoryDiagnoser]
public unsafe class ChangeFilterBench
{
    [Params(1_000_000)]
    public int N;

    [Params(WriteLayout.Spread, WriteLayout.Clustered)]
    public WriteLayout Layout;

    private NativeWorld _world;
    private Entity[] _toWrite = Array.Empty<Entity>();
    private NativeQuery _all;
    private NativeQuery _changed;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(N);
        var arch = _world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        var entities = new Entity[N];
        _world.CreateEntities(arch, entities);
        int k = N / 100;
        _toWrite = new Entity[k];
        for (int i = 0; i < k; i++)
            _toWrite[i] = Layout == WriteLayout.Spread ? entities[i * 100] : entities[i];

        _all = _world.Query().With<Position>().With<Velocity>().Build();
        _changed = _world.Query().With<Position>().With<Velocity>().WithChangeFilter<Position>().Build();

        var init = new InitVelocityJob();
        _all.ForEach<InitVelocityJob, Velocity>(ref init);
        _world.IncrementVersion();
        Console.WriteLine($"// {N} entities in {_all.CalculateChunkCount()} chunks; {Layout} writes touch " +
                          $"{_changed.WithChangeVersion(WriteFrame()).CalculateChunkCount()} chunks");
    }

    [GlobalCleanup]
    public void Cleanup() => _world.Dispose();

    private uint WriteFrame()
    {
        var w = _world;
        uint since = w.GlobalVersion;
        w.IncrementVersion();
        var es = _toWrite;
        var p = new Position { X = 1f, Y = 2f, Z = 3f };
        for (int i = 0; i < es.Length; i++)
            w.SetComponent(es[i], in p);
        return since;
    }

    [Benchmark]
    public uint WritesOnly() => WriteFrame();

    [Benchmark(Baseline = true)]
    public void Unfiltered_ForEach()
    {
        WriteFrame();
        var job = new MoveJob();
        _all.ForEach<MoveJob, Position, Velocity>(ref job);
    }

    [Benchmark]
    public void ChangeFiltered_ForEach()
    {
        uint since = WriteFrame();
        var job = new MoveJob();
        _changed.WithChangeVersion(since).ForEach<MoveJob, Position, Velocity>(ref job);
    }

    [Benchmark]
    public int ChangeFiltered_CalculateEntityCount()
    {
        uint since = WriteFrame();
        return _changed.WithChangeVersion(since).CalculateEntityCount();
    }

    [Benchmark]
    public void Unfiltered_ScheduleParallelForEach()
    {
        WriteFrame();
        _all.ScheduleParallelForEach<MoveJob, Position, Velocity>(new MoveJob());
    }

    [Benchmark]
    public void ChangeFiltered_ScheduleParallelForEach()
    {
        uint since = WriteFrame();
        _changed.WithChangeVersion(since).ScheduleParallelForEach<MoveJob, Position, Velocity>(new MoveJob());
    }
}
