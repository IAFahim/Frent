// Multithreading and command buffer benchmarks: `dotnet run -c Release --project Frent.Native.Perf -- --mt [label] [--quick]`.
// The parent process starts one child per thread count with DOTNET_PROCESSOR_COUNT set, so the default APIs
// (which size themselves from Environment.ProcessorCount) see 1, 2 or 4 CPUs. Children print rows; the parent renders
// results-mt-<label>.md.
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Frent.Native;

namespace Frent.Native.Perf;

public struct Tag { }
public struct Health { public int Value; }

public unsafe struct SetPositionChunkJob : IChunkJob
{
    public EntityCommandBuffer.ParallelWriter Writer;
    public ComponentType Pos;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        for (int i = 0; i < chunk.Count; i++)
            Writer.SetComponent(chunkIndexInQuery, chunk.Entities[i], Pos, new Position(i, 0, 0));
    }
}

#if !FRENT_BEFORE
public unsafe struct SetPositionBoundChunkJob : IChunkJob
{
    public EntityCommandBuffer.ParallelWriter Writer;
    public ComponentType Pos;

    public void Execute(in ChunkView chunk, int chunkIndexInQuery)
    {
        var w = Writer.ForThread(chunk.ThreadIndex);
        for (int i = 0; i < chunk.Count; i++)
            w.SetComponent(chunkIndexInQuery, chunk.Entities[i], Pos, new Position(i, 0, 0));
    }
}
#endif

#if !FRENT_BEFORE
public struct HealJob : IForEach<Health, Rotation>
{
    public void Execute(ref Health h, ref Rotation r) { h.Value += 1; r.W += h.Value; }
}

public struct MoveSystem : ISystem
{
    public NativeQuery Query;
    public bool Parallel;
    public void Update(ref SystemContext ctx)
    {
        if (Parallel) Query.ScheduleParallelForEach<MoveJob, Position, Velocity>(default, ctx.Options);
        else { var job = default(MoveJob); Query.ForEach<MoveJob, Position, Velocity>(ref job); }
    }
}

public struct HealSystem : ISystem
{
    public NativeQuery Query;
    public bool Parallel;
    public void Update(ref SystemContext ctx)
    {
        if (Parallel) Query.ScheduleParallelForEach<HealJob, Health, Rotation>(default, ctx.Options);
        else { var job = default(HealJob); Query.ForEach<HealJob, Health, Rotation>(ref job); }
    }
}

public struct EmptySystem : ISystem
{
    public void Update(ref SystemContext ctx) { }
}
#endif

public static unsafe partial class Program
{
    private static readonly int[] MtThreadCounts = { 1, 2, 4 };

    private static int MtMain(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--child")
            return MtChild(int.Parse(args[1], CultureInfo.InvariantCulture), args.Contains("--quick"));

        string label = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "mt";
        bool quick = args.Contains("--quick");
        var total = Stopwatch.StartNew();
        var rows = new List<(int Threads, Row Row)>();
        foreach (int t in MtThreadCounts)
        {
            Console.Error.WriteLine($"-- child with DOTNET_PROCESSOR_COUNT={t}");
            var psi = new ProcessStartInfo(Environment.ProcessPath!)
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            string dll = typeof(Program).Assembly.Location;
            if (Path.GetFileName(Environment.ProcessPath!).StartsWith("dotnet", StringComparison.OrdinalIgnoreCase))
                psi.ArgumentList.Add(dll);
            psi.ArgumentList.Add("--mt");
            psi.ArgumentList.Add("--child");
            psi.ArgumentList.Add(t.ToString(CultureInfo.InvariantCulture));
            if (quick) psi.ArgumentList.Add("--quick");
            psi.Environment["DOTNET_PROCESSOR_COUNT"] = t.ToString(CultureInfo.InvariantCulture);
            // With one CPU the runtime multiplies the tier-up delay by 10, so hot loops measured in short repeated calls
            // stayed in tier-0 code (7-13 ns/entity instead of ~1.7). Use the same delay for every thread count.
            psi.Environment["DOTNET_TC_DelaySingleProcMultiplier"] = "1";
            using var p = Process.Start(psi)!;
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) throw new Exception($"child failed with {p.ExitCode}");
            foreach (var line in output.Split('\n'))
            {
                if (!line.StartsWith("ROW\t", StringComparison.Ordinal)) continue;
                var f = line.TrimEnd('\r').Split('\t');
                var ci = CultureInfo.InvariantCulture;
                rows.Add((t, new Row(f[1], f[2], long.Parse(f[3], ci), double.Parse(f[4], ci), double.Parse(f[5], ci),
                    double.Parse(f[6], ci), f[7], double.Parse(f[8], ci), double.Parse(f[9], ci))));
            }
        }
        total.Stop();

        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        sb.AppendLine($"# Frent.Native.Perf multithreading and command buffer results: `{label}`");
        sb.AppendLine();
        sb.AppendLine($"- Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- {RuntimeInformationString()}");
        sb.AppendLine($"- Harness wall time {total.Elapsed.TotalSeconds:F1}s. One child process per thread count with `DOTNET_PROCESSOR_COUNT` = threads, so APIs that default to `Environment.ProcessorCount` use that many threads. `DOTNET_TC_DelaySingleProcMultiplier=1` so the 1-CPU child tiers up like the others.");
        sb.AppendLine("- Same measurement core as results-native.md: warmup >= 600 ms, median of the measured iterations, full GC before each iteration (outside timing). Small cases repeat the operation inside one timed iteration; the time is divided by the total operation count.");
        sb.AppendLine("- The machine has 4 logical CPUs and other builds were running at the same time, so treat differences under about 15% as noise.");
        sb.AppendLine();
        sb.AppendLine("| Scenario | API | ops/iter | threads | median | min | max | unit | alloc B/op |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---|---:|");
        foreach (var (t, r) in rows.OrderBy(x => x.Row.Scenario, StringComparer.Ordinal).ThenBy(x => x.Row.Api, StringComparer.Ordinal).ThenBy(x => x.Threads))
            sb.AppendLine(string.Create(inv, $"| {r.Scenario} | `{r.Api}` | {r.OpsPerIter:N0} | {t} | {r.MedianNs:F2} | {r.MinNs:F2} | {r.MaxNs:F2} | {r.Unit} | {r.AllocPerOp:F2} |"));
        string md = sb.ToString();
        Console.WriteLine(md);
        string path = Path.Combine(FindProjectDir(), $"results-mt-{label}.md");
        File.WriteAllText(path, md);
        Console.Error.WriteLine($"Wrote {path}");
        return 0;
    }

    private static void Emit(Row r)
    {
        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine(string.Create(ci, $"ROW\t{r.Scenario}\t{r.Api}\t{r.OpsPerIter}\t{r.MedianNs}\t{r.MinNs}\t{r.MaxNs}\t{r.Unit}\t{r.AllocPerOp}\t{r.Gen0PerIter}"));
    }

    private static int MtChild(int threads, bool quick)
    {
        Console.Error.WriteLine($"  child: ProcessorCount={Environment.ProcessorCount}");
        int iters = quick ? 11 : 31;
        foreach (int n in new[] { 10_000, 100_000, 1_000_000 })
            foreach (var r in ParallelIteration(n, iters)) Emit(r);
        foreach (var r in CommandBufferMt(quick ? 20_000 : 100_000, iters)) Emit(r);
#if !FRENT_BEFORE
        foreach (var r in SystemsMt(iters)) Emit(r);
#endif
        return 0;
    }

    /// <summary>Repetitions so one timed iteration covers about 2 ms of a 1.7 ns/entity loop.</summary>
    private static int Reps(int n) => Math.Max(1, 1_000_000 / n);

    private static IEnumerable<Row> ParallelIteration(int n, int iters)
    {
        var world = NativeWorld.Create();
        for (int i = 0; i < n; i++)
            world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        var query = world.Query().With<Position>().With<Velocity>().Build();
        var chunkJob = new MoveChunkJob { Pos = ComponentType<Position>.Value, Vel = ComponentType<Velocity>.Value };
        int reps = Reps(n);
        string sn = $"h. Iterate {n / 1000}k";
        var list = new List<Row>
        {
            Measure(sn, "query.RunChunks(ref IChunkJob) (1 thread, reference)", (long)n * reps, 5, iters, null, () =>
            {
                for (int r = 0; r < reps; r++) { var job = chunkJob; query.RunChunks(ref job); }
            }, null, "ns/entity"),
            Measure(sn, "query.ScheduleParallel(IChunkJob)", (long)n * reps, 5, iters, null, () =>
            {
                for (int r = 0; r < reps; r++) query.ScheduleParallel(chunkJob);
            }, null, "ns/entity"),
#if !FRENT_BEFORE
            Measure(sn, "query.ScheduleParallel(IChunkJob, MinItemsPerThread = 1) (always split)", (long)n * reps, 5, iters, null, () =>
            {
                var o = ScheduleOptions.Threads(0, 1);
                for (int r = 0; r < reps; r++) query.ScheduleParallel(chunkJob, o);
            }, null, "ns/entity"),
            Measure(sn, "query.ScheduleParallelForEach<MoveJob, Position, Velocity>(job)", (long)n * reps, 5, iters, null, () =>
            {
                for (int r = 0; r < reps; r++) query.ScheduleParallelForEach<MoveJob, Position, Velocity>(default);
            }, null, "ns/entity"),
#endif
        };
        world.Dispose();
        return list;
    }

    private static IEnumerable<Row> CommandBufferMt(int n, int iters)
    {
        var world = NativeWorld.Create();
        var entities = new Entity[n];
        for (int i = 0; i < n; i++)
            entities[i] = world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        var query = world.Query().With<Position>().With<Velocity>().Build();
        var ecb = world.CreateCommandBuffer();
        var pos = ComponentType<Position>.Value;
        var rot = ComponentType<Rotation>.Value;
        var tag = ComponentType<Tag>.Value;
        var list = new List<Row>();

        list.Add(Measure("i. ECB record (parallel job)", "ScheduleParallel job: ParallelWriter.SetComponent(chunkIndex, e, Position) per entity", n, 3, iters, null, () =>
        {
            query.ScheduleParallel(new SetPositionChunkJob { Writer = ecb.AsParallelWriter(), Pos = pos });
        }, () => ecb.Clear(), "ns/cmd"));

#if !FRENT_BEFORE
        list.Add(Measure("i. ECB record (parallel job, thread-bound)", "ScheduleParallel job: Writer.ForThread(chunk.ThreadIndex).SetComponent(chunkIndex, e, Position)", n, 3, iters, null, () =>
        {
            query.ScheduleParallel(new SetPositionBoundChunkJob { Writer = ecb.AsParallelWriter(), Pos = pos });
        }, () => ecb.Clear(), "ns/cmd"));

#endif
        list.Add(Measure("i. ECB record (1 thread)", "ParallelWriter.AddComponent(sortKey, e, type, Rotation), unbound", n, 3, iters, null, () =>
        {
            var pw = ecb.AsParallelWriter();
            for (int i = 0; i < entities.Length; i++) pw.AddComponent(i >> 9, entities[i], rot, default(Rotation));
        }, () => ecb.Clear(), "ns/cmd"));

#if !FRENT_BEFORE
        list.Add(Measure("i. ECB record (1 thread)", "ParallelWriter.ForThread(i).AddComponent(sortKey, e, type, Rotation)", n, 3, iters, null, () =>
        {
            var pw = ecb.AsParallelWriter().ForThread(NativeJobs.CurrentThreadIndex);
            for (int i = 0; i < entities.Length; i++) pw.AddComponent(i >> 9, entities[i], rot, default(Rotation));
        }, () => ecb.Clear(), "ns/cmd"));
#endif

        list.Add(Measure("i. ECB playback Set-only", "Playback of N SetComponent(Position) recorded by a parallel job", n, 3, iters,
            () => query.ScheduleParallel(new SetPositionChunkJob { Writer = ecb.AsParallelWriter(), Pos = pos }),
            () => ecb.Playback(ref world), null, "ns/cmd"));

        list.Add(Measure("i. ECB playback Add", "Playback of N AddComponent(Rotation) (then RemoveComponent untimed)", n, 3, iters,
            () =>
            {
                var pw = ecb.AsParallelWriter();
                for (int i = 0; i < entities.Length; i++) pw.AddComponent(i >> 9, entities[i], rot, default(Rotation));
            },
            () => ecb.Playback(ref world),
            () => { for (int i = 0; i < entities.Length; i++) world.RemoveComponent<Rotation>(entities[i]); }, "ns/entity"));

        list.Add(Measure("i. ECB playback Add+Add+Set", "Playback of AddComponent(Rotation), AddComponent(Tag), SetComponent(Position) per entity", n, 3, iters,
            () =>
            {
                var pw = ecb.AsParallelWriter();
                for (int i = 0; i < entities.Length; i++)
                {
                    pw.AddComponent(i >> 9, entities[i], rot, default(Rotation));
                    pw.AddComponent(i >> 9, entities[i], tag);
                    pw.SetComponent(i >> 9, entities[i], pos, new Position(i, 1, 1));
                }
            },
            () => ecb.Playback(ref world),
            () =>
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    world.RemoveComponent<Rotation>(entities[i]);
                    world.RemoveComponent<Tag>(entities[i]);
                }
            }, "ns/entity"));

        ecb.Dispose();
        world.Dispose();
        return list;
    }

#if !FRENT_BEFORE
    private static IEnumerable<Row> SystemsMt(int iters)
    {
        const int half = 500_000;
        var world = NativeWorld.Create();
        for (int i = 0; i < half; i++) world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        for (int i = 0; i < half; i++) world.CreateEntity(new Health { Value = i }, default(Rotation));
        var move = world.Query().With<Position>().With<Velocity>().Build();
        var heal = world.Query().With<Health>().With<Rotation>().Build();
        var moveDesc = SystemDesc.FromQuery(move.Desc).Write<Position>();
        var healDesc = SystemDesc.FromQuery(heal.Desc).Write<Health>().Write<Rotation>();
        var list = new List<Row>();
        const string sn = "j. Systems: 2 independent systems x 500k entities";

        list.Add(Measure(sn, "both systems' ForEach called in sequence (1 thread, reference)", 2 * half, 3, iters, null, () =>
        {
            var m = default(MoveJob); move.ForEach<MoveJob, Position, Velocity>(ref m);
            var h = default(HealJob); heal.ForEach<HealJob, Health, Rotation>(ref h);
        }, null, "ns/entity"));

        foreach (bool parallel in new[] { false, true })
        {
            using var s = new SystemScheduler();
            s.Add(new MoveSystem { Query = move, Parallel = parallel }, moveDesc);
            s.Add(new HealSystem { Query = heal, Parallel = parallel }, healDesc);
            list.Add(Measure(sn, parallel ? "SystemScheduler.Run, systems use ScheduleParallelForEach" : "SystemScheduler.Run, systems use serial ForEach (system-level parallelism only)",
                2 * half, 3, iters, null, () => s.Run(world), null, "ns/entity"));
        }

        using (var s = new SystemScheduler())
        {
            for (int i = 0; i < 8; i++) s.Add(new EmptySystem(), i % 2 == 0 ? SystemDesc.FromQuery(move.Desc) : SystemDesc.FromQuery(heal.Desc));
            const int runs = 1000;
            list.Add(Measure("j. Systems: scheduler overhead", "SystemScheduler.Run with 8 empty non-conflicting systems", runs, 3, iters, null, () =>
            {
                for (int r = 0; r < runs; r++) s.Run(world);
            }, null, "ns/run"));
        }
        using (var s = new SystemScheduler())
        {
            for (int i = 0; i < 8; i++) s.Add(new EmptySystem(), SystemDesc.FromQuery(move.Desc).Write<Position>());
            const int runs = 1000;
            list.Add(Measure("j. Systems: scheduler overhead", "SystemScheduler.Run with 8 empty systems in one chain", runs, 3, iters, null, () =>
            {
                for (int r = 0; r < runs; r++) s.Run(world);
            }, null, "ns/run"));
        }
        world.Dispose();
        return list;
    }
#endif
}
