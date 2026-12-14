// System pipeline benchmarks: `dotnet run -c Release --project Frent.Native.Perf -- --pipeline [label] [--quick] [--only=p1,p2]`.
// Runs in-process with every CPU of the machine and writes results-<label>.md (label defaults to "pipeline").
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Frent.Native;

namespace Frent.Native.Perf;

public struct K0 { } public struct K1 { } public struct K2 { } public struct K3 { }
public struct K4 { } public struct K5 { } public struct K6 { } public struct K7 { }

/// <summary>An empty system; the two tags only make 64 distinct system types.</summary>
public struct PEmpty<TA, TB> : ISystem where TA : struct where TB : struct
{
    public void Update(ref SystemContext c) { }
}

/// <summary>An empty system; three tags make 512 distinct system types.</summary>
public struct PEmpty3<TA, TB, TC> : ISystem where TA : struct where TB : struct where TC : struct
{
    public void Update(ref SystemContext c) { }
}

[UpdateInGroup(typeof(SimulationGroup))] public struct BenchGroupA : ISystemGroup { }
[UpdateInGroup(typeof(SimulationGroup)), UpdateAfter(typeof(BenchGroupA))] public struct BenchGroupB : ISystemGroup { }
[UpdateInGroup(typeof(SimulationGroup)), UpdateBefore(typeof(BenchGroupA))] public struct BenchGroupC : ISystemGroup { }
[UpdateInGroup(typeof(SimulationGroup), OrderLast = true)] public struct BenchGroupD : ISystemGroup { }

public struct MovePass : IForEach<Position> { public void Execute(ref Position p) { p.X = MathF.Sqrt(p.X * p.X + 1f); p.Y += 1f; } }
public struct DampPass : IForEach<Velocity> { public void Execute(ref Velocity v) { v.X = MathF.Sqrt(v.X * v.X + 0.5f) * 0.99f; v.Y *= 0.99f; } }
public struct SpinPass : IForEach<Rotation> { public void Execute(ref Rotation r) { r.W = MathF.Sqrt(r.W * r.W + 2f); r.X += 0.1f; } }

public struct MoveSys : ISystem { public NativeQuery Q; public void Update(ref SystemContext c) { var j = default(MovePass); Q.ForEach<MovePass, Position>(ref j); } }
public struct DampSys : ISystem { public NativeQuery Q; public void Update(ref SystemContext c) { var j = default(DampPass); Q.ForEach<DampPass, Velocity>(ref j); } }
public struct SpinSys : ISystem { public NativeQuery Q; public void Update(ref SystemContext c) { var j = default(SpinPass); Q.ForEach<SpinPass, Rotation>(ref j); } }

/// <summary>Records <see cref="Count"/> SetComponent commands into a playback point.</summary>
public struct SetIntoPoint : ISystem
{
    public PlaybackPoint Point; public Entity[] Targets;
    public void Update(ref SystemContext c)
    {
        var ecb = c.GetCommandBuffer(Point);
        var t = Targets;
        for (int i = 0; i < t.Length; i++) ecb.SetComponent(t[i], new Position(i, 0, 0));
    }
}

/// <summary>Records structural changes (add then remove a tag) into a playback point.</summary>
public struct AddIntoPoint : ISystem
{
    public PlaybackPoint Point; public Entity[] Targets; public bool Remove;
    public void Update(ref SystemContext c)
    {
        var ecb = c.GetCommandBuffer(Point);
        var t = Targets;
        if (Remove) for (int i = 0; i < t.Length; i++) ecb.RemoveComponent<Frozen>(t[i]);
        else for (int i = 0; i < t.Length; i++) ecb.AddComponent(t[i], default(Frozen));
        Remove = !Remove;
    }
}

public struct WriteRotationSys : ISystem { public void Update(ref SystemContext c) { } }
public struct WritePositionSys : ISystem { public void Update(ref SystemContext c) { } }

public static unsafe partial class Program
{
    private static int PipelineMain(string[] args)
    {
        string label = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "pipeline";
        bool quick = args.Contains("--quick");
        int iters = quick ? 11 : 31;
        var total = Stopwatch.StartNew();
        Console.Error.WriteLine($"Frent.Native.Perf --pipeline '{label}' ProcessorCount={Environment.ProcessorCount} {RuntimeInformationString()}");

        var rows = new List<Row>();
        string? only = args.FirstOrDefault(a => a.StartsWith("--only="))?.Substring(7); // e.g. --only=p2,p3
        bool Run(string id) => only == null || only.Split(',').Contains(id);
        if (Run("p1")) rows.AddRange(PipelineBuild(iters));
        if (Run("p2")) rows.AddRange(PipelineOverhead(iters));
        if (Run("p3")) rows.AddRange(PipelineParallel(quick ? 100_000 : 500_000, iters));
        if (Run("p4")) rows.AddRange(PipelinePlayback(quick ? 10_000 : 50_000, iters));
        if (Run("p5")) rows.AddRange(PipelineJobSync(quick ? 100_000 : 1_000_000, quick ? 15 : 41));

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"# Frent.Native.Perf system pipeline results: `{label}`");
        sb.AppendLine();
        sb.AppendLine($"- Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- {RuntimeInformationString()}");
        sb.AppendLine($"- Environment.ProcessorCount = {Environment.ProcessorCount}; harness wall time {total.Elapsed.TotalSeconds:F1}s. Library built Release.");
        sb.AppendLine("- Same measurement core as results-native.md (warmup >= 600 ms, median of the measured iterations, full GC before each iteration outside timing), except the rows marked *inner*, which time only `Update` inside each frame (median over frames).");
        sb.AppendLine("- The machine has 4 logical CPUs shared with other work, so treat differences under about 15% as noise.");
        sb.AppendLine();
        sb.AppendLine("| Scenario | API | ops/iter | median | min | max | unit | alloc B/op |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---|---:|");
        foreach (var r in rows)
            sb.AppendLine(string.Create(ci, $"| {r.Scenario} | `{r.Api}` | {r.OpsPerIter:N0} | {r.MedianNs:F2} | {r.MinNs:F2} | {r.MaxNs:F2} | {r.Unit} | {r.AllocPerOp:F2} |"));
        sb.AppendLine();
        sb.AppendLine("## Notes");
        sb.AppendLine();
        sb.AppendLine("- p1: `Build` sorts the group tree once (pointer-only Kahn sort per group), flattens it into stages and builds one scheduler graph per segment. It runs on the first `Update` after an `Add` and is cached after that, so this is a load-time cost.");
        sb.AppendLine("- p2: per-update overhead with empty systems. The pipeline adds one scheduler run per segment plus a check per playback point; with several workers each system finishes under the scheduler's lock and is timed, and pool helpers are woken only when the ready systems' measured time pays for it, so empty systems stay on the caller. `MaxThreads = 1` walks a precomputed order with no locks.");
        sb.AppendLine("- p3: three systems writing different components share a segment and run at the same time; the serialized row is the same pipeline with `MaxThreads = 1`.");
        sb.AppendLine("- p4: commands recorded into a playback point by a system and replayed at the point, against the same commands in a plain `EntityCommandBuffer` played by hand.");
        sb.AppendLine("- p5: before a system runs, the pipeline completes only in-flight jobs that touch the system's declared types. A system on an unrelated type starts at once; one on the job's type waits for it.");
        sb.AppendLine("- Before the scheduler work in this round (same machine, `--quick`): 16 empty systems cost 4.2 µs per run with one worker (scanning 193 command-buffer slots per system) and 13 to 17 µs with all threads (a pool wake-up for systems that take nanoseconds); creating and building a 64-system pipeline cost 30.7 µs per system (eager 12 KiB command buffers and attribute reflection per Add).");
        sb.AppendLine("- `alloc B/op` counts every thread; the pipeline and its schedulers allocate nothing per update after warm-up (PipelineTests.UpdateDoesNotAllocateAfterWarmUp).");
        string md = sb.ToString();
        Console.WriteLine(md);
        string path = Path.Combine(FindProjectDir(), $"results-{label}.md");
        File.WriteAllText(path, md);
        Console.Error.WriteLine($"Wrote {path}");
        return 0;
    }

    private static readonly Type[] Tags = { typeof(K0), typeof(K1), typeof(K2), typeof(K3), typeof(K4), typeof(K5), typeof(K6), typeof(K7) };

    private static void AddEmpty<TA, TB>(SystemPipeline p, SystemDesc desc, Type? group) where TA : struct where TB : struct
    {
        if (group == null) p.Add(default(PEmpty<TA, TB>), desc);
        else p.Add(default(PEmpty<TA, TB>), desc, group);
    }

    private static void AddEmpty3<TA, TB, TC>(SystemPipeline p, SystemDesc desc, Type? group) where TA : struct where TB : struct where TC : struct
        => p.Add(default(PEmpty3<TA, TB, TC>), desc, group!);

    private static void AddEmptyToScheduler<TA, TB>(SystemScheduler s, SystemDesc desc) where TA : struct where TB : struct
        => s.Add(default(PEmpty<TA, TB>), desc);

    private static List<T> EmptyAdders<T>(string method, int count) where T : Delegate
    {
        var mi = typeof(Program).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!;
        var list = new List<T>();
        for (int i = 0; i < count; i++)
            list.Add((T)mi.MakeGenericMethod(Tags[i / 8], Tags[i % 8]).CreateDelegate(typeof(T)));
        return list;
    }

    private static SystemDesc DescFor(int i) => (i % 3) switch
    {
        0 => default(SystemDesc).Write<Position>(),
        1 => default(SystemDesc).Write<Velocity>().Read<Position>(),
        _ => default(SystemDesc).Write<Rotation>(),
    };

    // ------------------------------------------------------------ p1. build and sort
    private static IEnumerable<Row> PipelineBuild(int iters)
    {
        var adders = EmptyAdders<Action<SystemPipeline, SystemDesc, Type?>>(nameof(AddEmpty), 64);
        var groups = new[] { typeof(BenchGroupA), typeof(BenchGroupB), typeof(BenchGroupC), typeof(BenchGroupD) };
        var list = new List<Row>();
        string sn = "p1. Build 64 systems in 4 ordered groups (+3 root groups, 6 points)";
        const int reps = 20;
        var pipes = new SystemPipeline[reps];

        list.Add(Measure(sn, "new SystemPipeline + 64 x Add + Build + Dispose", reps * 64, 3, iters, null, () =>
        {
            for (int r = 0; r < reps; r++)
            {
                var p = new SystemPipeline();
                for (int i = 0; i < 64; i++) adders[i](p, DescFor(i), groups[i % 4]);
                p.GetPlaybackPoint<BeginSimulationCommandBuffer>();
                p.GetPlaybackPoint<EndSimulationCommandBuffer>();
                p.Build();
                p.Dispose();
            }
        }, null, "ns/system"));

        list.Add(Measure(sn, "Build only (after 64 x Add)", reps * 64, 3, iters, () =>
        {
            for (int r = 0; r < reps; r++)
            {
                var p = new SystemPipeline();
                for (int i = 0; i < 64; i++) adders[i](p, DescFor(i), groups[i % 4]);
                p.GetPlaybackPoint<BeginSimulationCommandBuffer>();
                p.GetPlaybackPoint<EndSimulationCommandBuffer>();
                pipes[r] = p;
            }
        }, () =>
        {
            for (int r = 0; r < reps; r++) pipes[r].Build();
        }, () =>
        {
            for (int r = 0; r < reps; r++) pipes[r].Dispose();
        }, "ns/system"));

        // 512 systems in 4 groups: segments of 128 systems whose graphs are worth building on several threads
        var mi = typeof(Program).GetMethod(nameof(AddEmpty3), BindingFlags.NonPublic | BindingFlags.Static)!;
        var big = new List<Action<SystemPipeline, SystemDesc, Type?>>();
        for (int i = 0; i < 512; i++)
            big.Add((Action<SystemPipeline, SystemDesc, Type?>)mi.MakeGenericMethod(Tags[i / 64], Tags[i / 8 % 8], Tags[i % 8])
                .CreateDelegate(typeof(Action<SystemPipeline, SystemDesc, Type?>)));
        var threshold = typeof(SystemPipeline).GetField("ParallelBuildSystems", BindingFlags.NonPublic | BindingFlags.Static)!;
        object saved = threshold.GetValue(null)!;
        string sb = "p1. Build 512 systems in 4 ordered groups (segments of 128)";
        const int bigReps = 4;
        foreach (bool parallel in new[] { false, true })
        {
            threshold.SetValue(null, parallel ? 64 : int.MaxValue);
            list.Add(Measure(sb, parallel ? "Build only, segments built in parallel" : "Build only, segments built one after another", bigReps * 512, 2, iters, () =>
            {
                for (int r = 0; r < bigReps; r++)
                {
                    var p = new SystemPipeline();
                    for (int i = 0; i < 512; i++) big[i](p, DescFor(i), groups[i % 4]);
                    pipes[r] = p;
                }
            }, () =>
            {
                for (int r = 0; r < bigReps; r++) pipes[r].Build();
            }, () =>
            {
                for (int r = 0; r < bigReps; r++) pipes[r].Dispose();
            }, "ns/system"));
        }
        threshold.SetValue(null, saved);
        return list;
    }

    // ------------------------------------------------------------ p2. per-update overhead with empty systems
    private static IEnumerable<Row> PipelineOverhead(int iters)
    {
        var world = NativeWorld.Create();
        var list = new List<Row>();
        const int reps = 2000;
        const int n = 16;
        string sn = $"p2. Update overhead, {n} empty systems";
        var pAdders = EmptyAdders<Action<SystemPipeline, SystemDesc, Type?>>(nameof(AddEmpty), n);
        var sAdders = EmptyAdders<Action<SystemScheduler, SystemDesc>>(nameof(AddEmptyToScheduler), n);

        list.Add(Measure(sn, "direct calls: 16 x system.Update(ref ctx) (floor)", reps, 5, iters, null, () =>
        {
            var ctx = default(SystemContext);
            for (int r = 0; r < reps; r++)
            {
                default(PEmpty<K0, K0>).Update(ref ctx); default(PEmpty<K0, K1>).Update(ref ctx); default(PEmpty<K0, K2>).Update(ref ctx); default(PEmpty<K0, K3>).Update(ref ctx);
                default(PEmpty<K0, K4>).Update(ref ctx); default(PEmpty<K0, K5>).Update(ref ctx); default(PEmpty<K0, K6>).Update(ref ctx); default(PEmpty<K0, K7>).Update(ref ctx);
                default(PEmpty<K1, K0>).Update(ref ctx); default(PEmpty<K1, K1>).Update(ref ctx); default(PEmpty<K1, K2>).Update(ref ctx); default(PEmpty<K1, K3>).Update(ref ctx);
                default(PEmpty<K1, K4>).Update(ref ctx); default(PEmpty<K1, K5>).Update(ref ctx); default(PEmpty<K1, K6>).Update(ref ctx); default(PEmpty<K1, K7>).Update(ref ctx);
            }
        }, null, "ns/update"));

        foreach (int threads in new[] { 1, 0 })
        {
            var opts = threads == 1 ? ScheduleOptions.Threads(1) : default;
            string tl = threads == 1 ? "MaxThreads=1" : "all threads";

            using (var s = new SystemScheduler())
            {
                for (int i = 0; i < n; i++) sAdders[i](s, DescFor(i));
                s.Build();
                list.Add(Measure(sn, $"flat SystemScheduler.Run, {tl}", reps, 5, iters, null, () =>
                {
                    for (int r = 0; r < reps; r++) s.Run(world, opts);
                }, null, "ns/update"));
            }

            using (var p = new SystemPipeline())
            {
                for (int i = 0; i < n; i++) pAdders[i](p, DescFor(i), null);
                p.Build();
                list.Add(Measure(sn, $"SystemPipeline.Update, one group, {tl}", reps, 5, iters, null, () =>
                {
                    for (int r = 0; r < reps; r++) p.Update(world, opts);
                }, null, "ns/update"));
            }

            using (var p = new SystemPipeline())
            {
                var roots = new[] { typeof(InitializationGroup), typeof(SimulationGroup), typeof(PresentationGroup) };
                for (int i = 0; i < n; i++) pAdders[i](p, DescFor(i), roots[i % 3]);
                p.GetPlaybackPoint<BeginInitializationCommandBuffer>(); p.GetPlaybackPoint<EndInitializationCommandBuffer>();
                p.GetPlaybackPoint<BeginSimulationCommandBuffer>(); p.GetPlaybackPoint<EndSimulationCommandBuffer>();
                p.GetPlaybackPoint<BeginPresentationCommandBuffer>(); p.GetPlaybackPoint<EndPresentationCommandBuffer>();
                p.Build();
                list.Add(Measure(sn, $"SystemPipeline.Update, 3 root groups + 6 points ({p.StageCount} stages), {tl}", reps, 5, iters, null, () =>
                {
                    for (int r = 0; r < reps; r++) p.Update(world, opts);
                }, null, "ns/update"));
            }
        }
        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ p3. parallel segment on real work
    private static IEnumerable<Row> PipelineParallel(int n, int iters)
    {
        var world = NativeWorld.Create();
        for (int i = 0; i < n; i++) world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1), new Rotation());
        var qp = world.Query().With<Position>().Build();
        var qv = world.Query().With<Velocity>().Build();
        var qr = world.Query().With<Rotation>().Build();
        var list = new List<Row>();
        string sn = $"p3. 3 systems x {n / 1000}k entities, each writing its own component";

        list.Add(Measure(sn, "direct: three ForEach calls in a row", n, 3, iters, null, () =>
        {
            var ctx = default(SystemContext);
            new MoveSys { Q = qp }.Update(ref ctx); new DampSys { Q = qv }.Update(ref ctx); new SpinSys { Q = qr }.Update(ref ctx);
        }, null, "ns/entity"));

        using var p = new SystemPipeline();
        p.Add(new MoveSys { Q = qp }, default(SystemDesc).Write<Position>());
        p.Add(new DampSys { Q = qv }, default(SystemDesc).Write<Velocity>());
        p.Add(new SpinSys { Q = qr }, default(SystemDesc).Write<Rotation>());
        var one = ScheduleOptions.Threads(1);
        list.Add(Measure(sn, "SystemPipeline.Update, MaxThreads=1 (serialized)", n, 3, iters, null, () => p.Update(world, one), null, "ns/entity"));
        list.Add(Measure(sn, "SystemPipeline.Update, all threads (one segment, 3 systems at once)", n, 3, iters, null, () => p.Update(world), null, "ns/entity"));
        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ p4. playback point cost
    private static IEnumerable<Row> PipelinePlayback(int n, int iters)
    {
        var world = NativeWorld.Create();
        var targets = new Entity[n];
        for (int i = 0; i < n; i++) targets[i] = world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        var list = new List<Row>();
        string sn = $"p4. {n / 1000}k commands through a playback point";
        var one = ScheduleOptions.Threads(1);

        var ecb = EntityCommandBuffer.Create(NativeAllocator.Default);
        list.Add(Measure(sn, "plain ECB: record SetComponent + Playback", n, 3, iters, null, () =>
        {
            for (int i = 0; i < n; i++) ecb.SetComponent(targets[i], new Position(i, 0, 0));
            ecb.Playback(ref world);
        }, null, "ns/command"));

        using (var p = new SystemPipeline())
        {
            var point = p.GetPlaybackPoint<EndSimulationCommandBuffer>();
            p.Add(new SetIntoPoint { Point = point, Targets = targets }, default);
            list.Add(Measure(sn, "pipeline: system records SetComponent into EndSimulation, Update plays it", n, 3, iters, null,
                () => p.Update(world, one), null, "ns/command"));
        }

        bool remove = false;
        list.Add(Measure(sn, "plain ECB: record Add/Remove<Frozen> (alternating) + Playback", n, 3, iters, null, () =>
        {
            if (remove) for (int i = 0; i < n; i++) ecb.RemoveComponent<Frozen>(targets[i]);
            else for (int i = 0; i < n; i++) ecb.AddComponent(targets[i], default(Frozen));
            remove = !remove;
            ecb.Playback(ref world);
        }, null, "ns/command"));
        if (remove) { for (int i = 0; i < n; i++) ecb.RemoveComponent<Frozen>(targets[i]); ecb.Playback(ref world); }

        using (var p = new SystemPipeline())
        {
            var point = p.GetPlaybackPoint<EndSimulationCommandBuffer>();
            p.Add(new AddIntoPoint { Point = point, Targets = targets }, default);
            list.Add(Measure(sn, "pipeline: system records Add/Remove<Frozen> into EndSimulation, Update plays it", n, 3, iters, null,
                () => p.Update(world, one), null, "ns/command"));
        }
        ecb.Dispose();
        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ p5. selective job sync before systems
    private static IEnumerable<Row> PipelineJobSync(int n, int iters)
    {
        var world = NativeWorld.Create();
        for (int i = 0; i < n; i++) world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        world.CreateEntity(new Rotation());
        var qpv = world.Query().With<Position>().With<Velocity>().Build();
        var slow = new SlowMoveJob { Rounds = 6 };
        var rows = new List<Row>();
        string sn = $"p5. Update while a job over {n / 1000}k (Position, Velocity) runs";

        using var unrelated = new SystemPipeline();
        unrelated.Add(default(WriteRotationSys), default(SystemDesc).Write<Rotation>());
        using var related = new SystemPipeline();
        related.Add(default(WritePositionSys), default(SystemDesc).Write<Position>());
        var one = ScheduleOptions.Threads(1);

        foreach (var (p, api) in new[] { (unrelated, "inner: system writes Rotation (unrelated), starts at once"), (related, "inner: system writes Position, waits for the job") })
        {
            var times = new double[iters];
            int stillRunning = 0;
            for (int w = 0; w < 10; w++) { var hw = qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow); p.Update(world, one); hw.Complete(); }
            for (int it = 0; it < iters; it++)
            {
                FullCollect();
                var h = qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow);
                long t0 = Stopwatch.GetTimestamp();
                p.Update(world, one);
                long t1 = Stopwatch.GetTimestamp();
                if (!h.IsCompleted) stillRunning++;
                h.Complete();
                times[it] = (t1 - t0) * (1e9 / Stopwatch.Frequency) / 1000.0;
            }
            Array.Sort(times);
            var row = new Row(sn, api, 1, times[iters / 2], times[0], times[^1], "us/update", 0, 0);
            Console.Error.WriteLine($"  {sn,-36} {row.MedianNs,9:F2} us/update (min {row.MinNs:F2}, max {row.MaxNs:F2})  | {api}  [job still running after Update in {stillRunning}/{iters} frames]");
            rows.Add(row);
        }
        rows.Add(Measure(sn, "reference: ScheduleForEach<SlowMoveJob>().Complete()", 1000, 3, iters, null, () =>
        {
            qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow).Complete();
        }, null, "us/update"));
        world.Dispose();
        return rows;
    }
}
