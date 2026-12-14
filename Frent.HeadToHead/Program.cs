// Frent.HeadToHead: BenchmarkDotNet head-to-head of Frent master, Frent branch, Frent.Native, Arch and Friflo.
//
//   dotnet run -c Release --project Frent.HeadToHead                      full run, all scenarios, N = 10k/100k/1M
//   dotnet run -c Release --project Frent.HeadToHead -- --filter '*Iterate*'
//   dotnet run -c Release --project Frent.HeadToHead -- --quick           smoke: Dry job, N = 10k
//   dotnet run -c Release --project Frent.HeadToHead -- --verify          correctness checks only, no timing
//   dotnet run -c Release --project Frent.HeadToHead -- --memory          bytes per entity, fresh child process per cell
//
// Own options (everything else goes to BenchmarkDotNet): --quick, --n 10000,100000, --verify, --memory,
// --mem-repeats K, --launches K, --artifacts DIR, --no-copy.
using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Text;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Exporters;
using Perfolizer.Horology;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Order;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

namespace Frent.HeadToHead;

public static class Program
{
    /// <summary>Entity counts; read by ParamsSource in the host process, which bakes them into each benchmark case.</summary>
    public static int[] Sizes { get; private set; } = [10_000, 100_000, 1_000_000];

    /// <summary>--quick: Dry job and N = 10k.</summary>
    public static bool Quick { get; private set; }

    /// <summary>Measured iterations for the structural (single-invocation) scenarios.</summary>
    public static int StructuralIterations { get; private set; } = 15;

    /// <summary>Separate processes per benchmark case (--launches K).</summary>
    public static int Launches { get; private set; } = 2;

    public static int Main(string[] args)
    {
        if (args.Length >= 1 && args[0] == "--mem-child")
            return Memory.Child(args[1], int.Parse(args[2], CultureInfo.InvariantCulture));

        var rest = new List<string>();
        bool quick = false, verify = false, memory = false, copy = true;
        int memRepeats = 3;
        string? artifacts = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--quick": quick = true; break;
                case "--verify": verify = true; break;
                case "--memory": memory = true; break;
                case "--no-copy": copy = false; break;
                case "--n":
                    Sizes = args[++i].Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => int.Parse(s.Replace("_", ""), CultureInfo.InvariantCulture)).ToArray();
                    break;
                case "--mem-repeats": memRepeats = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                case "--artifacts": artifacts = args[++i]; break;
                case "--launches": Launches = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                default: rest.Add(args[i]); break;
            }
        }
        if (quick && !args.Contains("--n")) Sizes = [10_000];
        Quick = quick;

        string projectDir = FindProjectDir();
        Console.WriteLine($"Frent.HeadToHead  N = {string.Join(", ", Sizes.Select(n => n.ToString("N0", CultureInfo.InvariantCulture)))}  " +
                          $"GC = {(GCSettings.IsServerGC ? "server" : "workstation")}  {Environment.ProcessorCount} logical CPUs  .NET {Environment.Version}");

        if (verify) return VerifyAll();
        if (memory) return Memory.Run(projectDir, memRepeats);
        return RunBenchmarks(rest.ToArray(), quick, copy, projectDir, artifacts);
    }

    // ---------------------------------------------------------------------------------------------------- verify
    private static int VerifyAll()
    {
        var sw = Stopwatch.StartNew();
        foreach (int n in Sizes)
        {
            foreach (string name in Libs.All)
            {
                using IEcsBench lib = Libs.Create(name);
                var t = Stopwatch.StartNew();
                Verify.All(lib, n);
                Console.WriteLine($"  ok  {lib.Name,-14} N={n,9:N0}  ({t.Elapsed.TotalMilliseconds:F0} ms)");
            }
            // branch-only NativeQueryView path
            using var view = new FrentBranchImpl.FrentBench();
            view.Reserve(n);
            view.NewWorld();
            view.CreateStored(n);
            view.PrepareIterate();
            view.PrepareNativeView();
            view.IterateNativeView();
            Verify.Equal(Verify.ExpectedChecksum(n, 1), view.Checksum(), "checksum after NativeQueryView.ForEach", view, n);
            view.IterateNativeViewParallel();
            Verify.Equal(Verify.ExpectedChecksum(n, 2), view.Checksum(), "checksum after parallel NativeQueryView pass", view, n);
            Console.WriteLine($"  ok  {"Frent branch NativeQueryView",-14} N={n,9:N0}");
            // branch-only bulk query.Tag<Tag>() / query.Untag<Tag>() path
            view.NewWorld();
            view.CreateStored(n);
            view.PrepareQueryWide();
            view.TagByQueryBulk();
            Verify.Equal(n, view.CountTagged(), "tagged entities after query.Tag<Tag>()", view, n);
            view.UntagByQueryBulk();
            Verify.Equal(0, view.CountTagged(), "tagged entities after query.Untag<Tag>()", view, n);
            Verify.Equal(n, view.EntityCount, "entity count after bulk tag/untag", view, n);
            Verify.Equal(Verify.ExpectedChecksum(n, 0), view.Checksum(), "checksum after bulk tag/untag", view, n);
            Console.WriteLine($"  ok  {"Frent branch bulk Tag/Untag",-14} N={n,9:N0}");
        }
        Console.WriteLine($"All correctness checks passed in {sw.Elapsed.TotalSeconds:F1} s.");
        return 0;
    }

    // ---------------------------------------------------------------------------------------------------- BDN
    private static int RunBenchmarks(string[] bdnArgs, bool quick, bool copy, string projectDir, string? artifacts)
    {
        artifacts ??= Path.Combine(Path.GetTempPath(), "frent-headtohead-artifacts");
        Job job = quick
            ? Job.Dry.WithId("Quick")
            : Job.Default
                .WithLaunchCount(Launches)
                .WithWarmupCount(3)
                .WithIterationCount(10)
                .WithIterationTime(TimeInterval.FromMilliseconds(250))
                .WithId("H2H");

        var config = ManualConfig.CreateEmpty()
            .AddJob(job)
            .AddDiagnoser(MemoryDiagnoser.Default)
            .AddColumnProvider(DefaultColumnProviders.Instance)
            .AddColumn(CategoriesColumn.Default)
            .AddLogger(ConsoleLogger.Default)
            .AddExporter(MarkdownExporter.GitHub)
            .AddLogicalGroupRules(BenchmarkLogicalGroupRule.ByCategory, BenchmarkLogicalGroupRule.ByParams)
            .WithOrderer(new DefaultOrderer(SummaryOrderPolicy.Declared, MethodOrderPolicy.Declared))
            .WithSummaryStyle(SummaryStyle.Default.WithRatioStyle(RatioStyle.Value))
            .WithArtifactsPath(artifacts);

        if (!bdnArgs.Any(a => a.StartsWith("--filter", StringComparison.Ordinal) || a == "-f"))
            bdnArgs = [.. bdnArgs, "--filter", "*"];

        var sw = Stopwatch.StartNew();
        IEnumerable<Summary> summaries = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(bdnArgs, config);
        var list = summaries.ToList();
        sw.Stop();

        int failures = 0;
        foreach (Summary s in list)
        {
            if (s.HasCriticalValidationErrors)
            {
                failures++;
                foreach (var e in s.ValidationErrors) Console.Error.WriteLine($"VALIDATION ERROR: {e.Message}");
            }
            foreach (var r in s.Reports)
            {
                if (!r.Success || r.ResultStatistics is null)
                {
                    failures++;
                    Console.Error.WriteLine($"FAILED: {r.BenchmarkCase.DisplayInfo}");
                }
            }
        }

        if (copy)
        {
            string target = Path.Combine(projectDir, "results", quick ? "quick" : "");
            Directory.CreateDirectory(target);
            foreach (string f in Directory.EnumerateFiles(Path.Combine(artifacts, "results"), "*-report-github.md"))
            {
                // only the reports written by this run
                if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow - sw.Elapsed - TimeSpan.FromMinutes(1)) continue;
                string name = Path.GetFileName(f).Replace("Frent.HeadToHead.", "");
                File.Copy(f, Path.Combine(target, name), overwrite: true);
                Console.WriteLine($"copied {name} -> {target}");
            }
        }

        Console.WriteLine($"Total benchmark wall time: {sw.Elapsed:hh\\:mm\\:ss}  ({list.Sum(s => s.Reports.Length)} cases, {failures} failed)");
        return failures == 0 ? 0 : 1;
    }

    internal static string FindProjectDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Frent.HeadToHead.csproj")))
                return d.FullName;
        return Directory.GetCurrentDirectory();
    }

    internal static string RuntimeInfo() =>
        $".NET {Environment.Version}, {System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()}, " +
        $"{System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} logical CPUs, CPU: {CpuName()}";

    private static string CpuName()
    {
        try
        {
            foreach (string l in File.ReadLines("/proc/cpuinfo"))
                if (l.StartsWith("model name", StringComparison.Ordinal))
                    return l.Split(':', 2)[1].Trim();
        }
        catch { }
        return "unknown";
    }
}

/// <summary>Bytes per entity, each cell measured in a fresh child process (method from Frent.Perf).</summary>
public static class Memory
{
    private sealed record Cell(string Lib, int N, double GcLive, double GcCommitted, double RssAnon);

    public static int Run(string projectDir, int repeats)
    {
        var sw = Stopwatch.StartNew();
        var cells = new List<Cell>();
        foreach (int n in Program.Sizes)
        {
            foreach (string lib in Libs.All)
            {
                var runs = new List<Dictionary<string, double>>();
                for (int r = 0; r < repeats; r++) runs.Add(RunChild(lib, n));
                double Med(string k)
                {
                    var v = runs.Select(x => x[k]).OrderBy(x => x).ToArray();
                    return v[v.Length / 2] / n;
                }
                var cell = new Cell(lib, n, Med("gcLive"), Med("gcCommitted"), Med("rssAnon"));
                cells.Add(cell);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"  {lib,-12} N={n,9:N0}  GC live {cell.GcLive,7:F1} B/entity  GC committed {cell.GcCommitted,7:F1}  RssAnon {cell.RssAnon,7:F1}"));
            }
        }
        sw.Stop();

        string md = Render(cells, repeats, sw.Elapsed);
        string path = Path.Combine(projectDir, "results", "memory.md");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, md);
        Console.WriteLine(md);
        Console.WriteLine($"wrote {path}");
        return 0;
    }

    private static Dictionary<string, double> RunChild(string lib, int n)
    {
        string self = Environment.ProcessPath!;
        var psi = new ProcessStartInfo { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, FileName = self };
        if (Path.GetFileNameWithoutExtension(self).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(typeof(Program).Assembly.Location);
        psi.ArgumentList.Add("--mem-child");
        psi.ArgumentList.Add(lib);
        psi.ArgumentList.Add(n.ToString(CultureInfo.InvariantCulture));
        using var p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd();
        string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new Exception($"memory child {lib} N={n} failed with {p.ExitCode}\n{output}\n{err}");
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(l => l.Contains('='))
            .Select(l => l.Trim().Split('=', 2))
            .ToDictionary(a => a[0], a => double.Parse(a[1], CultureInfo.InvariantCulture));
    }

    public static int Child(string libName, int n)
    {
        using IEcsBench lib = Libs.Create(libName);
        lib.NewWorld();
        // one entity first, so the archetype, statics, tables and JIT exist before the baseline sample
        lib.CreateUnstored(0, 1);

        Sample(out long gc0, out long com0, out long rss0);
        lib.CreateUnstored(1, n);
        Sample(out long gc1, out long com1, out long rss1);

        if (lib.EntityCount != n + 1)
            throw new InvalidOperationException($"CORRECTNESS FAILURE [{lib.Name}] memory child: {lib.EntityCount} entities, expected {n + 1}");
        GC.KeepAlive(lib);

        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine("gcLive=" + (gc1 - gc0).ToString(ci));
        Console.WriteLine("gcCommitted=" + (com1 - com0).ToString(ci));
        Console.WriteLine("rssAnon=" + (rss1 - rss0).ToString(ci));
        return 0;
    }

    private static void Sample(out long gcLive, out long gcCommitted, out long rssAnon)
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        gcLive = GC.GetTotalMemory(true);
        gcCommitted = GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes;
        rssAnon = ReadRssAnon();
    }

    /// <summary>Linux: resident anonymous memory, i.e. the GC heap plus native heap that has been touched.</summary>
    private static long ReadRssAnon()
    {
        foreach (string line in File.ReadLines("/proc/self/status"))
        {
            if (line.StartsWith("RssAnon:", StringComparison.Ordinal))
            {
                string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return long.Parse(parts[1], CultureInfo.InvariantCulture) * 1024;
            }
        }
        throw new PlatformNotSupportedException("RssAnon not found in /proc/self/status (Linux only)");
    }

    private static string Render(List<Cell> cells, int repeats, TimeSpan elapsed)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("# Bytes per entity (Position + Velocity, 24 B of component data)");
        sb.AppendLine();
        sb.AppendLine($"- Date (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm}; {Program.RuntimeInfo()}");
        sb.AppendLine($"- Each cell: a fresh child process creates one entity (warm-up), samples, creates N more with the per-entity API, samples again; delta / N. Median of {repeats} child processes. Wall time {elapsed.TotalSeconds:F0} s.");
        sb.AppendLine("- **GC heap** = `GC.GetTotalMemory(true)` delta (managed objects only). **RssAnon** = `/proc/self/status` RssAnon delta: resident anonymous memory, GC heap *and* native memory (NativeMemory/malloc), so it is the column that compares managed and unmanaged storage. **GC committed** = `GCMemoryInfo.TotalCommittedBytes` delta.");
        sb.AppendLine("- Growth policy is included: a library that doubles its arrays may hold up to 2x the live data right after a resize. At N = 10k, RssAnon moves in 4 KiB pages and GC segment commits, so small differences there are noise.");
        sb.AppendLine();
        string[] libs = Libs.All;
        foreach (var (title, sel) in new (string, Func<Cell, double>)[] { ("GC heap delta (B/entity)", c => c.GcLive), ("RssAnon delta (B/entity)", c => c.RssAnon), ("GC committed delta (B/entity)", c => c.GcCommitted) })
        {
            sb.AppendLine($"## {title}");
            sb.AppendLine();
            sb.AppendLine("| N | " + string.Join(" | ", libs.Select(Display)) + " |");
            sb.AppendLine("|---:|" + string.Concat(libs.Select(_ => "---:|")));
            foreach (int n in cells.Select(c => c.N).Distinct())
            {
                sb.Append(ci, $"| {n:N0} |");
                foreach (string l in libs)
                {
                    Cell? c = cells.FirstOrDefault(x => x.Lib == l && x.N == n);
                    sb.Append(c is null ? " n/a |" : string.Create(ci, $" {sel(c):F1} |"));
                }
                sb.AppendLine();
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static string Display(string lib) => lib switch
    {
        Libs.FrentMaster => "Frent master",
        Libs.FrentBranch => "Frent branch",
        Libs.FrentNative => "Frent.Native",
        _ => lib,
    };
}
