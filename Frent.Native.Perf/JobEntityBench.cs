// j. IJobEntity: jobs written by Frent.Native.Generator against the hand-written ForEach / chunk loops they replace.
// Run with: dotnet run -c Release --project Frent.Native.Perf -- <label> --jobentity
using Frent.Native;

namespace Frent.Native.Perf;

/// <summary>Same math as <see cref="MoveJob"/>; Velocity read-only.</summary>
public partial struct GenMoveJob : IJobEntity
{
    void Execute(ref Position p, in Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

/// <summary>Same math and signature as <see cref="MoveJobWithEntity"/>.</summary>
public partial struct GenMoveJobWithEntity : IJobEntity
{
    void Execute(Entity e, ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

public struct W0 { public float V; }
public struct W1 { public float V; }
public struct W2 { public float V; }
public struct W3 { public float V; }
public struct W4 { public float V; }
public struct W5 { public float V; }

/// <summary>Six components: three written, three read.</summary>
public partial struct GenWideJob : IJobEntity
{
    void Execute(ref W0 a, ref W1 b, ref W2 c, in W3 d, in W4 e, in W5 f)
    {
        a.V += d.V; b.V += e.V; c.V += f.V * a.V;
    }
}

/// <summary>The hand-written chunk loop for <see cref="GenWideJob"/> (ForEach stops at four types).</summary>
public unsafe struct HandWideChunkJob : IChunkJob
{
    public ComponentType T0, T1, T2, T3, T4, T5;
    public uint Version;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        W0* a = chunk.GetComponents<W0>(T0); W1* b = chunk.GetComponents<W1>(T1); W2* c = chunk.GetComponents<W2>(T2);
        W3* d = chunk.GetComponents<W3>(T3); W4* e = chunk.GetComponents<W4>(T4); W5* f = chunk.GetComponents<W5>(T5);
        int n = chunk.Count;
        for (int i = 0; i < n; i++)
        {
            a[i].V += d[i].V; b[i].V += e[i].V; c[i].V += f[i].V * a[i].V;
        }
        chunk.MarkChanged(T0, Version); chunk.MarkChanged(T1, Version); chunk.MarkChanged(T2, Version);
    }
}

/// <summary>MoveJob over rows whose enableable Alive is enabled.</summary>
public partial struct GenMoveAliveJob : IJobEntity
{
    void Execute(ref Position p, in Velocity v, in Alive alive)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

public static unsafe partial class Program
{
    private static IEnumerable<Row> JobEntity()
    {
        var list = new List<Row>();
        var opts = default(ScheduleOptions);

        // Same data as "b. Iterate".
        var world = NativeWorld.Create();
        for (int i = 0; i < N; i++)
            world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        var query = world.Query().With<Position>().With<Velocity>().Build();

        list.AddRange(MeasurePair("j. IJobEntity",
            "hand: query.ForEach<MoveJob, Position, Velocity>(ref job)", () =>
            {
                var job = new MoveJob();
                query.ForEach<MoveJob, Position, Velocity>(ref job);
            },
            "generated: GenMoveJob.Run(query) (ref Position, in Velocity)", () => new GenMoveJob().Run(query)));
        list.AddRange(MeasurePair("j. IJobEntity",
            "hand: query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job)", () =>
            {
                var job = new MoveJobWithEntity();
                query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job);
            },
            "generated: GenMoveJobWithEntity.Run(query) (Entity, ref, ref)", () => new GenMoveJobWithEntity().Run(query)));
        list.AddRange(MeasurePair("j. IJobEntity (parallel)",
            $"hand: query.ScheduleParallelForEach<MoveJob, Position, Velocity> on {Environment.ProcessorCount} threads",
            () => query.ScheduleParallelForEach<MoveJob, Position, Velocity>(default, opts),
            $"generated: GenMoveJob.ScheduleParallel(query) on {Environment.ProcessorCount} threads",
            () => new GenMoveJob().ScheduleParallel(query, opts)));
        world.Dispose();

        // Six components.
        world = NativeWorld.Create();
        for (int i = 0; i < N; i++)
        {
            Entity e = world.CreateEntity(new W0 { V = i }, new W1(), new W2(), new W3 { V = 1 });
            world.AddComponent(e, new W4 { V = 2 });
            world.AddComponent(e, new W5 { V = 0.5f });
        }
        var wide = GenWideJob.CreateQuery(world);
        var hand = new HandWideChunkJob
        {
            T0 = ComponentType<W0>.Value, T1 = ComponentType<W1>.Value, T2 = ComponentType<W2>.Value,
            T3 = ComponentType<W3>.Value, T4 = ComponentType<W4>.Value, T5 = ComponentType<W5>.Value,
        };
        var w6 = world;
        list.AddRange(MeasurePair("j. IJobEntity (6 components)",
            "hand: query.RunChunks(ref IChunkJob) pointer loop", () =>
            {
                var job = hand;
                job.Version = w6.GlobalVersion;
                wide.RunChunks(ref job);
            },
            "generated: GenWideJob.Run(query) (3 ref, 3 in)", () => new GenWideJob().Run(wide)));
        world.Dispose();

        // Enableable filter, 50% disabled in runs of 64 rows (the mask path).
        world = NativeWorld.Create();
        for (int i = 0; i < N; i++)
        {
            Entity e = world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1), new Alive { Value = i });
            if ((i / 64) % 2 == 1) world.SetComponentEnabled<Alive>(e, false);
        }
        var alive = world.Query().With<Position>().With<Velocity>().With<Alive>().Build();
        list.AddRange(MeasurePair("j. IJobEntity (enableable)",
            "hand: query.ForEach<MoveJob, Position, Velocity>, With<Alive>, 50% disabled in runs of 64 (ns per entity in world)", () =>
            {
                var job = new MoveJob();
                alive.ForEach<MoveJob, Position, Velocity>(ref job);
            },
            "generated: GenMoveAliveJob.Run(query), same rows", () => new GenMoveAliveJob().Run(alive)));
        world.Dispose();

        return list;
    }

    /// <summary>
    /// Paired measurement for a noisy shared machine: warms both, then runs 101 rounds that time A and B back to back
    /// (order alternating every round, full GC before each round). Returns A's and B's median ns per entity and the
    /// median of the per-round ratios B / A, which cancels most of the load that other processes put on the machine.
    /// </summary>
    private static IEnumerable<Row> MeasurePair(string scenario, string apiA, Action a, string apiB, Action b)
    {
        const int rounds = 101;
        var warmClock = System.Diagnostics.Stopwatch.StartNew();
        for (int w = 0; w < 5 || warmClock.ElapsedMilliseconds < 1200; w++) { a(); b(); if (w > 1000) break; }
        Thread.Sleep(200);
        var ta = new double[rounds];
        var tb = new double[rounds];
        var ratio = new double[rounds];
        double perOp = 1e9 / System.Diagnostics.Stopwatch.Frequency / N;
        for (int r = 0; r < rounds; r++)
        {
            FullCollect();
            if ((r & 1) == 0) { ta[r] = Time(a) * perOp; tb[r] = Time(b) * perOp; }
            else { tb[r] = Time(b) * perOp; ta[r] = Time(a) * perOp; }
            ratio[r] = tb[r] / ta[r];
        }
        Array.Sort(ta); Array.Sort(tb); Array.Sort(ratio);
        var rows = new[]
        {
            new Row(scenario, apiA, N, ta[rounds / 2], ta[0], ta[^1], "ns/entity", 0, 0),
            new Row(scenario, apiB, N, tb[rounds / 2], tb[0], tb[^1], "ns/entity", 0, 0),
            new Row(scenario, "ratio generated / hand (median of per-round ratios; min, max = 10th, 90th percentile)", 1,
                ratio[rounds / 2], ratio[rounds / 10], ratio[rounds * 9 / 10], "ratio", 0, 0),
        };
        foreach (Row row in rows)
            Console.Error.WriteLine($"  {row.Scenario,-36} {row.MedianNs,9:F2} {row.Unit,-10} (min {row.MinNs:F2}, max {row.MaxNs:F2}) | {row.Api}");
        return rows;

        static long Time(Action run)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            run();
            return System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }
    }
}
