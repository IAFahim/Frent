using System.Collections.Immutable;
using Frent.Native.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Frent.Native.Generator.Tests;

/// <summary>
/// What the generators and the analyzer do in a project that uses the com.frent.native package. The snippets compile
/// against the package's own source, over the stand-ins for Unity in Frent.Unity/CompileCheck. That the jobs run is
/// tested in Unity, and off Unity by CompileCheck's smoke run.
/// </summary>
public class UnityJobTests
{
    private static readonly Lazy<MetadataReference[]> s_unity = new(() =>
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Frent.slnx"))) root = Path.GetDirectoryName(root)!;
        MetadataReference[] net = Harness.References;
        MetadataReference engine = Build("UnityStubs", Path.Combine(root, "Frent.Unity/CompileCheck/UnityStubs"), net);
        return net.Append(engine).Append(Build("Frent.Native.Unity", Path.Combine(root, "Frent.Unity/com.frent.native/Runtime"), net.Append(engine))).ToArray();
    });

    private static MetadataReference Build(string name, string folder, IEnumerable<MetadataReference> references)
    {
        var parse = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: new[] { "ENABLE_UNITY_COLLECTIONS_CHECKS" });
        var c = CSharpCompilation.Create(name,
            Directory.GetFiles(folder, "*.cs").Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), parse, f)),
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        using var ms = new MemoryStream();
        var emit = c.Emit(ms);
        Assert.That(emit.Success, Is.True, name + "\n" + string.Join("\n", emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return MetadataReference.CreateFromImage(ms.ToArray());
    }

    private const string Prelude = @"
using System;
using Frent.Native;
using Frent.Native.UnityBridge;
using Unity.Collections;
using Unity.Jobs;
using JobHandle = Unity.Jobs.JobHandle;
public struct P { public float X; }
public struct V { public float X; }
public struct W { public float X; }
public struct T : IBufferElementData { public Entity Value; }
";

    private sealed record Result(GeneratorDriver Driver, Compilation Output, ImmutableArray<Diagnostic> Generator, ImmutableArray<Diagnostic> Analyzer)
    {
        public string Text => string.Join("\n", Driver.GetRunResult().GeneratedTrees.Select(t => t.ToString()));
        public string[] Registered => Text.Split('\n').Where(l => l.StartsWith("[assembly: ")).Select(l => l.Replace("global::Unity.Jobs.", "").Replace("global::Frent.Native.UnityBridge.", "").Replace("global::Frent.Native.", "").Replace("global::", "")).ToArray();
    }

    private static Result Run(string source, bool unity = true, bool allowUnsafe = true)
    {
        CSharpCompilation input = CSharpCompilation.Create("Game", new[] { CSharpSyntaxTree.ParseText(source, Harness.Parse(), path: "Game.cs") },
            unity ? s_unity.Value : Harness.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: allowUnsafe, optimizationLevel: OptimizationLevel.Release, nullableContextOptions: NullableContextOptions.Disable));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            new[] { new JobEntityGenerator().AsSourceGenerator(), new ForEachKernelGenerator().AsSourceGenerator(), new UnityJobs().AsSourceGenerator(), new UnityLoad().AsSourceGenerator() },
            parseOptions: Harness.Parse(),
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGeneratorsAndUpdateCompilation(input, out Compilation output, out ImmutableArray<Diagnostic> generator);
        ImmutableArray<Diagnostic> analyzer = output.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new UnityJobAnalyzer())).GetAnalyzerDiagnosticsAsync().Result;
        var result = new Result(driver, output, generator, analyzer);
        Assert.That(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error || d.Severity == DiagnosticSeverity.Warning && d.Location.SourceTree?.FilePath.EndsWith(".g.cs") == true).Select(d => d.ToString()),
            Is.Empty, result.Text);
        return result;
    }

    /// <summary>The body of a main-thread method that has a world and a query.</summary>
    private static string Entry(string body) => "public static class Game { public static void Main(NativeWorld world, NativeQuery query, JobHandle before) { " + body + " } }";

    private static string Warning(Result r, string id)
    {
        Assert.That(r.Analyzer.Select(d => d.Id), Is.EqualTo(new[] { id }), string.Join("\n", r.Analyzer));
        return r.Analyzer[0].GetMessage();
    }

    // ---- registration

    [Test]
    public void EveryKindOfJobIsRegistered()
    {
        Result r = Run(Prelude + @"
public struct Chunks : IChunkJob { public void Execute(in ChunkView chunk, int i) { } }
public struct Runs : IChunkJob<P, V> { public void Execute(in ChunkRun<P, V> run, int i) { } }
public struct Move : IForEach<P, V> { public void Execute(ref P p, ref V v) { p.X += v.X; } }
public struct Look : IForEachWithEntity<P> { public void Execute(Entity e, ref P p) { } }
public partial struct Each : IJobEntity { void Execute(ref P p) { } }
");
        Assert.That(r.Registered, Is.SupersetOf(new[]
        {
            "[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<Chunks>))]",
            "[assembly: RegisterGenericJobType(typeof(ChunkJob<Chunks>))]",
            "[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<ChunkRunJob<Runs, P, V>>))]",
            "[assembly: RegisterGenericJobType(typeof(ChunkJob<ChunkRunJob<Runs, P, V>>))]",
            "[assembly: RegisterGenericJobType(typeof(ForEachJob<Move, P, V>))]",
            "[assembly: RegisterGenericJobType(typeof(ForEachWithEntityJob<Look, P>))]",
            "[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<Each.ChunkJob>))]",
            "[assembly: RegisterGenericJobType(typeof(ChunkJob<Each.ChunkJob>))]",
        }));
        Assert.That(r.Registered, Is.Unique);
        Assert.That(r.Generator, Is.Empty);
        Assert.That(r.Analyzer, Is.Empty);
    }

    [Test]
    public void ALineWrittenByHandIsNotRepeated()
    {
        Result r = Run(Prelude.Replace("public struct P ", "[assembly: RegisterGenericJobType(typeof(ForEachJob<Move, P, V>))]\n[assembly: RegisterGenericJobType(typeof(ChunkJob<Chunks>))]\npublic struct P ") + @"
public struct Chunks : IChunkJob { public void Execute(in ChunkView chunk, int i) { } }
public struct Move : IForEach<P, V> { public void Execute(ref P p, ref V v) { } }
" + Entry("new Move().ScheduleParallel(query);"));
        Assert.That(r.Registered, Is.EqualTo(new[] { "[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<Chunks>))]" }));
        Assert.That(r.Analyzer, Is.Empty);
    }

    [Test]
    public void NestedAndInternalJobsAreRegisteredWhereTheyCanBeNamed()
    {
        Result r = Run(Prelude + @"
namespace Game.Units
{
    public class Unit
    {
        internal struct Move : IForEach<P> { public void Execute(ref P p) { } }
        private struct Hidden : IForEach<P> { public void Execute(ref P p) { } }
        public void Update(NativeQuery query) { new Move().ScheduleParallel(query).Complete(); query.ScheduleForEach<Hidden, P>(new Hidden(), query.World); }
    }
}
");
        Assert.That(r.Registered, Has.Length.EqualTo(1).And.Contain("[assembly: RegisterGenericJobType(typeof(ForEachJob<Game.Units.Unit.Move, P>))]"));
        Assert.That(r.Text, Does.Contain("internal static class Unit_MoveScheduling"));
        Assert.That(Warning(r, "FNU002"), Does.Contain("Hidden").And.Contain("Declare it internal or public"));
    }

    [Test]
    public void AGenericJobNeedsItsLineForEveryVersion()
    {
        const string job = "public struct Add<TNumber> : IForEach<P> where TNumber : unmanaged { public TNumber By; public void Execute(ref P p) { } }\n";
        string call = Entry("query.ScheduleForEach<Add<int>, P>(new Add<int>(), world);");
        Assert.That(Warning(Run(Prelude + job + call), "FNU002"), Does.Contain("[assembly: RegisterGenericJobType(typeof(ForEachJob<Add<int>, P>))]"));
        Assert.That(Run(Prelude.Replace("public struct P ", "[assembly: RegisterGenericJobType(typeof(ForEachJob<Add<int>, P>))]\npublic struct P ") + job + call).Analyzer, Is.Empty);
    }

    [Test]
    public void APrivateJobEntityIsPointedOut()
    {
        Result r = Run(Prelude + "public partial class Unit { private partial struct Move : IJobEntity { void Execute(ref P p) { } } public void Update(NativeQuery q) => new Move().Run(q); }");
        Assert.That(r.Generator.Select(d => d.Id), Is.EqualTo(new[] { "FNJE017" }));
        Assert.That(r.Registered, Is.Empty);
    }

    [Test]
    public void JobsAreFoundBehindAUsingAlias()
    {
        Result r = Run(Prelude.Replace("public struct P ", "using IFrentJobEntity = Frent.Native.IJobEntity; using Loop = Frent.Native.IForEach<P>;\npublic struct P ") + @"
public partial struct Each : IFrentJobEntity { void Execute(ref P p) { } }
public struct Move : Loop { public void Execute(ref P p) { } }
namespace Units { using Chunk = Frent.Native.IChunkJob; public struct Chunks : Chunk { public void Execute(in ChunkView chunk, int i) { } } }
" + Entry("new Each().ScheduleParallel(query); new Move().ScheduleParallel(query);"));
        Assert.That(r.Registered, Is.SupersetOf(new[]
        {
            "[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<Each.ChunkJob>))]",
            "[assembly: RegisterGenericJobType(typeof(ForEachJob<Move, P>))]",
            "[assembly: RegisterGenericJobType(typeof(ChunkJob<Units.Chunks>))]",
        }));
    }

    // ---- the verbs

    [Test]
    public void EveryJobHasUnitysThreeVerbs()
    {
        Result r = Run(Prelude + @"
public struct Chunks : IChunkJob { public void Execute(in ChunkView chunk, int i) { } }
public struct Runs : IChunkJob<P, V> { public void Execute(in ChunkRun<P, V> run, int i) { } }
public struct Move : IForEach<P, V> { public void Execute(ref P p, ref V v) { } }
public struct Look : IForEachWithEntity<P> { public void Execute(Entity e, ref P p) { } }
public partial struct Each : IJobEntity { void Execute(ref P p) { } }
public partial struct Numbered : IJobEntity { void Execute([EntityIndexInQuery] int i, ref P p) { } }
" + Entry(string.Concat(new[] { "Chunks", "Move", "Look", "Each", "Numbered" }.Select(j => $@"
    before = new {j}().ScheduleParallel(query); before = new {j}().ScheduleParallel(query, before);
    before = new {j}().Schedule(query); before = new {j}().Schedule(query, before);
    new {j}().Run(query);"))
    + @"
    before = new Runs().ScheduleParallel(world.Query<P, V>().Build(), before); before = new Runs().Schedule(world.Query<P, V>().Build()); new Runs().Run(world.Query<P, V>().Build());
    before = new Each().ScheduleParallel(world, before); before = new Each().Schedule(world); new Each().Run(world);
    before = new Move().ScheduleParallel(query, default(SystemDesc).Read<W>(), before);"));
        Assert.That(r.Analyzer, Is.Empty, string.Join("\n", r.Analyzer));
    }

    [Test]
    public void AJobWithTwoLoopsHasNoVerbsToMixThemUp()
    {
        Result r = Run(Prelude + "public struct Both : IForEach<P>, IForEach<P, V> { public void Execute(ref P p) { } public void Execute(ref P p, ref V v) { } }");
        Assert.That(r.Registered, Has.Length.EqualTo(2));
        Assert.That(r.Text, Does.Not.Contain("BothScheduling"));
    }

    [Test]
    public void LookupFieldsAreDeclaredAsAccess()
    {
        const string fields = "[ReadOnly] public ComponentLookup<V> Speeds; public ComponentLookup<W> Weights; [ReadOnly] public BufferLookup<T> Targets; ";
        Result r = Run(Prelude + "public struct Move : IForEach<P> { " + fields + "public void Execute(ref P p) { } }\n"
            + "public struct Chunks : IChunkJob { " + fields + "public void Execute(in ChunkView chunk, int i) { } }\n"
            + "public partial struct Each : IJobEntity { " + fields + "void Execute(ref P p) { } }\n"
            + Entry("new Move().ScheduleParallel(query); new Move().Run(query, default(SystemDesc).Read<P>()); new Chunks().Schedule(query); new Each().ScheduleParallel(query);"));
        Assert.That(r.Text, Does.Contain("default(global::Frent.Native.SystemDesc).Read<global::V>().Read<global::T>().Write<global::W>()"));
        Assert.That(r.Text, Does.Contain("ComponentAccess.FromChunkJob(query.Desc).AndRead<global::V>().AndRead<global::T>().AndWrite<global::W>()"));
        Assert.That(r.Text.Split('\n').Count(l => l.Contains("lookup in the job struct")), Is.EqualTo(3), "IJobEntity's GetSystemDesc");
        Assert.That(r.Analyzer, Is.Empty);
    }

    // ---- what the analyzer points out

    [TestCase("query.ScheduleParallel(new Chunks());", "NativeQuery.ScheduleParallel", "job.ScheduleParallel(query, dependsOn)")]
    [TestCase("query.Schedule(new Chunks(), ComponentAccess.Write<P>());", "NativeQuery.Schedule", "job.ScheduleParallel(query, dependsOn)")]
    [TestCase("query.ScheduleParallelForEach<Move, P>(new Move());", "NativeQuery.ScheduleParallelForEach", "job.ScheduleParallel(query, dependsOn)")]
    [TestCase("world.ScheduleParallelFor(new Count(), 10, ComponentAccess.Write<P>());", "NativeWorld.ScheduleParallelFor", "IJobParallelFor")]
    public void DotNetThreadsArePointedOut(string call, string name, string instead)
    {
        string message = Warning(Run(Prelude + @"
public struct Chunks : IChunkJob { public void Execute(in ChunkView chunk, int i) { } }
public struct Move : IForEach<P> { public void Execute(ref P p) { } }
public struct Count : IParallelForJob { public void Execute(int start, int end, int thread) { } }
" + Entry(call)), "FNU001");
        Assert.That(message, Does.Contain("'" + name + "'").And.Contain(instead));
    }

    // ---- what Burst code needs before it runs

    private static string[] Types(Result r) => r.Text.Split('\n').Where(l => l.Contains("FrentComponentTypes.Register")).Select(l => l.Trim().Replace("global::", "").Replace("Frent.Native.UnityBridge.FrentComponentTypes.Register", "")).Distinct().OrderBy(l => l, StringComparer.Ordinal).ToArray();

    [Test]
    public void TheComponentTypesThatCodeNamesAreRegistered()
    {
        Result r = Run(Prelude + @"
public struct Team : ISharedComponentData { public int Id; }
public struct Box { public int Id; }
public struct Move : IForEach<P> { [ReadOnly] public ComponentLookup<W> Masses; public void Execute(ref P p) { } }
public struct Add : IForEachWithEntity<P> { public EntityCommandBuffer.ParallelWriter Commands; public void Execute(Entity e, ref P p) { Commands.AddComponent(0, e, new V()); } }
public static class Setup
{
    public static int Main(NativeWorld world, Entity e) => ComponentType<Entity>.Value.Size + world.GetChunkComponent<Box>(e).Id + world.GetSharedComponent<Team>(e).Id;
    static ComponentType Of<C>() where C : unmanaged => ComponentType<C>.Value;
    static void Start(NativeWorld world, NativeQuery query) { query.ScheduleForEach<Move, P>(new Move(), world); world.CreateEntity(new X1()); world.Query<X2>().Build(); ComponentAccess.Read<X3>(); }
}
public struct X1 { public int I; }
public struct X2 { public int I; }
public struct X3 { public int I; }");
        Assert.That(Types(r), Is.EqualTo(new[] { "<Frent.Native.Entity>();", "<P>();", "<V>();", "<W>();", "<X1>();", "<X2>();", "<X3>();", "Chunk<Box>();", "Shared<Team>();" }));
        Assert.That(r.Analyzer, Is.Empty);
    }

    [Test]
    public void TypesAreRegisteredWithoutUnsafeCodeToo()
        => Assert.That(Types(Run(Prelude + Entry("world.CreateEntity(new P(), new V());"), allowUnsafe: false)), Is.EqualTo(new[] { "<P>();", "<V>();" }));

    [Test]
    public void AnIJobEntityRegistersItsTypes()
        => Assert.That(Run(Prelude + "namespace Game { public partial struct Each : IJobEntity { void Execute(ref P p, in V v) { } } }").Text,
            Does.Contain("internal static class FrentJobTypes_Game_Each").And.Contain("try { global::Game.Each.GetSystemDesc(); }"));

    [Test]
    public void AJobWithARowLoopNamesItWhereItStarts()
    {
        Result r = Run(Prelude + "public struct Clamp : IForEach<P> { public void Execute(ref P p) { if (p.X < 0f) p.X = 0f; } }" + Entry("new Clamp().ScheduleParallel(query);"));
        Assert.That(r.Text, Does.Contain("internal struct Kernel_Clamp_P : "));
        Assert.That(r.Text, Does.Contain("StartForEachKernel<global::Clamp, global::Frent.Native.Generated.ForEachKernels_Game.Kernel_Clamp_P, global::P>(query, in job, "));
    }

    [Test]
    public void ABurstCompiledSystemUpdateGetsAStaticEntrance()
    {
        const string system = @"
SCOPE struct Age : IFrentJobSystem
{
    NativeQuery query;
    public void OnCreate(ref FrentSystemContext c) { }
    ATTRIBUTE public JobHandle OnUpdate(ref FrentSystemContext c) => c.Dependency;
    public void OnDestroy(ref FrentSystemContext c) { }
}";
        string text = Run(Prelude + system.Replace("SCOPE", "public").Replace("ATTRIBUTE", "[Unity.Burst.BurstCompile]")).Text;
        Assert.That(text, Does.Contain("FrentBurstSystems.Register<global::Age>(Update0);").And.Contain("=> *jobs = ((global::Age*)system)->OnUpdate(ref *context);"));
        Assert.That(Run(Prelude + system.Replace("SCOPE", "public").Replace("ATTRIBUTE", "")).Text, Does.Not.Contain("FrentBurstSystems"));
        Assert.That(Run(Prelude + "public class Outer {" + system.Replace("SCOPE", "private").Replace("ATTRIBUTE", "[Unity.Burst.BurstCompile]") + "}").Text, Does.Not.Contain("FrentBurstSystems"));
    }

    // ---- outside Unity, and while typing

    [Test]
    public void NothingHappensOutsideUnity()
    {
        Result r = Run(@"
using Frent.Native;
public struct P { public float X; }
public struct Chunks : IChunkJob { public void Execute(in ChunkView chunk, int i) { _ = ComponentType<P>.Value; } }
public struct Move : IForEach<P> { public void Execute(ref P p) { } }
public partial struct Each : IJobEntity { void Execute(ref P p) { } }
public static class Game { public static void Main(NativeQuery query) { query.ScheduleParallel(new Chunks()); new Each().ScheduleParallel(query); } }
", unity: false);
        Assert.That(r.Text, Does.Not.Contain("global::Unity").And.Not.Contain("UnityBridge"));
        Assert.That(r.Analyzer, Is.Empty);
    }

    [Test]
    public void AnUnrelatedEditKeepsTheJobsCached()
    {
        Result r = Run(Prelude + "public struct Move : IForEach<P> { public void Execute(ref P p) { } }\npublic static class Other { public static int F() => ComponentType<V>.Value.Size + 1; }");
        SyntaxTree tree = r.Output.SyntaxTrees.Single(t => t.FilePath == "Game.cs");
        Compilation edited = r.Output.RemoveSyntaxTrees(r.Output.SyntaxTrees.Where(t => t != tree))
            .ReplaceSyntaxTree(tree, tree.WithChangedText(Microsoft.CodeAnalysis.Text.SourceText.From(tree.ToString().Replace("+ 1;", "+ 2;"))));
        ImmutableArray<GeneratorRunResult> results = r.Driver.RunGenerators(edited).GetRunResult().Results;
        foreach ((Type generator, string name) in new[] { (typeof(UnityJobs), UnityJobs.TrackingName), (typeof(UnityLoad), UnityLoad.TrackingName) })
        {
            var steps = results.Single(x => x.Generator.GetGeneratorType() == generator).TrackedSteps[name];
            Assert.That(steps.SelectMany(s => s.Outputs), Is.Not.Empty);
            Assert.That(steps.SelectMany(s => s.Outputs).Select(o => o.Reason),
                Is.All.EqualTo(IncrementalStepRunReason.Unchanged).Or.All.EqualTo(IncrementalStepRunReason.Cached));
        }
    }
}
