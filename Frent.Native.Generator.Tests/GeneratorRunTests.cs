using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Frent.Native.Generator.Tests;

/// <summary>Snippets that must generate, compile (C# 9, as Unity compiles scripts) and run.</summary>
public class GeneratorRunTests
{
    private const string Components = @"
public struct P { public float X, Y; }
public struct V { public float X, Y; }
public struct A { public int V; }
public struct B { public int V; }
public struct C { public long V; }
public struct D { public double V; }
public struct E { public short V; }
public struct F { public byte V; }
public struct Flag : IEnableableComponent { public int V; }
public struct Tag { }
[InternalBufferCapacity(2)] public struct W : IBufferElementData { public int V; }
";

    [Test]
    public void Move_RunsLikeForEach_SerialAndParallel()
    {
        var asm = Harness.Load(@"
using Frent.Native;
namespace Game
{
" + Components + @"
    public partial struct MoveJob : IJobEntity
    {
        public float Dt;
        void Execute(ref P p, in V v) { p.X += v.X * Dt; p.Y += v.Y * Dt; }
    }

    public struct HandMove : IForEach<P, V>
    {
        public float Dt;
        public void Execute(ref P p, ref V v) { p.X += v.X * Dt; p.Y += v.Y * Dt; }
    }

    public static class Entry
    {
        static float[] Fill(NativeWorld w, int n)
        {
            for (int i = 0; i < n; i++)
            {
                var e = w.CreateEntity(new P { X = i }, new V { X = 1, Y = i % 7 });
                if (i % 3 == 0) w.AddComponent<Tag>(e);
            }
            return null;
        }

        static float Sum(NativeWorld w)
        {
            var job = new SumP();
            w.Query().With<P>().Build().ForEach<SumP, P>(ref job);
            return job.S;
        }

        struct SumP : IForEach<P> { public float S; public void Execute(ref P p) => S += p.X * 3 + p.Y; }

        public static float[] Run()
        {
            var a = NativeWorld.Create(); var b = NativeWorld.Create();
            Fill(a, 20000); Fill(b, 20000);
            var opts = new ScheduleOptions { MaxThreads = 4, MinItemsPerThread = 256 };
            var gen = new MoveJob { Dt = 0.25f };
            gen.Run(a);
            gen.ScheduleParallel(a, opts);
            var qb = b.Query().With<P>().With<V>().Build();
            var hand = new HandMove { Dt = 0.25f };
            qb.ForEach<HandMove, P, V>(ref hand);
            qb.ScheduleParallelForEach<HandMove, P, V>(hand, opts);
            var r = new[] { Sum(a), Sum(b) };
            a.Dispose(); b.Dispose();
            return r;
        }
    }
}");
        var r = (float[])Harness.Invoke(asm, "Game.Entry", "Run")!;
        Assert.That(r[0], Is.EqualTo(r[1]));
        Assert.That(r[0], Is.GreaterThan(0));
    }

    [Test]
    public void NineParameters_DisabledRows_MatchHandWrittenChunkLoop([Values(false, true)] bool parallel)
    {
        var asm = Harness.Load(@"
using Frent.Native;
" + Components + @"
[WithNone(typeof(Tag))]
public partial struct Wide : IJobEntity
{
    void Execute(Entity e, ref A a, ref B b, ref C c, in D d, in E ee, ref F f, ref Flag flag, DynamicBuffer<W> w, [EntityIndexInChunk] int row)
    {
        a.V += b.V + (int)d.V;
        b.V = e.Index;
        c.V += ee.V + row;
        f.V++;
        flag.V += a.V;
        w.Add(new W { V = a.V });
    }
}

public static unsafe class Entry
{
    struct Hand : IChunkJob
    {
        public ComponentType A, B, C, D, E, F, Flag, W;
        public void Execute(in ChunkView chunk, int index)
        {
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            var rows = new ChunkEntityEnumerator(chunk.GetEnabledMask(mask), mask, chunk.Count);
            var a = chunk.GetComponents<global::A>(A); var b = chunk.GetComponents<global::B>(B); var c = chunk.GetComponents<global::C>(C);
            var d = chunk.GetComponents<global::D>(D); var ee = chunk.GetComponents<global::E>(E); var f = chunk.GetComponents<global::F>(F);
            var fl = chunk.GetComponents<global::Flag>(Flag); var w = chunk.GetBufferAccessor<global::W>(W);
            while (rows.NextEntityIndex(out int i))
            {
                a[i].V += b[i].V + (int)d[i].V; b[i].V = chunk.Entities[i].Index; c[i].V += ee[i].V + i; f[i].V++; fl[i].V += a[i].V;
                w[i].Add(new global::W { V = a[i].V });
            }
        }
    }

    static void Fill(NativeWorld w, int n)
    {
        for (int i = 0; i < n; i++)
        {
            var e = w.CreateEntity(new A { V = i }, new B { V = 2 * i }, new C { V = i }, new D { V = i % 5 });
            w.AddComponent(e, new E { V = (short)(i % 9) });
            w.AddComponent(e, new F());
            w.AddComponent(e, new Flag());
            w.AddBuffer<W>(e);
            if (i % 10 == 0) w.AddComponent<Tag>(e);
            if (i % 4 == 1 || (i > 5000 && i < 6000)) w.SetComponentEnabled<Flag>(e, false);
        }
    }

    static long Hash(NativeWorld w, int n)
    {
        long h = 0;
        for (int i = 0; i < n; i++)
        {
            var e = new Entity(i, 1);
            h = h * 31 + w.GetComponent<A>(e).V; h = h * 31 + w.GetComponent<B>(e).V; h = h * 31 + w.GetComponent<C>(e).V;
            h = h * 31 + w.GetComponent<F>(e).V; h = h * 31 + w.GetComponent<Flag>(e).V; h = h * 31 + w.GetBuffer<W>(e).Length;
        }
        return h;
    }

    public static long[] Run(bool parallel)
    {
        const int n = 12000;
        var a = NativeWorld.Create(); var b = NativeWorld.Create();
        Fill(a, n); Fill(b, n);
        var opts = new ScheduleOptions { MaxThreads = 4, MinItemsPerThread = 256 };
        var job = new Wide();
        if (parallel) { job.ScheduleParallel(a, opts); job.ScheduleParallel(a, opts); }
        else { job.Run(a); job.Run(a); }
        var q = b.CreateQuery(Wide.GetQueryDesc());
        var hand = new Hand { A = ComponentType<A>.Value, B = ComponentType<B>.Value, C = ComponentType<C>.Value, D = ComponentType<D>.Value,
            E = ComponentType<E>.Value, F = ComponentType<F>.Value, Flag = ComponentType<Flag>.Value, W = ComponentType<W>.Value };
        q.RunChunks(ref hand); q.RunChunks(ref hand);
        var r = new[] { Hash(a, n), Hash(b, n), q.CalculateEntityCount() };
        a.Dispose(); b.Dispose();
        return r;
    }
}");
        var r = (long[])Harness.Invoke(asm, "Entry", "Run", parallel)!;
        Assert.That(r[0], Is.EqualTo(r[1]));
        Assert.That(r[2], Is.GreaterThan(1000).And.LessThan(12000));
    }

    [Test]
    public void NestedTypes_GlobalNamespace_AndManagedFieldWarningStillGenerates()
    {
        var r = Harness.Generate(@"
using Frent.Native;
public struct P { public float X; }
namespace Outer.Inner
{
    public static partial class Holder
    {
        public partial struct Deeper
        {
            public partial struct Job : IJobEntity { void Execute(ref P p) => p.X++; }
        }
    }
    public partial record Rec { public partial struct Job2 : IJobEntity { public string Name; void Execute(in P p) { } } }
}
public partial struct TopLevel : IJobEntity { void Execute(Entity e, ref P p) => p.X = e.Index; }
");
        Assert.That(r.CompileErrors.Select(d => d.ToString()), Is.Empty, r.GeneratedText);
        Assert.That(r.GeneratedFileDiagnostics, Is.Empty);
        Assert.That(r.Run.GeneratedTrees.Select(t => Path.GetFileName(t.FilePath)), Is.EquivalentTo(new[]
        {
            "Outer.Inner.Holder.Deeper.Job.JobEntity.g.cs", "Outer.Inner.Rec.Job2.JobEntity.g.cs", "TopLevel.JobEntity.g.cs",
        }));
        Diagnostic warning = r.GeneratorDiagnostics.Single();
        Assert.That(warning.Id, Is.EqualTo("FNJE016"));
        Assert.That(warning.Severity, Is.EqualTo(DiagnosticSeverity.Warning));
        Assert.That(warning.GetMessage(), Does.Contain("Name").And.Contain("string"));
    }

    [Test]
    public void PartialJobSplitOverTwoFiles_GeneratesOnce()
    {
        var r = Harness.Generate(@"
using Frent.Native;
public struct P { public float X; }
public partial struct Job : IJobEntity { public float K; }
public partial struct Job : IJobEntity { void Execute(ref P p) => p.X += K; }
");
        Assert.That(r.CompileErrors, Is.Empty);
        Assert.That(r.Run.GeneratedTrees, Has.Length.EqualTo(1));
    }

    [Test]
    public void UnrelatedEdit_KeepsTheJobModelCached()
    {
        var r = Harness.Generate(@"
using Frent.Native;
public struct P { public float X; }
public partial struct Job : IJobEntity { void Execute(ref P p) => p.X++; }
public static class Other { public static int F() => 1; }
");
        var tree = r.Input.SyntaxTrees.Single();
        var edited = r.Input.ReplaceSyntaxTree(tree, tree.WithChangedText(Microsoft.CodeAnalysis.Text.SourceText.From(
            tree.ToString().Replace("=> 1;", "=> 2;"))));
        GeneratorDriver second = r.Driver.RunGenerators(edited);
        var steps = second.GetRunResult().Results.Single(r => r.Generator.GetGeneratorType() == typeof(JobEntityGenerator)).TrackedSteps[JobEntityGenerator.TrackingName];
        Assert.That(steps.SelectMany(s => s.Outputs), Is.Not.Empty);
        Assert.That(steps.SelectMany(s => s.Outputs).Select(o => o.Reason),
            Is.All.EqualTo(IncrementalStepRunReason.Unchanged).Or.All.EqualTo(IncrementalStepRunReason.Cached));
    }

    [Test]
    public void GeneratedCode_CompilesAsCSharp9_WithoutWarnings_AndWithLatest()
    {
        const string src = @"
using Frent.Native;
public struct P { public float X; }
[InternalBufferCapacity(2)] public struct W : IBufferElementData { public int V; }
[WithAll(typeof(P))]
public partial struct Job : IJobEntity
{
    void Execute(Entity e, ref P p, ref DynamicBuffer<W> w, in DynamicBuffer<W> dummyNotAllowedTwice) { }
}
public partial struct Job2 : IJobEntity
{
    void Execute(Entity e, in Entity e2, ref P p, ref DynamicBuffer<W> w, [EntityIndexInQuery] int i, [ChunkIndexInQuery] int c, [EntityIndexInChunk] int r) { }
}";
        var r9 = Harness.Generate(src);
        Assert.That(r9.GeneratorDiagnostics.Select(d => d.Id), Is.EqualTo(new[] { "FNJE010" }), "the buffer passed twice is reported");
        Assert.That(r9.Run.GeneratedTrees, Has.Length.EqualTo(1));
        Assert.That(r9.CompileErrors.Select(d => d.ToString()), Is.Empty, r9.GeneratedText);
        Assert.That(r9.GeneratedFileDiagnostics.Select(d => d.ToString()), Is.Empty);

        var latest = Harness.Generate(src, LanguageVersion.Latest);
        Assert.That(latest.CompileErrors.Select(d => d.ToString()), Is.Empty);
        Assert.That(latest.GeneratedFileDiagnostics.Select(d => d.ToString()), Is.Empty);
    }

    [Test]
    public void EntityIndexInQuery_Snippet_DenseUnderFilter()
    {
        var asm = Harness.Load(@"
using Frent.Native;
public struct Flag : IEnableableComponent { public int V; }
public unsafe partial struct Idx : IJobEntity
{
    public int* Seen;
    void Execute(ref Flag f, [EntityIndexInQuery] int i) { f.V = i; System.Threading.Interlocked.Increment(ref Seen[i]); }
}
public static unsafe class Entry
{
    public static bool Run()
    {
        var w = NativeWorld.Create();
        for (int i = 0; i < 9000; i++) { var e = w.CreateEntity(new Flag()); if (i % 3 == 0) w.SetComponentEnabled<Flag>(e, false); }
        var q = Idx.CreateQuery(w);
        int n = q.CalculateEntityCount();
        int* seen = stackalloc int[n];
        new Idx { Seen = seen }.ScheduleParallel(q, new ScheduleOptions { MaxThreads = 4, MinItemsPerThread = 128 });
        bool ok = n == 6000;
        for (int i = 0; i < n; i++) ok &= seen[i] == 1;
        w.Dispose();
        return ok;
    }
}");
        Assert.That((bool)Harness.Invoke(asm, "Entry", "Run")!, Is.True);
    }

    [Test]
    public void ReadmeExample_Compiles()
    {
        var r = Harness.Generate(@"
using Frent.Native;
public struct Position { public float X, Y, Z; }
public struct Velocity { public float X, Y, Z; }
public struct Ship { }
public struct Frozen { }
public struct Waypoint : IBufferElementData { public float X, Y; }

[WithAll(typeof(Ship))]
[WithNone(typeof(Frozen))]
partial struct MoveJob : IJobEntity
{
    public float Dt;
    public EntityCommandBuffer.ParallelWriter Ecb;

    void Execute(Entity e, ref Position p, in Velocity v, DynamicBuffer<Waypoint> path,
                 [ChunkIndexInQuery] int sortKey, [EntityIndexInQuery] int index)
    {
        p.X += v.X * Dt;
        if (p.Y < -100) Ecb.DestroyEntity(sortKey, e);
    }
}

static class Use
{
    static void F(NativeWorld world, EntityCommandBuffer ecb)
    {
        var job = new MoveJob { Dt = 1 / 60f, Ecb = ecb.AsParallelWriter() };
        job.Run(world);
        job.ScheduleParallel(MoveJob.CreateQuery(world));
        SystemDesc desc = MoveJob.GetSystemDesc();
    }
}");
        Assert.That(r.GeneratorDiagnostics, Is.Empty);
        Assert.That(r.CompileErrors.Select(d => d.ToString()), Is.Empty);
    }
}
