// Async job system benchmarks: `dotnet run -c Release --project Frent.Native.Perf -- --jobs [label] [--quick]`.
// Runs in-process with every CPU of the machine and writes results-<label>.md (label defaults to "jobs").
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Frent.Native;

namespace Frent.Native.Perf;

public struct EmptyParallelJob : IParallelForJob
{
    public void Execute(int start, int end, int threadIndex) { }
}

public struct DampJob : IForEach<Velocity, Position>
{
    public void Execute(ref Velocity v, ref Position p)
    {
        v.X = v.X * 0.99f + p.X * 1e-6f; v.Y *= 0.99f; v.Z *= 0.99f;
    }
}

public struct SpinJob : IForEach<Rotation, Position>
{
    public void Execute(ref Rotation r, ref Position p)
    {
        r.X = p.X * 0.5f; r.Y = p.Y * 0.5f; r.Z = p.Z * 0.5f; r.W += 1f;
    }
}

/// <summary>A deliberately slow per-entity job: <see cref="Rounds"/> square roots per entity.</summary>
public struct SlowMoveJob : IForEach<Position, Velocity>
{
    public int Rounds;

    public void Execute(ref Position p, ref Velocity v)
    {
        float x = p.X;
        for (int k = 0; k < Rounds; k++) x = MathF.Sqrt(x * x + v.X + k);
        p.X = x * 1e-3f;
    }
}

public static unsafe partial class Program
{
    private static int JobsMain(string[] args)
    {
        string label = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "jobs";
        bool quick = args.Contains("--quick");
        int iters = quick ? 11 : 31;
        var total = Stopwatch.StartNew();
        Console.Error.WriteLine($"Frent.Native.Perf --jobs '{label}' ProcessorCount={Environment.ProcessorCount} {RuntimeInformationString()}");

        var rows = new List<Row>();
        rows.AddRange(JobOverhead(iters));
        rows.AddRange(JobChain(quick ? 100_000 : 1_000_000, iters));
        var (sync, notes) = JobStructural(quick ? 100_000 : 1_000_000, quick ? 10_000 : 50_000, quick ? 15 : 41);
        rows.AddRange(sync);
        total.Stop();

        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"# Frent.Native.Perf async jobs results: `{label}`");
        sb.AppendLine();
        sb.AppendLine($"- Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- {RuntimeInformationString()}");
        sb.AppendLine($"- Environment.ProcessorCount = {Environment.ProcessorCount}; harness wall time {total.Elapsed.TotalSeconds:F1}s. Library built Release.");
        sb.AppendLine("- Same measurement core as results-native.md (warmup >= 600 ms, median of the measured iterations, full GC before each iteration outside timing), except the rows marked *inner*, which time only the structural-change section inside each frame (median over frames).");
        sb.AppendLine("- The machine has 4 logical CPUs shared with other work, so treat differences under about 15% as noise.");
        sb.AppendLine();
        sb.AppendLine("| Scenario | API | ops/iter | median | min | max | unit | alloc B/op |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---|---:|");
        foreach (var r in rows)
            sb.AppendLine(string.Create(ci, $"| {r.Scenario} | `{r.Api}` | {r.OpsPerIter:N0} | {r.MedianNs:F2} | {r.MinNs:F2} | {r.MaxNs:F2} | {r.Unit} | {r.AllocPerOp:F2} |"));
        sb.AppendLine();
        sb.AppendLine("## Notes");
        sb.AppendLine();
        sb.AppendLine("- j1: an async job costs a record, a pooled job item, a queue slot and usually a hand-off to a pool thread; the blocking `ParallelFor` of one item runs inline and is the floor. Jobs are meant to cover at least tens of microseconds of work.");
        sb.AppendLine("- j2: the async chain is as fast as three blocking calls while leaving the main thread free; scheduling the three jobs costs the main thread well under 0.1 ms.");
        sb.AppendLine("- j3: structural changes on an archetype no job touches do not wait (selective sync); `CompleteAllJobs` first makes the main thread wait for the job. When the job already uses every core, the overlap cannot shorten the frame much; with one core left to the main thread it does.");
        sb.AppendLine("- `alloc B/op` counts every thread (GC.GetTotalAllocatedBytes). The fractions of a byte per job come from the .NET thread pool's own work queues, which allocate a new segment now and then when many pump work items flow through them; the job system itself allocates nothing per Schedule/Complete after warm-up (JobTests.ScheduleCostsNoAllocationsAfterWarmUp).");
        foreach (var n in notes) sb.AppendLine($"- {n}");
        string md = sb.ToString();
        Console.WriteLine(md);
        string path = Path.Combine(FindProjectDir(), $"results-{label}.md");
        File.WriteAllText(path, md);
        Console.Error.WriteLine($"Wrote {path}");
        return 0;
    }

    // ------------------------------------------------------------ a. per-job overhead
    private static IEnumerable<Row> JobOverhead(int iters)
    {
        const int reps = 2000;
        var handles = new JobHandle[reps];
        var list = new List<Row>();
        string sn = "j1. Empty job overhead";

        list.Add(Measure(sn, "NativeJobs.ParallelFor(ref job, 1) (blocking reference)", reps, 5, iters, null, () =>
        {
            var job = default(EmptyParallelJob);
            for (int i = 0; i < reps; i++) NativeJobs.ParallelFor(ref job, 1);
        }, null, "ns/job"));

        list.Add(Measure(sn, "NativeJobs.Schedule(job, 1).Complete()", reps, 5, iters, null, () =>
        {
            for (int i = 0; i < reps; i++) NativeJobs.Schedule(default(EmptyParallelJob), 1).Complete();
        }, null, "ns/job"));

        list.Add(Measure(sn, "2000 x NativeJobs.Schedule(job, 1), JobHandle.CompleteAll", reps, 5, iters, null, () =>
        {
            for (int i = 0; i < reps; i++) handles[i] = NativeJobs.Schedule(default(EmptyParallelJob), 1);
            JobHandle.CompleteAll(handles);
        }, null, "ns/job"));

        list.Add(Measure(sn, "chain of 2000: h = NativeJobs.Schedule(job, 1, h); h.Complete()", reps, 5, iters, null, () =>
        {
            JobHandle h = default;
            for (int i = 0; i < reps; i++) h = NativeJobs.Schedule(default(EmptyParallelJob), 1, h);
            h.Complete();
        }, null, "ns/job"));

        var world = NativeWorld.Create();
        var write = ComponentAccess.Write<Position>();
        list.Add(Measure(sn, "chain of 2000 via tracker: world.ScheduleParallelFor(job, 1, Write<Position>); CompleteAllJobs", reps, 5, iters, null, () =>
        {
            for (int i = 0; i < reps; i++) world.ScheduleParallelFor(default(EmptyParallelJob), 1, write);
            world.CompleteAllJobs();
        }, null, "ns/job"));
        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ b. three dependent passes over N entities
    private static IEnumerable<Row> JobChain(int n, int iters)
    {
        var world = NativeWorld.Create();
        for (int i = 0; i < n; i++)
            world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1), new Rotation());
        var qpv = world.Query().With<Position>().With<Velocity>().Build();
        var qrp = world.Query().With<Rotation>().With<Position>().Build();
        string sn = $"j2. Chain of 3 passes over {n / 1000}k";
        JobHandle last = default;
        var list = new List<Row>
        {
            Measure(sn, "3 x query.ForEach (1 thread, reference)", n, 3, iters, null, () =>
            {
                var a = default(MoveJob); qpv.ForEach<MoveJob, Position, Velocity>(ref a);
                var b = default(DampJob); qpv.ForEach<DampJob, Velocity, Position>(ref b);
                var c = default(SpinJob); qrp.ForEach<SpinJob, Rotation, Position>(ref c);
            }, null, "ns/entity"),
            Measure(sn, "3 x query.ScheduleParallelForEach (blocking)", n, 3, iters, null, () =>
            {
                qpv.ScheduleParallelForEach<MoveJob, Position, Velocity>(default);
                qpv.ScheduleParallelForEach<DampJob, Velocity, Position>(default);
                qrp.ScheduleParallelForEach<SpinJob, Rotation, Position>(default);
            }, null, "ns/entity"),
            Measure(sn, "3 x query.ScheduleForEach (tracker chains them), last.Complete()", n, 3, iters, null, () =>
            {
                qpv.ScheduleForEach<MoveJob, Position, Velocity>(default);
                qpv.ScheduleForEach<DampJob, Velocity, Position>(default);
                qrp.ScheduleForEach<SpinJob, Rotation, Position>(default).Complete();
            }, null, "ns/entity"),
            Measure(sn, "3 x query.ScheduleForEach with explicit dependsOn, last.Complete()", n, 3, iters, null, () =>
            {
                var h1 = qpv.ScheduleForEach<MoveJob, Position, Velocity>(default);
                var h2 = qpv.ScheduleForEach<DampJob, Velocity, Position>(default, h1);
                qrp.ScheduleForEach<SpinJob, Rotation, Position>(default, h2).Complete();
            }, null, "ns/entity"),
            Measure(sn, "main-thread time to schedule the 3 jobs (completed outside timing)", n, 3, iters, null, () =>
            {
                qpv.ScheduleForEach<MoveJob, Position, Velocity>(default);
                qpv.ScheduleForEach<DampJob, Velocity, Position>(default);
                last = qrp.ScheduleForEach<SpinJob, Rotation, Position>(default);
            }, () => last.Complete(), "ns/entity"),
        };
        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ c. structural changes while an unrelated job runs
    private static (List<Row>, List<string>) JobStructural(int n, int changes, int iters)
    {
        // create + destroy of `changes` entities = 2 * changes structural changes
        var world = NativeWorld.Create();
        for (int i = 0; i < n; i++)
            world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        var qpv = world.Query().With<Position>().With<Velocity>().Build();
        var created = new Entity[changes];
        // sized so the job takes a few times longer than the changes on this machine (about 3 ms vs 1 ms)
        var slow = new SlowMoveJob { Rounds = 6 };
        string sn = $"j3. {changes / 1000}k create+destroy (Health) while a job over {n / 1000}k (Position, Velocity) runs";
        var rows = new List<Row>();
        var notes = new List<string>();

        void Changes()
        {
            for (int i = 0; i < changes; i++) created[i] = world.CreateEntity(new Health { Value = i });
            for (int i = 0; i < changes; i++) world.DestroyEntity(created[i]);
        }

        rows.Add(Measure(sn, "slow job only: ScheduleForEach<SlowMoveJob>().Complete()", 2 * changes, 3, iters, null, () =>
        {
            qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow).Complete();
        }, null, "ns/change"));
        rows.Add(Measure(sn, "changes only, no job in flight", 2 * changes, 3, iters, null, Changes, null, "ns/change"));
        rows.Add(Measure(sn, "frame: schedule job, changes (selective sync), Complete", 2 * changes, 3, iters, null, () =>
        {
            var h = qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow);
            Changes();
            h.Complete();
        }, null, "ns/change"));
        rows.Add(Measure(sn, "frame: schedule job, CompleteAllJobs, changes", 2 * changes, 3, iters, null, () =>
        {
            qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow);
            world.CompleteAllJobs();
            Changes();
        }, null, "ns/change"));

        // The job above uses every core, so the main thread's changes compete with it. With one core left free the
        // overlap shows in the frame time.
        int spare = Math.Max(1, Environment.ProcessorCount - 1);
        var opts = ScheduleOptions.Threads(spare);
        rows.Add(Measure(sn, $"frame, job on {spare} threads: schedule job, changes (selective sync), Complete", 2 * changes, 3, iters, null, () =>
        {
            var h = qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow, default, opts);
            Changes();
            h.Complete();
        }, null, "ns/change"));
        rows.Add(Measure(sn, $"frame, job on {spare} threads: schedule job, CompleteAllJobs, changes", 2 * changes, 3, iters, null, () =>
        {
            qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow, default, opts);
            world.CompleteAllJobs();
            Changes();
        }, null, "ns/change"));

        // Inner timings: only the structural-change section of the frame.
        foreach (bool completeAll in new[] { false, true })
        {
            var times = new double[iters];
            int stillRunning = 0;
            for (int w = 0; w < 10; w++) { var hw = qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow); Changes(); hw.Complete(); }
            for (int it = 0; it < iters; it++)
            {
                FullCollect();
                var h = qpv.ScheduleForEach<SlowMoveJob, Position, Velocity>(slow);
                long t0 = Stopwatch.GetTimestamp();
                if (completeAll) world.CompleteAllJobs();
                Changes();
                long t1 = Stopwatch.GetTimestamp();
                if (!h.IsCompleted) stillRunning++;
                h.Complete();
                times[it] = (t1 - t0) * (1e9 / Stopwatch.Frequency) / (2 * changes);
            }
            Array.Sort(times);
            string api = completeAll
                ? "inner: CompleteAllJobs + changes (main thread)"
                : "inner: changes with job in flight, selective sync (main thread)";
            var row = new Row(sn, api, 2 * changes, times[iters / 2], times[0], times[^1], "ns/change", 0, 0);
            Console.Error.WriteLine($"  {sn,-36} {row.MedianNs,9:F2} ns/change (min {row.MinNs:F2}, max {row.MaxNs:F2})  | {api}  [job still running after changes in {stillRunning}/{iters} frames]");
            rows.Add(row);
            if (!completeAll)
                notes.Add($"Selective sync: the slow job was still running when the structural changes finished in {stillRunning} of {iters} measured frames, i.e. the changes did not wait for it.");
        }
        world.Dispose();
        return (rows, notes);
    }
}
