using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;

namespace Frent.HeadToHead;

// Every scenario class has one benchmark method per library, named after the library (see Libs), so BenchmarkDotNet
// can group by category and N and print the libraries side by side, with Frent master as the baseline (Ratio column).
// GlobalSetup is targeted per method: each benchmark case (its own process) builds only its own library.
// Before any timing, GlobalSetup runs the scenario once on a fresh world and checks the result; a mismatch throws,
// which makes BenchmarkDotNet report the case as failed (and Program exits non-zero).

/// <summary>Shared plumbing: N, the targeted setups and the checks.</summary>
public abstract class ScenarioBase
{
    [ParamsSource(nameof(Sizes))]
    public int N { get; set; }

    public static IEnumerable<int> Sizes => Program.Sizes;

    protected IEcsBench L = null!;

    [GlobalSetup(Target = Libs.FrentMaster)] public void SetupFrentMaster() => GlobalSetupFor(Libs.FrentMaster);
    [GlobalSetup(Target = Libs.FrentBranch)] public void SetupFrentBranch() => GlobalSetupFor(Libs.FrentBranch);
    [GlobalSetup(Target = Libs.FrentNative)] public void SetupFrentNative() => GlobalSetupFor(Libs.FrentNative);
    [GlobalSetup(Target = Libs.Arch)] public void SetupArch() => GlobalSetupFor(Libs.Arch);
    [GlobalSetup(Target = Libs.Friflo)] public void SetupFriflo() => GlobalSetupFor(Libs.Friflo);

    [GlobalCleanup]
    public void GlobalCleanup() => L?.Dispose();

    private void GlobalSetupFor(string lib)
    {
        L = Libs.Create(lib);
        L.Reserve(N);
        Setup();
    }

    /// <summary>Verify once for this library and N, then build whatever the timed method needs.</summary>
    protected abstract void Setup();

    protected void Check(double expected, double actual, string what) => Verify.Equal(expected, actual, what, L, N);

    /// <summary>Runs <paramref name="pass"/> for at least 500 ms (and 20 times), then lets tier-1 code get installed.</summary>
    protected static void Warm(Action pass)
    {
        if (Program.Quick) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; (i < 20 || sw.ElapsedMilliseconds < 500) && i < 1_000_000; i++) pass();
        Thread.Sleep(300);
    }
}

// ------------------------------------------------------------------------------------------------ Iterate
[BenchmarkCategory("Iterate")]
public class IterateBenchmarks : ScenarioBase
{
    private FrentBranchImpl.FrentBench? _view;

    protected override void Setup()
    {
        L.NewWorld();
        L.CreateStored(N);
        L.PrepareIterate();
        Check(N, L.EntityCount, "entity count");
        Check(Verify.ExpectedChecksum(N, 0), L.Checksum(), "checksum after create");
        L.Iterate();
        Check(Verify.ExpectedChecksum(N, 1), L.Checksum(), "checksum after one Iterate");
        Check(1f, L.Probe(), "probe after one Iterate");
        Warm(L.Iterate);
    }

    [GlobalSetup(Target = nameof(FrentBranch_NativeView))]
    public void SetupNativeView()
    {
        _view = new FrentBranchImpl.FrentBench();
        L = _view;
        L.Reserve(N);
        L.NewWorld();
        L.CreateStored(N);
        L.PrepareIterate();
        _view.PrepareNativeView();
        _view.IterateNativeView();
        Check(Verify.ExpectedChecksum(N, 1), L.Checksum(), "checksum after one NativeQueryView.ForEach");
        Warm(_view.IterateNativeView);
    }

    [Benchmark(Baseline = true)] public float FrentMaster() { L.Iterate(); return L.Probe(); }
    [Benchmark] public float FrentBranch() { L.Iterate(); return L.Probe(); }
    /// <summary>Branch only: query.CreateNativeView&lt;Position, Velocity&gt;() then view.ForEach (pointer loop).</summary>
    [Benchmark] public float FrentBranch_NativeView() { _view!.IterateNativeView(); return L.Probe(); }
    [Benchmark] public float FrentNative() { L.Iterate(); return L.Probe(); }
    [Benchmark] public float Arch() { L.Iterate(); return L.Probe(); }
    [Benchmark] public float Friflo() { L.Iterate(); return L.Probe(); }
}

// ------------------------------------------------------------------------------------------------ MultithreadIterate
[BenchmarkCategory("MultithreadIterate")]
public class MultithreadIterateBenchmarks : ScenarioBase
{
    private FrentBranchImpl.FrentBench? _view;

    protected override void Setup()
    {
        L.PopulateParallel(N);
        L.PrepareParallel();
        Check(Verify.ExpectedChecksum(N, 0), L.ChecksumParallel(), "checksum after create");
        L.IterateParallel();
        Check(Verify.ExpectedChecksum(N, 1), L.ChecksumParallel(), "checksum after one parallel Iterate");
        Check(1f, L.Probe(), "probe after one parallel Iterate");
        Warm(L.IterateParallel);
    }

    [GlobalSetup(Target = nameof(FrentBranch_NativeView))]
    public void SetupNativeView()
    {
        _view = new FrentBranchImpl.FrentBench();
        L = _view;
        L.Reserve(N);
        L.NewWorld();
        L.CreateStored(N);
        L.PrepareIterate();
        _view.PrepareNativeView();
        _view.IterateNativeViewParallel();
        Check(Verify.ExpectedChecksum(N, 1), L.Checksum(), "checksum after one parallel NativeQueryView pass");
        Warm(_view.IterateNativeViewParallel);
    }

    [Benchmark(Baseline = true)] public float FrentMaster() { L.IterateParallel(); return L.Probe(); }
    [Benchmark] public float FrentBranch() { L.IterateParallel(); return L.Probe(); }
    /// <summary>Branch only: Parallel.For over NativeQueryView batches (1024 rows) with ForEachInBatch.</summary>
    [Benchmark] public float FrentBranch_NativeView() { _view!.IterateNativeViewParallel(); return L.Probe(); }
    [Benchmark] public float FrentNative() { L.IterateParallel(); return L.Probe(); }
    [Benchmark] public float Arch() { L.IterateParallel(); return L.Probe(); }
    [Benchmark] public float Friflo() { L.IterateParallel(); return L.Probe(); }
}

// ------------------------------------------------------------------------------------------------ structural base
/// <summary>
/// Job mutator for the structural scenarios: one invocation per iteration (UnrollFactor 1) so every iteration gets a
/// fresh world from IterationSetup, and 15 measured iterations (instead of the default 10) because single-shot
/// iterations are noisier. In --quick mode only the invocation settings are applied, on top of the Dry job.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class StructuralJobAttribute : Attribute, IConfigSource
{
    public IConfig Config { get; } = ManualConfig.CreateEmpty().AddJob(
        (Program.Quick
            ? Job.Default.WithInvocationCount(1).WithUnrollFactor(1)
            : Job.Default.WithInvocationCount(1).WithUnrollFactor(1).WithIterationCount(Program.StructuralIterations))
        .AsMutator());
}

/// <summary>
/// Structural scenarios: one invocation per iteration on a fresh world built in IterationSetup.
/// </summary>
/// <remarks>
/// With one short invocation per iteration and a new world each time, the runtime keeps jitting new tier-0 code
/// between iterations, so tiered compilation may never promote the hot path to optimized code during BDN's few warmup
/// iterations (a first full run measured several libraries 5-10x slower per entity at 10k than at 1M). GlobalSetup
/// therefore runs the whole iteration (setup, scenario, cleanup) repeatedly for at least 1.5 s and 5 rounds, then
/// sleeps 500 ms so background tier-1 compilations are installed, the same method Frent.Perf uses.
/// </remarks>
[StructuralJob]
public abstract class StructuralBase : ScenarioBase
{
    protected override void Setup()
    {
        VerifyScenario();
        if (Program.Quick) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int rounds = 0;
        while ((sw.ElapsedMilliseconds < 1500 || rounds < 5) && rounds < 1000)
        {
            Prepare();
            Consume(Run());
            L.DisposeWorld();
            rounds++;
        }
        Thread.Sleep(500);
    }

    private static int s_sink;
    private static void Consume(int v) => s_sink ^= v;

    /// <summary>Runs this scenario once on a fresh world and checks counts and data.</summary>
    protected abstract void VerifyScenario();

    /// <summary>Builds the world the timed method starts from (not timed).</summary>
    protected abstract void Prepare();

    /// <summary>The timed scenario.</summary>
    protected abstract int Run();

    [IterationSetup]
    public void IterationSetup() => Prepare();

    [IterationCleanup]
    public void IterationCleanup() => L.DisposeWorld();
}

// ------------------------------------------------------------------------------------------------ CreateDestroy
[BenchmarkCategory("CreateDestroy")]
public class CreateDestroyBenchmarks : StructuralBase
{
    protected override void VerifyScenario() => Verify.CreateDestroyAndIterate(L, N);
    protected override void Prepare() => L.NewWorld();
    protected override int Run() { L.CreateStored(N); L.DestroyStored(); return L.EntityCount; }

    [Benchmark(Baseline = true)] public int FrentMaster() => Run();
    [Benchmark] public int FrentBranch() => Run();
    [Benchmark] public int FrentNative() => Run();
    [Benchmark] public int Arch() => Run();
    [Benchmark] public int Friflo() => Run();
}

/// <summary>Bulk create + bulk destroy, for the libraries that have a bulk API (managed Frent has none: n/a).</summary>
[BenchmarkCategory("CreateDestroyBulk")]
public class CreateDestroyBulkBenchmarks : StructuralBase
{
    protected override void VerifyScenario() => Verify.Bulk(L, N);
    protected override void Prepare() { L.NewWorld(); L.PrepareBulk(); }
    protected override int Run() { L.CreateBulk(N); L.DestroyBulk(); return L.EntityCount; }

    [Benchmark] public int FrentNative() => Run();
    [Benchmark] public int Arch() => Run();
    [Benchmark] public int Friflo() => Run();
}

// ------------------------------------------------------------------------------------------------ AddRemove
[BenchmarkCategory("AddRemove")]
public class AddRemoveBenchmarks : StructuralBase
{
    protected override void VerifyScenario() => Verify.AddRemove(L, N);
    protected override void Prepare() { L.NewWorld(); L.CreateStored(N); }
    protected override int Run() { L.AddHealthStored(); L.RemoveHealthStored(); return L.EntityCount; }

    [Benchmark(Baseline = true)] public int FrentMaster() => Run();
    [Benchmark] public int FrentBranch() => Run();
    [Benchmark] public int FrentNative() => Run();
    [Benchmark] public int Arch() => Run();
    [Benchmark] public int Friflo() => Run();
}

// ------------------------------------------------------------------------------------------------ QueryWide
[BenchmarkCategory("QueryWide")]
public class QueryWideBenchmarks : StructuralBase
{
    protected override void VerifyScenario() => Verify.QueryWide(L, N);
    protected override void Prepare() { L.NewWorld(); L.CreateStored(N); L.PrepareQueryWide(); }
    protected override int Run() { L.TagByQuery(); L.UntagByQuery(); return L.EntityCount; }

    private FrentBranchImpl.FrentBench? _bulk;

    /// <summary>Branch only: same scenario through query.Tag&lt;Tag&gt;() / query.Untag&lt;Tag&gt;() (whole-archetype moves).</summary>
    [GlobalSetup(Target = nameof(FrentBranch_Bulk))]
    public void SetupBulk()
    {
        _bulk = new FrentBranchImpl.FrentBench();
        L = _bulk;
        L.Reserve(N);
        L.NewWorld();
        L.CreateStored(N);
        L.PrepareQueryWide();
        _bulk.TagByQueryBulk();
        Check(N, L.CountTagged(), "tagged entities after query.Tag<Tag>()");
        _bulk.UntagByQueryBulk();
        Check(0, L.CountTagged(), "tagged entities after query.Untag<Tag>()");
        Check(N, L.EntityCount, "entity count after bulk tag/untag");
        Check(Verify.ExpectedChecksum(N, 0), L.Checksum(), "checksum after bulk tag/untag");
        L.DisposeWorld();
        if (Program.Quick) return;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int rounds = 0; (sw.ElapsedMilliseconds < 1500 || rounds < 5) && rounds < 1000; rounds++)
        {
            Prepare();
            _bulk.TagByQueryBulk();
            _bulk.UntagByQueryBulk();
            L.DisposeWorld();
        }
        Thread.Sleep(500);
    }

    [Benchmark(Baseline = true)] public int FrentMaster() => Run();
    [Benchmark] public int FrentBranch() => Run();
    /// <summary>Branch only: query.Tag&lt;Tag&gt;() then query.Untag&lt;Tag&gt;().</summary>
    [Benchmark] public int FrentBranch_Bulk() { _bulk!.TagByQueryBulk(); _bulk.UntagByQueryBulk(); return L.EntityCount; }
    [Benchmark] public int FrentNative() => Run();
    [Benchmark] public int Arch() => Run();
    [Benchmark] public int Friflo() => Run();
}
