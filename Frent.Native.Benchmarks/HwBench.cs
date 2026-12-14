using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;

namespace Frent.Native.Benchmarks;

// Hardware-level benchmarks for Frent.Native's hot paths (iteration, masked iteration, parallel dispatch, random access,
// structural changes, command buffers). Every method reports time per entity (OperationsPerInvoke = entity count).
//   dotnet run -c Release --project Frent.Native.Benchmarks -- --filter '*Hw*'

/// <summary>Enableable marker with a payload, so masked iteration has a real column to filter on.</summary>
public struct Active : IEnableableComponent { public int Value; }

public struct Rotation { public float X, Y, Z, W; }

public struct MoveActiveJob : IForEach<Position, Velocity>
{
    public void Execute(ref Position p, ref Velocity v) { p.X += v.X; p.Y += v.Y; p.Z += v.Z; }
}

public unsafe struct MoveChunkJob : IChunkJob
{
    public ComponentType Pos, Vel;
    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        Position* p = chunk.GetComponents<Position>(Pos);
        Velocity* v = chunk.GetComponents<Velocity>(Vel);
        int n = chunk.Count;
        for (int i = 0; i < n; i++) { p[i].X += v[i].X; p[i].Y += v[i].Y; p[i].Z += v[i].Z; }
    }
}

public class HwConfig : ManualConfig
{
    public HwConfig()
    {
        AddJob(Job.Default.WithWarmupCount(4).WithIterationCount(20).WithLaunchCount(1).WithId("hw"));
    }
}

/// <summary>Linear iteration over Position+Velocity: single thread, chunk jobs and all-core parallel.</summary>
[Config(typeof(HwConfig))]
public unsafe class HwIterateBench
{
    [Params(100_000, 1_000_000)] public int N;
    private NativeWorld _world;
    private NativeQuery _q;
    private ComponentType _pos, _vel;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(N);
        _pos = ComponentType<Position>.Value; _vel = ComponentType<Velocity>.Value;
        var a = _world.GetOrCreateArchetype(_pos, _vel);
        _world.CreateEntities(a, N);
        _q = _world.Query().With<Position>().With<Velocity>().Build();
        var init = new InitVelocityJob();
        _q.ForEach<InitVelocityJob, Velocity>(ref init);
    }

    [GlobalCleanup] public void Cleanup() => _world.Dispose();

    [Benchmark] public void ForEach_Total() { var j = new MoveJob(); _q.ForEach<MoveJob, Position, Velocity>(ref j); }
    [Benchmark] public void RunChunks() { var j = new MoveChunkJob { Pos = _pos, Vel = _vel }; _q.RunChunks(ref j); }
    [Benchmark] public void ParallelForEach() => _q.ScheduleParallelForEach<MoveJob, Position, Velocity>(new MoveJob());
    [Benchmark] public void ParallelChunks() => _q.ScheduleParallel(new MoveChunkJob { Pos = _pos, Vel = _vel });
}

public enum MaskPattern { AllEnabled, HalfBlocks, Random50, Sparse10, Dense90 }

/// <summary>ForEach over Position+Velocity+Active where Active is enabled on some rows.</summary>
[Config(typeof(HwConfig))]
public unsafe class HwMaskedBench
{
    public const int N = 1_000_000;
    [Params(MaskPattern.AllEnabled, MaskPattern.HalfBlocks, MaskPattern.Random50, MaskPattern.Sparse10, MaskPattern.Dense90)]
    public MaskPattern Pattern;
    private NativeWorld _world;
    private NativeQuery _q;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(N);
        var a = _world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value, ComponentType<Active>.Value);
        var es = new Entity[N];
        _world.CreateEntities(a, es);
        var rng = new Random(42);
        for (int i = 0; i < N; i++)
        {
            bool on = Pattern switch
            {
                MaskPattern.AllEnabled => true,
                MaskPattern.HalfBlocks => (i / 256) % 2 == 0,
                MaskPattern.Random50 => rng.Next(2) == 0,
                MaskPattern.Sparse10 => rng.Next(10) == 0,
                _ => rng.Next(10) != 0,
            };
            if (!on) _world.SetComponentEnabled<Active>(es[i], false);
        }
        _q = _world.Query().With<Position>().With<Velocity>().With<Active>().Build();
        var init = new InitVelocityJob();
        _q.ForEach<InitVelocityJob, Velocity>(ref init);
    }

    [GlobalCleanup] public void Cleanup() => _world.Dispose();

    [Benchmark(OperationsPerInvoke = N)] public void ForEach() { var j = new MoveActiveJob(); _q.ForEach<MoveActiveJob, Position, Velocity>(ref j); }
    [Benchmark(OperationsPerInvoke = N)] public void ParallelForEach() => _q.ScheduleParallelForEach<MoveActiveJob, Position, Velocity>(new MoveActiveJob());
}

/// <summary>Random access: Get, lookup and Has in shuffled order.</summary>
[Config(typeof(HwConfig))]
public unsafe class HwAccessBench
{
    public const int N = 1_000_000;
    private NativeWorld _world;
    private Entity[] _shuffled = Array.Empty<Entity>();

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(N);
        var a = _world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        _shuffled = new Entity[N];
        _world.CreateEntities(a, _shuffled);
        new Random(7).Shuffle(_shuffled);
    }

    [GlobalCleanup] public void Cleanup() => _world.Dispose();

    [Benchmark(OperationsPerInvoke = N)]
    public float GetShuffled()
    {
        float s = 0; var w = _world; var es = _shuffled;
        for (int i = 0; i < es.Length; i++) s += w.GetComponent<Position>(es[i]).X;
        return s;
    }

    [Benchmark(OperationsPerInvoke = N)]
    public float LookupShuffled()
    {
        float s = 0; var lk = _world.GetComponentLookup<Position>(true); var es = _shuffled;
        for (int i = 0; i < es.Length; i++) s += lk[es[i]].X;
        return s;
    }

    [Benchmark(OperationsPerInvoke = N)]
    public int HasShuffled()
    {
        int s = 0; var w = _world; var es = _shuffled;
        for (int i = 0; i < es.Length; i++) s += w.HasComponent<Velocity>(es[i]) ? 1 : 0;
        return s;
    }
}

/// <summary>Structural changes on fresh worlds: per-entity create, add/remove moves, destroy.</summary>
[Config(typeof(HwConfig))]
public unsafe class HwStructuralBench
{
    public const int N = 1_000_000;
    public const int M = 100_000;
    private NativeWorld _world;
    private Entity[] _es = new Entity[N];

    [IterationSetup(Targets = new[] { nameof(CreatePerEntity2), nameof(CreatePerEntity3), nameof(CreateBulk) })]
    public void FreshWorld() { _world = NativeWorld.Create(1024); }

    [IterationSetup(Targets = new[] { nameof(DestroyPerEntity), nameof(AddRemoveMove), nameof(AddTagPerEntity) })]
    public void FilledWorld()
    {
        _world = NativeWorld.Create(N);
        var a = _world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        _world.CreateEntities(a, _es);
    }

    [IterationCleanup] public void Cleanup() => _world.Dispose();

    [Benchmark(OperationsPerInvoke = N)]
    public void CreatePerEntity2()
    {
        var w = _world;
        for (int i = 0; i < N; i++) _es[i] = w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
    }

    [Benchmark(OperationsPerInvoke = N)]
    public void CreatePerEntity3()
    {
        var w = _world;
        for (int i = 0; i < N; i++) w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1), default(Rotation));
    }

    [Benchmark(OperationsPerInvoke = N)]
    public void CreateBulk()
    {
        var a = _world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        _world.CreateEntities(a, _es);
    }

    [Benchmark(OperationsPerInvoke = N)]
    public void DestroyPerEntity()
    {
        var w = _world;
        for (int i = 0; i < N; i++) w.DestroyEntity(_es[i]);
    }

    [Benchmark(OperationsPerInvoke = M)]
    public void AddRemoveMove()
    {
        var w = _world;
        for (int i = 0; i < M; i++) { w.AddComponent(_es[i], default(Rotation)); }
        for (int i = 0; i < M; i++) { w.RemoveComponent<Rotation>(_es[i]); }
    }

    [Benchmark(OperationsPerInvoke = M)]
    public void AddTagPerEntity()
    {
        var w = _world;
        for (int i = 0; i < M; i++) w.AddComponent(_es[i], default(Marker));
    }
}

/// <summary>Command buffers: recording on all cores (thread-bound and sort-key lanes), then playback.</summary>
[Config(typeof(HwConfig))]
public unsafe class HwCommandBufferBench
{
    public const int N = 1_000_000;
    private NativeWorld _world;
    private NativeQuery _q;
    private EntityCommandBuffer _ecb;
    private ComponentType _pos;

    [GlobalSetup]
    public void Setup()
    {
        _world = NativeWorld.Create(N);
        _pos = ComponentType<Position>.Value;
        var a = _world.GetOrCreateArchetype(_pos, ComponentType<Velocity>.Value);
        _world.CreateEntities(a, N);
        _q = _world.Query().With<Position>().With<Velocity>().Build();
        _ecb = _world.CreateCommandBuffer();
    }

    [GlobalCleanup] public void Cleanup() { _ecb.Dispose(); _world.Dispose(); }

    public struct RecordJob : IChunkJob
    {
        public EntityCommandBuffer.ParallelWriter W;
        public ComponentType Pos;
        public bool Bound;
        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            var w = Bound ? W.ForThread(chunk.ThreadIndex) : W;
            int n = chunk.Count;
            for (int i = 0; i < n; i++) w.SetComponent(chunkIndexInQuery, chunk.Entities[i], Pos, new Position(i, 1, 2));
        }
    }

    [Benchmark(OperationsPerInvoke = N)]
    public void RecordParallel_ThreadBound()
    {
        _q.ScheduleParallel(new RecordJob { W = _ecb.AsParallelWriter(), Pos = _pos, Bound = true });
        _ecb.Playback(ref _world);
    }

    [Benchmark(OperationsPerInvoke = N)]
    public void RecordParallel_Lanes()
    {
        _q.ScheduleParallel(new RecordJob { W = _ecb.AsParallelWriter(), Pos = _pos, Bound = false });
        _ecb.Playback(ref _world);
    }

    [Benchmark(OperationsPerInvoke = N)]
    public void RecordSingle_Playback()
    {
        var j = new RecordJob { W = _ecb.AsParallelWriter(), Pos = _pos, Bound = false };
        _q.RunChunks(ref j);
        _ecb.Playback(ref _world);
    }
}
