// Frent.Native.Perf - Stopwatch harness for Frent.Native, mirroring Frent.Perf (same scenarios, warmup, output format)
// so numbers are directly comparable with Frent.Perf/results-baseline.md.
// Usage: dotnet run -c Release --project Frent.Native.Perf -- [label] [--quick] [--parity] [--prefab] [--jobentity]  (label defaults to "native";
//        --parity runs only b. iteration and i. enableable/buffer scenarios; --prefab only j. prefab scenarios;
//        --jobentity only generated IJobEntity jobs against hand-written loops; --transforms [label] runs TransformBench.cs;
//        --serialize [label] runs SerializeBench.cs)
// Async jobs: dotnet run -c Release --project Frent.Native.Perf -- --jobs [label] [--quick]   (see JobBench.cs)
// System pipeline: dotnet run -c Release --project Frent.Native.Perf -- --pipeline [label] [--quick]   (see PipelineBench.cs)
using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Text;
using Frent.Native;

namespace Frent.Native.Perf;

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

/// <summary>Zero-size tag.</summary>
public struct Frozen { }

/// <summary>Third, 16-byte component.</summary>
public struct Rotation
{
    public float X, Y, Z, W;
}

public struct MoveJob : IForEach<Position, Velocity>
{
    public void Execute(ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

public struct MoveJobWithEntity : IForEachWithEntity<Position, Velocity>
{
    public void Execute(Entity e, ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

public unsafe struct MoveChunkJob : IChunkJob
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

// ---------------------------------------------------------------- harness
public sealed record Row(string Scenario, string Api, long OpsPerIter, double MedianNs, double MinNs, double MaxNs,
    string Unit, double AllocPerOp, double Gen0PerIter);

public sealed record MemRow(string Scenario, int N, double GcLivePerEntity, double GcCommittedPerEntity,
    double RssAnonPerEntity, double PrivatePerEntity, double WorkingSetPerEntity, double NativeEstimatePerEntity,
    double NativeLiveBytesPerEntity);

public static unsafe partial class Program
{
    private static int N = 1_000_000;
    private static int AddRemoveN = 100_000;

    public static float Sink;

    public static int Main(string[] args)
    {
        if (args.Length >= 1 && args[0] == "--mem-child")
            return MemChild(args[1], int.Parse(args[2], CultureInfo.InvariantCulture));
        if (args.Length >= 1 && args[0] == "--mt")
            return MtMain(args.Skip(1).ToArray());
        if (args.Length >= 1 && args[0] == "--jobs")
            return JobsMain(args.Skip(1).ToArray());
        if (args.Length >= 1 && args[0] == "--pipeline")
            return PipelineMain(args.Skip(1).ToArray());
        if (args.Length >= 1 && args[0] == "--transforms")
            return TransformsMain(args.Skip(1).ToArray());
        if (args.Length >= 1 && args[0] == "--serialize")
            return SerializeMain(args.Skip(1).ToArray());

        string label = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : "native";
        bool quick = args.Contains("--quick");
        bool parityOnly = args.Contains("--parity");
        bool prefabOnly = args.Contains("--prefab");
        bool jobEntityOnly = args.Contains("--jobentity");
        if (quick) { N = 100_000; AddRemoveN = 10_000; }

        var total = Stopwatch.StartNew();
        var rows = new List<Row>();
        var memRows = new List<MemRow>();

        Console.Error.WriteLine($"Frent.Native.Perf '{label}' N={N:N0} GC={(GCSettings.IsServerGC ? "server" : "workstation")} {RuntimeInformationString()}");

        if (prefabOnly)
        {
            // j. prefabs, linked groups and singletons only
            rows.AddRange(Prefabs());
            goto done;
        }

        if (jobEntityOnly)
        {
            // Generated IJobEntity jobs against the hand-written loops they replace (JobEntityBench.cs).
            rows.AddRange(JobEntity());
            goto done;
        }

        if (parityOnly)
        {
            // Iteration (regression check) plus the enableable/buffer scenarios only.
            rows.AddRange(Iteration());
            rows.AddRange(Parity());
            goto done;
        }

        // Memory first, in fresh child processes, so it is not polluted by earlier scenarios.
        memRows.Add(RunMemChild("mem2", N));
        memRows.Add(RunMemChild("mem3", N));

        // a. creation
        rows.Add(Create2());
        rows.Add(Create3());
        rows.AddRange(CreateBulk());

        // b. iteration
        rows.AddRange(Iteration());

        // c. random access
        rows.AddRange(RandomAccess());

        // d. structural changes
        rows.AddRange(AddRemove());

        // h. bulk structural changes by query
        rows.AddRange(BulkChanges());

        // e. destroy
        rows.AddRange(Destroy());

        // g. command buffer
        rows.AddRange(CommandBuffer());

        // i. enableable components and dynamic buffers
        rows.AddRange(Parity());

        // j. prefabs, linked groups and singletons
        rows.AddRange(Prefabs());

    done:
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
        NativeWorld w = default;
        return Measure("a. Create 2 comp", "world.CreateEntity<Position, Velocity>(..)", N, warmup: 2, iters: 11,
            setup: () => { w = NativeWorld.Create(); },
            run: () =>
            {
                var world = w;
                for (int i = 0; i < N; i++)
                    world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
            },
            teardown: () => { w.Dispose(); },
            unit: "ns/entity");
    }

    private static Row Create3()
    {
        NativeWorld w = default;
        return Measure("a. Create 3 comp", "world.CreateEntity<Position, Velocity, Rotation>(..)", N, warmup: 2, iters: 11,
            setup: () => { w = NativeWorld.Create(); },
            run: () =>
            {
                var world = w;
                for (int i = 0; i < N; i++)
                    world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1), default(Rotation));
            },
            teardown: () => { w.Dispose(); },
            unit: "ns/entity");
    }

    private static IEnumerable<Row> CreateBulk()
    {
        NativeWorld w = default;
        Archetype arch = default;
        var handles = new Entity[N];
        var list = new List<Row>();
        list.Add(Measure("a. Create bulk 2 comp", "world.CreateEntities(archetype, Entity*, N) (zeroed)", N, warmup: 2, iters: 11,
            setup: () => { w = NativeWorld.Create(); arch = w.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value); },
            run: () =>
            {
                fixed (Entity* p = handles) w.CreateEntities(arch, p, N);
            },
            teardown: () => { w.Dispose(); },
            unit: "ns/entity"));
        list.Add(Measure("a. Create bulk 2 comp", "world.CreateEntities(archetype, N) (handles discarded)", N, warmup: 2, iters: 11,
            setup: () => { w = NativeWorld.Create(); arch = w.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value); },
            run: () => w.CreateEntities(arch, N),
            teardown: () => { w.Dispose(); },
            unit: "ns/entity"));
        // Steady state: a reused world whose chunks/entity table are already resident (destroyed by query between runs).
        var reuse = NativeWorld.Create();
        var rarch = reuse.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
        var all = reuse.Query().Build();
        list.Add(Measure("a. Create bulk 2 comp (reused world)", "CreateEntities(archetype, Entity*, N) after DestroyEntities(query)", N, warmup: 2, iters: 11,
            setup: () => reuse.DestroyEntities(all),
            run: () =>
            {
                fixed (Entity* p = handles) reuse.CreateEntities(rarch, p, N);
            },
            teardown: null,
            unit: "ns/entity"));
        reuse.Dispose();
        return list;
    }

    // ------------------------------------------------------------ b. iterate
    private static IEnumerable<Row> Iteration()
    {
        var world = NativeWorld.Create();
        for (int i = 0; i < N; i++)
            world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        var query = world.Query().With<Position>().With<Velocity>().Build();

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

        list.Add(Measure("b. Iterate", "query.ForEach<MoveJob, Position, Velocity>(ref job)", N, warm, iters, null, () =>
        {
            var job = new MoveJob();
            query.ForEach<MoveJob, Position, Velocity>(ref job);
        }, null, "ns/entity"));

        list.Add(Measure("b. Iterate", "query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job)", N, warm, iters, null, () =>
        {
            var job = new MoveJobWithEntity();
            query.ForEachWithEntity<MoveJobWithEntity, Position, Velocity>(ref job);
        }, null, "ns/entity"));

        var chunkJob = new MoveChunkJob { Pos = ComponentType<Position>.Value, Vel = ComponentType<Velocity>.Value };
        list.Add(Measure("b. Iterate", "query.RunChunks(ref IChunkJob) (pointer loop)", N, warm, iters, null, () =>
        {
            var job = chunkJob;
            query.RunChunks(ref job);
        }, null, "ns/entity"));

        list.Add(Measure("b. Iterate", "foreach chunk in query.GetChunkIterator() (pointers)", N, warm, iters, null, () =>
        {
            var pt = ComponentType<Position>.Value;
            var vt = ComponentType<Velocity>.Value;
            foreach (var chunk in query.GetChunkIterator())
            {
                Position* p = chunk.GetComponents<Position>(pt);
                Velocity* v = chunk.GetComponents<Velocity>(vt);
                for (int i = 0; i < chunk.Count; i++)
                {
                    p[i].X += v[i].X; p[i].Y += v[i].Y; p[i].Z += v[i].Z;
                }
            }
        }, null, "ns/entity"));

        list.Add(Measure("b. Iterate (parallel)", $"query.ScheduleParallel(IChunkJob) on {Environment.ProcessorCount} threads", N, warm, iters, null, () =>
        {
            query.ScheduleParallel(chunkJob);
        }, null, "ns/entity"));

        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ c. random access
    private static IEnumerable<Row> RandomAccess()
    {
        var world = NativeWorld.Create();
        var entities = new Entity[N];
        for (int i = 0; i < N; i++)
            entities[i] = world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));

        var shuffled = (Entity[])entities.Clone();
        new Random(42).Shuffle(shuffled);
        var lookup = world.GetComponentLookup<Position>(readOnly: true);

        var list = new List<Row>();
        list.Add(Measure("c. Get (sequential)", "world.GetComponent<Position>(e) in creation order", N, 3, 31, null, () =>
        {
            float sum = 0;
            var es = entities;
            var w = world;
            for (int i = 0; i < es.Length; i++)
                sum += w.GetComponent<Position>(es[i]).X;
            Sink = sum;
        }, null, "ns/op"));

        list.Add(Measure("c. Get (shuffled)", "world.GetComponent<Position>(e) shuffled order", N, 3, 31, null, () =>
        {
            float sum = 0;
            var es = shuffled;
            var w = world;
            for (int i = 0; i < es.Length; i++)
                sum += w.GetComponent<Position>(es[i]).X;
            Sink = sum;
        }, null, "ns/op"));

        list.Add(Measure("c. Lookup (shuffled)", "ComponentLookup<Position>[e] shuffled order", N, 3, 31, null, () =>
        {
            float sum = 0;
            var es = shuffled;
            var l = lookup;
            for (int i = 0; i < es.Length; i++)
                sum += l[es[i]].X;
            Sink = sum;
        }, null, "ns/op"));

        list.Add(Measure("c. Lookup.TryGet (shuffled)", "ComponentLookup<Position>.TryGetComponent(e) shuffled", N, 3, 31, null, () =>
        {
            float sum = 0;
            var es = shuffled;
            var l = lookup;
            for (int i = 0; i < es.Length; i++)
                if (l.TryGetComponent(es[i], out var p)) sum += p.X;
            Sink = sum;
        }, null, "ns/op"));

        list.Add(Measure("c. Has (shuffled)", "world.HasComponent<Velocity>(e) shuffled order", N, 3, 31, null, () =>
        {
            int c = 0;
            var es = shuffled;
            var w = world;
            for (int i = 0; i < es.Length; i++)
                c += w.HasComponent<Velocity>(es[i]) ? 1 : 0;
            Sink = c;
        }, null, "ns/op"));

        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ d. add/remove
    private static IEnumerable<Row> AddRemove()
    {
        var world = NativeWorld.Create();
        var entities = new Entity[AddRemoveN];
        for (int i = 0; i < entities.Length; i++)
            entities[i] = world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));

        void AddAll() { var w = world; foreach (var e in entities) w.AddComponent(e, default(Rotation)); }
        void RemoveAll() { var w = world; foreach (var e in entities) w.RemoveComponent<Rotation>(e); }

        var list = new List<Row>
        {
            Measure("d. Add (archetype move)", "world.AddComponent(e, Rotation) on Pos+Vel entity", AddRemoveN, 3, 31, null, AddAll, RemoveAll, "ns/op"),
            Measure("d. Remove (archetype move)", "world.RemoveComponent<Rotation>(e)", AddRemoveN, 3, 31, AddAll, RemoveAll, null, "ns/op"),
            Measure("d. Add+Remove pair", "world.AddComponent(e, Rotation); world.RemoveComponent<Rotation>(e) per entity", AddRemoveN, 3, 31, null, () =>
            {
                var w = world;
                foreach (var e in entities) { w.AddComponent(e, default(Rotation)); w.RemoveComponent<Rotation>(e); }
            }, null, "ns/pair"),
        };
        world.Dispose();
        return list;
    }

    // ------------------------------------------------------------ h. bulk structural changes by query
    private static IEnumerable<Row> BulkChanges()
    {
        var list = new List<Row>();

        // per-entity tag add, for comparison with the query version
        {
            var world = NativeWorld.Create();
            var entities = new Entity[AddRemoveN];
            for (int i = 0; i < entities.Length; i++)
                entities[i] = world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
            void AddTag() { var w = world; foreach (var e in entities) w.AddComponent<Frozen>(e); }
            void RemoveTag() { var w = world; foreach (var e in entities) w.RemoveComponent<Frozen>(e); }
            list.Add(Measure("h. Add tag (per entity)", "world.AddComponent<Frozen>(e) on Pos+Vel entity", AddRemoveN, 3, 31, null, AddTag, RemoveTag, "ns/op"));
            world.Dispose();
        }

        {
            var world = NativeWorld.Create();
            var arch = world.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value);
            world.CreateEntities(arch, N);
            NativeQuery all = world.Query().With<Position>().Build();
            NativeQuery frozen = world.Query().With<Frozen>().Build();
            NativeQuery rotated = world.Query().With<Rotation>().Build();
            list.Add(Measure("h. Add tag (query, bulk)", "world.AddComponent<Frozen>(query) on N Pos+Vel entities (chunk relabel)", N, 3, 21,
                null, () => world.AddComponent<Frozen>(all), () => world.RemoveComponent<Frozen>(frozen), "ns/entity"));
            list.Add(Measure("h. Remove tag (query, bulk)", "world.RemoveComponent<Frozen>(query) (chunk relabel)", N, 3, 21,
                () => world.AddComponent<Frozen>(all), () => world.RemoveComponent<Frozen>(frozen), null, "ns/entity"));
            list.Add(Measure("h. Add data (query, bulk)", "world.AddComponent(query, default(Rotation)) on N Pos+Vel entities (memcpy runs)", N, 3, 11,
                null, () => world.AddComponent(all, default(Rotation)), () => world.RemoveComponent<Rotation>(rotated), "ns/entity"));
            list.Add(Measure("h. Remove data (query, bulk)", "world.RemoveComponent<Rotation>(query) (memcpy runs)", N, 3, 11,
                () => world.AddComponent(all, default(Rotation)), () => world.RemoveComponent<Rotation>(rotated), null, "ns/entity"));
            world.Dispose();
        }
        return list;
    }

    // ------------------------------------------------------------ e. destroy
    private static IEnumerable<Row> Destroy()
    {
        NativeWorld w = default;
        var entities = new Entity[N];
        var list = new List<Row>();
        list.Add(Measure("e. Destroy", "world.DestroyEntity(e) on Pos+Vel entities", N, 2, 11,
            setup: () =>
            {
                w = NativeWorld.Create();
                for (int i = 0; i < N; i++)
                    entities[i] = w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
            },
            run: () =>
            {
                var es = entities;
                var world = w;
                for (int i = 0; i < es.Length; i++)
                    world.DestroyEntity(es[i]);
            },
            teardown: () => { w.Dispose(); },
            unit: "ns/entity"));

        NativeQuery q = default;
        list.Add(Measure("e. Destroy (bulk)", "world.DestroyEntities(query) on Pos+Vel entities", N, 2, 11,
            setup: () =>
            {
                w = NativeWorld.Create();
                for (int i = 0; i < N; i++)
                    w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
                q = w.Query().With<Position>().Build();
            },
            run: () => w.DestroyEntities(q),
            teardown: () => { w.Dispose(); },
            unit: "ns/entity"));
        return list;
    }

    // ------------------------------------------------------------ g. command buffer
    private static IEnumerable<Row> CommandBuffer()
    {
        var world = NativeWorld.Create();
        var entities = new Entity[AddRemoveN];
        for (int i = 0; i < entities.Length; i++)
            entities[i] = world.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
        var ecb = world.CreateCommandBuffer();
        var rot = ComponentType<Rotation>.Value;
        var list = new List<Row>();

        list.Add(Measure("g. ECB record", "ParallelWriter.AddComponent(sortKey, e, type, Rotation) (1 thread)", AddRemoveN, 3, 31, null, () =>
        {
            var pw = ecb.AsParallelWriter();
            var es = entities;
            for (int i = 0; i < es.Length; i++) pw.AddComponent(i >> 9, es[i], rot, default(Rotation));
        }, () => ecb.Clear(), "ns/op"));

        list.Add(Measure("g. ECB record+playback", "record AddComponent then ecb.Playback(ref world) (then RemoveComponent untimed)", AddRemoveN, 3, 31, null, () =>
        {
            var pw = ecb.AsParallelWriter();
            var es = entities;
            for (int i = 0; i < es.Length; i++) pw.AddComponent(i >> 9, es[i], rot, default(Rotation));
            ecb.Playback(ref world);
        }, () =>
        {
            var w = world;
            foreach (var e in entities) w.RemoveComponent<Rotation>(e);
        }, "ns/op"));

        ecb.Dispose();
        world.Dispose();
        return list;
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
            (kv["rssAnon"] - kv["gcCommitted"]) / n, per("nativeLive"));
    }

    private static int MemChild(string kind, int n)
    {
        var w = NativeWorld.Create();
        // Create one entity of the archetype first so static tables / JIT / archetype exist before the baseline sample.
        Create(w, kind, 0);

        Sample(out long gc0, out long com0, out long rss0, out long priv0, out long ws0);
        long native0 = NativeAllocator.DefaultLiveBytes;
        for (int i = 1; i <= n; i++)
            Create(w, kind, i);
        Sample(out long gc1, out long com1, out long rss1, out long priv1, out long ws1);
        long native1 = NativeAllocator.DefaultLiveBytes;

        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine("gcLive=" + (gc1 - gc0).ToString(ci));
        Console.WriteLine("gcCommitted=" + (com1 - com0).ToString(ci));
        Console.WriteLine("rssAnon=" + (rss1 - rss0).ToString(ci));
        Console.WriteLine("private=" + (priv1 - priv0).ToString(ci));
        Console.WriteLine("workingSet=" + (ws1 - ws0).ToString(ci));
        Console.WriteLine("nativeLive=" + (native1 - native0).ToString(ci));
        w.Dispose();
        return 0;

        static void Create(NativeWorld w, string kind, int i)
        {
            if (kind == "mem2") w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1));
            else w.CreateEntity(new Position(i, 0, 0), new Velocity(1, 1, 1), default(Rotation));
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

    // ------------------------------------------------------------ measurement core (identical to Frent.Perf)
    private static void FullCollect()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    private const int WarmupMs = 600;

    internal static Row Measure(string scenario, string api, long ops, int warmup, int iters,
        Action? setup, Action run, Action? teardown, string unit)
    {
        var times = new double[iters];
        double allocTotal = 0;
        long gen0Total = 0;

        // Warmup: at least `warmup` iterations AND at least WarmupMs of wall time, then a short pause so
        // background tier-1 (TieredPGO) compilations are installed before measuring.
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

            times[it] = (t1 - t0) * (1e9 / Stopwatch.Frequency) / ops;
            allocTotal += allocAfter - allocBefore;
            gen0Total += gen0After - gen0Before;
        }

        Array.Sort(times);
        double median = times[times.Length / 2];
        var row = new Row(scenario, api, ops, median, times[0], times[^1], unit, allocTotal / iters / ops, (double)gen0Total / iters);
        Console.Error.WriteLine($"  {scenario,-36} {median,9:F2} {unit,-10} (min {times[0]:F2}, max {times[^1]:F2}) alloc {row.AllocPerOp:F2} B/op  | {api}");
        return row;
    }

    // ------------------------------------------------------------ output
    private static string Render(string label, List<Row> rows, List<MemRow> mem, TimeSpan elapsed)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"# Frent.Native.Perf results: `{label}`");
        sb.AppendLine();
        sb.AppendLine($"- Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- {RuntimeInformationString()}");
        sb.AppendLine($"- GC: {(GCSettings.IsServerGC ? "server" : "workstation")}, concurrent={IsConcurrentGc()}, latency={GCSettings.LatencyMode}");
        sb.AppendLine($"- N = {N:N0} (add/remove: {AddRemoveN:N0}); harness wall time {elapsed.TotalSeconds:F1}s");
        sb.AppendLine("- Harness mirrors Frent.Perf: >= 600 ms warmup + 200 ms sleep, median over measured iterations, full blocking GC before every iteration (outside timing). Creation and destroy scenarios build a fresh world per iteration (page faults on fresh native memory are included).");
        sb.AppendLine("- `alloc` = GC.GetTotalAllocatedBytes(precise) delta during the timed region, per op. `gen0/iter` = gen0 GCs inside the timed region.");
        sb.AppendLine("- Library built Release (FRENT_NATIVE_CHECKS off).");
        sb.AppendLine();
        sb.AppendLine("## Time");
        sb.AppendLine();
        sb.AppendLine("| Scenario | API | ops/iter | median | min | max | unit | alloc B/op | gen0/iter |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---|---:|---:|");
        foreach (var r in rows)
            sb.AppendLine(string.Create(ci, $"| {r.Scenario} | `{r.Api}` | {r.OpsPerIter:N0} | {r.MedianNs:F2} | {r.MinNs:F2} | {r.MaxNs:F2} | {r.Unit} | {r.AllocPerOp:F2} | {r.Gen0PerIter:F1} |"));
        sb.AppendLine();
        sb.AppendLine("## Memory (bytes per entity, fresh child process, delta after creating N entities one by one)");
        sb.AppendLine();
        sb.AppendLine("| Scenario | N | GC live (GetTotalMemory) | GC committed | RssAnon (Linux) | PrivateMemorySize64 | WorkingSet | native est. (RssAnon - GC committed) | native allocator live bytes |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var m in mem)
            sb.AppendLine(string.Create(ci, $"| {m.Scenario} | {m.N:N0} | {m.GcLivePerEntity:F1} | {m.GcCommittedPerEntity:F1} | {m.RssAnonPerEntity:F1} | {m.PrivatePerEntity:F1} | {m.WorkingSetPerEntity:F1} | {m.NativeEstimatePerEntity:F1} | {m.NativeLiveBytesPerEntity:F1} |"));
        sb.AppendLine();
        sb.AppendLine("Notes: RssAnon is resident anonymous memory and includes both the GC heap and native allocations, so it is the column to compare with managed Frent. `native allocator live bytes` is what Frent.Native's allocator reports as allocated (chunks + entity table + metadata), excluding malloc overhead.");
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
            if (File.Exists(Path.Combine(dir.FullName, "Frent.Native.Perf.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }
}
