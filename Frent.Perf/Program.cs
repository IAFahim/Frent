// Frent.Perf - a quick, Stopwatch-based performance and memory harness for Frent.
// Uses PUBLIC Frent APIs only, so the same file compiles against master and the unmanaged-core branch.
// Usage: dotnet run -c Release --project Frent.Perf -- <label> [--quick]
using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Text;
using Frent;
using Frent.Components;
using Frent.Systems;

namespace Frent.Perf;

// ---------------------------------------------------------------- components
public struct Position
{
    public float X, Y, Z;
    public Position(float x, float y, float z) { X = x; Y = y; Z = z; }
}

public struct Velocity
{
    public float X, Y, Z;
    public Velocity(float x, float y, float z) { X = x; Y = y; Z = z; }
}

/// <summary>Third, 16-byte component.</summary>
public struct Rotation
{
    public float X, Y, Z, W;
}

/// <summary>Velocity that moves Position through world.Update() (IUpdate&lt;Position&gt;).</summary>
public struct UpdVelocity : IUpdate<Position>
{
    public float X, Y, Z;
    public UpdVelocity(float x, float y, float z) { X = x; Y = y; Z = z; }

    public void Update(ref Position p)
    {
        p.X += X; p.Y += Y; p.Z += Z;
    }
}

/// <summary>Sparse component used for the sparse add/remove scenario.</summary>
public struct SparseFlag : ISparseComponent
{
    public int Value;
}

public struct MoveAction : IAction<Position, Velocity>
{
    public void Run(ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

// ---------------------------------------------------------------- harness
public sealed record Row(string Scenario, string Api, long OpsPerIter, double MedianNs, double MinNs, double MaxNs,
    string Unit, double AllocPerOp, double Gen0PerIter);

public sealed record MemRow(string Scenario, int N, double GcLivePerEntity, double GcCommittedPerEntity,
    double RssAnonPerEntity, double PrivatePerEntity, double WorkingSetPerEntity, double NativeEstimatePerEntity);

public static class Program
{
    private static int N = 1_000_000;
    private static int AddRemoveN = 100_000;

    public static float Sink;

    public static int Main(string[] args)
    {
        if (args.Length >= 1 && args[0] == "--mem-child")
            return MemChild(args[1], int.Parse(args[2], CultureInfo.InvariantCulture));

        string label = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "run";
        bool quick = args.Contains("--quick");
        if (quick) { N = 100_000; AddRemoveN = 10_000; }

        var total = Stopwatch.StartNew();
        var rows = new List<Row>();
        var memRows = new List<MemRow>();

        Console.Error.WriteLine($"Frent.Perf '{label}' N={N:N0} GC={(GCSettings.IsServerGC ? "server" : "workstation")} {RuntimeInformationString()}");

        // Memory first, in fresh child processes, so it is not polluted by earlier scenarios.
        memRows.Add(RunMemChild("mem2", N));
        memRows.Add(RunMemChild("mem3", N));

        // a. creation
        rows.Add(Create2());
        rows.Add(Create3());

        // b. iteration
        rows.AddRange(Iteration());

        // c. random access
        rows.AddRange(RandomAccess());

        // d. structural changes
        rows.AddRange(AddRemove());

        // e. destroy
        rows.Add(Destroy());

        total.Stop();
        string md = Render(label, rows, memRows, total.Elapsed);
        Console.WriteLine(md);

        string dir = FindProjectDir();
        string path = Path.Combine(dir, $"results-{label}.md");
        File.WriteAllText(path, md);
        Console.Error.WriteLine($"Wrote {path}");
        return 0;
    }

    // ------------------------------------------------------------ a. create
    private static Row Create2()
    {
        World? w = null;
        return Measure("a. Create 2 comp", "world.Create<Position, Velocity>(..)", N, warmup: 2, iters: 11,
            setup: () => { w = new World(); },
            run: () =>
            {
                var world = w!;
                for (int i = 0; i < N; i++)
                    world.Create(new Position(i, 0, 0), new Velocity(1, 1, 1));
            },
            teardown: () => { w!.Dispose(); w = null; },
            unit: "ns/entity");
    }

    private static Row Create3()
    {
        World? w = null;
        return Measure("a. Create 3 comp", "world.Create<Position, Velocity, Rotation>(..)", N, warmup: 2, iters: 11,
            setup: () => { w = new World(); },
            run: () =>
            {
                var world = w!;
                for (int i = 0; i < N; i++)
                    world.Create(new Position(i, 0, 0), new Velocity(1, 1, 1), default(Rotation));
            },
            teardown: () => { w!.Dispose(); w = null; },
            unit: "ns/entity");
    }

    // ------------------------------------------------------------ b. iterate
    private static readonly QueryDelegates.Execute<Position, Velocity> MoveDelegate =
        static (ref Position p, ref Velocity v) => { p.X += v.X; p.Y += v.Y; p.Z += v.Z; };

    private static IEnumerable<Row> Iteration()
    {
        var world = new World();
        for (int i = 0; i < N; i++)
            world.Create(new Position(i, 0, 0), new Velocity(1, 1, 1));
        var query = world.Query<Position, Velocity>();

        const int warm = 5, iters = 101;
        var list = new List<Row>();

        // Reference floor: two plain managed arrays, same math.
        {
            var ps = new Position[N];
            var vs = new Velocity[N];
            for (int i = 0; i < N; i++) vs[i] = new Velocity(1, 1, 1);
            list.Add(Measure("b. Iterate (reference)", "plain Position[]/Velocity[] span loop (not Frent)", N, warm, iters, null, () =>
            {
                Span<Position> p = ps;
                Span<Velocity> v = vs.AsSpan(0, p.Length);
                for (int i = 0; i < p.Length; i++)
                {
                    ref Position pp = ref p[i];
                    Velocity vv = v[i];
                    pp.X += vv.X; pp.Y += vv.Y; pp.Z += vv.Z;
                }
            }, null, "ns/entity"));
            GC.KeepAlive(ps); GC.KeepAlive(vs);
        }

        list.Add(Measure("b. Iterate", "query.Inline<MoveAction, Position, Velocity>(default)", N, warm, iters, null,
            () => query.Inline<MoveAction, Position, Velocity>(default), null, "ns/entity"));

        list.Add(Measure("b. Iterate", "query.Delegate((ref Position, ref Velocity) => ..)", N, warm, iters, null,
            () => query.Delegate(MoveDelegate), null, "ns/entity"));

        list.Add(Measure("b. Iterate", "foreach chunk in query.EnumerateChunks<Position, Velocity>() (spans)", N, warm, iters, null, () =>
        {
            foreach (var chunk in query.EnumerateChunks<Position, Velocity>())
            {
                chunk.Deconstruct(out Span<Position> ps, out Span<Velocity> vs);
                vs = vs.Slice(0, ps.Length);
                for (int i = 0; i < ps.Length; i++)
                {
                    ref Position p = ref ps[i];
                    Velocity v = vs[i];
                    p.X += v.X; p.Y += v.Y; p.Z += v.Z;
                }
            }
        }, null, "ns/entity"));

        list.Add(Measure("b. Iterate", "foreach (p, v) in query.Enumerate<Position, Velocity>()", N, warm, iters, null, () =>
        {
            foreach (var (p, v) in query.Enumerate<Position, Velocity>())
            {
                ref Position pp = ref p.Value;
                Velocity vv = v.Value;
                pp.X += vv.X; pp.Y += vv.Y; pp.Z += vv.Z;
            }
        }, null, "ns/entity"));

        world.Dispose();

        // world.Update(): Position + UpdVelocity : IUpdate<Position>
        var uworld = new World();
        for (int i = 0; i < N; i++)
            uworld.Create(new Position(i, 0, 0), new UpdVelocity(1, 1, 1));
        list.Add(Measure("b. Iterate", "world.Update() with UpdVelocity : IUpdate<Position>", N, warm, iters, null,
            () => uworld.Update(), null, "ns/entity"));
        uworld.Dispose();

        return list;
    }

    // ------------------------------------------------------------ c. random access
    private static IEnumerable<Row> RandomAccess()
    {
        var world = new World();
        var entities = new Entity[N];
        for (int i = 0; i < N; i++)
            entities[i] = world.Create(new Position(i, 0, 0), new Velocity(1, 1, 1));

        var shuffled = (Entity[])entities.Clone();
        new Random(42).Shuffle(shuffled);

        var list = new List<Row>();
        list.Add(Measure("c. Get (sequential)", "entity.Get<Position>() in creation order", N, 3, 31, null, () =>
        {
            float sum = 0;
            var es = entities;
            for (int i = 0; i < es.Length; i++)
                sum += es[i].Get<Position>().X;
            Sink = sum;
        }, null, "ns/op"));

        list.Add(Measure("c. Get (shuffled)", "entity.Get<Position>() shuffled order", N, 3, 31, null, () =>
        {
            float sum = 0;
            var es = shuffled;
            for (int i = 0; i < es.Length; i++)
                sum += es[i].Get<Position>().X;
            Sink = sum;
        }, null, "ns/op"));

        list.Add(Measure("c. Has (shuffled)", "entity.Has<Velocity>() shuffled order", N, 3, 31, null, () =>
        {
            int c = 0;
            var es = shuffled;
            for (int i = 0; i < es.Length; i++)
                c += es[i].Has<Velocity>() ? 1 : 0;
            Sink = c;
        }, null, "ns/op"));

        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ d. add/remove
    private static IEnumerable<Row> AddRemove()
    {
        var world = new World();
        var entities = new Entity[AddRemoveN];
        for (int i = 0; i < entities.Length; i++)
            entities[i] = world.Create(new Position(i, 0, 0), new Velocity(1, 1, 1));

        void AddAll() { foreach (var e in entities) e.Add(default(Rotation)); }
        void RemoveAll() { foreach (var e in entities) e.Remove<Rotation>(); }
        void AddSparse() { foreach (var e in entities) e.Add(new SparseFlag { Value = 1 }); }
        void RemoveSparse() { foreach (var e in entities) e.Remove<SparseFlag>(); }

        var list = new List<Row>
        {
            Measure("d. Add (archetype move)", "entity.Add(Rotation) on Pos+Vel entity", AddRemoveN, 3, 31, null, AddAll, RemoveAll, "ns/op"),
            Measure("d. Remove (archetype move)", "entity.Remove<Rotation>()", AddRemoveN, 3, 31, AddAll, RemoveAll, null, "ns/op"),
            Measure("d. Add+Remove pair", "entity.Add(Rotation); entity.Remove<Rotation>() per entity", AddRemoveN, 3, 31, null, () =>
            {
                foreach (var e in entities) { e.Add(default(Rotation)); e.Remove<Rotation>(); }
            }, null, "ns/pair"),
            Measure("d. Add (sparse)", "entity.Add(SparseFlag : ISparseComponent)", AddRemoveN, 3, 31, null, AddSparse, RemoveSparse, "ns/op"),
            Measure("d. Remove (sparse)", "entity.Remove<SparseFlag>()", AddRemoveN, 3, 31, AddSparse, RemoveSparse, null, "ns/op"),
        };
        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ e. destroy
    private static Row Destroy()
    {
        World? w = null;
        var entities = new Entity[N];
        return Measure("e. Destroy", "entity.Delete() on Pos+Vel entities", N, 2, 11,
            setup: () =>
            {
                w = new World();
                for (int i = 0; i < N; i++)
                    entities[i] = w.Create(new Position(i, 0, 0), new Velocity(1, 1, 1));
            },
            run: () =>
            {
                var es = entities;
                for (int i = 0; i < es.Length; i++)
                    es[i].Delete();
            },
            teardown: () => { w!.Dispose(); w = null; },
            unit: "ns/entity");
    }

    // ------------------------------------------------------------ f. memory (child process)
    private static MemRow RunMemChild(string kind, int n)
    {
        string self = Environment.ProcessPath!;
        var psi = new ProcessStartInfo { RedirectStandardOutput = true, UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = self;
            psi.ArgumentList.Add(typeof(Program).Assembly.Location);
        }
        else
        {
            psi.FileName = self;
        }
        psi.ArgumentList.Add("--mem-child");
        psi.ArgumentList.Add(kind);
        psi.ArgumentList.Add(n.ToString(CultureInfo.InvariantCulture));

        using var p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new Exception($"mem child {kind} failed: {p.ExitCode}\n{output}");

        var kv = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(l => l.Contains('='))
            .Select(l => l.Trim().Split('=', 2))
            .ToDictionary(a => a[0], a => double.Parse(a[1], CultureInfo.InvariantCulture));

        double per(string k) => kv[k] / n;
        string name = kind == "mem2" ? "f. Memory 2 comp (Pos+Vel, 24 B payload)" : "f. Memory 3 comp (Pos+Vel+Rot, 40 B payload)";
        return new MemRow(name, n, per("gcLive"), per("gcCommitted"), per("rssAnon"), per("private"), per("workingSet"),
            (kv["rssAnon"] - kv["gcCommitted"]) / n);
    }

    private static int MemChild(string kind, int n)
    {
        var w = new World();
        // Create one entity of the archetype first so static tables / JIT / archetype exist before the baseline sample.
        Create(w, kind, 0);

        Sample(out long gc0, out long com0, out long rss0, out long priv0, out long ws0);
        for (int i = 1; i <= n; i++)
            Create(w, kind, i);
        Sample(out long gc1, out long com1, out long rss1, out long priv1, out long ws1);
        GC.KeepAlive(w);

        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine("gcLive=" + (gc1 - gc0).ToString(ci));
        Console.WriteLine("gcCommitted=" + (com1 - com0).ToString(ci));
        Console.WriteLine("rssAnon=" + (rss1 - rss0).ToString(ci));
        Console.WriteLine("private=" + (priv1 - priv0).ToString(ci));
        Console.WriteLine("workingSet=" + (ws1 - ws0).ToString(ci));
        return 0;

        static void Create(World w, string kind, int i)
        {
            if (kind == "mem2") w.Create(new Position(i, 0, 0), new Velocity(1, 1, 1));
            else w.Create(new Position(i, 0, 0), new Velocity(1, 1, 1), default(Rotation));
        }
    }

    private static void Sample(out long gcLive, out long gcCommitted, out long rssAnon, out long priv, out long ws)
    {
        FullCollect();
        gcLive = GC.GetTotalMemory(true);
        gcCommitted = GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes;
        using var proc = Process.GetCurrentProcess();
        proc.Refresh();
        priv = proc.PrivateMemorySize64;
        ws = proc.WorkingSet64;
        rssAnon = ReadRssAnon() ?? priv;
    }

    /// <summary>Linux: resident anonymous memory (GC heap + native heap that has actually been touched).</summary>
    private static long? ReadRssAnon()
    {
        try
        {
            if (!File.Exists("/proc/self/status")) return null;
            foreach (var line in File.ReadLines("/proc/self/status"))
            {
                if (line.StartsWith("RssAnon:", StringComparison.Ordinal))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    return long.Parse(parts[1], CultureInfo.InvariantCulture) * 1024;
                }
            }
        }
        catch { }
        return null;
    }

    // ------------------------------------------------------------ measurement core
    private static void FullCollect()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    private const int WarmupMs = 600;

    private static Row Measure(string scenario, string api, long ops, int warmup, int iters,
        Action? setup, Action run, Action? teardown, string unit)
    {
        var times = new double[iters];
        double allocTotal = 0;
        long gen0Total = 0;

        // Warmup: at least `warmup` iterations AND at least WarmupMs of wall time, then a short pause so
        // background tier-1 (TieredPGO) compilations are installed before measuring. Without this, short
        // scenarios get measured half in tier-0 code and come out bimodal.
        var warmClock = Stopwatch.StartNew();
        for (int w = 0; w < warmup || warmClock.ElapsedMilliseconds < WarmupMs; w++)
        {
            setup?.Invoke();
            run();
            teardown?.Invoke();
            if (w > 1000) break;
        }
        Thread.Sleep(200);

        for (int it = 0; it < iters; it++)
        {
            setup?.Invoke();
            FullCollect();

            int gen0Before = GC.CollectionCount(0);
            long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
            long t0 = Stopwatch.GetTimestamp();
            run();
            long t1 = Stopwatch.GetTimestamp();
            long allocAfter = GC.GetTotalAllocatedBytes(precise: true);
            int gen0After = GC.CollectionCount(0);

            teardown?.Invoke();

            if (it >= 0)
            {
                times[it] = (t1 - t0) * (1e9 / Stopwatch.Frequency) / ops;
                allocTotal += allocAfter - allocBefore;
                gen0Total += gen0After - gen0Before;
            }
        }

        Array.Sort(times);
        double median = times[times.Length / 2];
        var row = new Row(scenario, api, ops, median, times[0], times[^1], unit, allocTotal / iters / ops, (double)gen0Total / iters);
        Console.Error.WriteLine($"  {scenario,-28} {median,9:F2} {unit,-10} (min {times[0]:F2}, max {times[^1]:F2}) alloc {row.AllocPerOp:F2} B/op  | {api}");
        return row;
    }

    // ------------------------------------------------------------ output
    private static string Render(string label, List<Row> rows, List<MemRow> mem, TimeSpan elapsed)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"# Frent.Perf results: `{label}`");
        sb.AppendLine();
        sb.AppendLine($"- Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- {RuntimeInformationString()}");
        sb.AppendLine($"- GC: {(GCSettings.IsServerGC ? "server" : "workstation")}, concurrent={IsConcurrentGc()}, latency={GCSettings.LatencyMode}");
        sb.AppendLine($"- N = {N:N0} (add/remove: {AddRemoveN:N0}); harness wall time {elapsed.TotalSeconds:F1}s");
        sb.AppendLine("- Times are the median over measured iterations (min/max shown) after warmup; full blocking GC before every iteration (outside timing).");
        sb.AppendLine("- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.");
        sb.AppendLine();
        sb.AppendLine("## Time");
        sb.AppendLine();
        sb.AppendLine("| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---|---:|---:|");
        foreach (var r in rows)
            sb.AppendLine(string.Create(ci, $"| {r.Scenario} | `{r.Api}` | {r.OpsPerIter:N0} | {r.MedianNs:F2} | {r.MinNs:F2} | {r.MaxNs:F2} | {r.Unit} | {r.AllocPerOp:F2} | {r.Gen0PerIter:F1} |"));
        sb.AppendLine();
        sb.AppendLine("## Memory (bytes per entity, fresh child process, delta after creating N entities)");
        sb.AppendLine();
        sb.AppendLine("| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var m in mem)
            sb.AppendLine(string.Create(ci, $"| {m.Scenario} | {m.N:N0} | {m.GcLivePerEntity:F1} | {m.GcCommittedPerEntity:F1} | {m.RssAnonPerEntity:F1} | {m.PrivatePerEntity:F1} | {m.WorkingSetPerEntity:F1} | {m.NativeEstimatePerEntity:F1} |"));
        sb.AppendLine();
        sb.AppendLine("Notes: GC live counts only managed objects. RssAnon is resident anonymous memory and includes both the GC heap and native (NativeMemory/malloc) allocations, so it is the column to compare across managed vs native storage. On Linux, PrivateMemorySize64 maps to VmData (virtual, includes untouched reservations) and is less reliable.");
        return sb.ToString();
    }

    private static string RuntimeInformationString() =>
        $".NET {Environment.Version}, {System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} logical CPUs, CPU: {CpuName()}";

    private static string IsConcurrentGc() =>
        AppContext.GetData("System.GC.Concurrent")?.ToString() ?? "default";

    private static string CpuName()
    {
        try
        {
            if (File.Exists("/proc/cpuinfo"))
                foreach (var l in File.ReadLines("/proc/cpuinfo"))
                    if (l.StartsWith("model name", StringComparison.Ordinal))
                        return l.Split(':', 2)[1].Trim();
        }
        catch { }
        return "unknown";
    }

    private static string FindProjectDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Frent.Perf.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }
}
