using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.Emit;
using BenchmarkDotNet.Toolchains.CsProj;
using BenchmarkDotNet.Toolchains.DotNetCli;
using BenchmarkDotNet.Toolchains;
using Frent;
using Frent.Components;
using Frent.Systems;
using Frent.Updating;
using Perfolizer.Horology;

namespace Frent.Baseline;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.StartsWithSingle("--check"))
        {
            var b = new Reads();
            b.Setup();
            if (b.One() != 134209536 || b.Two() != 268419072 || b.Four() != 536838144 || b.Filter() != 67100672)
                throw new InvalidOperationException("Traversal checksum failed");
            b.Cleanup();
            var s = new Structural();
            s.SetupEmpty();
            if (s.Create() != Structural.N) throw new InvalidOperationException();
            if (s.Destroy() != 0) throw new InvalidOperationException();
            s.Cleanup();
            s.SetupFull();
            s.Add();
            if (!s.Edges()) throw new InvalidOperationException("Add failed");
            s.Remove();
            if (s.Edges()) throw new InvalidOperationException("Remove failed");
            s.Cleanup();
            var u = new Updates();
            u.Setup();
            u.Single(); u.Parallel();
            if (u.First() != 2 || u.Last() != 2) throw new InvalidOperationException("Update failed");
            u.Cleanup();
            Console.WriteLine("CHECKSUM PASS: 4 traversals, 4 structural operations and both update paths");
            return 0;
        }
        IToolchain tool = Environment.GetEnvironmentVariable("FRENT_BDN_ISOLATED") == "1" ? CsProjCoreToolchain.From(new NetCoreAppSettings("net10.0", null, "net10.0")) : InProcessEmitToolchain.Instance;
        var config = ManualConfig.Create(DefaultConfig.Instance).AddJob(Job.ShortRun.WithToolchain(tool).WithWarmupCount(3).WithIterationCount(7).WithIterationTime(TimeInterval.FromMilliseconds(180)).WithId("LocalBase"));
        var summaries = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config).ToArray();
        return summaries.Length == 0 || summaries.Any(s => s.HasCriticalValidationErrors || s.Reports.Any(r => !r.Success)) ? 1 : 0;
    }
    static bool StartsWithSingle(this string[] args, string value) => args.Length == 1 && args[0] == value;
}
public record struct A(int Value);
public record struct B(int Value);
public record struct C(int Value);
public record struct D(int Value);
public struct Skip;
public struct Extra;

[MemoryDiagnoser]
public class Reads
{
    const int N = 16384;
    World world = null!;
    Query<A> one = null!;
    Query<A,B> two = null!;
    Query<A,B,C,D> four = null!;
    Query filtered = null!;
    [GlobalSetup]
    public void Setup()
    {
        world = new();
        for (int i=0;i<N;i++)
        {
            var e = world.Create(new A(i),new B(i),new C(i),new D(i));
            if ((i&1)!=0) e.Add(default(Skip));
        }
        one=world.Query<A>(); two=world.Query<A,B>(); four=world.Query<A,B,C,D>();
        filtered=world.CreateQuery().With<A>().Without<Skip>().Build();
    }
    [Benchmark] public long One() { long sum=0; foreach (ref var a in one) sum+=a.Value; return sum; }
    [Benchmark] public long Two() { long sum=0; foreach(var (a,b) in two) sum+=a.Value.Value+b.Value.Value; return sum; }
    [Benchmark] public long Four() { long sum=0; foreach(var (a,b,c,d) in four) sum+=a.Value.Value+b.Value.Value+c.Value.Value+d.Value.Value; return sum; }
    [Benchmark] public long Filter() { long sum=0; foreach(ref var a in filtered.Enumerate<A>()) sum+=a.Value; return sum; }
    [GlobalCleanup] public void Cleanup() => world.Dispose();
}

[MemoryDiagnoser]
public class Structural
{
    public const int N=16384;
    World world=null!;
    Entity[] ids=null!;
    [GlobalSetup] public void Init() => ids=new Entity[N];
    [IterationSetup(Target=nameof(Create))] public void SetupEmpty() { world=new(); ids ??= new Entity[N]; }
    [IterationSetup(Targets=new[]{nameof(Destroy),nameof(Add)})] public void SetupFull() {SetupEmpty(); Create();}
    [IterationSetup(Target=nameof(Remove))] public void SetupExtra() {SetupFull(); Add();}
    [Benchmark] public int Create() {for(int i=0;i<N;i++) ids[i]=world.Create(default(A)); return world.EntityCount;}
    [Benchmark] public int Destroy() {foreach(var e in ids) e.Delete(); return world.EntityCount;}
    [Benchmark] public void Add() {foreach(var e in ids) e.Add(default(Extra));}
    [Benchmark] public void Remove() {foreach(var e in ids) e.Remove<Extra>();}
    public bool Edges() => ids[0].Has<Extra>() && ids[^1].Has<Extra>();
    [IterationCleanup] public void Cleanup() => world.Dispose();
}

[MemoryDiagnoser]
public class Updates
{
    const int N=16384;
    World world=null!;
    Entity first,last;
    [GlobalSetup]
    public void Setup()
    {
        world=new();
        for (int i=0;i<N;i++) {var e=world.Create(default(Step),1); if(i==0) first=e;if(i==N-1) last=e;}
    }
    [Benchmark] public void Single() => world.Update<SingleTick>();
    [Benchmark] public void Parallel() => world.Update<ParallelTick>();
    public int First() => first.Get<Step>().Count;
    public int Last() => last.Get<Step>().Count;
    [GlobalCleanup] public void Cleanup() => world.Dispose();
}
internal class SingleTick : UpdateTypeAttribute;
internal class ParallelTick : MultithreadUpdateTypeAttribute;
public struct Step : IUpdate<int>
{
    public int Count;
    [SingleTick,ParallelTick]
    public void Update(ref int value) => Count+=value;
}
